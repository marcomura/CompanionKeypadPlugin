# CompanionKeypadPlugin for Logitech MX Creative Keypad

[![Build CompanionKeypad Plugin](https://img.shields.io/github/actions/workflow/status/marcomura/CompanionKeypadPlugin/build.yml?branch=main)](https://github.com/marcomura/CompanionKeypadPlugin/actions/workflows/build.yml)
[![Latest Release](https://img.shields.io/github/v/release/marcomura/CompanionKeypadPlugin)](https://github.com/marcomura/CompanionKeypadPlugin/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

A cross-platform, zero-configuration C# plugin (`LogiPluginApi` / Loupedeck SDK) for **Logi Options+** on **Windows**, **macOS**, and **Linux** that turns your 9-button keypad into a Steam launcher and real-time achievement tracker:

* **First-Run Setup Wizard:** Guides you through mapping `Slot 1`-`Slot 9` onto your 3×3 keypad in exact grid order with a green `✓ START` confirmation button on Slot 9.
* **Adaptive Steam Game Launcher (Idle Mode):** Automatically discovers installed Steam games across all local library drives, sorted by most recently played—using a single-page layout (`<= 8` games + **Steam** on Slot 9) or a multi-page grid (`> 8` games, 6 per page with `<-`, **Steam**, and `1/N ->` along the bottom row).
* **Live Achievement Tracker (In-Game Mode):** Switches automatically within 5 seconds of launching any Steam game to display unlocked achievements in full color (newest first), locked visible achievements in monochrome, a `+N` counter for locked hidden achievements, and built-in multi-page navigation on Slot 9.
* **Steam Overlay Integration:** Tapping any achievement or `+N` badge opens your personal achievement progress page directly inside the **Steam Overlay**.

---

## Installation & First-Time Setup

### 1. Install the Plugin
1. Download **`CompanionKeypad.lplug4`** from the [Releases](../../releases) page.
2. Double-click **`CompanionKeypad.lplug4`** to open it in **Logi Options+** and approve the installation prompt.
3. Make sure you have signed in to **Steam** at least once on your PC so your account is listed in `loginusers.vdf`.

### 2. Map the 9 Keypad Buttons (First-Run Wizard)
On first launch, the plugin enters **Setup Mode** so you can assign every button in exact 3×3 grid order:
1. Open **Logi Options+** and select your **MX Creative Keypad** (or Loupedeck device).
2. In the right-hand actions panel, expand **Companion Keypad for Steam -> Steam Keypad**. You will see **`Slot 1`** through **`Slot 9`** listed in sequential order.
3. Drag **`Slot 1`** through **`Slot 9`** onto your 3×3 keypad from **top-left (`Slot 1`)** to **bottom-right (`Slot 9`)**:

   <img src="doc-images/keypad-setup.png" alt="Keypad setup" width="198">

4. Verify on your physical keypad that the LCD keys display **`1`** through **`8`** in order and **`✓ START`** in green on **Slot 9**.
5. Press the physical **`✓ START` (Slot 9)** button on your keypad to complete setup. The plugin saves `"Initialized": true` and immediately switches to your **Installed Games Launcher** (or **Live Achievement Tracker** if a Steam game is already running).

---

## Controls & Button Behavior

| Mode | Button | Action |
| :--- | :--- | :--- |
| **Setup (`!Initialized`)** | **Slot 9 (`✓ START`)** | Completes setup and activates live Steam polling (Slots 1-8 are no-ops). |

<img src="doc-images/keypad-setup.png" alt="Keypad setup" width="198">

| Mode | Button | Action |
| :--- | :--- | :--- |
| **Idle (`<= 8` games)** | **Slots 1-8** | Launches the selected installed game (`steam://rungameid/<AppID>`). |
| **Idle (`<= 8` games)** | **Slot 9 (`Steam`)** | Opens Steam (`steam://open/main`) and refreshes the installed-games list. |
| **Idle (`> 8` games)** | **Slots 1-6** | Launches the selected installed game. |
| **Idle (`> 8` games)** | **Slot 7 (`<-`) / Slot 9 (`->`)** | Pages backward or forward through your installed Steam library. |
| **Idle (`> 8` games)** | **Slot 8 (`Steam`)** | Opens Steam (`steam://open/main`) and refreshes the installed-games list. |

<img src="doc-images/keypad-few-games.png" alt="Keypad with less than 8 games" width="198"> <img src="doc-images/keypad-more-games.png" alt="Keypad with more than 8 games" width="198">

| Mode | Button | Action |
| :--- | :--- | :--- |
| **In-Game (`<= 9` items)** | **Slots 1-9** | Opens your personal Steam achievements page inside the **Steam Overlay**. |
| **In-Game (`> 9` items)** | **Slots 1-8** | Opens your personal Steam achievements page inside the **Steam Overlay**. |
| **In-Game (`> 9` items)** | **Slot 9 (`->` / `↩`)** | Advances to the next achievement page (wraps back to page 1 at the end). |

<img src="doc-images/keypad-achievements.png" alt="Keypad with achievements" width="198">

---

## Configuration

Auto-created inside your platform's local application data folder (`Environment.SpecialFolder.LocalApplicationData`):

* **Windows:** `%LocalAppData%\CompanionKeypadPlugin\config.json`
* **macOS / Linux:** `~/.local/share/CompanionKeypadPlugin/config.json`

```json
{
  "Initialized": false,
  "ActivePollSeconds": 5,
  "IdlePollSeconds": 300
}
```
* Set `"Initialized": false` at any time (or delete `config.json`) to re-run the `Slot 1`-`Slot 9` + `✓ START` hardware mapping wizard.

---

## Architecture & Building from Source

For a full breakdown of the repository structure, state machine, Steam Registry/PID checks, binary VDF parsing, and icon filtering, see **[ARCHITECTURE.md](ARCHITECTURE.md)**.

### Building from Source

#### Prerequisites
* [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) (or newer)
* Logitech Plugin Tool (`logiplugintool`), installed via the .NET CLI:
  ```bash
  dotnet tool install --global LogiPluginTool
  ```

#### Build & Pack
From the repository root, compile the project in `Release` mode and package it into a `.lplug4` archive:

```bash
dotnet build .\src\CompanionKeypadPlugin.csproj -c Release
logiplugintool pack .\bin\Release\ .\CompanionKeypad.lplug4
```

Double-click the generated **`CompanionKeypad.lplug4`** file to install the plugin into **Logi Options+**.

---

## License & Trademarks

Copyright © 2026 Marco Mura. Released under the [MIT License](LICENSE).

*Disclaimer: This project is an independent third-party plugin and is not affiliated with, endorsed by, or sponsored by Valve Corporation or Logitech. Steam and the Steam logo are trademarks and/or registered trademarks of Valve Corporation in the U.S. and/or other countries. Logi Options+ and MX Creative Console are trademarks of Logitech.*
