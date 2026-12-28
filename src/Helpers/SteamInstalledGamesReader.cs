namespace Loupedeck.CompanionKeypadPlugin
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Text.RegularExpressions;

    public static class SteamInstalledGamesReader
    {
        public class InstalledSteamGame
        {
            public String AppId { get; set; } = String.Empty;
            public String Name { get; set; } = String.Empty;
            public Int64 LastPlayed { get; set; }
            public Byte[] IconBytes { get; set; }
        }

        private static readonly HashSet<String> ExcludedAppIds = new HashSet<String>(StringComparer.OrdinalIgnoreCase)
        {
            "228980",
        };

        public static List<InstalledSteamGame> GetRecentInstalledGames(Int32 maxCount)
        {
            var results = new List<InstalledSteamGame>();
            try
            {
                var normalizedSteamRoot = SteamPlatformHelper.GetSteamRootPath();
                if (String.IsNullOrWhiteSpace(normalizedSteamRoot))
                {
                    return results;
                }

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
                var root = SteamPlatformHelper.GetSteamRootPath();
                if (String.IsNullOrWhiteSpace(root))
                {
                    return null;
                }

                // 1. Check direct PNG assets (macOS / Linux / Steam skins)
                var pngCandidates = new List<String>
                {
                    Path.Combine(root, "public", "steam_tray.png"),
                    Path.Combine(root, "tenfoot", "resource", "images", "steam_logo.png"),
                    Path.Combine(root, "graphics", "icon_button_steam.png"),
                };

                if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    pngCandidates.Add("/usr/share/icons/hicolor/256x256/apps/steam.png");
                    pngCandidates.Add("/usr/share/icons/hicolor/128x128/apps/steam.png");
                    pngCandidates.Add("/usr/share/pixmaps/steam.png");
                }

                foreach (var path in pngCandidates)
                {
                    if (File.Exists(path))
                    {
                        return File.ReadAllBytes(path);
                    }
                }

                // 2. Windows: Extract embedded PNG frame from Steam's .ico files (zero System.Drawing dependency)
                var icoCandidates = new[]
                {
                    Path.Combine(root, "public", "steam_tray.ico"),
                    Path.Combine(root, "public", "steam.ico"),
                };

                foreach (var icoPath in icoCandidates)
                {
                    var pngBytes = ExtractLargestPngFromIco(icoPath);
                    if (pngBytes != null)
                    {
                        return pngBytes;
                    }
                }

                // 3. Fallback on Windows: scan steam.exe for its embedded 256x256 PNG icon
                var exePath = Path.Combine(root, "steam.exe");
                var exePng = ExtractEmbeddedPngFromBinary(exePath);
                if (exePng != null)
                {
                    return exePng;
                }
            }
            catch
            {
            }

            return null;
        }

        private static Byte[] ExtractLargestPngFromIco(String icoPath)
        {
            if (!File.Exists(icoPath))
            {
                return null;
            }

            var data = File.ReadAllBytes(icoPath);
            if (data.Length < 6)
            {
                return null;
            }

            var count = BitConverter.ToUInt16(data, 4);
            Byte[] bestPng = null;

            for (var i = 0; i < count; i++)
            {
                var entryOffset = 6 + (i * 16);
                if (entryOffset + 16 > data.Length)
                {
                    break;
                }

                var size = BitConverter.ToInt32(data, entryOffset + 8);
                var offset = BitConverter.ToInt32(data, entryOffset + 12);

                if (offset > 0 && size > 8 && offset + size <= data.Length)
                {
                    // Check for PNG signature: 89 50 4E 47 0D 0A 1A 0A
                    if (data[offset] == 0x89 && data[offset + 1] == 0x50 &&
                        data[offset + 2] == 0x4E && data[offset + 3] == 0x47)
                    {
                        if (bestPng == null || size > bestPng.Length)
                        {
                            bestPng = new Byte[size];
                            Buffer.BlockCopy(data, offset, bestPng, 0, size);
                        }
                    }
                }
            }

            return bestPng;
        }

        private static Byte[] ExtractEmbeddedPngFromBinary(String filePath)
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            var data = File.ReadAllBytes(filePath);
            ReadOnlySpan<Byte> pngHeader = new Byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            ReadOnlySpan<Byte> iendChunk = new Byte[] { 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 };

            var span = data.AsSpan();
            var searchStart = 0;
            Byte[] bestPng = null;

            while (searchStart < span.Length)
            {
                var relIdx = span.Slice(searchStart).IndexOf(pngHeader);
                if (relIdx < 0)
                {
                    break;
                }

                var start = searchStart + relIdx;
                var endRel = span.Slice(start).IndexOf(iendChunk);
                if (endRel > 0)
                {
                    var length = endRel + iendChunk.Length;
                    if (length > 1024 && (bestPng == null || length > bestPng.Length))
                    {
                        bestPng = span.Slice(start, length).ToArray();
                    }

                    searchStart = start + length;
                }
                else
                {
                    searchStart = start + pngHeader.Length;
                }
            }

            return bestPng;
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
                        if (!TryGetImageDimensions(path, out var w, out var h))
                        {
                            return null;
                        }

                        var ratio = (Double)w / Math.Max(1, h);
                        return new
                        {
                            Path = path,
                            Ratio = ratio,
                            Squareness = Math.Abs(1.0 - ratio),
                            Pixels = w * h,
                        };
                    })
                    .Where(x => x != null && x.Ratio >= 0.75 && x.Ratio <= 1.35)
                    .OrderBy(x => x.Squareness)
                    .ThenByDescending(x => x.Pixels)
                    .FirstOrDefault();

                if (candidates != null)
                {
                    return File.ReadAllBytes(candidates.Path);
                }
            }
            catch
            {
            }

            return null;
        }

        private static Boolean TryGetImageDimensions(String path, out Int32 width, out Int32 height)
        {
            width = 0;
            height = 0;
            try
            {
                using var fs = File.OpenRead(path);
                using var br = new BinaryReader(fs);
                if (fs.Length < 24)
                {
                    return false;
                }

                var b0 = br.ReadByte();
                var b1 = br.ReadByte();

                // PNG signature: 89 50
                if (b0 == 0x89 && b1 == 0x50)
                {
                    fs.Seek(16, SeekOrigin.Begin);
                    var wBytes = br.ReadBytes(4);
                    var hBytes = br.ReadBytes(4);
                    if (BitConverter.IsLittleEndian)
                    {
                        Array.Reverse(wBytes);
                        Array.Reverse(hBytes);
                    }
                    width = BitConverter.ToInt32(wBytes, 0);
                    height = BitConverter.ToInt32(hBytes, 0);
                    return width > 0 && height > 0;
                }

                // JPEG signature: FF D8
                if (b0 == 0xFF && b1 == 0xD8)
                {
                    while (fs.Position < fs.Length - 9)
                    {
                        if (br.ReadByte() != 0xFF)
                        {
                            continue;
                        }

                        var marker = br.ReadByte();
                        if (marker >= 0xC0 && marker <= 0xC3)
                        {
                            fs.Seek(3, SeekOrigin.Current);
                            var hBytes = br.ReadBytes(2);
                            var wBytes = br.ReadBytes(2);
                            if (BitConverter.IsLittleEndian)
                            {
                                Array.Reverse(hBytes);
                                Array.Reverse(wBytes);
                            }
                            height = BitConverter.ToUInt16(hBytes, 0);
                            width = BitConverter.ToUInt16(wBytes, 0);
                            return width > 0 && height > 0;
                        }

                        var lenBytes = br.ReadBytes(2);
                        if (BitConverter.IsLittleEndian)
                        {
                            Array.Reverse(lenBytes);
                        }
                        var len = BitConverter.ToUInt16(lenBytes, 0);
                        if (len < 2)
                        {
                            break;
                        }
                        fs.Seek(len - 2, SeekOrigin.Current);
                    }
                }
            }
            catch
            {
            }

            return false;
        }
    }
}
