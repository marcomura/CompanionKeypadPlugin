namespace Loupedeck.CompanionKeypadPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Linq;
    using System.Text.RegularExpressions;
    using Microsoft.Win32;

    public class InstalledSteamGame
    {
        public String AppId { get; set; } = String.Empty;
        public String Name { get; set; } = String.Empty;
        public Int64 LastPlayed { get; set; }
        public Byte[] IconBytes { get; set; }
    }

    public static class SteamInstalledGamesReader
    {
        private static readonly HashSet<String> ExcludedAppIds = new HashSet<String>(StringComparer.OrdinalIgnoreCase)
        {
            "228980",
        };

        public static List<InstalledSteamGame> GetRecentInstalledGames(Int32 maxCount)
        {
            var results = new List<InstalledSteamGame>();
            try
            {
                var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as String;
                if (String.IsNullOrWhiteSpace(steamPath))
                {
                    return results;
                }

                var normalizedSteamRoot = steamPath.Replace('/', Path.DirectorySeparatorChar);
                var lastPlayedMap = ReadLastPlayedTimestamps(normalizedSteamRoot);
                var libraryPaths = GetLibraryFolderPaths(normalizedSteamRoot);

                foreach (var libPath in libraryPaths)
                {
                    var steamAppsDir = Path.Combine(libPath, "steamapps");
                    if (!Directory.Exists(steamAppsDir))
                    {
                        continue;
                    }

                    foreach (var acfPath in Directory.EnumerateFiles(steamAppsDir, "appmanifest_*.acf"))
                    {
                        try
                        {
                            var text = File.ReadAllText(acfPath);
                            var appIdMatch = Regex.Match(text, @"""appid""\s+""(\d+)""", RegexOptions.IgnoreCase);
                            var nameMatch = Regex.Match(text, @"""name""\s+""([^""]+)""", RegexOptions.IgnoreCase);
                            var updatedMatch = Regex.Match(text, @"""LastUpdated""\s+""(\d+)""", RegexOptions.IgnoreCase);

                            if (!appIdMatch.Success || !nameMatch.Success)
                            {
                                continue;
                            }

                            var appId = appIdMatch.Groups[1].Value;
                            var name = nameMatch.Groups[1].Value;
                            if (ExcludedAppIds.Contains(appId) ||
                                name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
                                name.StartsWith("Proton ", StringComparison.OrdinalIgnoreCase) ||
                                name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            lastPlayedMap.TryGetValue(appId, out var lastPlayed);
                            if (lastPlayed == 0 && updatedMatch.Success && Int64.TryParse(updatedMatch.Groups[1].Value, out var upd))
                            {
                                lastPlayed = upd;
                            }

                            results.Add(new InstalledSteamGame
                            {
                                AppId = appId,
                                Name = name,
                                LastPlayed = lastPlayed,
                                IconBytes = FindLocalGameIconBytes(normalizedSteamRoot, appId),
                            });
                        }
                        catch
                        {
                        }
                    }
                }

                return results
                    .GroupBy(g => g.AppId)
                    .Select(grp => grp.OrderByDescending(x => x.LastPlayed).First())
                    .OrderByDescending(g => g.LastPlayed)
                    .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                    .Take(maxCount)
                    .ToList();
            }
            catch (Exception ex)
            {
                PluginLog.Warning($"Failed reading installed games: {ex.Message}");
                return results;
            }
        }

        public static Byte[] GetSteamAppIconBytes()
        {
            try
            {
                var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as String;
                if (String.IsNullOrWhiteSpace(steamPath))
                {
                    return null;
                }

                var root = steamPath.Replace('/', Path.DirectorySeparatorChar);
                var exePath = Path.Combine(root, "steam.exe");
                if (File.Exists(exePath))
                {
                    using var ico = Icon.ExtractAssociatedIcon(exePath);
                    if (ico != null)
                    {
                        using var bmp = ico.ToBitmap();
                        using var ms = new MemoryStream();
                        bmp.Save(ms, ImageFormat.Png);
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static List<String> GetLibraryFolderPaths(String steamRoot)
        {
            var paths = new HashSet<String>(StringComparer.OrdinalIgnoreCase) { steamRoot };
            var vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdfPath))
            {
                return paths.ToList();
            }

            try
            {
                var text = File.ReadAllText(vdfPath);
                foreach (Match m in Regex.Matches(text, @"""path""\s+""([^""]+)""", RegexOptions.IgnoreCase))
                {
                    var folder = m.Groups[1].Value.Replace(@"\\", @"\").Replace('/', Path.DirectorySeparatorChar);
                    if (Directory.Exists(folder))
                    {
                        paths.Add(folder);
                    }
                }
            }
            catch
            {
            }

            return paths.ToList();
        }

        private static Dictionary<String, Int64> ReadLastPlayedTimestamps(String steamRoot)
        {
            var entries = new Dictionary<String, Int64>(StringComparer.OrdinalIgnoreCase);
            var userdataDir = Path.Combine(steamRoot, "userdata");
            if (!Directory.Exists(userdataDir))
            {
                return entries;
            }

            foreach (var vdfPath in Directory.EnumerateFiles(userdataDir, "localconfig.vdf", SearchOption.AllDirectories))
            {
                try
                {
                    var text = File.ReadAllText(vdfPath);
                    foreach (Match m in Regex.Matches(text, @"""(\d+)""\s*\{[^{}]*?""LastPlayed""\s*""(\d+)"""))
                    {
                        if (Int64.TryParse(m.Groups[2].Value, out var ts) && ts > 0)
                        {
                            var appId = m.Groups[1].Value;
                            if (!entries.TryGetValue(appId, out var existing) || ts > existing)
                            {
                                entries[appId] = ts;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return entries;
        }

        private static Byte[] FindLocalGameIconBytes(String steamRoot, String appId)
        {
            try
            {
                var cacheDir = Path.Combine(steamRoot, "appcache", "librarycache");
                if (!Directory.Exists(cacheDir))
                {
                    return null;
                }

                var flatIcon = Path.Combine(cacheDir, $"{appId}_icon.jpg");
                if (File.Exists(flatIcon))
                {
                    return File.ReadAllBytes(flatIcon);
                }

                var subDir = Path.Combine(cacheDir, appId);
                if (!Directory.Exists(subDir))
                {
                    return null;
                }

                var candidates = Directory.EnumerateFiles(subDir, "*.jpg")
                    .Concat(Directory.EnumerateFiles(subDir, "*.png"))
                    .Select(path =>
                    {
                        try
                        {
                            using var img = Image.FromFile(path);
                            var ratio = (Double)img.Width / Math.Max(1, img.Height);
                            return new
                            {
                                Path = path,
                                Ratio = ratio,
                                Squareness = Math.Abs(1.0 - ratio),
                                Pixels = img.Width * img.Height,
                            };
                        }
                        catch
                        {
                            return null;
                        }
                    })
                    .Where(x => x != null && x.Ratio >= 0.75 && x.Ratio <= 1.35)
                    .OrderBy(x => x.Squareness)
                    .ThenByDescending(x => x.Pixels)
                    .FirstOrDefault();

                if (candidates != null)
                {
                    return File.ReadAllBytes(candidates.Path);
                }

                var icoFile = Directory.EnumerateFiles(subDir, "*.ico").FirstOrDefault();
                if (icoFile != null)
                {
                    using var ico = new Icon(icoFile, 128, 128);
                    using var bmp = ico.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
            catch
            {
            }

            return null;
        }
    }
}
