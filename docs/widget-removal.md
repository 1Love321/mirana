# The Game Bar widget is removed (#378)

Lossless Scaling was taken out after this (#465, `taken-out.md`): what this page says about it no longer applies.

The widget and its helper (Atlas Broker) left the package after 0.29.824, on the user's request, before the pause screen's
device test (#380) was reported. The pause screen (#379) replaces them. What only the widget did, and what became of it:

| What only the widget did | Now |
|---|---|
| **Image tab** (#305, #312): Brightness, Contrast, Gamma, Saturation and Radeon Image Sharpening on AMD handhelds | Dropped. It changed the driver for every game and the desktop. Values set there stay in the driver; AMD Software changes or resets them. |
| **AMDNR tab** (#340): experimental, third-party | Dropped. |
| **Games not started from Game Atlas** | Dropped. The pause screen opens only over games it started. Game options still changes a game's settings before Play. |
| **Notice after Game Bar closes** (#196) that frame generation is about to start | Dropped. The same notice after Play, Resume and the shortcut comes from Game Atlas and stays. |
| **Jump back in** (#220): recent games when none is running | Dropped. Home has them. |
| **Trying values without saving them** (Save profile, Undo) | Dropped. On the pause screen each change is the game's setting at once. |
| **In-game controls setting**: starts Lossless Scaling hidden at Play for every game (#241) | Kept, with the player's choice, as Settings › Game improvements › Start Lossless Scaling with every game. |

- **Existing installs:** Windows removes the programs with the update. At the first start Game Atlas stops one that stayed, deletes
  the files it left (`WidgetLeftovers`) and says once what replaces it. Lossless Scaling profiles and backups aren't touched.
- **Package:** `scripts/Check-WidgetGone.ps1` fails the build if any of it comes back, or if a dll needs the C++ runtime (VCLibs)
  that only the Game Bar SDK used.
- **Shared rows:** `ImprovementsModel`, `ImprovementRow`, `ImprovementStates` and `DrawerImprovements` in `GameAtlas.Core` were the
  widget's and are the pause screen's.
- The old drawer's code (#379) is still in the app. It goes separately.
