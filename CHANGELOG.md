# Changelog

## 1.1.0 - 2026-12-28

### Added

- Cross-Platform Support (Windows, macOS, and Linux): Added SteamPlatformHelper to automatically resolve Steam root paths across Windows Registry, macOS (~/Library/Application Support/Steam), and Linux (~/.local/share/Steam, ~/.steam/steam, ~/.steam/debian-installation, and Flatpak).
- Cross-Platform Running Game Detection: Added Unix registry.vdf parsing alongside Windows Registry checks to detect active Steam games and verify process PIDs across all three operating systems.
- Pure-C# Icon & PNG Extraction: Replaced System.Drawing.Common dependencies with native PNG/JPEG header dimension parsing and pure-C# .ico / binary PNG extraction so game and Steam app icons render cleanly on all platforms.
- Linux URI Launching & Multi-OS CI Matrix: Added xdg-open URI launching support on Linux and expanded GitHub Actions CI to build and verify across windows-latest, macos-latest, and ubuntu-latest.

### Changed

- Package & Project Configuration: Enabled pluginFolderMac: bin in LoupedeckPackage.yaml and updated CompanionKeypadPlugin.csproj with OS-aware PluginDir paths and conditional post-build linking.

## 1.0.0 - 2026-12-28

### Added

- First-Run Setup Wizard: Sequential Slot 1–Slot 9 mapping in Logi Options+ with a green ✓ START confirmation key on Slot 9.
- Adaptive Steam Game Launcher (Idle Mode): Multi-drive discovery of installed Steam games sorted by LastPlayed, switching automatically between a single-page layout (<= 8 games + Steam on Slot 9) and a multi-page grid (> 8 games, 6 per page with <-, Steam, and 1/N -> along the bottom row).
- Live In-Game Achievement Tracker: Automatic mode switch within 5 seconds of launching any Steam game, displaying unlocked achievements in color (newest first), locked visible achievements in monochrome, a +N counter for locked hidden achievements, and virtual pagination on Slot 9.
- Dual-Source Achievement Pipeline: Combines session-cached Steam Community XML (?xml=1) with instant local binary VDF (UserGameStats*.bin) unlock merging and full local fallback for legacy titles and offline play.
- Steam Overlay Integration: Opens personal achievement progress directly inside the Steam Overlay (steam://openurl/...) when tapping any achievement or +N badge.