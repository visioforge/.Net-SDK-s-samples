using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.AudioVisualizers;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioVisualizers;
using VisioForge.Core.Types.X.Sources;

namespace LibVisual_Demo
{
    /// <summary>
    /// Audio visualizer demo: plays an audio file and renders the selected visualizer with the Media Blocks SDK.
    /// </summary>
    public partial class MainWindow : Window
    {
        /// <summary>
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// Set when the window is closed while the SDK is still starting.
        /// </summary>
        private bool _closeAfterInit;

        /// <summary>
        /// Set while the SDK is starting: the init and the UI it re-enables after it.
        /// </summary>
        private bool _loading;

        /// <summary>
        /// Initializes a new instance of the <see cref="MainWindow"/> class.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();

            cbVisualizer.SelectedIndex = 0;
        }

        /// <summary>
        /// Handles the Loaded event of the Window.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                // The first start builds the GStreamer registry.
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");
                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);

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

        /// <summary>
        /// Creates the visualizer selected in the picker.
        /// </summary>
        private static MediaBlock CreateVisualizer(int index)
        {
            switch (index)
            {
                case 1:
                    return new SpectrascopeBlock();
                case 2:
                    return new SynaescopeBlock();
                case 3:
                    return new SpacescopeBlock(new SpacescopeSettings { Style = SpacescopeSettingsStyle.Lines });
                default:
                    return new WavescopeBlock(new WavescopeSettings { Style = WavescopeSettingsStyle.Lines });
            }
        }

        /// <summary>
        /// Builds the pipeline: the audio file is split between the visualizer and the audio output.
        /// </summary>
        private async Task CreateEngineAsync(string filename)
        {
            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            // sslStrict: an https source must present a certificate the system trusts.
            var fileSource = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(filename), renderVideo: true, renderAudio: true, renderSubtitle: false, ignoreMediaInfoReader: false, deepDiscovery: false, context: null, sslStrict: true));
            var tee = new TeeBlock(2, MediaBlockPadMediaType.Audio);
            var visualizer = CreateVisualizer(cbVisualizer.SelectedIndex);
            var videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);
            var audioRenderer = new AudioRendererBlock();

            _pipeline.Connect(fileSource.AudioOutput, tee.Input);
            _pipeline.Connect(tee.Outputs[0], visualizer.Input);
            _pipeline.Connect(visualizer.Output, videoRenderer.Input);
            _pipeline.Connect(tee.Outputs[1], audioRenderer.Input);
        }

        /// <summary>
        /// Stops and disposes the pipeline.
        /// </summary>
        private async Task StopEngineAsync()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                await _pipeline.StopAsync(true);
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }
        }

        /// <summary>
        /// Restores the controls to the idle state.
        /// </summary>
        private void SetIdleUi()
        {
            btStart.IsEnabled = true;
            cbVisualizer.IsEnabled = true;
            btSelectFile.IsEnabled = true;
            btStop.IsEnabled = false;
        }

        /// <summary>
        /// Handles the OnError event of the Pipeline.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                UpdateStatus(e.Message);
            }));
        }

        /// <summary>
        /// Handles the OnStop event of the Pipeline: the file has played to its end.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                SetIdleUi();
                UpdateStatus("Playback finished.");
            }));
        }

        /// <summary>
        /// Handles the Click event of the btSelectFile control.
        /// </summary>
        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog();
            if (dialog.ShowDialog() == true)
            {
                edFilename.Text = dialog.FileName;
            }
        }

        /// <summary>
        /// Handles the Click event of the btStart control.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            var filename = edFilename.Text;
            if (string.IsNullOrWhiteSpace(filename) || (!filename.Contains("://") && !File.Exists(filename)))
            {
                MessageBox.Show("Please select an audio file.");
                return;
            }

            btStart.IsEnabled = false;
            cbVisualizer.IsEnabled = false;
            btSelectFile.IsEnabled = false;

            try
            {
                // A previous run that ended at the end of the file keeps its pipeline until the next start.
                await StopEngineAsync();

                await CreateEngineAsync(filename);
                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    UpdateStatus("Failed to start the pipeline.");
                    try { await _pipeline.StopAsync(true); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await StopEngineAsync();
                    SetIdleUi();
                    return;
                }

                btStop.IsEnabled = true;
                UpdateStatus("Playing.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                await StopEngineAsync();
                SetIdleUi();
                UpdateStatus($"Error: {ex.Message}");
            }
        }

        /// <summary>
        /// Handles the Click event of the btStop control.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopEngineAsync();
            SetIdleUi();
            UpdateStatus("Stopped.");
        }

        /// <summary>
        /// Writes a timestamped message to the status bar.
        /// </summary>
        private void UpdateStatus(string message)
        {
            tbStatus.Text = $"{DateTime.Now:HH:mm:ss} - {message}";
        }

        /// <summary>
        /// Handles the Closing event of the Window.
        /// </summary>
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                _pipeline.Stop(true);
                _pipeline.Dispose();
                _pipeline = null;
            }

            VisioForgeX.DestroySDK();
        }
    }
}
