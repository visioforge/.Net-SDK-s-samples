namespace VST3_Audio_Effects_Demo_MB
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Interop;
    using System.Windows.Navigation;
    using VisioForge.Core;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.AudioProcessing;
    using VisioForge.Core.MediaBlocks.AudioRendering;
    using VisioForge.Core.MediaBlocks.Sinks;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.MediaBlocks.Special;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X.AudioEffects;
    using VisioForge.Core.Types.X.AudioEncoders;
    using VisioForge.Core.Types.X.Sources;

    /// <summary>
    /// Plays a microphone or a file through a chain of up to four VST 3 effects to the speakers, optionally recording the result.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        private const int MaxEffects = 4;

        /// <summary>
        /// One effect of the chain.
        /// </summary>
        private sealed class Slot
        {
            public string Path { get; set; }

            public string Name { get; set; }

            public VST3AudioBlock Block { get; set; }

            public override string ToString() => Name;
        }

        private readonly List<Slot> _slots = new List<Slot>();

        // The parameters of the selected effect as shown, each with its label and slider.
        private readonly List<(VST3ParameterInfo Info, TextBlock Label, Slider Slider)> _rows = new List<(VST3ParameterInfo, TextBlock, Slider)>();

        // Set while the sliders take values from the plug-in, so they are not sent back to it.
        private bool _updating;

        private MediaBlocksPipeline _pipeline;

        private Task _stopping = Task.CompletedTask;

        private bool _closing;

        private bool _closed;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                IsEnabled = true;
                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                foreach (var device in await DeviceEnumerator.Shared.AudioSourcesAsync())
                {
                    cbMicrophone.Items.Add(device.DisplayName);
                }

                foreach (var device in await DeviceEnumerator.Shared.AudioOutputsAsync())
                {
                    cbOutput.Items.Add(device.DisplayName);
                }

                cbMicrophone.SelectedIndex = cbMicrophone.Items.Count > 0 ? 0 : -1;
                cbOutput.SelectedIndex = cbOutput.Items.Count > 0 ? 0 : -1;
                edRecording.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "vst3-effects.mp3");

                // Plug-ins installed in the standard VST 3 folder: each is a .vst3 bundle folder (or an older single .vst3 file).
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VST3");
                if (Directory.Exists(folder))
                {
                    var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden };
                    foreach (var path in Directory.EnumerateFileSystemEntries(folder, "*.vst3", options))
                    {
                        // Skip the binary inside a bundle.
                        if (!Path.GetDirectoryName(path).Contains(".vst3", StringComparison.OrdinalIgnoreCase))
                        {
                            AddPluginChoice(path);
                        }
                    }
                }

                if (!VST3AudioBlock.IsAvailable())
                {
                    Log("The VST 3 host is not available: add the VisioForge.CrossPlatform.Core.Windows.Adds.x64 package.");
                    btAdd.IsEnabled = false;
                }
                else if (cbPlugins.Items.Count == 0)
                {
                    Log($"No plug-ins found in {folder}. Install one from the list below, or pick a bundle with '...'.");
                }
            }
            catch (Exception ex)
            {
                Log(ex.Message);

                if (!_closeAfterInit)
                {
                    MessageBox.Show(this, $"Error during initialization: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _loading = false;

                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        private void AddPluginChoice(string path)
        {
            var item = new ComboBoxItem { Content = Path.GetFileNameWithoutExtension(path), Tag = path, ToolTip = path };
            cbPlugins.Items.Add(item);
            cbPlugins.SelectedItem = item;
        }

        private void btBrowsePlugin_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select a .vst3 bundle folder" };
            if (dialog.ShowDialog() == true)
            {
                AddPluginChoice(dialog.FolderName);
            }
        }

        private void btAdd_Click(object sender, RoutedEventArgs e)
        {
            if (!(cbPlugins.SelectedItem is ComboBoxItem item))
            {
                return;
            }

            if (_slots.Count == MaxEffects)
            {
                Log($"The demo chains up to {MaxEffects} effects.");
                return;
            }

            var slot = new Slot { Path = (string)item.Tag };
            slot.Block = CreateBlock(slot, null, false);

            // The plug-in loads on the first call that needs it, here GetParameters (in ShowParameters).
            _slots.Add(slot);
            lbSlots.Items.Add(slot);
            lbSlots.SelectedItem = slot;
            slot.Name = slot.Block.ClassName;
            if (slot.Name == null)
            {
                Log($"'{slot.Path}' did not load: is it a 64-bit VST 3 audio effect?");
                RemoveSlot(slot);
                return;
            }

            lbSlots.Items.Refresh();
        }

        private VST3AudioBlock CreateBlock(Slot slot, byte[] state, bool bypass)
        {
            var block = new VST3AudioBlock(slot.Path) { Bypass = bypass };

            // A preset loaded in the plug-in's editor, or a plug-in that rebuilt its parameter list.
            block.ParametersChanged += (s, e) => Dispatcher.InvokeAsync(() =>
            {
                if (!_closing && dpParameters.IsEnabled && lbSlots.SelectedItem == slot && slot.Block == block)
                {
                    UpdateParameters(slot);
                }
            });

            if (state != null && !block.SetState(state))
            {
                Log($"{slot.Name}: its settings were not restored.");
            }

            return block;
        }

        private void btRemove_Click(object sender, RoutedEventArgs e)
        {
            if (lbSlots.SelectedItem is Slot slot)
            {
                RemoveSlot(slot);
            }
        }

        private void RemoveSlot(Slot slot)
        {
            slot.Block.Dispose();
            _slots.Remove(slot);
            lbSlots.Items.Remove(slot);
        }

        private void btEditor_Click(object sender, RoutedEventArgs e)
        {
            if (!(lbSlots.SelectedItem is Slot slot))
            {
                return;
            }

            try
            {
                if (!slot.Block.ShowEditor(new WindowInteropHelper(this).Handle))
                {
                    Log($"{slot.Name} has no editor window: use the parameters on the right.");
                }
            }
            catch (InvalidOperationException ex)
            {
                Log(ex.Message); // for example a VST 3 host build older than the SDK
            }
        }

        private void lbSlots_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ShowParameters();
        }

        private void btRefresh_Click(object sender, RoutedEventArgs e)
        {
            ShowParameters();
        }

        /// <summary>
        /// Lists the selected effect's parameters with a slider each. Values are normalized, 0.0 to 1.0.
        /// </summary>
        private void ShowParameters()
        {
            spParameters.Children.Clear();
            _rows.Clear();
            if (!(lbSlots.SelectedItem is Slot slot))
            {
                return;
            }

            foreach (var parameter in VisibleParameters(slot))
            {
                var label = new TextBlock { Text = parameter.Title, Margin = new Thickness(0, 6, 0, 0) };
                var slider = new Slider
                {
                    Minimum = 0,
                    Maximum = 1,
                    Value = parameter.Value,
                    IsEnabled = !parameter.Flags.HasFlag(VST3ParameterFlags.IsReadOnly),
                };

                // A parameter with steps (a switch, a list) snaps to them.
                if (parameter.StepCount > 0)
                {
                    slider.TickFrequency = 1.0 / parameter.StepCount;
                    slider.IsSnapToTickEnabled = true;
                }

                var id = parameter.ID;
                slider.ValueChanged += (s, e) =>
                {
                    if (!_updating)
                    {
                        slot.Block.SetParameter(id, e.NewValue);
                    }
                };

                spParameters.Children.Add(label);
                spParameters.Children.Add(slider);
                _rows.Add((parameter, label, slider));
            }
        }

        /// <summary>
        /// After ParametersChanged: the sliders take the new values (a preset loaded in the editor), and a
        /// changed list of parameters is shown again.
        /// </summary>
        private void UpdateParameters(Slot slot)
        {
            // Other parameters, another order, steps or flags: list them again.
            var parameters = VisibleParameters(slot);
            if (!parameters.Select(p => (p.ID, p.StepCount, p.Flags)).SequenceEqual(_rows.Select(r => (r.Info.ID, r.Info.StepCount, r.Info.Flags))))
            {
                ShowParameters();
                return;
            }

            _updating = true;
            for (var i = 0; i < parameters.Length; i++)
            {
                _rows[i].Label.Text = parameters[i].Title;
                _rows[i].Slider.Value = parameters[i].Value;
            }

            _updating = false;
        }

        /// <summary>
        /// The parameters that get a slider: not hidden ones, nor a value a plug-in left unset (NaN).
        /// </summary>
        private static VST3ParameterInfo[] VisibleParameters(Slot slot)
        {
            return slot.Block.GetParameters()
                .Where(p => !p.Flags.HasFlag(VST3ParameterFlags.IsHidden) && !double.IsNaN(p.Value))
                .ToArray();
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                mmLog.Clear();

                // The effects play to the speakers: without an audio output device there is nothing to hear.
                var speakers = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(d => d.DisplayName == cbOutput.Text);
                if (speakers == null)
                {
                    MessageBox.Show(this, "No audio output device found.");
                    return;
                }

                SetPlaying(true);
                btStop.IsEnabled = false; // until the pipeline runs

                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;
                _pipeline.OnStop += Pipeline_OnStop;

                // Look up the devices and read the file first: the blocks are built once nothing else is awaited.
                var microphone = rbMicrophone.IsChecked == true
                    ? (await DeviceEnumerator.Shared.AudioSourcesAsync()).First(d => d.DisplayName == cbMicrophone.Text)
                    : null;
                var file = microphone == null
                    ? await UniversalSourceSettings.CreateAsync(edFile.Text, renderVideo: false, renderAudio: true)
                    : null;
                if (_closing)
                {
                    return; // the window closed meanwhile and disposed the pipeline
                }

                var output = microphone != null
                    ? new SystemAudioSourceBlock(microphone.CreateSourceSettings()).Output
                    : new UniversalSourceBlock(file).AudioOutput;

                // The effects in the list order: each one's output feeds the next.
                foreach (var slot in _slots)
                {
                    _pipeline.Connect(output, slot.Block.Input);
                    output = slot.Block.Output;
                }

                // A microphone plays as it comes; a file plays at its own pace.
                var renderer = new AudioRendererBlock(speakers) { IsSync = rbFile.IsChecked == true };

                if (cbRecord.IsChecked == true)
                {
                    var tee = new TeeBlock(2, MediaBlockPadMediaType.Audio);
                    _pipeline.Connect(output, tee.Input);
                    _pipeline.Connect(tee.Outputs[0], renderer.Input);
                    _pipeline.Connect(tee.Outputs[1], new MP3OutputBlock(edRecording.Text, new MP3EncoderSettings()).Input);
                }
                else
                {
                    _pipeline.Connect(output, renderer.Input);
                }

                if (await _pipeline.StartAsync())
                {
                    btStop.IsEnabled = _pipeline != null; // a very short file may have ended already
                }
                else
                {
                    await StopAsync();
                }
            }
            catch (Exception ex)
            {
                Log(ex.Message);
                await StopAsync();
            }
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopAsync();
        }

        /// <summary>
        /// Stops and disposes the pipeline, once; a second call returns the stop already running.
        /// </summary>
        private Task StopAsync()
        {
            if (_pipeline != null)
            {
                var pipeline = _pipeline;
                _pipeline = null;
                _stopping = StopAsync(pipeline);
            }

            return _stopping;
        }

        /// <summary>
        /// The pipeline disposes its blocks, so each effect is loaded again with the settings it had
        /// (GetState, SetState): the chain can be edited and played again.
        /// </summary>
        private async Task StopAsync(MediaBlocksPipeline pipeline)
        {
            // The effects are disposed and loaded again meanwhile.
            gbEffects.IsEnabled = false;
            dpParameters.IsEnabled = false;
            try
            {
                await pipeline.StopAsync();

                if (_closing)
                {
                    await pipeline.DisposeAsync();
                    return; // the window disposes the effects
                }

                var states = _slots.Select(s => s.Block.GetState()).ToList();
                await pipeline.DisposeAsync();

                for (var i = 0; i < _slots.Count; i++)
                {
                    var old = _slots[i].Block;
                    if (states[i] == null)
                    {
                        Log($"{_slots[i].Name}: its settings could not be read (did it load?).");
                    }

                    old.Dispose(); // a block a failed start did not connect is not the pipeline's
                    _slots[i].Block = CreateBlock(_slots[i], states[i], old.Bypass);
                }

                lbSlots.Items.Refresh();
                ShowParameters();
            }
            catch (Exception ex)
            {
                Log(ex.Message);
            }

            gbEffects.IsEnabled = true;
            dpParameters.IsEnabled = true;
            SetPlaying(false);
        }

        private void SetPlaying(bool playing)
        {
            btStart.IsEnabled = !playing;
            btStop.IsEnabled = playing;

            // The chain is built when playback starts: effects are added and removed while stopped.
            gbSource.IsEnabled = !playing;
            gbOutput.IsEnabled = !playing;
            btAdd.IsEnabled = !playing && VST3AudioBlock.IsAvailable();
            btRemove.IsEnabled = !playing;
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        private void Pipeline_OnStop(object sender, EventArgs e)
        {
            // The end of a file, or an error: get ready to play again.
            Dispatcher.InvokeAsync(async () => await StopAsync());
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog();
            if (dialog.ShowDialog() == true)
            {
                edFile.Text = dialog.FileName;
                rbFile.IsChecked = true;
            }
        }

        private void btSelectRecording_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "MP3 files|*.mp3", FileName = edRecording.Text };
            if (dialog.ShowDialog() == true)
            {
                edRecording.Text = dialog.FileName;
                cbRecord.IsChecked = true;
            }
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }

        private void Log(string text)
        {
            Dispatcher.InvokeAsync(() => mmLog.AppendText(text + Environment.NewLine));
        }

        private async void Window_Closing(object sender, CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_closed)
            {
                return;
            }

            // Keep the window open until the pipeline has stopped and the SDK is destroyed, then close again.
            e.Cancel = true;
            if (_closing)
            {
                return;
            }

            _closing = true;
            IsEnabled = false;

            try
            {
                await StopAsync();
                foreach (var slot in _slots)
                {
                    slot.Block.Dispose();
                }

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }

            // Queued: when nothing was playing, the code above ran inside this Closing event, where Close() throws.
            _closed = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}
