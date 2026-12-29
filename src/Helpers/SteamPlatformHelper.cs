namespace Loupedeck.CompanionKeypadPlugin
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text.RegularExpressions;

    using Microsoft.Win32;

    public static class SteamPlatformHelper
    {
        public static String GetSteamRootPath()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var winPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as String;
                return String.IsNullOrWhiteSpace(winPath) ? null : winPath.Replace('/', Path.DirectorySeparatorChar);
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (String.IsNullOrWhiteSpace(home))
            {
                return null;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var macPath = Path.Combine(home, "Library", "Application Support", "Steam");
                return Directory.Exists(macPath) ? macPath : null;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                var linuxCandidates = new[]
                {
                    Path.Combine(home, ".local", "share", "Steam"),
                    Path.Combine(home, ".steam", "steam"),
                    Path.Combine(home, ".steam", "debian-installation"),
                    Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
                };

                foreach (var candidate in linuxCandidates)
                {
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        public static Int32 GetVerifiedRunningSteamAppId()
        {
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    var runningObj = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "RunningAppID", 0);
                    var pidObj = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "pid", 0);

                    var runningAppId = runningObj is Int32 r ? r : 0;
                    var steamPid = pidObj is Int32 p ? p : 0;

                    if (runningAppId <= 0 || steamPid <= 0)
                    {
                        return 0;
                    }

                    using var proc = Process.GetProcessById(steamPid);
                    if (proc.HasExited || !proc.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase))
                    {
                        return 0;
                    }

                    return runningAppId;
                }

                var regVdfPath = GetUnixRegistryVdfPath();
                if (String.IsNullOrEmpty(regVdfPath) || !File.Exists(regVdfPath))
                {
                    return 0;
                }

                var text = File.ReadAllText(regVdfPath);
                var appMatch = Regex.Match(text, @"""RunningAppID""\s+""(\d+)""", RegexOptions.IgnoreCase);
                var pidMatch = Regex.Match(text, @"""pid""\s+""(\d+)""", RegexOptions.IgnoreCase);

                if (!appMatch.Success || !Int32.TryParse(appMatch.Groups[1].Value, out var unixAppId) || unixAppId <= 0)
                {
                    return 0;
                }

                if (pidMatch.Success && Int32.TryParse(pidMatch.Groups[1].Value, out var unixPid) && unixPid > 0)
                {
                    using var proc = Process.GetProcessById(unixPid);
                    if (proc.HasExited)
                    {
                        return 0;
                    }
                }

                return unixAppId;
            }
            catch
            {
                return 0;
            }
        }

        private static String GetUnixRegistryVdfPath()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (String.IsNullOrWhiteSpace(home))
            {
                return null;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return Path.Combine(home, "Library", "Application Support", "Steam", "registry.vdf");
            }

            var standard = Path.Combine(home, ".steam", "registry.vdf");
            if (File.Exists(standard))
            {
                return standard;
            }

            var flatpak = Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".steam", "registry.vdf");
            return File.Exists(flatpak) ? flatpak : null;
        }
    }
}
