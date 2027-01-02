// Copyright (c) Microsoft Corporation and Contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using VisioForge.Core.Helpers;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.Output;
using VisioForge.Core.Types.VideoCapture;
using VisioForge.Core.Types.VideoEffects;
using VisioForge.Core.Types;
using VisioForge.Core.VideoCapture;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Storage.Pickers;
using Windows.UI;
using Microsoft.UI.Windowing;
using VisioForge.Core.UI.WinUI;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Simple_Video_Capture;
/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class MainWindow : Window
{
    private System.Timers.Timer tmRecording = new System.Timers.Timer(1000);

    private VideoCaptureCore VideoCapture1;

    /// <summary>
    /// The format and frame rate the demo starts with: the ones the SDK picks for "use best".
    /// </summary>
    private string _defaultVideoFormat;

    private VideoFrameRate _defaultVideoFrameRate;

    private VisioForge.Core.UI.WinUI.VideoView _videoView;

    private bool disposedValue;

    public MainWindow()
    {
        this.InitializeComponent();
    }

        /// <summary>
        /// Handles the bt video capture device settings click event.
        /// </summary>
    private void btVideoCaptureDeviceSettings_Click(object sender, RoutedEventArgs e)
    {
        VideoCapture1.Video_CaptureDevice_SettingsDialog_Show(IntPtr.Zero, cbVideoInputDevice.SelectedValue.ToString());
    }

        /// <summary>
        /// Tb audio volume value changed.
        /// </summary>
    private void tbAudioVolume_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        VideoCapture1?.Audio_OutputDevice_Volume_Set((int)tbAudioVolume.Value);
    }

        /// <summary>
        /// Tb audio balance value changed.
        /// </summary>
    private void tbAudioBalance_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        VideoCapture1.Audio_OutputDevice_Balance_Set((int)tbAudioBalance.Value);
    }

        /// <summary>
        /// Cb output format selection changed.
        /// </summary>
    private void cbOutputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        switch (cbOutputFormat.SelectedIndex)
        {
            case 0:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".avi");
                    break;
                }
            case 1:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".wmv");
                    break;
                }
            case 2:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".mp4"); //-V3139
                    break;
                }
            case 3:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".mp4");
                    break;
                }
            case 4:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".gif");
                    break;
                }
            case 5:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".ts");
                    break;
                }
            case 6:
                {
                    edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".mov");
                    break;
                }
        }
    }

        /// <summary>
        /// Handles the bt select output click event.
        /// </summary>
    private async void btSelectOutput_Click(object sender, RoutedEventArgs e)
    {
        string filename = await SaveFileDialog(new List<string>() { ".mp4", ".avi", ".wmv", ".ts", ".mov", ".gif" });
        if (!string.IsNullOrEmpty(filename))
        {
            edOutput.Text = filename;
        }
    }

        /// <summary>
        /// Tb lightness value changed.
        /// </summary>
    private void tbLightness_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        IVideoEffectLightness lightness;
        var effect = VideoCapture1.Video_Effects_Get("Lightness");
        if (effect == null)
        {
            lightness = new VideoEffectLightness(true, (int)tbLightness.Value);
            VideoCapture1.Video_Effects_Add(lightness);
        }
        else
        {
            lightness = effect as IVideoEffectLightness;
            if (lightness != null)
            {
                lightness.Value = (int)tbLightness.Value;
            }
        }
    }

        /// <summary>
        /// Tb saturation value changed.
        /// </summary>
    private void tbSaturation_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (VideoCapture1 != null)
        {
            IVideoEffectSaturation saturation;
            var effect = VideoCapture1.Video_Effects_Get("Saturation");
            if (effect == null)
            {
                saturation = new VideoEffectSaturation((int)tbSaturation.Value);
                VideoCapture1.Video_Effects_Add(saturation);
            }
            else
            {
                saturation = effect as IVideoEffectSaturation;
                if (saturation != null)
                {
                    saturation.Value = (int)tbSaturation.Value;
                }
            }
        }
    }

        /// <summary>
        /// Tb contrast value changed.
        /// </summary>
    private void tbContrast_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        IVideoEffectContrast contrast;
        var effect = VideoCapture1.Video_Effects_Get("Contrast");
        if (effect == null)
        {
            contrast = new VideoEffectContrast(true, (int)tbContrast.Value);
            VideoCapture1.Video_Effects_Add(contrast);
        }
        else
        {
            contrast = effect as IVideoEffectContrast;
            if (contrast != null)
            {
                contrast.Value = (int)tbContrast.Value;
            }
        }
    }

        /// <summary>
        /// Tb darkness value changed.
        /// </summary>
    private void tbDarkness_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        IVideoEffectDarkness darkness;
        var effect = VideoCapture1.Video_Effects_Get("Darkness");
        if (effect == null)
        {
            darkness = new VideoEffectDarkness(true, (int)tbDarkness.Value);
            VideoCapture1.Video_Effects_Add(darkness);
        }
        else
        {
            darkness = effect as IVideoEffectDarkness;
            if (darkness != null)
            {
                darkness.Value = (int)tbDarkness.Value;
            }
        }
    }

        /// <summary>
        /// Handles the cb greyscale click event.
        /// </summary>
    private void cbGreyscale_Click(object sender, RoutedEventArgs e)
    {
        IVideoEffectGrayscale grayscale;
        var effect = VideoCapture1.Video_Effects_Get("Grayscale");
        if (effect == null)
        {
            grayscale = new VideoEffectGrayscale(cbGreyscale.IsChecked == true);
            VideoCapture1.Video_Effects_Add(grayscale);
        }
        else
        {
            grayscale = effect as IVideoEffectGrayscale;
            if (grayscale != null)
            {
                grayscale.Enabled = cbGreyscale.IsChecked == true;
            }
        }
    }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
    private async void btStop_Click(object sender, RoutedEventArgs e)
    {
        tmRecording.Stop();

        await VideoCapture1.StopAsync();
    }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
    private async void btResume_Click(object sender, RoutedEventArgs e)
    {
        await VideoCapture1.ResumeAsync();
    }

        /// <summary>
        /// Handles the bt pause click event.
        /// </summary>
    private async void btPause_Click(object sender, RoutedEventArgs e)
    {
        await VideoCapture1.PauseAsync();
    }

        /// <summary>
        /// Handles the cb invert click event.
        /// </summary>
    private void cbInvert_Click(object sender, RoutedEventArgs e)
    {
        IVideoEffectInvert invert;
        var effect = VideoCapture1.Video_Effects_Get("Invert");
        if (effect == null)
        {
            invert = new VideoEffectInvert(cbInvert.IsChecked == true);
            VideoCapture1.Video_Effects_Add(invert);
        }
        else
        {
            invert = effect as IVideoEffectInvert;
            if (invert != null)
            {
                invert.Enabled = cbInvert.IsChecked == true;
            }
        }
    }

        /// <summary>
        /// Create engine.
        /// </summary>
    private void CreateEngine()
    {
        VideoCapture1 = new VideoCaptureCore(_videoView as IVideoView);

        VideoCapture1.OnError += VideoCapture1_OnError;
    }

        /// <summary>
        /// Destroy engine.
        /// </summary>
    private void DestroyEngine()
    {
        if (VideoCapture1 != null)
        {
            VideoCapture1.OnError -= VideoCapture1_OnError;

            VideoCapture1.Dispose();
            VideoCapture1 = null;
        }
    }

        /// <summary>
        /// Save file dialog.
        /// </summary>
    private async Task<string> SaveFileDialog(List<string> defaultExts)    
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
            SuggestedFileName = "output",
            DefaultFileExtension = ".mp4"
        };
        picker.FileTypeChoices.Add("Video", defaultExts);

        var m_hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, m_hwnd);

        var file = await picker.PickSaveFileAsync();
        if (file != null)
        {
            return file.Path;
        }

        return string.Empty;
    }

        /// <summary>
        /// Handles the bt audio input device settings click event.
        /// </summary>
    private void btAudioInputDeviceSettings_Click(object sender, RoutedEventArgs e)
    {
        VideoCapture1.Audio_CaptureDevice_SettingsDialog_Show(IntPtr.Zero, cbAudioInputDevice.SelectedValue.ToString());
    }

        /// <summary>
        /// Log.
        /// </summary>
    private void Log(string txt)
    {
        DispatcherQueue.TryEnqueue(() => { mmLog.Text = mmLog.Text + txt + Environment.NewLine; });
    }

        /// <summary>
        /// Video capture 1 on error.
        /// </summary>
    private void VideoCapture1_OnError(object sender, ErrorsEventArgs e)
    {
        Log(e.Message);
    }

        /// <summary>
        /// Cb video input device selection changed.
        /// </summary>
    private void cbVideoInputDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (cbVideoInputDevice.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
        {
            cbVideoInputFormat.Items.Clear();

            var deviceItem =
                VideoCapture1.Video_CaptureDevices().FirstOrDefault(device => device.Name == e.AddedItems[0].ToString());
            if (deviceItem == null)
            {
                return;
            }

            foreach (var format in deviceItem.VideoFormats)
            {
                cbVideoInputFormat.Items.Add(format);
            }

            if (cbVideoInputFormat.Items.Count > 0)
            {
                // Start from the format the SDK picks for "use best" instead of the first listed one.
                var bestFormat = new VideoCaptureSource(deviceItem);
                _defaultVideoFormat = bestFormat.Format;
                _defaultVideoFrameRate = bestFormat.FrameRate;

                var formatIndex = deviceItem.VideoFormats.FindIndex(format => format.Name == _defaultVideoFormat);
                cbVideoInputFormat.SelectedIndex = formatIndex >= 0 ? formatIndex : 0;
                cbVideoInputFormat_SelectionChanged(null, null);
            }

            btVideoCaptureDeviceSettings.IsEnabled = deviceItem.DialogDefault;
        }
    }

        /// <summary>
        /// Cb audio input device selection changed.
        /// </summary>
    private void cbAudioInputDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (cbAudioInputDevice.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
        {
            cbAudioInputFormat.Items.Clear();

            var deviceItem = VideoCapture1.Audio_CaptureDevices().FirstOrDefault(device => device.Name == e.AddedItems[0].ToString());
            if (deviceItem == null)
            {
                return;
            }

            var defaultValue = "PCM, 44100 Hz, 16 Bits, 2 Channels";
            var defaultValueExists = false;
            foreach (string format in deviceItem.Formats)
            {
                cbAudioInputFormat.Items.Add(format);

                if (defaultValue == format)
                {
                    defaultValueExists = true;
                }
            }

            if (cbAudioInputFormat.Items.Count > 0)
            {
                cbAudioInputFormat.SelectedIndex = 0;

                if (defaultValueExists)
                {
                    cbAudioInputFormat.Text = defaultValue;
                }
            }

            cbAudioInputLine.Items.Clear();

            foreach (var line in deviceItem.Lines)
            {
                cbAudioInputLine.Items.Add(line);
            }

            if (cbAudioInputLine.Items.Count > 0)
            {
                cbAudioInputLine.SelectedIndex = 0;
            }

            btAudioInputDeviceSettings.IsEnabled = deviceItem.DialogDefault;
        }
    }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
    private async void btStart_Click(object sender, RoutedEventArgs e)
    {
        mmLog.Text = string.Empty;

        VideoCapture1.Video_Sample_Grabber_Enabled = true;

        VideoCapture1.Debug_Mode = cbDebugMode.IsChecked == true;
        VideoCapture1.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

        VideoCapture1.Audio_OutputDevice = "Default DirectSound Device";

        if (cbRecordAudio.IsChecked == true)
        {
            VideoCapture1.Audio_RecordAudio = true;
            VideoCapture1.Audio_PlayAudio = true;
        }
        else
        {
            VideoCapture1.Audio_RecordAudio = false;
            VideoCapture1.Audio_PlayAudio = false;
        }

        VideoCapture1.Audio_OutputDevice = cbAudioOutputDevice.SelectedValue.ToString();

        // apply capture params
        VideoCapture1.Video_CaptureDevice = new VideoCaptureSource(cbVideoInputDevice.SelectedValue.ToString());
        VideoCapture1.Video_CaptureDevice.Format = cbVideoInputFormat.SelectedValue.ToString();
        VideoCapture1.Video_CaptureDevice.Format_UseBest = false;

        VideoCapture1.Audio_CaptureDevice = new AudioCaptureSource(cbAudioInputDevice.SelectedValue.ToString());
        VideoCapture1.Audio_CaptureDevice.Format = cbAudioInputFormat.SelectedValue.ToString();

        if (cbVideoInputFrameRate.SelectedIndex != -1)
        {
            VideoCapture1.Video_CaptureDevice.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoInputFrameRate.SelectedValue.ToString()));
        }
        else
        {
            // The device constructor stored another format's rate. An empty box clears it.
            VideoCapture1.Video_CaptureDevice.FrameRate = VideoFrameRate.Empty;
        }

        if (rbPreview.IsChecked == true)
        {
            VideoCapture1.Mode = VideoCaptureMode.VideoPreview;
        }
        else
        {
            VideoCapture1.Mode = VideoCaptureMode.VideoCapture;

            VideoCapture1.Output_Filename = edOutput.Text;

            switch (cbOutputFormat.SelectedIndex)
            {
                case 0:
                    {
                        var aviOutput = new AVIOutput();
                        VideoCapture1.Output_Format = aviOutput;

                        break;
                    }
                case 1:
                    {
                        var wmvOutput = new WMVOutput();
                        VideoCapture1.Output_Format = wmvOutput;

                        break;
                    }
                case 2:
                    {
                        var mp4Output = new MP4Output();
                        VideoCapture1.Output_Format = mp4Output;

                        break;
                    }
                case 3:
                    {
                        var mp4Output = new MP4HWOutput();
                        VideoCapture1.Output_Format = mp4Output;

                        break;
                    }
                case 4:
                    {
                        var gifOutput = new AnimatedGIFOutput();
                        VideoCapture1.Output_Format = gifOutput;

                        break;
                    }
                case 5:
                    {
                        var tsOutput = new MPEGTSOutput();
                        VideoCapture1.Output_Format = tsOutput;

                        break;
                    }
                case 6:
                    {
                        var movOutput = new MOVOutput();
                        VideoCapture1.Output_Format = movOutput;

                        break;
                    }
            }
        }

        VideoCapture1.Video_Effects_Enabled = true;
        VideoCapture1.Video_Effects_Clear();
        ConfigureVideoEffects();

        await VideoCapture1.StartAsync();

        tcMain.SelectedIndex = 3;
        tmRecording.Start();
    }

        /// <summary>
        /// Configure video effects.
        /// </summary>
    private void ConfigureVideoEffects()
    {
        if (tbLightness.Value > 0)
        {
            tbLightness_ValueChanged(null, null);
        }

        if (tbSaturation.Value < 255)
        {
            tbSaturation_ValueChanged(null, null);
        }

        if (tbContrast.Value > 0)
        {
            tbContrast_ValueChanged(null, null);
        }

        if (tbDarkness.Value > 0)
        {
            tbDarkness_ValueChanged(null, null);
        }

        if (cbGreyscale.IsChecked == true)
        {
            cbGreyscale_Click(null, null);
        }

        if (cbInvert.IsChecked == true)
        {
            cbInvert_CheckedChanged(null, null);
        }

        if (cbFlipX.IsChecked == true)
        {
            cbFlipX_Checked(null, null);
        }

        if (cbFlipY.IsChecked == true)
        {
            cbFlipY_Checked(null, null);
        }

        if (cbTextLogo.IsChecked == true)
        {
            cbTextLogo_Click(null, null);
        }

        if (cbImageLogo.IsChecked == true)
        {
            cbImageLogo_Click(null, null);
        }
    }

        /// <summary>
        /// Cb video input format selection changed.
        /// </summary>
    private void cbVideoInputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(cbVideoInputFormat.SelectedValue?.ToString()) || string.IsNullOrEmpty(cbVideoInputDevice.SelectedValue.ToString()))
        {
            return;
        }

        if (cbVideoInputDevice.SelectedIndex != -1)
        {
            var deviceItem = VideoCapture1.Video_CaptureDevices().FirstOrDefault(device => device.Name == cbVideoInputDevice.SelectedValue.ToString());
            if (deviceItem == null)
            {
                return;
            }

            var videoFormat = deviceItem.VideoFormats.FirstOrDefault(format => format.Name == cbVideoInputFormat.SelectedValue.ToString());
            if (videoFormat == null)
            {
                return;
            }

            cbVideoInputFrameRate.Items.Clear();
            foreach (var frameRate in videoFormat.FrameRates)
            {
                cbVideoInputFrameRate.Items.Add(frameRate.ToString(CultureInfo.CurrentCulture));
            }

            if (cbVideoInputFrameRate.Items.Count > 0)
            {
                // The "use best" default keeps its own frame rate; any other format starts at the first rate.
                var index = 0;
                if (videoFormat.Name == _defaultVideoFormat)
                {
                    var rateIndex = cbVideoInputFrameRate.Items.IndexOf(_defaultVideoFrameRate.ToString(CultureInfo.CurrentCulture));
                    if (rateIndex >= 0)
                    {
                        index = rateIndex;
                    }
                }

                cbVideoInputFrameRate.SelectedIndex = index;
            }
        }
    }

        /// <summary>
        /// Update recording time.
        /// </summary>
    private void UpdateRecordingTime()
    {
        var ts = VideoCapture1.Duration_Time();

        if (Math.Abs(ts.TotalMilliseconds) < 0.01)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            lbTimestamp.Text = "Recording time: " + ts.ToString(@"hh\:mm\:ss");
        });
    }

        /// <summary>
        /// Handles the cb invert checked changed event.
        /// </summary>
    private void cbInvert_CheckedChanged(object sender, RoutedEventArgs e)
    {

    }

        /// <summary>
        /// Cb flip checked.
        /// </summary>
    private void cbFlipX_Checked(object sender, RoutedEventArgs e)
    {
        IVideoEffectFlipDown flip;
        var effect = VideoCapture1.Video_Effects_Get("FlipDown");
        if (effect == null)
        {
            flip = new VideoEffectFlipHorizontal(cbFlipX.IsChecked == true);
            VideoCapture1.Video_Effects_Add(flip);
        }
        else
        {
            flip = effect as IVideoEffectFlipDown;
            if (flip != null)
            {
                flip.Enabled = cbFlipX.IsChecked == true;
            }
        }
    }

        /// <summary>
        /// Cb flip checked.
        /// </summary>
    private void cbFlipY_Checked(object sender, RoutedEventArgs e)
    {
        IVideoEffectFlipRight flip;
        var effect = VideoCapture1.Video_Effects_Get("FlipRight");
        if (effect == null)
        {
            flip = new VideoEffectFlipVertical(cbFlipY.IsChecked == true);
            VideoCapture1.Video_Effects_Add(flip);
        }
        else
        {
            flip = effect as IVideoEffectFlipRight;
            if (flip != null)
            {
                flip.Enabled = cbFlipY.IsChecked == true;
            }
        }
    }

        /// <summary>
        /// Window closing.
        /// </summary>
    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        DestroyEngine();
    }

        /// <summary>
        /// Dispose.
        /// </summary>
    private void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                tmRecording?.Dispose();
                tmRecording = null;

                VideoCapture1?.Dispose();
                VideoCapture1 = null;
            }

            // TODO: free unmanaged resources (unmanaged objects) and override finalizer
            // TODO: set large fields to null
            disposedValue = true;
        }
    }

    // // TODO: override finalizer only if 'Dispose(bool disposing)' has code to free unmanaged resources
    // ~Window1()
    // {
    //     // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
    //     Dispose(disposing: false);
    // }

        /// <summary>
        /// Dispose.
        /// </summary>
    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

        /// <summary>
        /// Handles the cb text logo click event.
        /// </summary>
    private void cbTextLogo_Click(object sender, RoutedEventArgs e)
    {
        IVideoEffectTextLogo textLogo;
        var effect = VideoCapture1.Video_Effects_Get("TextLogo");
        if (effect == null)
        {
            textLogo = new VideoEffectTextLogo(cbTextLogo.IsChecked == true) { Text = "Hello world!" };
            VideoCapture1.Video_Effects_Add(textLogo);
        }
        else
        {
            textLogo = effect as IVideoEffectTextLogo;
            if (textLogo != null)
            {
                textLogo.Enabled = cbTextLogo.IsChecked == true;
            }
        }
    }

        /// <summary>
        /// Handles the cb image logo click event.
        /// </summary>
    private void cbImageLogo_Click(object sender, RoutedEventArgs e)
    {
        IVideoEffectImageLogo textLogo;
        var effect = VideoCapture1.Video_Effects_Get("ImageLogo");
        if (effect == null)
        {
            var imagePath = Path.Combine(AppContext.BaseDirectory, "Assets", "LogoOverlay.png");
            textLogo = new VideoEffectImageLogo(cbImageLogo.IsChecked == true) { Filename = imagePath };
            VideoCapture1.Video_Effects_Add(textLogo);
        }
        else
        {
            textLogo = effect as IVideoEffectImageLogo;
            if (textLogo != null)
            {
                textLogo.Enabled = cbImageLogo.IsChecked == true;
            }
        }
    }

        /// <summary>
        /// Set icon.
        /// </summary>
    private void SetIcon()
    {
        try
        {
            IntPtr windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
            WindowId windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
            var appWindow = AppWindow.GetFromWindowId(windowId);
            appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "visioforge_main_icon.ico"));
        }
        catch (Exception ex)
        {
            // Ignore icon setting errors - not critical for functionality
            System.Diagnostics.Debug.WriteLine($"Failed to set window icon: {ex.Message}");
        }
    }

    private bool _isInitiated = false;

        /// <summary>
        /// Window activated.
        /// </summary>
    private void Window_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (_isInitiated)
        {
            return;
        }

        _isInitiated = true;

        _videoView = new VideoView(canvasControl);

        CreateEngine();

        Title = $"Video Capture SDK .Net - Simple Video Capture Demo for WinUI 3 Desktop (SDK v{VideoCapture1.SDK_Version()})";

        SetIcon();

        tmRecording.Elapsed += (senderx, args) => { UpdateRecordingTime(); };

        cbOutputFormat.SelectedIndex = 2;

        foreach (var device in VideoCapture1.Video_CaptureDevices())
        {
            cbVideoInputDevice.Items.Add(device.Name);
        }

        if (cbVideoInputDevice.Items.Count > 0)
        {
            cbVideoInputDevice.SelectedIndex = 0;
        }

        cbVideoInputDevice_SelectionChanged(null, null);

        foreach (var device in VideoCapture1.Audio_CaptureDevices())
        {
            cbAudioInputDevice.Items.Add(device.Name);
        }

        if (cbAudioInputDevice.Items.Count > 0)
        {
            cbAudioInputDevice.SelectedIndex = 0;
            cbAudioInputDevice_SelectionChanged(null, null);
        }

        cbAudioInputLine.Items.Clear();

        if (!string.IsNullOrEmpty(cbAudioInputDevice.SelectedValue.ToString()))
        {
            var deviceItem =
                VideoCapture1.Audio_CaptureDevices().FirstOrDefault(device => device.Name == cbAudioInputDevice.SelectedValue.ToString());
            if (deviceItem != null)
            {
                foreach (var line in deviceItem.Lines)
                {
                    cbAudioInputLine.Items.Add(line);
                }

                if (cbAudioInputLine.Items.Count > 0)
                {
                    cbAudioInputLine.SelectedIndex = 0;
                }
            }
        }

        string defaultAudioRenderer = string.Empty;
        foreach (string audioOutputDevice in VideoCapture1.Audio_OutputDevices())
        {
            cbAudioOutputDevice.Items.Add(audioOutputDevice);

            if (audioOutputDevice.Contains("Default DirectSound Device"))
            {
                defaultAudioRenderer = audioOutputDevice;
            }
        }

        if (cbAudioOutputDevice.Items.Count > 0)
        {
            if (string.IsNullOrEmpty(defaultAudioRenderer))
            {
                cbAudioOutputDevice.SelectedIndex = 0;
            }
            else
            {
                cbAudioOutputDevice.SelectedValue = defaultAudioRenderer;
            }
        }

        edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");
    }
}
