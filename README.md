# RDR2 Co-op Launcher

A small Windows launcher for the unofficial [RDR2 Co-op](https://github.com/BigCheeseThe3st/rdr2-coop) story-mode mod. It is not made or supported by the mod's author.

One window: type your name, choose Host or Join, enter the password, press Play.

## Install

Download `RDR2CoopLauncherSetup.exe` from the [newest release](https://github.com/GuyWithPaper/rdr2-coop-launcher/releases/latest) and run it. It installs for your Windows account only (no administrator rights), adds Start menu and desktop shortcuts, and opens the launcher. Windows may warn that the publisher is unknown, because the file isn't signed: choose "More info", then "Run anyway". To remove it, use Windows' Installed apps list; the game and the mod are left alone.

## What it does for you

- Finds Red Dead Redemption 2 in Steam, Rockstar Games Launcher and Epic installs.
- Installs what's missing when you press the main button:
  - ScriptHookRDR2 (only the exact file the mod was tested with, checked by SHA-256).
  - The newest co-op mod release (refused unless it is signed with the mod's release key).
- Moves `ScriptHookRDRDotNet.asi` out of the way and removes an old copy of the mod in `scripts`.
- Asks Windows for permission once when the game is under Program Files, and gives your account write access to the game's `scripts` and `RDR2Coop` folders so settings can be saved.
- Adds the Windows Firewall rule for the game's port when you host.
- When you join with no address typed, fills in a co-op game found on your home network.
- Answers the mod's "send your logs to the developer?" question with No, so it never appears in game (the co-op menu can still switch log sending on).
- Writes the same `[Coop]` settings in `scripts\RDR2Coop.ini` that the mod's in-game F10 menu writes, then starts the game.

It asks you only for what it can't know: your name, the password, and a host's address.

## Updates

Every time the launcher opens it checks this project's newest release and, when that is newer, replaces itself with it (`Updater.cs`). To publish a version: raise `<Version>` in `Launcher.csproj`, commit, and run `.\release.ps1` (needs the GitHub CLI). The download is trusted because it comes from this project's GitHub releases over HTTPS; the SHA-256 in `latest.txt` only catches a damaged download.

## Build

Needs the .NET SDK (8 or newer) on Windows. The result runs on .NET Framework 4.8, which Windows 10 and 11 already have.

```powershell
dotnet build -c Release
```

The exe lands in `bin\Release\net48\RDR2CoopLauncher.exe`. If the build fails with a "file not found" error under `obj\`, the folder path is too long for the build tools: move the project to a shorter path.

After changing `Assets\icon.png`, remake the exe icon with `python make_art.py` (needs Pillow).

## Layout

| File | What it is |
| --- | --- |
| `MainWindow.xaml`, `MainWindow.xaml.cs` | The window and what its buttons do |
| `Game.cs` | Finding the game, reading and writing the co-op settings, starting the game |
| `Setup.cs` | Installing ScriptHookRDR2 and the mod, permissions, firewall |
| `Auto.cs` | Finding a co-op game on the home network |
| `Updater.cs`, `release.ps1` | The launcher's own updates, and publishing one |
| `Installed.cs`, `installer/` | Installing and uninstalling the launcher, and the installer exe |
| `vendor/` | `Ini.cs` and `UpdateCheck.cs`, copied unchanged from the mod (`src/Net/`) |
| `Assets/` | Panel art, icon, icon set, and Oswald SemiBold |

## Licence

GPL-3.0 (see `LICENSE`). The files in `vendor/`, and the game-finding and install steps in `Game.cs` and `Setup.cs`, come from or follow the mod's GPL-3.0 source, so anyone you give the launcher to is entitled to this source under the same licence.

Oswald is used under the SIL Open Font Licence (`Assets/Oswald-OFL.txt`). ScriptHookRDR2 is by Alexander Blade and is downloaded from its own site, not included here.
