using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;

namespace RTSP_RAW_Capture_Demo
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        // Preview pipeline (with decoding for display)
        private MediaBlocksPipeline _previewPipeline;
        private RTSPSourceBlock _previewSource;
        private VideoRendererBlock _videoRenderer;
        private AudioRendererBlock _audioRenderer;

        // Recording pipeline (RAW - no video decoding, optional audio re-encoding)
        private MediaBlocksPipeline _recordPipeline;
        private RTSPRAWSourceBlock _recordSource;
        private DecodeBinBlock _decodeBin;
        private AACEncoderBlock _audioEncoder;
        private MediaBlock _muxer;

        private bool _isPreviewStarted = false;
        private bool _isRecordingStarted = false;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Window loaded.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                // Initialize SDK
                Title += " [INITIALIZING SDK...]";
                IsEnabled = false;

                await VisioForgeX.InitSDKAsync();
                Title = Title.Replace(" [INITIALIZING SDK...]", "");
                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
                if (_closeAfterInit) return;

                edFilename.Text = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");

                LogMessage("SDK initialized successfully.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);

                if (!_closeAfterInit)
                {
                    MessageBox.Show($"Failed to initialize SDK: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _loading = false;

                IsEnabled = true;

                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        /// <summary>
        /// Log message.
        /// </summary>
        private void LogMessage(string message)
        {
            mmLog.Text += $"[{DateTime.Now:HH:mm:ss}] {message}\n";
            mmLog.ScrollToEnd();
        }

        /// <summary>
        /// Handles the bt start preview click event.
        /// </summary>
        private async void btStartPreview_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_isPreviewStarted)
                {
                    LogMessage("Preview is already started.");
                    return;
                }

                try
                {
                    LogMessage("Starting preview...");

                    // Create pipeline
                    _previewPipeline = new MediaBlocksPipeline();
                    _previewPipeline.OnError += Pipeline_OnError;

                    // Create RTSP source with decoding for preview
                    var rtspSettings = await RTSPSourceSettings.CreateAsync(
                        new Uri(edURL.Text),
                        edLogin.Text,
                        edPassword.Password,
                        cbAudioEnabled.IsChecked == true);

                    _previewSource = new RTSPSourceBlock(rtspSettings);

                    // Create video renderer for preview
                    _videoRenderer = new VideoRendererBlock(_previewPipeline, VideoView1);
                    _previewPipeline.Connect(_previewSource.VideoOutput, _videoRenderer.Input);

                    // Create audio renderer if the camera sends audio (no output with audio off or camera info without audio; compatibility mode keeps it)
                    if (_previewSource.AudioOutput != null)
                    {
                        _audioRenderer = new AudioRendererBlock();
                        _previewPipeline.Connect(_previewSource.AudioOutput, _audioRenderer.Input);
                    }

                    // Start pipeline
                    var result = await _previewPipeline.StartAsync();
                    if (result)
                    {
                        _isPreviewStarted = true;
                        lbStatus.Text = "Status: Preview Running";
                        LogMessage("Preview started successfully.");
                    }
                    else
                    {
                        LogMessage("Failed to start preview.");
                        await CleanupPreviewAsync();
                    }
                }
                catch (Exception ex)
                {
                    LogMessage($"Error starting preview: {ex.Message}");
                    MessageBox.Show($"Failed to start preview: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    await CleanupPreviewAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt stop preview click event.
        /// </summary>
        private async void btStopPreview_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!_isPreviewStarted)
                {
                    LogMessage("Preview is not running.");
                    return;
                }

                LogMessage("Stopping preview...");
                await CleanupPreviewAsync();
                lbStatus.Text = "Status: Preview Stopped";
                LogMessage("Preview stopped.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Cleanup preview async.
        /// </summary>
        private async Task CleanupPreviewAsync()
        {
            if (_previewPipeline != null)
            {
                _previewPipeline.OnError -= Pipeline_OnError;
                await _previewPipeline.StopAsync();
                await _previewPipeline.DisposeAsync();
                _previewPipeline = null;
            }

            _videoRenderer?.Dispose();
            _videoRenderer = null;

            _audioRenderer?.Dispose();
            _audioRenderer = null;

            _previewSource?.Dispose();
            _previewSource = null;

            _isPreviewStarted = false;
        }

        /// <summary>
        /// Handles the bt start record click event.
        /// </summary>
        private async void btStartRecord_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_isRecordingStarted)
                {
                    LogMessage("Recording is already started.");
                    return;
                }

                try
                {
                    LogMessage("Starting recording...");

                    // Create pipeline
                    _recordPipeline = new MediaBlocksPipeline();
                    _recordPipeline.OnError += Pipeline_OnError;

                    // Create RTSP RAW source (no video decoding)
                    RTSPRAWSourceSettings rtspSettings;
                    try
                    {
                        rtspSettings = await RTSPRAWSourceSettings.CreateAsync(
                            new Uri(edURL.Text),
                            edLogin.Text,
                            edPassword.Password,
                            cbAudioEnabled.IsChecked == true);
                    }
                    catch (Exception ex)
                    {
                        LogMessage($"Failed to connect to RTSP stream: {ex.Message}");
                        MessageBox.Show($"Failed to connect to RTSP stream: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                        await CleanupRecordingAsync();
                        return;
                    }

                    // Validate codec compatibility with target container
                    bool isMP4 = rbMP4Output.IsChecked == true;
                    string targetContainer = isMP4 ? "mp4" : "mpegts";

                    var mediaInfo = rtspSettings.GetInfo();
                    if (!CodecValidationHelper.IsCodecCompatibleWithContainer(mediaInfo, targetContainer, out string errorMessage))
                    {
                        LogMessage($"Codec compatibility error: {errorMessage}");
                        MessageBox.Show(errorMessage, "Codec Not Compatible", MessageBoxButton.OK, MessageBoxImage.Warning);
                        await CleanupRecordingAsync();
                        return;
                    }

                    string codec = CodecValidationHelper.GetVideoCodec(mediaInfo);
                    LogMessage($"Video codec detected: {codec ?? "Unknown"}");

                    _recordSource = new RTSPRAWSourceBlock(rtspSettings);

                    // Create muxer based on output format
                    if (isMP4)
                    {
                        _muxer = new MP4SinkBlock(new MP4SinkSettings(edFilename.Text));
                        LogMessage("Using MP4 muxer.");
                    }
                    else
                    {
                        _muxer = new MPEGTSSinkBlock(new MPEGTSSinkSettings(edFilename.Text));
                        LogMessage("Using MPEG-TS muxer.");
                    }

                    // Connect video (no re-encoding, RAW)
                    var inputVideoPad = (_muxer as IMediaBlockDynamicInputs).CreateNewInput(MediaBlockPadMediaType.Video);
                    _recordPipeline.Connect(_recordSource.VideoOutput, inputVideoPad);
                    LogMessage("Video connected (no re-encoding).");

                    // Connect audio
                    if (rtspSettings.AudioEnabled)
                    {
                        var inputAudioPad = (_muxer as IMediaBlockDynamicInputs).CreateNewInput(MediaBlockPadMediaType.Audio);

                        if (cbReencodeAudio.IsChecked == true)
                        {
                            // Re-encode audio to AAC
                            _decodeBin = new DecodeBinBlock(false, true, false)
                            {
                                DisableAudioConverter = true
                            };

                            _audioEncoder = new AACEncoderBlock(new AVENCAACEncoderSettings());

                            _recordPipeline.Connect(_recordSource.AudioOutput, _decodeBin.Input);
                            _recordPipeline.Connect(_decodeBin.AudioOutput, _audioEncoder.Input);
                            _recordPipeline.Connect(_audioEncoder.Output, inputAudioPad);
                            LogMessage("Audio connected (with AAC re-encoding).");
                        }
                        else
                        {
                            // No audio re-encoding
                            _recordPipeline.Connect(_recordSource.AudioOutput, inputAudioPad);
                            LogMessage("Audio connected (no re-encoding).");
                        }
                    }

                    // Start recording
                    var result = await _recordPipeline.StartAsync();
                    if (result)
                    {
                        _isRecordingStarted = true;
                        lbStatus.Text = "Status: Recording";
                        LogMessage($"Recording started to: {edFilename.Text}");
                    }
                    else
                    {
                        LogMessage("Failed to start recording.");
                        await CleanupRecordingAsync();
                    }
                }
                catch (Exception ex)
                {
                    LogMessage($"Error starting recording: {ex.Message}");
                    MessageBox.Show($"Failed to start recording: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    await CleanupRecordingAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt stop record click event.
        /// </summary>
        private async void btStopRecord_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!_isRecordingStarted)
                {
                    LogMessage("Recording is not running.");
                    return;
                }

                LogMessage("Stopping recording...");
                await CleanupRecordingAsync();
                lbStatus.Text = "Status: Recording Stopped";
                LogMessage("Recording stopped.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Cleanup recording async.
        /// </summary>
        private async Task CleanupRecordingAsync()
        {
            if (_recordPipeline != null)
            {
                _recordPipeline.OnError -= Pipeline_OnError;
                await _recordPipeline.StopAsync();
                await _recordPipeline.DisposeAsync();
                _recordPipeline = null;
            }

            (_muxer as IDisposable)?.Dispose();
            _muxer = null;

            _recordSource?.Dispose();
            _recordSource = null;

            _decodeBin?.Dispose();
            _decodeBin = null;

            _audioEncoder?.Dispose();
            _audioEncoder = null;

            _isRecordingStarted = false;
        }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                LogMessage($"Pipeline error: {e.Message}");
            });
        }

        /// <summary>
        /// Handles the bt browse click event.
        /// </summary>
        private void btBrowse_Click(object sender, RoutedEventArgs e)
        {
            var saveFileDialog = new SaveFileDialog();
            
            if (rbMP4Output.IsChecked == true)
            {
                saveFileDialog.Filter = "MP4 files (*.mp4)|*.mp4|All files (*.*)|*.*";
                saveFileDialog.DefaultExt = ".mp4";
            }
            else
            {
                saveFileDialog.Filter = "MPEG-TS files (*.ts)|*.ts|All files (*.*)|*.*";
                saveFileDialog.DefaultExt = ".ts";
            }

            saveFileDialog.FileName = edFilename.Text;

            if (saveFileDialog.ShowDialog() == true)
            {
                edFilename.Text = saveFileDialog.FileName;
            }
        }

        /// <summary>
        /// Lb video tutorial mouse left button up.
        /// </summary>
        private void lbVideoTutorial_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://www.visioforge.com/video-tutorials",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                LogMessage($"Failed to open video tutorial: {ex.Message}");
            }
        }

        /// <summary>
        /// Window closing.
        /// </summary>
        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_readyToClose)
            {
                return; // our own Close() after the teardown: let it through
            }

            if (_closing)
            {
                // The teardown is still running: block the repeated close, or the window
                // vanishes before the SDK shutdown completes.
                e.Cancel = true;
                return;
            }

            // The teardown awaits: hold the window open until it ends, then close for real.
            e.Cancel = true;
            _closing = true;

            try
            {
                // Stop and cleanup preview
                await CleanupPreviewAsync();

                // Stop and cleanup recording
                await CleanupRecordingAsync();

                // Cleanup SDK
                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                // The teardown is done: close for real.
                _readyToClose = true;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }
}
