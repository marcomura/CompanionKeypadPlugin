\# Changelog



\## - 2026-12-28



\### Added



\* \*\*First-Run Setup Wizard:\*\* Sequential `Slot 1`–`Slot 9` mapping in Logi Options+ with a green `✓ START` confirmation key on Slot 9.

\* \*\*Adaptive Steam Game Launcher (Idle Mode):\*\* Multi-drive discovery of installed Steam games sorted by `LastPlayed`, switching automatically between a single-page layout (`<= 8` games + \*\*Steam\*\* on Slot 9) and a multi-page grid (`> 8` games, 6 per page with `<-`, \*\*Steam\*\*, and `1/N ->` along the bottom row).

\* \*\*Live In-Game Achievement Tracker:\*\* Automatic mode switch within 5 seconds of launching any Steam game, displaying unlocked achievements in color (newest first), locked visible achievements in monochrome, a `+N` counter for locked hidden achievements, and virtual pagination on Slot 9.

\* \*\*Dual-Source Achievement Pipeline:\*\* Combines session-cached Steam Community XML (`?xml=1`) with instant local binary VDF (`UserGameStats\*.bin`) unlock merging and full local fallback for legacy titles and offline play.

\* \*\*Steam Overlay Integration:\*\* Opens personal achievement progress directly inside the Steam Overlay (`steam://openurl/...`) when tapping any achievement or `+N` badge.



