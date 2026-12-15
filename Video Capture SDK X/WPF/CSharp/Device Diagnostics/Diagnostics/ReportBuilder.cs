using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Device_Diagnostics.Diagnostics
{
    /// <summary>Builds report.txt, report.json and the ZIP handed to support. No SDK types.</summary>
    public static class ReportBuilder
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static string BuildJson(DiagnosticsReport report)
        {
            return JsonSerializer.Serialize(report, JsonOptions);
        }

        public static string BuildText(DiagnosticsReport report)
        {
            var sb = new StringBuilder();
            var sys = report.System;

            sb.AppendLine("VisioForge Device Diagnostics");
            sb.AppendLine("Schema version: " + report.SchemaVersion.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Tool: " + report.Tool);
            sb.AppendLine("Created (UTC): " + report.CreatedUtc);
            sb.AppendLine();

            sb.AppendLine("[System]");
            sb.AppendLine("OS: " + sys.Os);
            sb.AppendLine("OS build: " + sys.OsBuild);
            sb.AppendLine("Architecture: " + sys.Arch);
            sb.AppendLine(".NET: " + sys.Dotnet);
            sb.AppendLine("SDK version: " + sys.SdkVersion);
            sb.AppendLine("GStreamer found: " + Bool(sys.GstreamerFound));
            sb.AppendLine("Classic redist found: " + Bool(sys.ClassicRedistFound));
            sb.AppendLine("Licence: " + sys.Licence);
            foreach (var gpu in sys.Gpus)
            {
                sb.AppendLine("GPU: " + gpu.Name + " | driver " + gpu.DriverVersion);
            }

            sb.AppendLine("Decoders: d3d11H264=" + Bool(sys.Decoders.D3D11H264) + ", d3d11H265=" + Bool(sys.Decoders.D3D11H265)
                + ", nvH264=" + Bool(sys.Decoders.NVH264) + ", nvH265=" + Bool(sys.Decoders.NVH265));
            sb.AppendLine("Encoders: nvencH264=" + Bool(sys.Encoders.NvencH264) + ", qsvH264=" + Bool(sys.Encoders.QsvH264)
                + ", amfH264=" + Bool(sys.Encoders.AmfH264) + ", mfH264=" + Bool(sys.Encoders.MfH264));
            sb.AppendLine();

            sb.AppendLine("[Devices]");
            foreach (var d in report.Devices)
            {
                sb.AppendLine(d.Name + " | " + d.Engine + " | " + d.Api
                    + " | driver " + (d.Driver?.Version ?? "unknown")
                    + " | opens " + (d.Opens.HasValue ? Bool(d.Opens.Value) : "not tested")
                    + " | formats " + d.Formats.Count.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(d.OpenError))
                {
                    sb.AppendLine("  open error: " + d.OpenError);
                }
            }

            sb.AppendLine();
            sb.AppendLine("[Probes]");
            foreach (var p in report.Probes)
            {
                var negotiated = "none";
                if (p.Negotiated != null)
                {
                    negotiated = p.Negotiated.Width.ToString(CultureInfo.InvariantCulture) + "x" + p.Negotiated.Height.ToString(CultureInfo.InvariantCulture)
                        + (string.IsNullOrEmpty(p.Negotiated.PixelFormat) ? string.Empty : " " + p.Negotiated.PixelFormat);
                }
                sb.AppendLine(p.Device + " | " + p.Engine
                    + " | requested " + (p.RequestedFormat ?? "none")
                    + " | negotiated " + negotiated
                    + " | first frame " + (p.FirstFrameMs.HasValue ? p.FirstFrameMs.Value.ToString("0.#", CultureInfo.InvariantCulture) + " ms" : "none")
                    + " | frames " + p.FramesReceived.ToString(CultureInfo.InvariantCulture)
                    + " | fps " + (p.DeliveredFps.HasValue ? p.DeliveredFps.Value.ToString("0.##", CultureInfo.InvariantCulture) : "none")
                    + " | duration " + p.DurationMs.ToString("0.#", CultureInfo.InvariantCulture) + " ms"
                    + " | snapshot " + (p.SnapshotFile ?? "none"));
                foreach (var err in p.Errors)
                {
                    sb.AppendLine("  error: " + err);
                }
            }

            sb.AppendLine();
            sb.AppendLine("[Errors]");
            var anyError = false;
            if (!string.IsNullOrEmpty(report.InitError))
            {
                sb.AppendLine("Init: " + report.InitError);
                anyError = true;
            }

            foreach (var e in report.ScanErrors)
            {
                sb.AppendLine("Scan: " + e);
                anyError = true;
            }

            foreach (var p in report.Probes)
            {
                foreach (var e in p.Errors)
                {
                    sb.AppendLine(p.Device + " (" + p.Engine + "): " + e);
                    anyError = true;
                }
            }

            if (!anyError)
            {
                sb.AppendLine("none");
            }

            return sb.ToString();
        }

        /// <summary>Points the report at the one snapshot saved beside the ZIP; earlier probes lose a stale file name.</summary>
        public static void AttachSnapshot(DiagnosticsReport report, ProbeEntry probe, string snapshotFileName)
        {
            foreach (var p in report.Probes)
            {
                p.SnapshotFile = null;
            }

            if (probe != null)
            {
                probe.SnapshotFile = snapshotFileName;
            }
        }

        /// <summary>Writes report.txt, report.json and the logs (scrubbed) into the ZIP. Returns the ZIP path.</summary>
        public static string WriteZip(DiagnosticsReport report, string zipPath, IEnumerable<string> logFiles, CredentialScrubber scrubber)
        {
            // Driver versions are dotted quads (e.g. 16.6.0.0); they are not addresses.
            foreach (var d in report.Devices)
            {
                scrubber.AddExempt(d.Driver?.Version);
            }

            foreach (var gpu in report.System.Gpus)
            {
                scrubber.AddExempt(gpu.DriverVersion);
            }

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "report.txt", scrubber.Scrub(BuildText(report)));
                WriteEntry(zip, "report.json", scrubber.Scrub(BuildJson(report)));

                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (logFiles != null)
                {
                    foreach (var file in logFiles)
                    {
                        if (!File.Exists(file))
                        {
                            continue;
                        }

                        var name = Path.GetFileName(file);
                        var entryName = "logs/" + name;
                        var i = 1;
                        while (!usedNames.Add(entryName))
                        {
                            entryName = "logs/" + i.ToString(CultureInfo.InvariantCulture) + "_" + name;
                            i++;
                        }

                        WriteEntry(zip, entryName, scrubber.Scrub(File.ReadAllText(file)));
                    }
                }
            }

            return zipPath;
        }

        private static void WriteEntry(ZipArchive zip, string entryName, string content)
        {
            var entry = zip.CreateEntry(entryName);
            using (var stream = entry.Open())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(content);
            }
        }

        private static string Bool(bool value)
        {
            return value ? "true" : "false";
        }
    }
}
