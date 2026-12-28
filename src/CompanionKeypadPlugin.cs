namespace Loupedeck.CompanionKeypadPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Xml.Linq;
    using Microsoft.Win32;

    public enum SlotKind
    {
        Empty,
        SetupSlot,
        SetupConfirm,
        Achievement,
        HiddenSummary,
        PrevPage,
        NextPage,
        FirstPage,
        GameLaunch,
        SteamApp,
    }

    public class SlotView
    {
        public SlotKind Kind { get; set; } = SlotKind.Empty;
        public String Label { get; set; } = String.Empty;
        public String AppId { get; set; } = String.Empty;
        public Byte[] ImageBytes { get; set; }
        public Int32 HiddenCount { get; set; }
        public Int32 PageNumber { get; set; }
        public Int32 TotalPages { get; set; }
    }

    public class UnlockedAchievement
    {
        public String AppId { get; set; } = "";
        public String ApiName { get; set; } = "";
        public String Name { get; set; } = "";
        public String Description { get; set; } = "";
        public String IconUrl { get; set; } = "";
        public Int64 UnlockTimestamp { get; set; }
        public Boolean IsUnlocked { get; set; } = true;
        public Byte[] ImageBytes { get; set; }
    }

    public class PluginConfig
    {
        public Boolean Initialized { get; set; } = false;
        public Int32 ActivePollSeconds { get; set; } = 5;
        public Int32 IdlePollSeconds { get; set; } = 300;
    }

    public class CompanionKeypadPlugin : Plugin
    {
        public override Boolean UsesApplicationApiOnly => true;
        public override Boolean HasNoApplication => true;

        public static CompanionKeypadPlugin Instance { get; private set; }

        private const String SteamProfileBase = "https://steamcommunity.com" + "/profiles/";

        private readonly HttpClient _http = new HttpClient();
        private readonly List<InstalledSteamGame> _installedGames = new List<InstalledSteamGame>();
        private readonly List<UnlockedAchievement> _activeGameItems = new List<UnlockedAchievement>();
        private readonly Object _lock = new Object();
        private CancellationTokenSource _cts;
        private PluginConfig _config = new PluginConfig();
        private Byte[] _steamAppIconBytes;
        private String _cachedXmlAppId = String.Empty;
        private String _cachedXmlText = String.Empty;
        private Int32 _currentRunningAppId = 0;
        private Int32 _activeHiddenCount = 0;
        private Int32 _currentPageIndex = 0;
        private Int32 _idlePageIndex = 0;

        private String DataDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CompanionKeypadPlugin");
        private String ConfigPath => Path.Combine(this.DataDir, "config.json");
        private String CacheDir => Path.Combine(this.DataDir, "cache");

        public event Action AchievementsUpdated;

        public CompanionKeypadPlugin()
        {
            Instance = this;
            PluginLog.Init(this.Log);
            PluginResources.Init(this.Assembly);
            this._http.DefaultRequestHeaders.UserAgent.ParseAdd("LogiMXKeypadCompanionKeypad/3.0");
        }

        public override void Load()
        {
            Directory.CreateDirectory(this.DataDir);
            Directory.CreateDirectory(this.CacheDir);
            this.LoadOrCreateConfig();
            this._steamAppIconBytes = SteamInstalledGamesReader.GetSteamAppIconBytes();

            if (this._config.Initialized)
            {
                this.RefreshInstalledGames();
            }

            this._cts = new CancellationTokenSource();
            Task.Run(() => this.PollLoopAsync(this._cts.Token));
        }

        public override void Unload()
        {
            this._cts?.Cancel();
            this._http.Dispose();
        }

        public SlotView GetSlotView(Int32 zeroBasedIndex)
        {
            lock (this._lock)
            {
                if (!this._config.Initialized)
                {
                    if (zeroBasedIndex == 8)
                    {
                        return new SlotView
                        {
                            Kind = SlotKind.SetupConfirm,
                            Label = "Slot 9",
                        };
                    }

                    return new SlotView
                    {
                        Kind = SlotKind.SetupSlot,
                        Label = $"Slot {zeroBasedIndex + 1}",
                    };
                }

                if (this._currentRunningAppId <= 0)
                {
                    if (this._installedGames.Count <= 8)
                    {
                        if (zeroBasedIndex == 8)
                        {
                            return new SlotView
                            {
                                Kind = SlotKind.SteamApp,
                                Label = "Steam",
                                ImageBytes = this._steamAppIconBytes,
                            };
                        }

                        if (zeroBasedIndex >= 0 && zeroBasedIndex < this._installedGames.Count)
                        {
                            var game = this._installedGames[zeroBasedIndex];
                            return new SlotView
                            {
                                Kind = SlotKind.GameLaunch,
                                Label = game.Name,
                                AppId = game.AppId,
                                ImageBytes = game.IconBytes,
                            };
                        }

                        return new SlotView();
                    }

                    var totalGamePages = (Int32)Math.Ceiling(this._installedGames.Count / 6.0);
                    if (this._idlePageIndex >= totalGamePages || this._idlePageIndex < 0)
                    {
                        this._idlePageIndex = 0;
                    }

                    if (zeroBasedIndex == 6)
                    {
                        return new SlotView
                        {
                            Kind = SlotKind.PrevPage,
                            Label = "Prev Page",
                            PageNumber = this._idlePageIndex + 1,
                            TotalPages = totalGamePages,
                        };
                    }

                    if (zeroBasedIndex == 7)
                    {
                        return new SlotView
                        {
                            Kind = SlotKind.SteamApp,
                            Label = "Steam",
                            ImageBytes = this._steamAppIconBytes,
                        };
                    }

                    if (zeroBasedIndex == 8)
                    {
                        var isLastPage = this._idlePageIndex >= totalGamePages - 1;
                        return new SlotView
                        {
                            Kind = isLastPage ? SlotKind.FirstPage : SlotKind.NextPage,
                            Label = isLastPage ? "First Page" : "Next Page",
                            PageNumber = this._idlePageIndex + 1,
                            TotalPages = totalGamePages,
                        };
                    }

                    var gameIdx = (this._idlePageIndex * 6) + zeroBasedIndex;
                    if (gameIdx >= 0 && gameIdx < this._installedGames.Count)
                    {
                        var game = this._installedGames[gameIdx];
                        return new SlotView
                        {
                            Kind = SlotKind.GameLaunch,
                            Label = game.Name,
                            AppId = game.AppId,
                            ImageBytes = game.IconBytes,
                        };
                    }

                    return new SlotView();
                }

                var totalVirtualItems = this._activeGameItems.Count + (this._activeHiddenCount > 0 ? 1 : 0);
                if (totalVirtualItems == 0)
                {
                    return new SlotView();
                }

                if (totalVirtualItems <= 9)
                {
                    if (zeroBasedIndex < this._activeGameItems.Count)
                    {
                        var item = this._activeGameItems[zeroBasedIndex];
                        return new SlotView
                        {
                            Kind = SlotKind.Achievement,
                            Label = item.Name ?? String.Empty,
                            ImageBytes = item.ImageBytes,
                        };
                    }
                    if (zeroBasedIndex == this._activeGameItems.Count && this._activeHiddenCount > 0)
                    {
                        return new SlotView
                        {
                            Kind = SlotKind.HiddenSummary,
                            Label = "Hidden",
                            HiddenCount = this._activeHiddenCount,
                        };
                    }
                    return new SlotView();
                }

                var totalPages = (Int32)Math.Ceiling(totalVirtualItems / 8.0);
                if (this._currentPageIndex >= totalPages)
                {
                    this._currentPageIndex = 0;
                }

                if (zeroBasedIndex == 8)
                {
                    var isLastPage = this._currentPageIndex >= totalPages - 1;
                    return new SlotView
                    {
                        Kind = isLastPage ? SlotKind.FirstPage : SlotKind.NextPage,
                        Label = isLastPage ? "First Page" : "Next Page",
                        PageNumber = this._currentPageIndex + 1,
                        TotalPages = totalPages,
                    };
                }

                var virtualIdx = (this._currentPageIndex * 8) + zeroBasedIndex;
                if (virtualIdx < this._activeGameItems.Count)
                {
                    var item = this._activeGameItems[virtualIdx];
                    return new SlotView
                    {
                        Kind = SlotKind.Achievement,
                        Label = item.Name ?? String.Empty,
                        ImageBytes = item.ImageBytes,
                    };
                }
                if (virtualIdx == this._activeGameItems.Count && this._activeHiddenCount > 0)
                {
                    return new SlotView
                    {
                        Kind = SlotKind.HiddenSummary,
                        Label = "Hidden",
                        HiddenCount = this._activeHiddenCount,
                    };
                }

                return new SlotView();
            }
        }

        public void HandleSlotPressed(Int32 zeroBasedIndex)
        {
            SlotView slot;
            var handledAchievementPaging = false;
            var completedSetup = false;

            lock (this._lock)
            {
                if (!this._config.Initialized)
                {
                    if (zeroBasedIndex == 8)
                    {
                        this._config.Initialized = true;
                        completedSetup = true;
                    }
                    else
                    {
                        return;
                    }
                }

                slot = this.GetSlotView(zeroBasedIndex);

                if (!completedSetup && this._currentRunningAppId <= 0 && this._installedGames.Count > 8)
                {
                    var totalGamePages = (Int32)Math.Ceiling(this._installedGames.Count / 6.0);
                    if (zeroBasedIndex == 6)
                    {
                        this._idlePageIndex = (this._idlePageIndex - 1 + totalGamePages) % totalGamePages;
                        this.AchievementsUpdated?.Invoke();
                        return;
                    }
                    if (zeroBasedIndex == 8)
                    {
                        this._idlePageIndex = (this._idlePageIndex + 1) % totalGamePages;
                        this.AchievementsUpdated?.Invoke();
                        return;
                    }
                }

                if (!completedSetup && this._currentRunningAppId > 0 && zeroBasedIndex == 8)
                {
                    var totalVirtualItems = this._activeGameItems.Count + (this._activeHiddenCount > 0 ? 1 : 0);
                    if (totalVirtualItems > 9)
                    {
                        var totalPages = (Int32)Math.Ceiling(totalVirtualItems / 8.0);
                        this._currentPageIndex = (this._currentPageIndex + 1) % totalPages;
                        handledAchievementPaging = true;
                    }
                }
            }

            if (completedSetup)
            {
                this.SaveConfig();
                this.RefreshInstalledGames();
                this.AchievementsUpdated?.Invoke();
                this.TriggerImmediateRefresh();
                return;
            }

            if (handledAchievementPaging)
            {
                Task.Run(async () =>
                {
                    await this.EnsureCurrentPageIconsAsync(CancellationToken.None);
                    this.AchievementsUpdated?.Invoke();
                });
                return;
            }

            if (slot.Kind == SlotKind.GameLaunch && !String.IsNullOrWhiteSpace(slot.AppId))
            {
                LaunchUri($"steam://rungameid/{slot.AppId}");
                return;
            }

            if (slot.Kind == SlotKind.SteamApp)
            {
                LaunchUri("steam://open/main");
                this.TriggerImmediateRefresh();
                return;
            }

            if ((slot.Kind == SlotKind.Achievement || slot.Kind == SlotKind.HiddenSummary) &&
                this._currentRunningAppId > 0)
            {
                var steamId64 = DetectSteamId64FromLoginUsers();
                if (!String.IsNullOrWhiteSpace(steamId64))
                {
                    LaunchUri($"steam://openurl/{SteamProfileBase}{steamId64}/stats/{this._currentRunningAppId}/achievements/");
                }
            }

            this.TriggerImmediateRefresh();
        }

        private void SaveConfig()
        {
            try
            {
                var json = JsonSerializer.Serialize(this._config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(this.ConfigPath, json);
            }
            catch (Exception ex)
            {
                PluginLog.Warning($"Config save error: {ex.Message}");
            }
        }

        private static void LaunchUri(String uri)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                PluginLog.Warning($"Failed to launch '{uri}': {ex.Message}");
            }
        }

        private void RefreshInstalledGames()
        {
            var games = SteamInstalledGamesReader.GetRecentInstalledGames(200);
            lock (this._lock)
            {
                this._installedGames.Clear();
                this._installedGames.AddRange(games);
                var totalPages = Math.Max(1, (Int32)Math.Ceiling(this._installedGames.Count / 6.0));
                if (this._idlePageIndex >= totalPages)
                {
                    this._idlePageIndex = 0;
                }
            }
        }

        public void TriggerImmediateRefresh()
        {
            Task.Run(async () =>
            {
                try
                {
                    if (!this._config.Initialized)
                    {
                        return;
                    }

                    var runningAppId = this.GetVerifiedRunningSteamAppId();
                    if (runningAppId > 0)
                    {
                        await this.RefreshSingleAppAsync(runningAppId.ToString(), CancellationToken.None);
                    }
                    else
                    {
                        this.RefreshInstalledGames();
                        this.AchievementsUpdated?.Invoke();
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warning($"Manual refresh failed: {ex.Message}");
                }
            });
        }

        private void LoadOrCreateConfig()
        {
            try
            {
                if (File.Exists(this.ConfigPath))
                {
                    var json = File.ReadAllText(this.ConfigPath);
                    this._config = JsonSerializer.Deserialize<PluginConfig>(json) ?? new PluginConfig();
                }
                else
                {
                    this.SaveConfig();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning($"Config load error: {ex.Message}");
            }
        }

        private static String DetectSteamId64FromLoginUsers()
        {
            try
            {
                var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as String;
                if (String.IsNullOrWhiteSpace(steamPath))
                {
                    return null;
                }

                var vdfPath = Path.Combine(steamPath.Replace('/', Path.DirectorySeparatorChar), "config", "loginusers.vdf");
                if (!File.Exists(vdfPath))
                {
                    return null;
                }

                var text = File.ReadAllText(vdfPath);
                var blocks = Regex.Matches(text, @"""(7656119\d{10})""\s*\{([^{}]*)\}");
                String fallbackId = null;

                foreach (Match m in blocks)
                {
                    var id64 = m.Groups[1].Value;
                    fallbackId ??= id64;
                    if (Regex.IsMatch(m.Groups[2].Value, @"""MostRecent""\s+""1"""))
                    {
                        return id64;
                    }
                }

                return fallbackId;
            }
            catch
            {
                return null;
            }
        }

        private async Task PollLoopAsync(CancellationToken ct)
        {
            var lastIdleScan = DateTime.MinValue;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    this.LoadOrCreateConfig();
                    var tickSeconds = Math.Max(2, this._config.ActivePollSeconds);

                    if (!this._config.Initialized)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(tickSeconds), ct);
                        continue;
                    }

                    var runningAppId = this.GetVerifiedRunningSteamAppId();
                    var previousRunningAppId = this._currentRunningAppId;

                    if (runningAppId != previousRunningAppId)
                    {
                        lock (this._lock)
                        {
                            this._currentRunningAppId = runningAppId;
                            this._currentPageIndex = 0;
                            this._cachedXmlAppId = String.Empty;
                            this._cachedXmlText = String.Empty;
                            if (runningAppId > 0)
                            {
                                this._activeGameItems.Clear();
                                this._activeHiddenCount = 0;
                            }
                        }

                        if (runningAppId == 0)
                        {
                            this.RefreshInstalledGames();
                            lastIdleScan = DateTime.UtcNow;
                        }

                        this.AchievementsUpdated?.Invoke();
                    }

                    if (runningAppId > 0)
                    {
                        await this.RefreshSingleAppAsync(runningAppId.ToString(), ct);
                    }
                    else if ((DateTime.UtcNow - lastIdleScan).TotalSeconds >= Math.Max(30, this._config.IdlePollSeconds))
                    {
                        this.RefreshInstalledGames();
                        lastIdleScan = DateTime.UtcNow;
                        this.AchievementsUpdated?.Invoke();
                    }

                    await Task.Delay(TimeSpan.FromSeconds(tickSeconds), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    PluginLog.Warning($"Poll loop error: {ex.Message}");
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                }
            }
        }

        private Int32 GetVerifiedRunningSteamAppId()
        {
            try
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
            catch
            {
                return 0;
            }
        }

        private async Task EnsureCurrentPageIconsAsync(CancellationToken ct)
        {
            List<UnlockedAchievement> slice;
            lock (this._lock)
            {
                var start = this._currentPageIndex * 8;
                slice = this._activeGameItems.Skip(start).Take(9).ToList();
            }

            foreach (var item in slice)
            {
                if (item.ImageBytes == null || item.ImageBytes.Length == 0)
                {
                    item.ImageBytes = await this.GetOrDownloadIconAsync(item, ct);
                }
            }
        }

        private async Task RefreshSingleAppAsync(String appId, CancellationToken ct)
        {
            var allItems = new List<UnlockedAchievement>();
            var hiddenCount = 0;
            var steamId64 = DetectSteamId64FromLoginUsers();
            var localSummary = SteamLocalStatsReader.TryReadGameSummary(appId, steamId64);
            var localUnlockedMap = localSummary.Items
                .Where(x => x.IsUnlocked && x.UnlockTimestamp > 0)
                .ToDictionary(x => x.ApiName, x => x.UnlockTimestamp, StringComparer.OrdinalIgnoreCase);

            if (!String.IsNullOrWhiteSpace(steamId64))
            {
                var url = $"{SteamProfileBase}{steamId64}/stats/{appId}/achievements/?xml=1";
                try
                {
                    var xmlText = String.Equals(this._cachedXmlAppId, appId, StringComparison.Ordinal) &&
                                  !String.IsNullOrEmpty(this._cachedXmlText)
                        ? this._cachedXmlText
                        : await this._http.GetStringAsync(url, ct);

                    if (xmlText.Contains("<achievements>", StringComparison.OrdinalIgnoreCase))
                    {
                        this._cachedXmlAppId = appId;
                        this._cachedXmlText = xmlText;

                        var doc = XDocument.Parse(xmlText);
                        var unlockedXml = new List<UnlockedAchievement>();
                        var lockedXml = new List<UnlockedAchievement>();
                        var hiddenNames = SteamLocalStatsReader.GetHiddenApiNames(appId);

                        foreach (var a in doc.Descendants("achievement"))
                        {
                            var apiName = a.Element("apiname")?.Value ?? "";
                            var name = a.Element("name")?.Value ?? "";
                            var desc = a.Element("description")?.Value ?? "";
                            var closed = a.Attribute("closed")?.Value == "1";
                            var ts = Int64.TryParse(a.Element("unlockTimestamp")?.Value, out var parsedTs) ? parsedTs : 0;

                            if (!closed && localUnlockedMap.TryGetValue(apiName, out var localTs) && localTs > 0)
                            {
                                closed = true;
                                ts = localTs;
                            }

                            if (closed)
                            {
                                unlockedXml.Add(new UnlockedAchievement
                                {
                                    AppId = appId,
                                    ApiName = apiName,
                                    Name = name,
                                    Description = desc,
                                    IconUrl = a.Element("iconClosed")?.Value ?? "",
                                    UnlockTimestamp = ts,
                                    IsUnlocked = true,
                                });
                            }
                            else if (hiddenNames.Contains(apiName))
                            {
                                hiddenCount++;
                            }
                            else
                            {
                                var grayUrl = a.Element("iconOpen")?.Value ?? a.Element("iconClosed")?.Value ?? "";
                                if (!String.IsNullOrWhiteSpace(grayUrl))
                                {
                                    lockedXml.Add(new UnlockedAchievement
                                    {
                                        AppId = appId,
                                        ApiName = $"{apiName}_gray",
                                        Name = name,
                                        Description = desc,
                                        IconUrl = grayUrl,
                                        UnlockTimestamp = 0,
                                        IsUnlocked = false,
                                    });
                                }
                            }
                        }

                        allItems.AddRange(unlockedXml.Where(x => x.UnlockTimestamp > 0).OrderByDescending(x => x.UnlockTimestamp));
                        allItems.AddRange(lockedXml);
                    }
                }
                catch
                {
                }
            }

            if (allItems.Count == 0 && hiddenCount == 0)
            {
                allItems = localSummary.Items;
                hiddenCount = localSummary.HiddenLockedCount;
            }

            lock (this._lock)
            {
                this._activeGameItems.Clear();
                this._activeGameItems.AddRange(allItems);
                this._activeHiddenCount = hiddenCount;
            }

            await this.EnsureCurrentPageIconsAsync(ct);
            this.AchievementsUpdated?.Invoke();
        }

        private String GetCachedIconPath(String appId, String apiName)
        {
            var safeName = String.Concat($"{appId}_{apiName}".Where(c => Char.IsLetterOrDigit(c) || c == '_' || c == '-'));
            return Path.Combine(this.CacheDir, $"{safeName}.png");
        }

        private async Task<Byte[]> GetOrDownloadIconAsync(UnlockedAchievement item, CancellationToken ct)
        {
            var path = this.GetCachedIconPath(item.AppId, item.ApiName);
            if (File.Exists(path))
            {
                return await File.ReadAllBytesAsync(path, ct);
            }

            try
            {
                var bytes = await this._http.GetByteArrayAsync(item.IconUrl, ct);
                await File.WriteAllBytesAsync(path, bytes, ct);
                return bytes;
            }
            catch
            {
                return null;
            }
        }
    }
}

