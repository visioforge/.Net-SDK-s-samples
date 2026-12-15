using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Device_Diagnostics.Diagnostics
{
    /// <summary>
    /// Reads the driver record of a capture device from the registry. A missing key or a path that is not a
    /// PnP instance path returns null, never a guess.
    /// </summary>
    public static class DriverInfo
    {
        private const string GpuClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Resolves the driver record of the PnP device behind a DirectShow moniker or device interface path.</summary>
        public static DriverEntry GetDriver(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath))
            {
                return null;
            }

            try
            {
                var path = devicePath.Trim();

                const string pnpPrefix = "@device:pnp:";
                if (path.StartsWith(pnpPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    path = path.Substring(pnpPrefix.Length);
                }

                if (path.StartsWith("\\\\?\\", StringComparison.Ordinal))
                {
                    path = path.Substring(4);
                }
                else if (path.StartsWith("\\??\\", StringComparison.Ordinal))
                {
                    path = path.Substring(4);
                }

                // \\?\usb#vid_x&pid_y&mi_00#7&abc&0&0000#{guid}\... -> enumerator#device id#instance id#{guid}
                var parts = path.Split('#');
                if (parts.Length < 3 || parts[0].IndexOf('{') >= 0 || parts[1].IndexOf('{') >= 0 || parts[2].IndexOf('{') >= 0)
                {
                    return null;
                }

                var instanceId = parts[0] + "\\" + parts[1] + "\\" + parts[2];

                using (var enumKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + instanceId))
                {
                    var driverRef = enumKey?.GetValue("Driver") as string;
                    if (string.IsNullOrEmpty(driverRef))
                    {
                        return null;
                    }

                    using (var classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driverRef))
                    {
                        return classKey == null ? null : ReadDriver(classKey);
                    }
                }
            }
            catch (SecurityException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        /// <summary>Lists the display adapters from the display class registry key.</summary>
        public static List<GpuInfo> GetGpus()
        {
            var gpus = new List<GpuInfo>();
            try
            {
                using (var classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + GpuClassGuid))
                {
                    if (classKey == null)
                    {
                        return gpus;
                    }

                    foreach (var subKeyName in classKey.GetSubKeyNames())
                    {
                        if (subKeyName.Length != 4 || !int.TryParse(subKeyName, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                        {
                            continue;
                        }

                        using (var subKey = classKey.OpenSubKey(subKeyName))
                        {
                            var description = subKey?.GetValue("DriverDesc") as string;
                            if (string.IsNullOrEmpty(description))
                            {
                                continue;
                            }

                            gpus.Add(new GpuInfo
                            {
                                Name = description,
                                DriverVersion = (subKey.GetValue("DriverVersion") as string) ?? string.Empty
                            });
                        }
                    }
                }
            }
            catch (SecurityException)
            {
                return gpus;
            }
            catch (UnauthorizedAccessException)
            {
                return gpus;
            }
            catch (IOException)
            {
                return gpus;
            }

            return gpus;
        }

        private static DriverEntry ReadDriver(RegistryKey classKey)
        {
            var name = classKey.GetValue("DriverDesc") as string;
            var version = classKey.GetValue("DriverVersion") as string;
            var provider = classKey.GetValue("ProviderName") as string;
            var date = classKey.GetValue("DriverDate") as string;

            if (name == null && version == null && provider == null && date == null)
            {
                return null;
            }

            return new DriverEntry
            {
                Name = name,
                Version = version,
                Provider = provider,
                Date = date
            };
        }
    }
}
