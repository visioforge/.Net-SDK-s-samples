using System.Diagnostics;
#if !MACCATALYST
using VisioForge.Core.UI.MAUI;
#endif


namespace PhotoCapture
{
    public partial class MainPage : ContentPage
    {
        private bool _isPreview = false;

#if !MACCATALYST
        private VisioForge.Core.PhotoCapture.PhotoCaptureView _photoCaptureCore;
        private VisioForge.Core.UI.MAUI.PhotoCaptureView photoCaptureView;
#endif

        /// <summary>
        /// Interaction logic for the MAUI Photo Capture demo's MainPage.
        /// Demonstrates how to initialize the camera, switch cameras, and capture photos using <see cref="VisioForge.Core.PhotoCapture.PhotoCaptureView"/>.
        /// </summary>
        public MainPage()
        {
            InitializeComponent();

#if !MACCATALYST
            photoCaptureView = new VisioForge.Core.UI.MAUI.PhotoCaptureView
            {
                HorizontalOptions = LayoutOptions.FillAndExpand,
                VerticalOptions = LayoutOptions.FillAndExpand
            };
            rootGrid.Add(photoCaptureView, 0, 0);
#else
            var notice = new Label
            {
                Text = "PhotoCapture is not supported on Mac Catalyst.",
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(16)
            };
            rootGrid.Add(notice, 0, 0);
            btCamera.IsEnabled = false;
            btPhoto.IsEnabled = false;
#endif

            Loaded += MainPage_Loaded;
        }

        /// <summary>
        /// Handles the Loaded event of the MainPage.
        /// Initiates the camera permission request process on supported platforms.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private async void MainPage_Loaded(object? sender, EventArgs e)
        {
            try
            {
                // Ask for permissions
#if __ANDROID__ || __MACOS__ || __IOS__
                await RequestCameraPermissionAsync();
#endif

#if __IOS__ && !__MACCATALYST__
                //RequestPhotoPermission();
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading page: {ex.Message}");
            }
        }

        /// <summary>
        /// Handles the layout changes of the page.
        /// Updates the camera preview on Android to ensure correct scaling and orientation.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private void MainPage_LayoutChanged(object? sender, EventArgs e)
        {
            Debug.WriteLine("MainPage_LayoutChanged");

#if __ANDROID__
            _photoCaptureCore?.UpdatePreview();
#endif
        }

        /// <summary>
        /// Handles the Loaded event of the ContentPage.
        /// Initializes the <see cref="VisioForge.Core.PhotoCapture.PhotoCaptureView"/> core logic and starts the camera.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private async void ContentPage_Loaded(object? sender, EventArgs e)
        {
#if !MACCATALYST
            try
            {
                this.SizeChanged += MainPage_LayoutChanged;

#if __ANDROID__ || __IOS__ || WINDOWS
                await RequestCameraPermissionAsync();
#endif

                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    _photoCaptureCore = (photoCaptureView.Handler as PhotoCaptureViewHandler).Core;

                    // On Windows the camera list is filled in the background; wait for it before reading it.
                    if (_photoCaptureCore != null)
                    {
                        var cameras = await _photoCaptureCore.GetCamerasAsync();
                        if (cameras.Count > 0)
                        {
                            // The selected camera may be gone (unplugged since the page was last shown).
                            if (PhotoConfig.CurrentCamera >= cameras.Count)
                            {
                                PhotoConfig.CurrentCamera = 0;
                            }

                            _photoCaptureCore.Camera = cameras[PhotoConfig.CurrentCamera];
                            await _photoCaptureCore.StartCameraAsync();
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in content page loaded: {ex.Message}");
            }
#else
            await Task.CompletedTask;
#endif
        }

        /// <summary>
        /// Asynchronously requests camera permissions from the user.
        /// Displays an alert if permission is denied but can be requested again.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        private async Task RequestCameraPermissionAsync()
        {
            var result = await Permissions.RequestAsync<Permissions.Camera>();

            // Check result from permission request. If it is allowed by the user, connect to scanner
            if (result == PermissionStatus.Granted)
            {
            }
            else
            {
                if (Permissions.ShouldShowRationale<Permissions.Camera>())
                {
                    if (await DisplayAlertAsync(null, "You need to allow access to the Camera", "OK", "Cancel"))
                        await RequestCameraPermissionAsync();
                }
            }
        }

        /// <summary>
        /// Handles the Unloaded event of the ContentPage.
        /// Disposes of the camera resources to free up system hardware.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private void ContentPage_Unloaded(object? sender, EventArgs e)
        {
#if !MACCATALYST
            _photoCaptureCore?.Dispose();
            _photoCaptureCore = null;
#endif
        }

        /// <summary>
        /// Handles the Click event of the camera switch button.
        /// Switches to the next camera in the list and restarts the stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private async void btCamera_Clicked(object? sender, EventArgs e)
        {
#if !MACCATALYST
            try
            {
                if (_photoCaptureCore.Cameras.Count < 2)
                {
                    return;
                }

                // Next camera in the list, back to the first after the last.
                PhotoConfig.CurrentCamera = (PhotoConfig.CurrentCamera + 1) % _photoCaptureCore.Cameras.Count;
                _photoCaptureCore.Camera = _photoCaptureCore.Cameras[PhotoConfig.CurrentCamera];

                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    await _photoCaptureCore.StopCameraAsync();
                    await _photoCaptureCore.StartCameraAsync();
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error switching camera: {ex.Message}");
            }
#else
            await Task.CompletedTask;
#endif
        }

        /// <summary>
        /// Handles the Click event of the take photo button.
        /// Captures a photo and saves it to the device, requesting photo library permissions if necessary.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private async void btPhoto_Clicked(object? sender, EventArgs e)
        {
#if !MACCATALYST
            try
            {
#if WINDOWS
                // Windows doesn't require photo permission for saving to Pictures library
                await photoCaptureView.SavePhotoAsync($"{Guid.NewGuid()}.jpg");
#else
                var status = await Permissions.RequestAsync<Permissions.Photos>();
                if (status == PermissionStatus.Granted)
                {
                    // Access granted
                    await photoCaptureView.SavePhotoAsync($"{Guid.NewGuid()}.jpg");
                }
                else
                {
                    // Access denied
                    await DisplayAlertAsync("Permission Required", "Photo permission is required to save photos.", "OK");
                }
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error taking photo: {ex.Message}");
                await DisplayAlertAsync("Error", $"Failed to take photo: {ex.Message}", "OK");
            }
#else
            await Task.CompletedTask;
#endif
        }
    }

}
