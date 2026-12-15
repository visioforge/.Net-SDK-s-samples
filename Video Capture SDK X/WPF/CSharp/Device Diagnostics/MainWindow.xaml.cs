using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Device_Diagnostics.Diagnostics;
using Microsoft.Win32;
using VisioForge.Core.Types;

namespace Device_Diagnostics
{
    /// <summary>
    /// Device Diagnostics: scan devices, probe one source for 5 seconds and save a scrubbed ZIP for support.
    /// </summary>
    public partial class MainWindow : Window
    {
        private const string DefaultFormatLabel = "(default)";

        private readonly Collector _collector = new Collector();
        private CancellationTokenSource _cts;
        private bool _busy;
        private bool _closeRequested;
        private string _lastFolder;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _busy = true;
            UpdateButtons();
            try
            {
                await _collector.InitializeAsync();
            }
            catch (Exception ex)
            {
                StatusText.Text = "Initialization failed: " + ex.Message;
                _busy = false;
                UpdateButtons();
                CloseIfRequested();
                return;
            }

            _busy = false;
            UpdateButtons();
            StatusText.Text = _collector.Report.System.GstreamerFound
                ? "Ready. Click Scan."
                : "SDK initialization failed: " + _collector.Report.InitError;
            CloseIfRequested();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_busy)
            {
                // Let the running scan/probe stop and tear its engine down before the window closes.
                _cts?.Cancel();
                _closeRequested = true;
                e.Cancel = true;
            }
        }

        private void CloseIfRequested()
        {
            if (_closeRequested)
            {
                Close();
            }
        }

        private async void BtnScan_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }

            _cts = new CancellationTokenSource();
            _busy = true;
            UpdateButtons();
            try
            {
                StatusText.Text = "Scanning...";
                await _collector.ScanAsync(msg => StatusText.Text = msg, _cts.Token);
                RebindDevices();
                StatusText.Text = $"Scan finished: {_collector.Report.Devices.Count} device(s), {_collector.Report.ScanErrors.Count} scan error(s).";
            }
            catch (OperationCanceledException)
            {
                RebindDevices();
                StatusText.Text = "Scan cancelled.";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Scan failed: " + ex.Message;
            }
            finally
            {
                _busy = false;
                _cts.Dispose();
                _cts = null;
                UpdateButtons();
                CloseIfRequested();
            }
        }

        private void BtnLicence_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Load licence",
                Filter = "VisioForge licence (*.vflicense)|*.vflicense|All files (*.*)|*.*"
            };

            if (dialog.ShowDialog(this) == true)
            {
                try
                {
                    _collector.LoadLicence(File.ReadAllBytes(dialog.FileName));
                    StatusText.Text = "Licence loaded: " + Path.GetFileName(dialog.FileName);
                }
                catch (Exception ex)
                {
                    StatusText.Text = "Licence load failed: " + ex.Message;
                }
            }
        }

        private async void BtnProbe_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }

            var device = DeviceList.SelectedItem as DeviceEntry;
            if (device == null)
            {
                return;
            }

            var requestedFormat = FormatCombo.SelectedItem as string;
            if (requestedFormat == DefaultFormatLabel)
            {
                requestedFormat = null;
            }

            var login = device.Kind == "onvif" ? LoginBox.Text : null;
            var password = device.Kind == "onvif" ? PasswordInput.Password : null;

            _cts = new CancellationTokenSource();
            _busy = true;
            UpdateButtons();
            try
            {
                StatusText.Text = "Probing " + device.Name + "...";
                var entry = await _collector.ProbeAsync(device, requestedFormat, login, password, VideoView1 as IVideoView, _cts.Token);
                RebindDevices();
                DeviceList.SelectedItem = device;
                StatusText.Text = DescribeProbe(entry);
            }
            catch (OperationCanceledException)
            {
                StatusText.Text = "Probe cancelled.";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Probe failed: " + ex.Message;
            }
            finally
            {
                _busy = false;
                _cts.Dispose();
                _cts = null;
                UpdateButtons();
                CloseIfRequested();
            }
        }

        private async void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            UpdateButtons();
            try
            {
                var defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge Diagnostics");
                Directory.CreateDirectory(defaultFolder);

                var dialog = new OpenFolderDialog
                {
                    Title = "Select the report folder",
                    InitialDirectory = _lastFolder ?? defaultFolder
                };

                if (dialog.ShowDialog(this) != true)
                {
                    return;
                }

                var folder = dialog.FolderName;
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                var zipPath = Path.Combine(folder, "VisioForgeDiagnostics_" + stamp + ".zip");

                // The snapshot sits beside the ZIP, never inside it.
                string snapshotName = null;
                if (_collector.HasSnapshot && _collector.LastSnapshotProbe != null && File.Exists(_collector.SnapshotTempPath))
                {
                    snapshotName = "VisioForgeDiagnostics_" + stamp + "_snapshot.jpg";
                    File.Copy(_collector.SnapshotTempPath, Path.Combine(folder, snapshotName), true);
                }

                ReportBuilder.AttachSnapshot(_collector.Report, snapshotName == null ? null : _collector.LastSnapshotProbe, snapshotName);

                _collector.Report.CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                var logs = _collector.GetLogFiles();
                await Task.Run(() => ReportBuilder.WriteZip(_collector.Report, zipPath, logs, _collector.Scrubber));

                _lastFolder = folder;
                StatusText.Text = "Report saved: " + zipPath;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Save failed: " + ex.Message;
            }
            finally
            {
                _busy = false;
                UpdateButtons();
                CloseIfRequested();
            }
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            var folder = _lastFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge Diagnostics");
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
        }

        private void DeviceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var device = DeviceList.SelectedItem as DeviceEntry;
            if (device != null && device.Formats.Count > 0)
            {
                FormatCombo.ItemsSource = new[] { DefaultFormatLabel }.Concat(device.Formats).ToList();
                FormatCombo.SelectedIndex = 0;
            }
            else
            {
                FormatCombo.ItemsSource = null;
            }

            UpdateButtons();
        }

        private void RebindDevices()
        {
            DeviceList.ItemsSource = null;
            DeviceList.ItemsSource = _collector.Report.Devices;
        }

        private string DescribeProbe(ProbeEntry entry)
        {
            var text = "Probe " + entry.Device + ": "
                + entry.FramesReceived.ToString(CultureInfo.InvariantCulture) + " frame(s), "
                + "first " + (entry.FirstFrameMs.HasValue ? entry.FirstFrameMs.Value.ToString("0.#", CultureInfo.InvariantCulture) + " ms" : "none") + ", "
                + "fps " + (entry.DeliveredFps.HasValue ? entry.DeliveredFps.Value.ToString("0.##", CultureInfo.InvariantCulture) : "none") + ", "
                + "duration " + entry.DurationMs.ToString("0.#", CultureInfo.InvariantCulture) + " ms";

            if (_collector.HasSnapshot && _collector.LastSnapshotProbe == entry)
            {
                text += ", snapshot saved beside the ZIP";
            }

            if (entry.Errors.Count > 0)
            {
                text += "; errors: " + _collector.Scrubber.Scrub(string.Join(" | ", entry.Errors));
            }

            return text;
        }

        private void UpdateButtons()
        {
            var device = DeviceList.SelectedItem as DeviceEntry;
            var onvif = device != null && device.Kind == "onvif";

            BtnScan.IsEnabled = !_busy;
            BtnLicence.IsEnabled = !_busy;
            BtnProbe.IsEnabled = !_busy && device != null;
            BtnSave.IsEnabled = !_busy;
            BtnOpenFolder.IsEnabled = !_busy;
            BtnCancel.IsEnabled = _busy && _cts != null;

            FormatCombo.IsEnabled = !_busy && device != null && device.Formats.Count > 0;
            LoginBox.IsEnabled = !_busy && onvif;
            PasswordInput.IsEnabled = !_busy && onvif;
        }
    }
}
