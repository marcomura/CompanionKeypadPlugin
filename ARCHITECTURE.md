# Architecture & Technical Deep Dive

This document explains the internal architecture, state machine, cross-platform Steam data pipelines, and UI rendering mechanics behind **CompanionKeypadPlugin**.

## Repository Structure

```text
CompanionKeypadPlugin/
├── src/
│   ├── CompanionKeypadPlugin.cs            # Core lifecycle, setup gate, 5s state machine, paging & XML fetcher
│   ├── Actions/
│   │   └── AchievementSlotCommand.cs       # Renders 9 dynamic slots & handles hardware key presses
│   ├── Helpers/
│   │   ├── SteamPlatformHelper.cs          # Cross-platform Steam root discovery & RunningAppID + PID validation
│   │   ├── SteamInstalledGamesReader.cs    # Parses libraryfolders.vdf, appmanifest_*.acf & pure-C# square icons
│   │   └── SteamLocalStatsReader.cs        # Binary VDF parser for UserGameStatsSchema & UserGameStats
│   └── package/
│       └── metadata/
│           └── LoupedeckPackage.yaml       # Plugin manifest, cross-platform folders & Logi Options+ registration
├── README.md                               # Installation, setup wizard, controls & build instructions
├── ARCHITECTURE.md                         # Internal design & Steam integration details
└── CHANGELOG.md                            # Release history
```

---

## Runtime State Machine

```text
                  ┌──────────────────────────────────────────┐
                  │           Plugin Load / Startup          │
                  │  Reads LocalApplicationData/.../config   │
                  └────────────────────┬─────────────────────┘
                                       │
                   ┌───────────────────┴───────────────────┐
                   ▼                                       ▼
        [ Initialized == false ]                [ Initialized == true ]
        First-Run Setup Wizard                  PollLoopAsync (Every 5 sec)
        • Slots 1–9 labeled in order            SteamPlatformHelper:
        • Slot 9 renders green "✓ START"        • Windows Registry OR Unix registry.vdf
        • Tap Slot 9 -> saves Initialized=true  • Verifies active Steam PID
                                                   │
                                       ┌───────────┴───────────┐
                                       ▼                       ▼
                            [ RunningAppID == 0 ]   [ RunningAppID > 0 ]
                            Idle Game Launcher      In-Game Achievement Tracker
                                       │                       │
                                       ▼                       ▼
                         SteamInstalledGamesReader   1. DetectSteamId64FromLoginUsers()
                         • libraryfolders.vdf        2. Try Steam Community XML (?xml=1)
                         • appmanifest_*.acf         3. Fallback: SteamLocalStatsReader
                         • localconfig.vdf sort         (binary VDF appcache/stats/*.bin)
                         • Pure-C# icon parser       4. Sort: Unlocked -> Locked -> +N Hidden
                                       │             5. Lazy-download active page icons
                                       └───────────┬───────────┘
                                                   ▼
                                       AchievementSlotCommand
                                 Updates slot_1 .. slot_9 on Keypad
```

---

## Key Components & Complicated Logic Explained

### 1. First-Run Hardware Setup Wizard (`Initialized` State)
* **Why it exists:** Logi Options+ alphabetically sorts dynamic parameters in its sidebar by `displayName`. If live game titles or empty strings were exposed immediately on install, dragging `slot_1` through `slot_9` onto the 3×3 grid in order would be error-prone.
* **How it works:**
  * On fresh install (`Initialized: false` in `config.json`), `GetSlotView` exposes parameters named `"Slot 1"` through `"Slot 9"` in clean sequential order and draws matching numbers (`1`–`9`) on the LCD keys, with **Slot 9** rendered as a green **`✓ START`** confirmation tile.
  * Tapping any key other than Slot 9 is ignored so you can freely drag and test placement.
  * Tapping **Slot 9** persists `"Initialized": true` to `config.json`, immediately activates polling, and transitions all 9 keys to live mode.

### 2. Cross-Platform Steam Root & SteamID64 Auto-Detection (`SteamPlatformHelper`)
* **Platform-aware root resolution (`GetSteamRootPath`):**
  * **Windows:** Reads `HKEY_CURRENT_USER\Software\Valve\Steam\SteamPath`.
  * **macOS:** Checks `~/Library/Application Support/Steam`.
  * **Linux:** Probes standard and containerized installs in priority order: `~/.local/share/Steam`, `~/.steam/steam`, `~/.steam/debian-installation`, and Flatpak (`~/.var/app/com.valvesoftware.Steam/.local/share/Steam`).
* **Zero-config SteamID64 detection (`DetectSteamId64FromLoginUsers`):**
  * Reads `<SteamRoot>/config/loginusers.vdf` dynamically whenever fetching achievements or opening the Steam Overlay.
  * Parses all `7656119...` user blocks and selects the account flagged `"MostRecent" "1"` (falling back to the first valid ID if needed), automatically adapting if you switch Steam accounts.

### 3. Verified Cross-Platform Game Detection (`GetVerifiedRunningSteamAppId`)
* **Windows Registry + PID validation:** Reads `RunningAppID` and `ActiveProcess\pid` from `HKEY_CURRENT_USER\Software\Valve\Steam` and verifies via `System.Diagnostics.Process` that `steam.exe` is still running so stale keys from a Steam crash are ignored.
* **macOS & Linux `registry.vdf` + PID validation:** On Unix platforms, the Steam client mirrors its internal registry state to `<SteamRoot>/registry.vdf` (or `~/.steam/registry.vdf` / Flatpak `~/.var/app/com.valvesoftware.Steam/.steam/registry.vdf`). `SteamPlatformHelper` parses `"RunningAppID"` and `"pid"` from `registry.vdf` and verifies the active Steam process PID before switching modes.
* **Unified polling cadence:**
  * **Main tick (`ActivePollSeconds = 5`):** Drives setup detection, active game checks, and live in-game achievement updates every **5 seconds**.
  * **Idle installed-games scan (`IdlePollSeconds = 300`):** Scans multi-drive `.acf` manifests once every **5 minutes** when idle, plus an immediate refresh whenever a game exits (`RunningAppID` transitions `> 0` to `0`).

### 4. Dual-Source Achievement Resolution (Session-Cached XML + Instant Local VDF Merge)
Modern Steamworks games expose personal achievement progress via:
```text
https://steamcommunity.com/profiles/<SteamID64>/stats/<AppID>/achievements/?xml=1
```
However, **legacy Steam titles** (such as *Monkey Island 2 Special Edition*, AppID `32460`) use legacy community slugs rather than numeric AppIDs in web URLs, causing `?xml=1` to redirect to the generic Community homepage—and Valve's web CDN caches newly unlocked achievements for 5–10 minutes.

`RefreshSingleAppAsync` solves both problems with a hybrid pipeline:
1. **Per-Session XML Cache + Local Unlock Merge:** Fetches `?xml=1` **once per game session** (`_cachedXmlText`) to retrieve achievement names and icon URLs, then merges local unlock timestamps from `UserGameStats_<AccountID>_<AppID>.bin` on every 5-second tick. New unlocks appear on your keypad within **5 seconds** with **zero recurring network traffic**, while `SteamLocalStatsReader.GetHiddenApiNames(appId)` filters locked hidden achievements into `+N`.
2. **Full Binary VDF Fallback (`SteamLocalStatsReader`):** When XML returns zero items (legacy games or offline mode), the plugin reads `UserGameStatsSchema_<AppID>.bin` and `UserGameStats_<AccountID>_<AppID>.bin` directly from `<SteamRoot>/appcache/stats/`, reconstructing full CDN icon URLs via `https://shared.fastly.steamstatic.com/community_assets/images/apps/<AppID>/<iconHash>`.

### 5. In-Game Achievement Ordering, `+N` Hidden Collapsing & Virtual Paging
When `RunningAppID > 0`, `GetSlotView` builds a virtual item list in strict priority order:
1. **Unlocked achievements first:** Rendered in full color, sorted newest unlock first (`OrderByDescending(UnlockTimestamp)`).
2. **Locked visible achievements second:** Rendered using Steam's native monochrome badge (`iconOpen` / `icon_gray`) in schema order.
3. **Locked hidden achievements last (`+N` badge):** Any locked achievement marked `hidden == 1` is collapsed into a single dark summary tile at the end displaying `+N`. Unlocked hidden achievements are never hidden.
4. **Zero-achievement games:** If a game has no Steam achievements, all 9 keys render pure black (`BitmapColor.Black`) with empty labels.

Because Logi Options+ manages hardware page buttons (`<` / `>`) at the device-profile level, `AchievementSlotCommand` implements **zero-setup virtual pagination** across the 9 physical keys:
* **Single-page games (`<= 9` total virtual items):** All 9 buttons display achievements (and `+N` if present).
* **Multi-page games (`> 9` total virtual items):**
  * **Slots 1–8** display 8 items per page (`_currentPageIndex * 8 + slotIndex`), with unused slots on the final page rendered pure black.
  * **Slot 9** is always reserved as a navigation button: `1/N` over `->` (`"Next Page"`) on pages `1 .. N-1`, and `N/N` over `↩` (`"First Page"`) on the final page.
  * **Lazy icon caching:** `EnsureCurrentPageIconsAsync` only downloads and caches (`<LocalApplicationData>/CompanionKeypadPlugin/cache/`) the icons visible on the active page.

### 6. Installed Game Discovery & Pure-C# Icon Pipeline (`SteamInstalledGamesReader`)
When `RunningAppID == 0`:
* **Multi-drive discovery:** Parses `steamapps/libraryfolders.vdf` to locate every Steam library folder across all drives and mount points.
* **Installed-only filtering:** Reads `appmanifest_<AppID>.acf` manifests (which only exist for installed titles), excludes non-game runtimes (`228980` Steamworks Common Redistributables, Proton, Steam Linux Runtime), and sorts by `LastPlayed` from `userdata/*/config/localconfig.vdf`.
* **Zero-`System.Drawing` icon resolution:** Avoids Windows-only `System.Drawing.Common` APIs so the plugin runs identically on Windows, macOS, and Linux:
  * **Game icons:** Inspects cached artwork inside `appcache/librarycache/<AppID>/` by reading raw PNG (`IHDR`) and JPEG (`SOF0`–`SOF3`) file headers to filter out wide banners outside a `0.75–1.35` aspect ratio.
  * **Steam client icon:** Checks native PNG assets (`public/steam_tray.png`, `tenfoot/resource/images/steam_logo.png`, Linux `/usr/share/icons/...`), extracts the largest embedded PNG frame from Windows `public/steam_tray.ico`, and falls back to scanning `steam.exe` for its embedded PNG resource.
* **Adaptive single-page vs. multi-page layout:**
  * **`<= 8` installed games:** Displays up to 8 recent installed games on **Slots 1–8** (leaving unused slots pure black) and anchors **Steam** on **Slot 9**.
  * **`> 8` installed games:** Automatically switches to a multi-page grid displaying **6 games per page** on **Slots 1–6** and a symmetrical navigation bar along the bottom row: **`<-` (`Prev Page`)** on **Slot 7**, **Steam** centered on **Slot 8**, and **`1/N ->` (`Next Page`) / `N/N ↩` (`First Page`)** on **Slot 9**.

### 7. Cross-Platform Interactive Button Actions (`HandleSlotPressed`)
* **URI dispatching (`LaunchUri`):** Uses `ProcessStartInfo` with `UseShellExecute = true` on Windows and macOS (`open`) and invokes `xdg-open` directly on Linux.
* **Setup Mode (`!Initialized`):** Pressing **Slot 9 (`✓ START`)** completes setup (`Initialized = true`); all other keys are no-ops.
* **Idle Game Slot:** Launches the selected game directly via `steam://rungameid/<AppID>`.
* **Idle Steam Slot (Slot 9 in single-page mode, Slot 8 in multi-page mode):** Brings up the Steam client via `steam://open/main` and triggers an immediate installed-games refresh.
* **Idle Prev / Next Page (Slots 7 & 9 in multi-page mode):** Steps `_idlePageIndex` backward or forward across all installed games.
* **In-Game Slot 9 (Multi-page achievements):** Advances `_currentPageIndex` modulo `totalPages` and refreshes icons immediately.
* **In-Game Achievement / `+N` Badge:** Opens your personal Steam Community achievement progress page directly inside the **Steam Overlay** (`steam://openurl/https://steamcommunity.com/profiles/<SteamID64>/stats/<AppID>/achievements/`) and triggers an immediate background refresh.

---

*Copyright © 2026 Marco Mura · Released under the [MIT License](LICENSE).*
