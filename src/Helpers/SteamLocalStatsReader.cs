namespace Loupedeck.CompanionKeypadPlugin
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;

    using Microsoft.Win32;

    using UnlockedAchievement = Loupedeck.CompanionKeypadPlugin.CompanionKeypadPlugin.UnlockedAchievement;

    public static class SteamLocalStatsReader
    {
        public class GameAchievementSummary
        {
            public List<UnlockedAchievement> Items { get; set; } = new List<UnlockedAchievement>();
            public Int32 HiddenLockedCount { get; set; }
        }

        private static readonly String IconCdnBase = "https://" + String.Join(".", "shared", "fastly", "steamstatic", "com") + "/community_assets/images/apps/";

        public static GameAchievementSummary TryReadGameSummary(String appId, String steamId64)
        {
            var summary = new GameAchievementSummary();
            try
            {
                var steamPath = SteamPlatformHelper.GetSteamRootPath();
                if (String.IsNullOrWhiteSpace(steamPath))
                {
                    return summary;
                }

                var statsDir = Path.Combine(steamPath.Replace('/', Path.DirectorySeparatorChar), "appcache", "stats");
                var schemaPath = Path.Combine(statsDir, $"UserGameStatsSchema_{appId}.bin");
                if (!File.Exists(schemaPath))
                {
                    return summary;
                }

                String userStatsPath = null;
                if (Int64.TryParse(steamId64, out var id64) && id64 > 76561197960265728L)
                {
                    var accountId = id64 - 76561197960265728L;
                    var candidate = Path.Combine(statsDir, $"UserGameStats_{accountId}_{appId}.bin");
                    if (File.Exists(candidate))
                    {
                        userStatsPath = candidate;
                    }
                }

                if (userStatsPath == null)
                {
                    userStatsPath = Directory.EnumerateFiles(statsDir, $"UserGameStats_*_{appId}.bin").FirstOrDefault();
                }

                var schemaRoot = ParseBinaryVdf(File.ReadAllBytes(schemaPath));
                var definitions = ExtractAchievementDefinitions(schemaRoot);
                if (definitions.Count == 0)
                {
                    return summary;
                }

                var unlockTimes = new Dictionary<String, Int64>(StringComparer.OrdinalIgnoreCase);
                if (userStatsPath != null && File.Exists(userStatsPath))
                {
                    var userRoot = ParseBinaryVdf(File.ReadAllBytes(userStatsPath));
                    unlockTimes = ExtractAchievementTimes(userRoot);
                }

                var unlockedList = new List<UnlockedAchievement>();
                var lockedVisibleList = new List<UnlockedAchievement>();
                var hiddenLocked = 0;

                foreach (var def in definitions)
                {
                    if (unlockTimes.TryGetValue(def.BitKey, out var ts) && ts > 0)
                    {
                        unlockedList.Add(new UnlockedAchievement
                        {
                            AppId = appId,
                            ApiName = def.ApiName,
                            Name = def.Name,
                            Description = def.Description,
                            IconUrl = $"{IconCdnBase}{appId}/{def.IconFile}",
                            UnlockTimestamp = ts,
                            IsUnlocked = true,
                        });
                    }
                    else if (def.IsHidden)
                    {
                        hiddenLocked++;
                    }
                    else
                    {
                        var grayFile = !String.IsNullOrWhiteSpace(def.IconGrayFile) ? def.IconGrayFile : def.IconFile;
                        lockedVisibleList.Add(new UnlockedAchievement
                        {
                            AppId = appId,
                            ApiName = $"{def.ApiName}_gray",
                            Name = def.Name,
                            Description = def.Description,
                            IconUrl = $"{IconCdnBase}{appId}/{grayFile}",
                            UnlockTimestamp = 0,
                            IsUnlocked = false,
                        });
                    }
                }

                summary.Items.AddRange(unlockedList.OrderByDescending(x => x.UnlockTimestamp));
                summary.Items.AddRange(lockedVisibleList);
                summary.HiddenLockedCount = hiddenLocked;
                return summary;
            }
            catch (Exception ex)
            {
                PluginLog.Warning($"LocalVDF [{appId}] error: {ex.Message}");
                return summary;
            }
        }

        public static List<UnlockedAchievement> TryReadLocalAchievements(String appId, String steamId64)
        {
            return TryReadGameSummary(appId, steamId64).Items.Where(x => x.IsUnlocked).ToList();
        }

        public static HashSet<String> GetHiddenApiNames(String appId)
        {
            var hidden = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var steamPath = SteamPlatformHelper.GetSteamRootPath();
                if (String.IsNullOrWhiteSpace(steamPath))
                {
                    return hidden;
                }

                var schemaPath = Path.Combine(
                    steamPath.Replace('/', Path.DirectorySeparatorChar),
                    "appcache",
                    "stats",
                    $"UserGameStatsSchema_{appId}.bin");

                if (!File.Exists(schemaPath))
                {
                    return hidden;
                }

                var schemaRoot = ParseBinaryVdf(File.ReadAllBytes(schemaPath));
                foreach (var def in ExtractAchievementDefinitions(schemaRoot))
                {
                    if (def.IsHidden && !String.IsNullOrWhiteSpace(def.ApiName))
                    {
                        hidden.Add(def.ApiName);
                    }
                }
            }
            catch
            {
            }

            return hidden;
        }

        private static Dictionary<String, Int64> ExtractAchievementTimes(Dictionary<String, Object> userRoot)
        {
            var times = new Dictionary<String, Int64>(StringComparer.OrdinalIgnoreCase);
            if (!TryGetDict(userRoot, "cache", out var cacheDict))
            {
                cacheDict = userRoot;
            }

            foreach (var statKv in cacheDict)
            {
                if (statKv.Value is not Dictionary<String, Object> statEntry)
                {
                    continue;
                }

                if (TryGetDict(statEntry, "AchievementTimes", out var timesDict))
                {
                    foreach (var kv in timesDict)
                    {
                        var scopedKey = $"{statKv.Key}:{kv.Key}";
                        if (kv.Value is Int32 ts32 && ts32 > 0)
                        {
                            times[scopedKey] = (UInt32)ts32;
                        }
                        else if (kv.Value is Int64 ts64 && ts64 > 0)
                        {
                            times[scopedKey] = ts64;
                        }
                    }
                }
            }

            return times;
        }

        private class AchievementDef
        {
            public String BitKey { get; set; }
            public String ApiName { get; set; }
            public String Name { get; set; }
            public String Description { get; set; }
            public String IconFile { get; set; }
            public String IconGrayFile { get; set; }
            public Boolean IsHidden { get; set; }
        }

        private static List<AchievementDef> ExtractAchievementDefinitions(Dictionary<String, Object> schemaRoot)
        {
            var list = new List<AchievementDef>();
            var seen = new HashSet<String>(StringComparer.OrdinalIgnoreCase);
            CollectBitsRecursive(schemaRoot, String.Empty, list, seen);
            return list;
        }

        private static void CollectBitsRecursive(
            Dictionary<String, Object> current,
            String parentKey,
            List<AchievementDef> list,
            HashSet<String> seen)
        {
            if (TryGetDict(current, "bits", out var bitsDict))
            {
                foreach (var bitEntry in bitsDict)
                {
                    if (bitEntry.Value is not Dictionary<String, Object> achDict)
                    {
                        continue;
                    }

                    var apiName = GetString(achDict, "name") ?? $"{parentKey}:{bitEntry.Key}";
                    if (!seen.Add(apiName))
                    {
                        continue;
                    }

                    TryGetDict(achDict, "display", out var displayDict);
                    var iconFile = GetString(achDict, "icon")
                        ?? (displayDict != null ? GetString(displayDict, "icon") : null);
                    var iconGrayFile = GetString(achDict, "icon_gray")
                        ?? (displayDict != null ? GetString(displayDict, "icon_gray") : null);

                    var name = GetLocalizedString(achDict, "display");
                    var desc = GetLocalizedString(achDict, "desc");
                    if (String.IsNullOrWhiteSpace(desc) && displayDict != null)
                    {
                        desc = GetLocalizedString(displayDict, "desc");
                    }

                    var isHidden = GetBoolOrInt(achDict, "hidden") || (displayDict != null && GetBoolOrInt(displayDict, "hidden"));

                    if (!String.IsNullOrWhiteSpace(iconFile))
                    {
                        list.Add(new AchievementDef
                        {
                            BitKey = $"{parentKey}:{bitEntry.Key}",
                            ApiName = apiName,
                            Name = name,
                            Description = desc,
                            IconFile = iconFile,
                            IconGrayFile = iconGrayFile,
                            IsHidden = isHidden,
                        });
                    }
                }
            }

            foreach (var childKv in current)
            {
                if (childKv.Value is Dictionary<String, Object> childDict)
                {
                    CollectBitsRecursive(childDict, childKv.Key, list, seen);
                }
            }
        }

        private static Boolean GetBoolOrInt(Dictionary<String, Object> dict, String key)
        {
            if (!dict.TryGetValue(key, out var val) || val == null)
            {
                return false;
            }

            if (val is Int32 i)
            {
                return i > 0;
            }

            if (val is String s)
            {
                return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        private static String GetLocalizedString(Dictionary<String, Object> parent, String sectionKey)
        {
            if (!TryGetDict(parent, sectionKey, out var locDict))
            {
                return GetString(parent, sectionKey) ?? String.Empty;
            }

            if (TryGetDict(locDict, "name", out var innerName))
            {
                locDict = innerName;
            }
            else if (locDict.TryGetValue("name", out var directName) && directName is String sName)
            {
                return sName;
            }

            return GetString(locDict, "english")
                ?? GetString(locDict, "default")
                ?? locDict.Values.OfType<String>().FirstOrDefault(s => !String.IsNullOrWhiteSpace(s))
                ?? String.Empty;
        }

        private static String GetString(Dictionary<String, Object> dict, String key) =>
            dict.TryGetValue(key, out var val) ? val as String : null;

        private static Boolean TryGetDict(Dictionary<String, Object> dict, String key, out Dictionary<String, Object> result)
        {
            if (dict.TryGetValue(key, out var val) && val is Dictionary<String, Object> d)
            {
                result = d;
                return true;
            }

            result = null;
            return false;
        }

        private static Dictionary<String, Object> ParseBinaryVdf(Byte[] data)
        {
            var idx = 0;
            return ReadMap(data, ref idx);
        }

        private static Dictionary<String, Object> ReadMap(Byte[] data, ref Int32 idx)
        {
            var map = new Dictionary<String, Object>(StringComparer.OrdinalIgnoreCase);
            while (idx < data.Length)
            {
                var type = data[idx++];
                if (type == 0x08)
                {
                    break;
                }

                var key = ReadNullTermString(data, ref idx);
                switch (type)
                {
                    case 0x00:
                        map[key] = ReadMap(data, ref idx);
                        break;
                    case 0x01:
                        map[key] = ReadNullTermString(data, ref idx);
                        break;
                    case 0x02:
                    case 0x04:
                    case 0x06:
                        if (idx + 4 <= data.Length)
                        {
                            map[key] = BitConverter.ToInt32(data, idx);
                            idx += 4;
                        }
                        break;
                    case 0x03:
                        if (idx + 4 <= data.Length)
                        {
                            map[key] = BitConverter.ToSingle(data, idx);
                            idx += 4;
                        }
                        break;
                    case 0x07:
                    case 0x0A:
                        if (idx + 8 <= data.Length)
                        {
                            map[key] = BitConverter.ToInt64(data, idx);
                            idx += 8;
                        }
                        break;
                    default:
                        return map;
                }
            }

            return map;
        }

        private static String ReadNullTermString(Byte[] data, ref Int32 idx)
        {
            var start = idx;
            while (idx < data.Length && data[idx] != 0x00)
            {
                idx++;
            }

            var str = Encoding.UTF8.GetString(data, start, idx - start);
            if (idx < data.Length)
            {
                idx++;
            }

            return str;
        }
    }
}


