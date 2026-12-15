using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Device_Diagnostics.Diagnostics
{
    // Report schema v1. Every JSON name is explicit: JsonNamingPolicy.CamelCase would turn D3D11H264 into d3D11H264.

    public class DiagnosticsReport
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = 1;

        [JsonPropertyName("tool")]
        public string Tool { get; set; } = "VisioForge Device Diagnostics";

        [JsonPropertyName("createdUtc")]
        public string CreatedUtc { get; set; } = string.Empty;

        [JsonPropertyName("system")]
        public SystemReport System { get; set; } = new SystemReport();

        [JsonPropertyName("devices")]
        public List<DeviceEntry> Devices { get; set; } = new List<DeviceEntry>();

        [JsonPropertyName("probes")]
        public List<ProbeEntry> Probes { get; set; } = new List<ProbeEntry>();

        /// <summary>SDK initialization failure text, printed in report.txt only.</summary>
        [JsonIgnore]
        public string InitError { get; set; }

        /// <summary>Discovery errors (ONVIF/NDI/DeckLink enumeration), printed in report.txt only.</summary>
        [JsonIgnore]
        public List<string> ScanErrors { get; set; } = new List<string>();
    }

    public class SystemReport
    {
        [JsonPropertyName("os")]
        public string Os { get; set; } = string.Empty;

        [JsonPropertyName("osBuild")]
        public string OsBuild { get; set; } = string.Empty;

        [JsonPropertyName("arch")]
        public string Arch { get; set; } = string.Empty;

        [JsonPropertyName("dotnet")]
        public string Dotnet { get; set; } = string.Empty;

        [JsonPropertyName("sdkVersion")]
        public string SdkVersion { get; set; } = string.Empty;

        [JsonPropertyName("gstreamerFound")]
        public bool GstreamerFound { get; set; }

        [JsonPropertyName("classicRedistFound")]
        public bool ClassicRedistFound { get; set; }

        [JsonPropertyName("licence")]
        public string Licence { get; set; } = "trial";

        [JsonPropertyName("gpus")]
        public List<GpuInfo> Gpus { get; set; } = new List<GpuInfo>();

        [JsonPropertyName("decoders")]
        public DecoderSupport Decoders { get; set; } = new DecoderSupport();

        [JsonPropertyName("encoders")]
        public EncoderSupport Encoders { get; set; } = new EncoderSupport();
    }

    public class GpuInfo
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("driverVersion")]
        public string DriverVersion { get; set; } = string.Empty;
    }

    public class DecoderSupport
    {
        [JsonPropertyName("d3d11H264")]
        public bool D3D11H264 { get; set; }

        [JsonPropertyName("d3d11H265")]
        public bool D3D11H265 { get; set; }

        [JsonPropertyName("nvH264")]
        public bool NVH264 { get; set; }

        [JsonPropertyName("nvH265")]
        public bool NVH265 { get; set; }
    }

    public class EncoderSupport
    {
        [JsonPropertyName("nvencH264")]
        public bool NvencH264 { get; set; }

        [JsonPropertyName("qsvH264")]
        public bool QsvH264 { get; set; }

        [JsonPropertyName("amfH264")]
        public bool AmfH264 { get; set; }

        [JsonPropertyName("mfH264")]
        public bool MfH264 { get; set; }
    }

    public class DeviceEntry
    {
        [JsonPropertyName("kind")]
        public string Kind { get; set; } = string.Empty;

        [JsonPropertyName("engine")]
        public string Engine { get; set; } = string.Empty;

        [JsonPropertyName("api")]
        public string Api { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("driver")]
        public DriverEntry Driver { get; set; }

        [JsonPropertyName("formats")]
        public List<string> Formats { get; set; } = new List<string>();

        [JsonPropertyName("opens")]
        public bool? Opens { get; set; }

        [JsonPropertyName("openError")]
        public string OpenError { get; set; }

        // Runtime only, never written to the report.

        [JsonIgnore]
        public string DevicePath { get; set; }

        [JsonIgnore]
        public string Endpoint { get; set; }

        [JsonIgnore]
        public string Url { get; set; }

        [JsonIgnore]
        public uint DeviceNumber { get; set; }

        [JsonIgnore]
        public string SourceName { get; set; }
    }

    public class DriverEntry
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("version")]
        public string Version { get; set; }

        [JsonPropertyName("provider")]
        public string Provider { get; set; }

        [JsonPropertyName("date")]
        public string Date { get; set; }
    }

    public class ProbeEntry
    {
        [JsonPropertyName("device")]
        public string Device { get; set; } = string.Empty;

        [JsonPropertyName("engine")]
        public string Engine { get; set; } = string.Empty;

        [JsonPropertyName("requestedFormat")]
        public string RequestedFormat { get; set; }

        [JsonPropertyName("negotiated")]
        public NegotiatedFormat Negotiated { get; set; }

        [JsonPropertyName("firstFrameMs")]
        public double? FirstFrameMs { get; set; }

        [JsonPropertyName("framesReceived")]
        public int FramesReceived { get; set; }

        [JsonPropertyName("deliveredFps")]
        public double? DeliveredFps { get; set; }

        [JsonPropertyName("durationMs")]
        public double DurationMs { get; set; }

        [JsonPropertyName("errors")]
        public List<string> Errors { get; set; } = new List<string>();

        [JsonPropertyName("snapshotFile")]
        public string SnapshotFile { get; set; }
    }

    public class NegotiatedFormat
    {
        [JsonPropertyName("width")]
        public int Width { get; set; }

        [JsonPropertyName("height")]
        public int Height { get; set; }

        [JsonPropertyName("pixelFormat")]
        public string PixelFormat { get; set; }
    }
}
