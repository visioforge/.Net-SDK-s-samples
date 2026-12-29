using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using System.Diagnostics;


namespace MediaBlocks_Simple_Player_3D_Demo_WPF
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        private System.Timers.Timer _timer;

        private volatile bool _timerFlag;

        /// <summary>
        /// The duration of the current file, shown in the time label after playback stops.
        /// </summary>
        private TimeSpan _duration;

        private MediaBlocksPipeline _pipeline;

        private VideoRendererBlock _videoRenderer;

        private AudioRendererBlock _audioRenderer;

        private UniversalSourceBlock _fileSource;

        private ModelVisual3D _cubeModel;

        private ContainerUIElement3D _cubeContainer;

        private DispatcherTimer _animationTimer;

        private double _rotationAngle = 0;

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
                // We have to initialize the engine on start
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                var audioOutputDevices = (await AudioRendererBlock.GetDevicesAsync(AudioOutputDeviceAPI.DirectSound)).ToArray();
                cbAudioOutput.Items.Clear();
                if (audioOutputDevices.Length > 0)
                {
                    foreach (var item in audioOutputDevices)
                    {
                        cbAudioOutput.Items.Add(item.DisplayName);
                    }

                    cbAudioOutput.SelectedIndex = 0;
                }

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                // Initialize 3D scene
                Initialize3DScene();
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
        /// Initialize 3 d scene.
        /// </summary>
        private void Initialize3DScene()
        {
            // Create light sources
            var lightGroup = new Model3DGroup();
            lightGroup.Children.Add(new AmbientLight(Colors.White));
            lightGroup.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-1, -1, -1)));

            var lightModel = new ModelVisual3D();
            lightModel.Content = lightGroup;
            Viewport3D1.Children.Add(lightModel);

            // Create rainbow cube (hidden initially)
            _cubeModel = CreateRainbowCube();
            _cubeContainer = new ContainerUIElement3D();
            _cubeContainer.Children.Add(_cubeModel);
            _cubeContainer.Visibility = Visibility.Hidden;
            Viewport3D1.Children.Add(_cubeContainer);

            // Setup animation timer (but don't start it yet)
            _animationTimer = new DispatcherTimer();
            _animationTimer.Interval = TimeSpan.FromMilliseconds(16); // ~60 FPS
            _animationTimer.Tick += AnimationTimer_Tick;
        }

        /// <summary>
        /// Handles the animation timer tick event.
        /// </summary>
        private void AnimationTimer_Tick(object sender, EventArgs e)
        {
            // Rotate the cube
            _rotationAngle += 2;
            if (_rotationAngle >= 360)
                _rotationAngle = 0;

            var rotateTransform = new RotateTransform3D();
            var axisAngleRotation = new AxisAngleRotation3D(new Vector3D(1, 1, 0), _rotationAngle);
            rotateTransform.Rotation = axisAngleRotation;
            _cubeModel.Transform = rotateTransform;
        }

        /// <summary>
        /// Create rainbow cube.
        /// </summary>
        private ModelVisual3D CreateRainbowCube()
        {
            var model = new ModelVisual3D();
            var meshGroup = new Model3DGroup();

            // Define the 6 faces of the cube with rainbow colors
            var faces = new[]
            {
                new { Normal = new Vector3D(0, 0, 1), Color = Colors.Red },      // Front - Red
                new { Normal = new Vector3D(0, 0, -1), Color = Colors.Orange },  // Back - Orange
                new { Normal = new Vector3D(0, 1, 0), Color = Colors.Yellow },   // Top - Yellow
                new { Normal = new Vector3D(0, -1, 0), Color = Colors.Green },   // Bottom - Green
                new { Normal = new Vector3D(1, 0, 0), Color = Colors.Blue },     // Right - Blue
                new { Normal = new Vector3D(-1, 0, 0), Color = Colors.Violet }   // Left - Violet
            };

            // Create each face
            foreach (var face in faces)
            {
                var mesh = CreateCubeFace(face.Normal);
                var material = new DiffuseMaterial(new SolidColorBrush(face.Color));
                var geometryModel = new GeometryModel3D(mesh, material);
                meshGroup.Children.Add(geometryModel);
            }

            model.Content = meshGroup;
            return model;
        }

        /// <summary>
        /// Create cube face.
        /// </summary>
        private MeshGeometry3D CreateCubeFace(Vector3D normal)
        {
            var mesh = new MeshGeometry3D();
            
            // Determine which face we're creating based on the normal
            // Using 0.3 scale to make cube smaller
            double scale = 0.3;
            if (normal.Z > 0.5) // Front face
            {
                mesh.Positions.Add(new Point3D(-scale, -scale, scale));
                mesh.Positions.Add(new Point3D(scale, -scale, scale));
                mesh.Positions.Add(new Point3D(scale, scale, scale));
                mesh.Positions.Add(new Point3D(-scale, scale, scale));
            }
            else if (normal.Z < -0.5) // Back face
            {
                mesh.Positions.Add(new Point3D(scale, -scale, -scale));
                mesh.Positions.Add(new Point3D(-scale, -scale, -scale));
                mesh.Positions.Add(new Point3D(-scale, scale, -scale));
                mesh.Positions.Add(new Point3D(scale, scale, -scale));
            }
            else if (normal.Y > 0.5) // Top face
            {
                mesh.Positions.Add(new Point3D(-scale, scale, scale));
                mesh.Positions.Add(new Point3D(scale, scale, scale));
                mesh.Positions.Add(new Point3D(scale, scale, -scale));
                mesh.Positions.Add(new Point3D(-scale, scale, -scale));
            }
            else if (normal.Y < -0.5) // Bottom face
            {
                mesh.Positions.Add(new Point3D(-scale, -scale, -scale));
                mesh.Positions.Add(new Point3D(scale, -scale, -scale));
                mesh.Positions.Add(new Point3D(scale, -scale, scale));
                mesh.Positions.Add(new Point3D(-scale, -scale, scale));
            }
            else if (normal.X > 0.5) // Right face
            {
                mesh.Positions.Add(new Point3D(scale, -scale, scale));
                mesh.Positions.Add(new Point3D(scale, -scale, -scale));
                mesh.Positions.Add(new Point3D(scale, scale, -scale));
                mesh.Positions.Add(new Point3D(scale, scale, scale));
            }
            else // Left face
            {
                mesh.Positions.Add(new Point3D(-scale, -scale, -scale));
                mesh.Positions.Add(new Point3D(-scale, -scale, scale));
                mesh.Positions.Add(new Point3D(-scale, scale, scale));
                mesh.Positions.Add(new Point3D(-scale, scale, -scale));
            }

            // Add triangle indices (two triangles per face)
            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(1);
            mesh.TriangleIndices.Add(2);
            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(2);
            mesh.TriangleIndices.Add(3);

            return mesh;
        }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                edLog.Text = edLog.Text + e.Message + Environment.NewLine;
            }));
        }

        /// <summary>
        /// Pipeline on stop.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                _timer.Stop();
                _animationTimer.Stop();
                _cubeContainer.Visibility = Visibility.Hidden;
                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
            }));
        }

        /// <summary>
        /// Create engine async.
        /// </summary>
        private async Task CreateEngineAsync()
        {
            await StopEngineAsync();

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;
            _pipeline.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

            // No audio output device or no audio stream: play the video only.
            _audioRenderer = null;
            var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.DirectSound)).FirstOrDefault(device => device.DisplayName == cbAudioOutput.Text);

            _fileSource = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: audioOutputDevice != null, ignoreMediaInfoReader: true));

            _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);

            VideoView1.SetNativeRendering(false);            

            _pipeline.Connect(_fileSource.VideoOutput, _videoRenderer.Input);

            if (audioOutputDevice != null && _fileSource.AudioOutput != null)
            {
                _audioRenderer = new AudioRendererBlock(audioOutputDevice);
                _pipeline.Connect(_fileSource.AudioOutput, _audioRenderer.Input);
            }
        }

        /// <summary>
        /// Timer elapsed.
        /// </summary>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                _timerFlag = true;

                var position = await _pipeline.Position_GetAsync();
                var duration = await _pipeline.DurationAsync();

                Dispatcher.Invoke((Action)(() =>
                {
                    // Playback has stopped: keep the reset label.
                    if (!_timer.Enabled)
                    {
                        return;
                    }

                    // At the end of the file the pipeline may already report 0: keep the last real duration.
                    if (duration > TimeSpan.Zero)
                    {
                        _duration = duration;
                    }

                    tbTimeline.Maximum = (int)duration.TotalSeconds;

                    lbTime.Text = position.ToString("hh\\:mm\\:ss") + " | " + duration.ToString("hh\\:mm\\:ss");

                    if (tbTimeline.Maximum >= position.TotalSeconds)
                    {
                        tbTimeline.Value = (int)position.TotalSeconds;
                    }
                }));

                _timerFlag = false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Stop engine async.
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
        /// Destroy engine.
        /// </summary>
        private void DestroyEngine()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                _pipeline.Stop(true);
                _pipeline.Dispose();
                _pipeline = null;
            }
        }

        /// <summary>
        /// Handles the bt select file click event.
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
        /// Tb timeline value changed.
        /// </summary>
        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            try
            {
                if (!_timerFlag && _pipeline != null)
                {
                    await _pipeline.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(edFilename.Text) || (!edFilename.Text.Contains("://") && !File.Exists(edFilename.Text)))
                {
                    MessageBox.Show("Please select a file or enter a URL.");
                    return;
                }

                btStart.IsEnabled = false;

                _timer.Stop();
                _animationTimer.Stop();
                _cubeContainer.Visibility = Visibility.Hidden;

                edLog.Clear();

                await CreateEngineAsync();

                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    edLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await StopEngineAsync();

                    // The previous session's timer and cube animation stop too.
                    _timer.Stop();
                    _animationTimer.Stop();
                    _cubeContainer.Visibility = Visibility.Hidden;
                    tbTimeline.Value = 0;
                    lbTime.Text = "00:00:00 | 00:00:00";
                    return;
                }

                _duration = TimeSpan.Zero;
                _timer.Start();

                // Show and start cube rotation animation when playback starts
                _cubeContainer.Visibility = Visibility.Visible;
                _animationTimer.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                btStart.IsEnabled = true;
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _timer.Stop();
                _animationTimer.Stop();
                _cubeContainer.Visibility = Visibility.Hidden;

                if (_pipeline != null)
                {
                    await StopEngineAsync();
                }

                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt pause click event.
        /// </summary>
        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _pipeline.PauseAsync();
                _animationTimer.Stop();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _pipeline.ResumeAsync();
                _animationTimer.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Tb volume value changed.
        /// </summary>
        private void tbVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_audioRenderer != null)
            {
                _audioRenderer.Volume = tbVolume.Value / 100.0;
            }
        }

        /// <summary>
        /// Window closing.
        /// </summary>
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            _timer?.Stop();
            _animationTimer?.Stop();

            if (_pipeline != null)
            {
                DestroyEngine();
            }

            VisioForgeX.DestroySDK();
        }
    }
}
