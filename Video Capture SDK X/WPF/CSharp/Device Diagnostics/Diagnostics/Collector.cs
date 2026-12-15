using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoDecoders;
using VisioForge.Core.ONVIFX;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.VideoCapture;
using VisioForge.Core.Types.X.Decklink;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;
using VisioForge.Core.VideoCapture;
using VisioForge.Core.VideoCaptureX;

namespace Device_Diagnostics.Diagnostics
{
    /// <summary>All SDK calls of the tool: system info, device scan, open test and 5 s probe.</summary>
    public class Collector
    {
        public const int ProbeDurationMs = 5000;
        public const int SnapshotAtMs = 2000;
        public const int OpenTimeoutMs = 3000;

        private static readonly TimeSpan OnvifDiscoveryTimeout = TimeSpan.FromSeconds(5);

        private readonly string _sessionDir;
        private readonly string _logDir;
        private readonly string _snapshotTempPath;
        private readonly CredentialScrubber _scrubber = new CredentialScrubber();
        private byte[] _licence;

        public Collector()
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            _sessionDir = Path.Combine(Path.GetTempPath(), "VisioForgeDiagnostics", stamp);
            _logDir = Path.Combine(_sessionDir, "logs");
            _snapshotTempPath = Path.Combine(_sessionDir, "snapshot.jpg");
            Directory.CreateDirectory(_logDir);

            Report.CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }

        public DiagnosticsReport Report { get; } = new DiagnosticsReport();

        public CredentialScrubber Scrubber => _scrubber;

        public string LogDir => _logDir;

        /// <summary>SDK log files of this session; graph dumps written to the same folder are left out.</summary>
        public List<string> GetLogFiles()
        {
            if (!Directory.Exists(_logDir))
            {
                return new List<string>();
            }

            return Directory.GetFiles(_logDir)
                .Where(f =>
                {
                    var name = Path.GetFileName(f);
                    return (name.StartsWith("video_capture_log_", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("media_player_log_", StringComparison.OrdinalIgnoreCase))
                        && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
                })
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public string SnapshotTempPath => _snapshotTempPath;

        public bool HasSnapshot { get; private set; }

        public ProbeEntry LastSnapshotProbe { get; private set; }

        /// <summary>Call once at startup: fills the system section and initializes the X engine runtime.</summary>
        public async Task InitializeAsync()
        {
            var sys = Report.System;
            sys.Os = RuntimeInformation.OSDescription;
            sys.OsBuild = Environment.OSVersion.Version.ToString();
            sys.Arch = RuntimeInformation.ProcessArchitecture.ToString();
            sys.Dotnet = RuntimeInformation.FrameworkDescription;

            var assembly = typeof(VisioForgeX).Assembly;
            sys.SdkVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString()
                ?? string.Empty;

            sys.Gpus = DriverInfo.GetGpus();
            sys.Licence = _licence != null ? "certificate" : "trial";

            try
            {
                await VisioForgeX.InitSDKAsync();
                sys.GstreamerFound = VisioForgeX.IsSDKInitialized;
                if (!sys.GstreamerFound)
                {
                    Report.InitError = "SDK initialization did not complete.";
                }
            }
            catch (Exception ex)
            {
                sys.GstreamerFound = false;
                Report.InitError = ex.Message;
            }

            if (sys.GstreamerFound)
            {
                sys.Decoders.D3D11H264 = Try(() => D3D11H264DecoderBlock.IsAvailable());
                sys.Decoders.D3D11H265 = Try(() => D3D11H265DecoderBlock.IsAvailable());
                sys.Decoders.NVH264 = Try(() => NVH264DecoderBlock.IsAvailable());
                sys.Decoders.NVH265 = Try(() => NVH265DecoderBlock.IsAvailable());

                sys.Encoders.NvencH264 = Try(() => NVENCH264EncoderSettings.IsAvailable());
                sys.Encoders.QsvH264 = Try(() => QSVH264EncoderSettings.IsAvailable());
                sys.Encoders.AmfH264 = Try(() => AMFH264EncoderSettings.IsAvailable());
                sys.Encoders.MfH264 = Try(() => MFH264EncoderSettings.IsAvailable());
            }
        }

        /// <summary>Keeps the licence file content in memory; applied before every engine start.</summary>
        public void LoadLicence(byte[] certificateData)
        {
            _licence = certificateData;
            Report.System.Licence = _licence != null ? "certificate" : "trial";
        }

        /// <summary>Lists every device of both engines, DeckLink, NDI and ONVIF, then open-tests local video/audio devices.</summary>
        public async Task ScanAsync(Action<string> status, CancellationToken ct)
        {
            Report.Devices.Clear();
            Report.ScanErrors.Clear();

            status?.Invoke("Listing classic engine devices...");
            ScanClassicDevices();

            if (Report.System.GstreamerFound)
            {
                status?.Invoke("Listing X engine video devices...");
                await ScanXVideoDevicesAsync(ct);

                status?.Invoke("Listing X engine audio devices...");
                await ScanXAudioDevicesAsync(ct);

                status?.Invoke("Listing DeckLink devices...");
                await ScanDecklinkDevicesAsync(ct);

                status?.Invoke("Listing NDI sources...");
                await ScanNdiSourcesAsync(ct);

                status?.Invoke("Discovering ONVIF cameras...");
                await ScanOnvifSourcesAsync(ct);
            }

            foreach (var device in Report.Devices.Where(d => d.Kind == "video" || d.Kind == "audio").ToList())
            {
                ct.ThrowIfCancellationRequested();
                status?.Invoke($"Testing {device.Name} ({device.Engine})...");

                ProbeEntry result;
                if (device.Engine == "classic")
                {
                    result = await RunClassicAsync(device, null, null, false, ct);
                }
                else
                {
                    result = await RunXAsync(device, null, null, false, ct);
                }

                device.Opens = result.FramesReceived > 0;
                device.OpenError = device.Opens.Value
                    ? null
                    : (result.Errors.Count > 0 ? string.Join("; ", result.Errors) : "No data received.");
            }
        }

        /// <summary>Runs the 5 s probe on one device. Network credentials are added to the scrubber first.</summary>
        public async Task<ProbeEntry> ProbeAsync(DeviceEntry device, string requestedFormat, string login, string password, IVideoView view, CancellationToken ct)
        {
            _scrubber.AddSecret(login);
            _scrubber.AddSecret(password);

            HasSnapshot = false;
            LastSnapshotProbe = null;
            TryDeleteFile(_snapshotTempPath);

            ProbeEntry entry;
            try
            {
                if (device.Kind == "onvif")
                {
                    entry = await ProbeOnvifAsync(device, requestedFormat, login, password, view, ct);
                }
                else if (device.Kind == "ndi")
                {
                    entry = await ProbeNdiAsync(device, requestedFormat, view, ct);
                }
                else if (device.Engine == "classic")
                {
                    entry = await RunClassicAsync(device, requestedFormat, view, true, ct);
                }
                else
                {
                    entry = await RunXAsync(device, requestedFormat, view, true, ct);
                }
            }
            catch (OperationCanceledException)
            {
                // The cancelled probe is not recorded, so its snapshot must not travel with a later report.
                HasSnapshot = false;
                LastSnapshotProbe = null;
                TryDeleteFile(_snapshotTempPath);
                throw;
            }

            Report.Probes.Add(entry);
            return entry;
        }

        private static bool Try(Func<bool> check)
        {
            try
            {
                return check();
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void ScanClassicDevices()
        {
            try
            {
                using (var classic = new VideoCaptureCore())
                {
                    classic.Debug_Telemetry = false;
                    classic.Debug_Dir = _logDir;
                    classic.Debug_Mode = true;
                    classic.Debug_DisableMessageDialogs = true;

                    foreach (var d in classic.Video_CaptureDevices())
                    {
                        var formats = d.VideoFormats != null
                            ? d.VideoFormats.Select(f => f.Name).Where(n => !string.IsNullOrEmpty(n)).ToList()
                            : new List<string>();
                        Report.Devices.Add(new DeviceEntry
                        {
                            Kind = "video",
                            Engine = "classic",
                            Api = "DirectShow",
                            Name = d.Name,
                            Driver = DriverInfo.GetDriver(d.DevicePath),
                            DevicePath = d.DevicePath,
                            Formats = formats
                        });
                    }

                    foreach (var d in classic.Audio_CaptureDevices())
                    {
                        Report.Devices.Add(new DeviceEntry
                        {
                            Kind = "audio",
                            Engine = "classic",
                            Api = "DirectShow",
                            Name = d.Name,
                            Driver = DriverInfo.GetDriver(d.DevicePath),
                            DevicePath = d.DevicePath,
                            Formats = d.Formats != null ? d.Formats.ToList() : new List<string>()
                        });
                    }

                    Report.System.ClassicRedistFound = true;
                }
            }
            catch (Exception ex)
            {
                Report.System.ClassicRedistFound = false;
                Report.ScanErrors.Add("Classic engine: " + ex.Message);
            }
        }

        private async Task ScanXVideoDevicesAsync(CancellationToken ct)
        {
            try
            {
                foreach (var d in await DeviceEnumerator.Shared.VideoSourcesAsync(ct))
                {
                    Report.Devices.Add(new DeviceEntry
                    {
                        Kind = "video",
                        Engine = "x",
                        Api = d.API.ToString(),
                        Name = d.Name,
                        Driver = DriverInfo.GetDriver(d.DevicePath),
                        DevicePath = d.DevicePath,
                        Formats = d.VideoFormats != null ? d.VideoFormats.Select(f => f.Name).ToList() : new List<string>()
                    });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report.ScanErrors.Add("X video devices: " + ex.Message);
            }
        }

        private async Task ScanXAudioDevicesAsync(CancellationToken ct)
        {
            try
            {
                foreach (var d in await DeviceEnumerator.Shared.AudioSourcesAsync(null, ct))
                {
                    Report.Devices.Add(new DeviceEntry
                    {
                        Kind = "audio",
                        Engine = "x",
                        Api = d.API.ToString(),
                        Name = d.Name,
                        Driver = DriverInfo.GetDriver(d.DevicePath),
                        DevicePath = d.DevicePath,
                        Formats = d.Formats != null ? d.Formats.Select(f => f.Name).ToList() : new List<string>()
                    });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report.ScanErrors.Add("X audio devices: " + ex.Message);
            }
        }

        private async Task ScanDecklinkDevicesAsync(CancellationToken ct)
        {
            try
            {
                foreach (var d in await DeviceEnumerator.Shared.DecklinkVideoSourcesAsync(ct))
                {
                    Report.Devices.Add(new DeviceEntry
                    {
                        Kind = "decklinkVideo",
                        Engine = "x",
                        Api = "Decklink",
                        Name = d.Name,
                        DeviceNumber = d.DeviceNumber
                    });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report.ScanErrors.Add("DeckLink video devices: " + ex.Message);
            }

            try
            {
                foreach (var d in await DeviceEnumerator.Shared.DecklinkAudioSourcesAsync(ct))
                {
                    Report.Devices.Add(new DeviceEntry
                    {
                        Kind = "decklinkAudio",
                        Engine = "x",
                        Api = "Decklink",
                        Name = d.Name,
                        DeviceNumber = d.DeviceNumber
                    });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report.ScanErrors.Add("DeckLink audio devices: " + ex.Message);
            }
        }

        private async Task ScanNdiSourcesAsync(CancellationToken ct)
        {
            try
            {
                var index = 1;
                foreach (var d in await DeviceEnumerator.Shared.NDISourcesAsync(ct))
                {
                    // Default NDI sender names carry the sender host name, so the report lists them anonymously.
                    Report.Devices.Add(new DeviceEntry
                    {
                        Kind = "ndi",
                        Engine = "x",
                        Api = "NDI",
                        Name = "NDI source " + index.ToString(CultureInfo.InvariantCulture),
                        SourceName = d.Name,
                        Url = d.URL
                    });
                    index++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report.ScanErrors.Add("NDI: " + ex.Message);
            }
        }

        private async Task ScanOnvifSourcesAsync(CancellationToken ct)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var addresses = await DeviceEnumerator.Shared.ONVIF_ListSourcesAsync(OnvifDiscoveryTimeout, null);
                if (addresses == null)
                {
                    return;
                }

                var index = 1;
                foreach (var address in addresses)
                {
                    Report.Devices.Add(new DeviceEntry
                    {
                        Kind = "onvif",
                        Engine = "x",
                        Api = "ONVIF",
                        Name = "ONVIF camera " + index.ToString(CultureInfo.InvariantCulture),
                        Endpoint = address.AbsoluteUri
                    });
                    index++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report.ScanErrors.Add("ONVIF: " + ex.Message);
            }
        }

        private async Task<ProbeEntry> ProbeOnvifAsync(DeviceEntry device, string requestedFormat, string login, string password, IVideoView view, CancellationToken ct)
        {
            var entry = NewProbe(device, requestedFormat);
            var sw = Stopwatch.StartNew();
            try
            {
                using (var client = new ONVIFClientX())
                {
                    var connected = await client.ConnectAsync(device.Endpoint, login ?? string.Empty, password ?? string.Empty);
                    if (!connected)
                    {
                        entry.Errors.Add("ONVIF connection failed.");
                        entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                        return entry;
                    }

                    var info = client.DeviceInformation;
                    if (info != null && device.Name.IndexOf('(') < 0)
                    {
                        var suffix = ((info.Manufacturer ?? string.Empty) + " " + (info.Model ?? string.Empty)).Trim();
                        if (suffix.Length > 0)
                        {
                            device.Name = device.Name + " (" + suffix + ")";
                            entry.Device = device.Name;
                        }
                    }

                    var profiles = await client.GetProfilesAsync();
                    var profile = profiles?.FirstOrDefault(p => p.VideoEncoderConfiguration != null) ?? profiles?.FirstOrDefault();
                    if (profile == null)
                    {
                        entry.Errors.Add("ONVIF device returned no media profile.");
                        entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                        return entry;
                    }

                    var streamUri = await client.GetStreamUriAsync(profile);
                    if (streamUri == null || string.IsNullOrEmpty(streamUri.Uri))
                    {
                        entry.Errors.Add("ONVIF device returned no stream URI.");
                        entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                        return entry;
                    }

                    if (!Report.System.GstreamerFound)
                    {
                        entry.Errors.Add("GStreamer runtime not initialized.");
                        entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                        return entry;
                    }

                    var settings = await RTSPSourceSettings.CreateAsync(new Uri(streamUri.Uri), login ?? string.Empty, password ?? string.Empty, false);
                    var core = view != null ? new VideoCaptureCoreX(view) : new VideoCaptureCoreX();
                    try
                    {
                        core.Video_Source = settings;
                        return await RunXCoreAsync(core, entry, false, true, ct);
                    }
                    finally
                    {
                        await core.DisposeAsync();
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                entry.Errors.Add(ex.Message);
                entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                return entry;
            }
        }

        private async Task<ProbeEntry> ProbeNdiAsync(DeviceEntry device, string requestedFormat, IVideoView view, CancellationToken ct)
        {
            var entry = NewProbe(device, requestedFormat);
            var sw = Stopwatch.StartNew();
            try
            {
                _scrubber.AddSecret(device.SourceName);

                if (!Report.System.GstreamerFound)
                {
                    entry.Errors.Add("GStreamer runtime not initialized.");
                    entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                    return entry;
                }

                var core = view != null ? new VideoCaptureCoreX(view) : new VideoCaptureCoreX();
                try
                {
                    var settings = await NDISourceSettings.CreateAsync(core.GetContext(), device.SourceName ?? device.Name, device.Url);
                    core.Video_Source = settings;
                    return await RunXCoreAsync(core, entry, false, true, ct);
                }
                finally
                {
                    await core.DisposeAsync();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                entry.Errors.Add(ex.Message);
                entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                return entry;
            }
        }

        private async Task<ProbeEntry> RunXAsync(DeviceEntry device, string requestedFormat, IVideoView view, bool probeMode, CancellationToken ct)
        {
            var entry = NewProbe(device, requestedFormat);
            var sw = Stopwatch.StartNew();
            try
            {
                if (!Report.System.GstreamerFound)
                {
                    entry.Errors.Add("GStreamer runtime not initialized.");
                    entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                    return entry;
                }

                var isAudio = device.Kind == "audio" || device.Kind == "decklinkAudio";
                string negotiatedPixelFormat = null;
                var core = view != null && !isAudio ? new VideoCaptureCoreX(view) : new VideoCaptureCoreX();
                try
                {
                    if (device.Kind == "video")
                    {
                        var info = (await DeviceEnumerator.Shared.VideoSourcesAsync(ct))
                            .FirstOrDefault(d => d.Name == device.Name && d.API.ToString() == device.Api);
                        if (info == null)
                        {
                            entry.Errors.Add("Device is not listed by the X engine any more.");
                            return entry;
                        }

                        var settings = BuildXVideoSettings(info, requestedFormat, entry);
                        if (settings == null)
                        {
                            return entry;
                        }

                        core.Video_Source = settings;
                        negotiatedPixelFormat = settings.Format?.Format;
                    }
                    else if (device.Kind == "audio")
                    {
                        var info = (await DeviceEnumerator.Shared.AudioSourcesAsync(null, ct))
                            .FirstOrDefault(d => d.Name == device.Name && d.API.ToString() == device.Api);
                        if (info == null)
                        {
                            entry.Errors.Add("Device is not listed by the X engine any more.");
                            return entry;
                        }

                        AudioCaptureDeviceFormat format = null;
                        if (!string.IsNullOrEmpty(requestedFormat))
                        {
                            var formatInfo = info.Formats?.FirstOrDefault(f => f.Name == requestedFormat);
                            if (formatInfo == null)
                            {
                                entry.Errors.Add("Format not found: " + requestedFormat);
                                return entry;
                            }

                            format = formatInfo.ToFormat();
                        }

                        core.Audio_Source = info.CreateSourceSettingsVC(format);
                    }
                    else if (device.Kind == "decklinkVideo")
                    {
                        var info = (await DeviceEnumerator.Shared.DecklinkVideoSourcesAsync(ct))
                            .FirstOrDefault(x => x.Name == device.Name && x.DeviceNumber == device.DeviceNumber);
                        if (info == null)
                        {
                            entry.Errors.Add("DeckLink video device is not listed any more.");
                            return entry;
                        }

                        core.Video_Source = new DecklinkVideoSourceSettings(info);
                    }
                    else if (device.Kind == "decklinkAudio")
                    {
                        var info = (await DeviceEnumerator.Shared.DecklinkAudioSourcesAsync(ct))
                            .FirstOrDefault(x => x.Name == device.Name && x.DeviceNumber == device.DeviceNumber);
                        if (info == null)
                        {
                            entry.Errors.Add("DeckLink audio device is not listed any more.");
                            return entry;
                        }

                        core.Audio_Source = new DecklinkAudioSourceSettings(info);
                    }

                    return await RunXCoreAsync(core, entry, isAudio, probeMode, ct, negotiatedPixelFormat);
                }
                finally
                {
                    await core.DisposeAsync();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                entry.Errors.Add(ex.Message);
                entry.DurationMs = sw.Elapsed.TotalMilliseconds;
                return entry;
            }
        }

        private static VideoCaptureDeviceSourceSettings BuildXVideoSettings(VisioForge.Core.Types.X.Sources.VideoCaptureDeviceInfo info, string requestedFormat, ProbeEntry entry)
        {
            if (string.IsNullOrEmpty(requestedFormat))
            {
                return new VideoCaptureDeviceSourceSettings(info);
            }

            var formatInfo = info.VideoFormats?.FirstOrDefault(f => f.Name == requestedFormat);
            if (formatInfo == null)
            {
                entry.Errors.Add("Format not found: " + requestedFormat);
                return null;
            }

            var settings = new VideoCaptureDeviceSourceSettings(info);
            settings.Format = formatInfo.ToFormat();
            return settings;
        }

        private async Task<ProbeEntry> RunXCoreAsync(VideoCaptureCoreX core, ProbeEntry entry, bool isAudio, bool probeMode, CancellationToken ct, string negotiatedPixelFormat = null)
        {
            var state = new ProbeState { PixelFormat = negotiatedPixelFormat };
            var sw = new Stopwatch();

            core.Debug_Telemetry = false;
            core.Debug_Dir = _logDir;
            core.Debug_Mode = true;
            core.Debug_DisableMessageDialogs = true;
            core.OnError += (sender, e) =>
            {
                if (e.Level == DebugLevel.Error && !string.IsNullOrEmpty(e.Message))
                {
                    state.Errors.Enqueue(e.Message);
                }
            };

            if (probeMode && !isAudio)
            {
                core.Snapshot_Grabber_Enabled = true;
            }

            if (!isAudio)
            {
                // The grabber buffer is converted; the negotiated format comes from the source caps below.
                core.OnVideoFrameBuffer += (sender, e) => RecordFrame(state, sw, e.Frame.Width, e.Frame.Height, null);
            }
            else
            {
                core.OnAudioFrameBuffer += (sender, e) => RecordAudio(state, sw);
            }

            if (isAudio)
            {
                core.Audio_Play = false;
                core.Audio_Record = false;
                core.Audio_OutputBlock = new NullRendererBlock(MediaBlockPadMediaType.Audio) { IsSync = false };
            }
            else
            {
                core.Audio_Play = false;
                core.Audio_Record = false;
            }

            core.Outputs_Clear();

            if (_licence != null)
            {
                await core.SetLicenseCertificateAsync(_licence);
            }

            sw.Start();
            var started = false;
            try
            {
                started = await core.StartAsync();
            }
            catch (Exception ex)
            {
                state.Errors.Enqueue(ex.Message);
            }

            if (started)
            {
                var snapshotTried = false;
                while (probeMode ? sw.ElapsedMilliseconds < ProbeDurationMs : sw.ElapsedMilliseconds < OpenTimeoutMs && state.FirstMs < 0)
                {
                    ct.ThrowIfCancellationRequested();

                    if (probeMode && !isAudio && !snapshotTried && state.FirstMs >= 0 && sw.ElapsedMilliseconds >= SnapshotAtMs)
                    {
                        snapshotTried = true;
                        await TrySaveSnapshotXAsync(core, entry, state);
                    }

                    await Task.Delay(25, ct);
                }

                if (!isAudio && state.Frames > 0)
                {
                    var size = core.Video_Source_GetResolutionAndFrameRate(out _);
                    if (size != null && size.Width > 0 && size.Height > 0)
                    {
                        lock (state.Sync)
                        {
                            state.Width = size.Width;
                            state.Height = size.Height;
                        }
                    }
                }

                try
                {
                    await core.StopAsync();
                }
                catch (Exception ex)
                {
                    state.Errors.Enqueue(ex.Message);
                }
            }
            else if (state.Errors.IsEmpty)
            {
                state.Errors.Enqueue("Start failed.");
            }

            sw.Stop();
            FillEntry(entry, state, sw.Elapsed.TotalMilliseconds, isAudio, probeMode);
            return entry;
        }

        private async Task<ProbeEntry> RunClassicAsync(DeviceEntry device, string requestedFormat, IVideoView view, bool probeMode, CancellationToken ct)
        {
            var entry = NewProbe(device, requestedFormat);
            if (device.Kind == "audio" || device.Kind == "decklinkAudio")
            {
                view = null;
            }

            var state = new ProbeState();
            var sw = new Stopwatch();
            VideoCaptureCore core = null;
            try
            {
                core = view != null ? new VideoCaptureCore(view) : new VideoCaptureCore();
                core.Debug_Telemetry = false;
                core.Debug_Dir = _logDir;
                core.Debug_Mode = true;
                core.Debug_DisableMessageDialogs = true;
                core.OnError += (sender, e) =>
                {
                    if (e.Level == DebugLevel.Error && !string.IsNullOrEmpty(e.Message))
                    {
                        state.Errors.Enqueue(e.Message);
                    }
                };

                if (_licence != null)
                {
                    await core.SetLicenseCertificateAsync(_licence);
                }

                core.Audio_PlayAudio = false;
                core.Audio_RecordAudio = false;

                if (device.Kind == "video")
                {
                    core.Video_Renderer.VideoRenderer = view != null ? VideoRendererMode.WPF_WinUI_Callback : VideoRendererMode.None;

                    var source = new VideoCaptureSource(device.Name);
                    if (!string.IsNullOrEmpty(device.DevicePath))
                    {
                        source.Path = device.DevicePath;
                    }

                    source.Format_UseBest = string.IsNullOrEmpty(requestedFormat);
                    if (!string.IsNullOrEmpty(requestedFormat))
                    {
                        source.Format = requestedFormat;
                    }

                    source.UseRAWSampleGrabber = true;
                    core.Video_CaptureDevice = source;
                    core.Video_Sample_Grabber_Enabled = true;
                    core.Mode = VideoCaptureMode.VideoPreview;

                    // OnVideoFrameBuffer delivers RGB24 converted frames; the RAW event carries the negotiated format.
                    core.OnVideoFrameBufferRAW += (sender, e) =>
                    {
                        var colorspace = e.Frame.Info.Colorspace;
                        var pixelFormat = colorspace != RAWVideoColorSpace.Unknown
                            ? colorspace.ToString()
                            : (!string.IsNullOrEmpty(e.FourCC) ? e.FourCC : null);
                        RecordFrame(state, sw, e.Frame.Info.Width, e.Frame.Info.Height, pixelFormat);
                    };
                }
                else
                {
                    // Classic adds no audio source unless playback or recording is on; the NULL renderer keeps it silent.
                    core.Audio_OutputDevice = "NULL";
                    core.Audio_PlayAudio = true;
                    core.Audio_Sample_Grabber_Enabled = true;
                    core.Mode = VideoCaptureMode.AudioPreview;

                    var source = new AudioCaptureSource(device.Name);
                    if (!string.IsNullOrEmpty(device.DevicePath))
                    {
                        source.Path = device.DevicePath;
                    }

                    source.Format_UseBest = string.IsNullOrEmpty(requestedFormat);
                    if (!string.IsNullOrEmpty(requestedFormat))
                    {
                        source.Format = requestedFormat;
                    }

                    core.Audio_CaptureDevice = source;
                    core.OnAudioFrameBuffer += (sender, e) => RecordAudio(state, sw);
                }

                sw.Start();
                var started = false;
                try
                {
                    started = await core.StartAsync();
                }
                catch (Exception ex)
                {
                    state.Errors.Enqueue(ex.Message);
                }

                if (started)
                {
                    var snapshotTried = false;
                    while (probeMode ? sw.ElapsedMilliseconds < ProbeDurationMs : sw.ElapsedMilliseconds < OpenTimeoutMs && state.FirstMs < 0)
                    {
                        ct.ThrowIfCancellationRequested();

                        if (probeMode && device.Kind == "video" && !snapshotTried && state.FirstMs >= 0 && sw.ElapsedMilliseconds >= SnapshotAtMs)
                        {
                            snapshotTried = true;
                            await TrySaveSnapshotClassicAsync(core, entry, state);
                        }

                        await Task.Delay(25, ct);
                    }

                    try
                    {
                        await core.StopAsync();
                    }
                    catch (Exception ex)
                    {
                        state.Errors.Enqueue(ex.Message);
                    }
                }
                else if (state.Errors.IsEmpty)
                {
                    state.Errors.Enqueue("Start failed.");
                }

                sw.Stop();
                FillEntry(entry, state, sw.Elapsed.TotalMilliseconds, device.Kind == "audio" || device.Kind == "decklinkAudio", probeMode);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                entry.Errors.Add(ex.Message);
                entry.DurationMs = sw.Elapsed.TotalMilliseconds;
            }
            finally
            {
                core?.Dispose();
            }

            return entry;
        }

        private async Task TrySaveSnapshotXAsync(VideoCaptureCoreX core, ProbeEntry entry, ProbeState state)
        {
            try
            {
                var saved = await core.Snapshot_SaveAsync(_snapshotTempPath, SKEncodedImageFormat.Jpeg, 85);
                if (saved)
                {
                    HasSnapshot = true;
                    LastSnapshotProbe = entry;
                }
                else
                {
                    state.Errors.Enqueue("Snapshot save failed.");
                }
            }
            catch (Exception ex)
            {
                state.Errors.Enqueue("Snapshot: " + ex.Message);
            }
        }

        private async Task TrySaveSnapshotClassicAsync(VideoCaptureCore core, ProbeEntry entry, ProbeState state)
        {
            try
            {
                var saved = await core.Frame_SaveAsync(_snapshotTempPath, ImageFormat.Jpeg, 85);
                if (saved)
                {
                    HasSnapshot = true;
                    LastSnapshotProbe = entry;
                }
                else
                {
                    state.Errors.Enqueue("Snapshot save failed.");
                }
            }
            catch (Exception ex)
            {
                state.Errors.Enqueue("Snapshot: " + ex.Message);
            }
        }

        private static ProbeEntry NewProbe(DeviceEntry device, string requestedFormat)
        {
            return new ProbeEntry
            {
                Device = device.Name,
                Engine = device.Engine,
                RequestedFormat = string.IsNullOrEmpty(requestedFormat) ? null : requestedFormat
            };
        }

        private static void RecordFrame(ProbeState state, Stopwatch sw, int width, int height, string pixelFormat)
        {
            var ms = sw.Elapsed.TotalMilliseconds;
            lock (state.Sync)
            {
                state.Frames++;
                if (state.FirstMs < 0)
                {
                    state.FirstMs = ms;
                    state.Width = width;
                    state.Height = height;
                    if (state.PixelFormat == null)
                    {
                        state.PixelFormat = pixelFormat;
                    }
                }

                state.LastMs = ms;
            }
        }

        private static void RecordAudio(ProbeState state, Stopwatch sw)
        {
            var ms = sw.Elapsed.TotalMilliseconds;
            lock (state.Sync)
            {
                state.Frames++;
                if (state.FirstMs < 0)
                {
                    state.FirstMs = ms;
                }

                state.LastMs = ms;
            }
        }

        private static void FillEntry(ProbeEntry entry, ProbeState state, double durationMs, bool isAudio, bool probeMode)
        {
            int frames;
            double firstMs;
            double lastMs;
            int width;
            int height;
            string pixelFormat;
            lock (state.Sync)
            {
                frames = state.Frames;
                firstMs = state.FirstMs;
                lastMs = state.LastMs;
                width = state.Width;
                height = state.Height;
                pixelFormat = state.PixelFormat;
            }

            entry.DurationMs = durationMs;
            entry.FramesReceived = frames;
            entry.FirstFrameMs = firstMs >= 0 ? firstMs : (double?)null;
            entry.DeliveredFps = frames >= 2 && lastMs > firstMs ? (frames - 1) * 1000.0 / (lastMs - firstMs) : (double?)null;

            if (!isAudio && width > 0 && height > 0)
            {
                entry.Negotiated = new NegotiatedFormat
                {
                    Width = width,
                    Height = height,
                    PixelFormat = pixelFormat
                };
            }

            while (state.Errors.TryDequeue(out var error))
            {
                entry.Errors.Add(error);
            }

            if (frames == 0)
            {
                var seconds = probeMode ? ProbeDurationMs / 1000 : OpenTimeoutMs / 1000;
                entry.Errors.Add(isAudio
                    ? "No audio data received within " + seconds.ToString(CultureInfo.InvariantCulture) + " s."
                    : "No video frames received within " + seconds.ToString(CultureInfo.InvariantCulture) + " s.");
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private sealed class ProbeState
        {
            public readonly object Sync = new object();
            public int Frames;
            public double FirstMs = -1;
            public double LastMs = -1;
            public int Width;
            public int Height;
            public string PixelFormat;
            public readonly ConcurrentQueue<string> Errors = new ConcurrentQueue<string>();
        }
    }
}
