# Kodu Game Lab Reborn

> **This project is made with AI.** The port and this README were written by AI (Anthropic's Claude, through Claude Code), directed and tested by a human. Keep that in mind when you read or reuse the code. [PORTING_NOTES.md](PORTING_NOTES.md) records what was changed, what was checked and what was not.

[Kodu Game Lab](https://github.com/microsoft/KoduGameLab) is Microsoft's 3D game creation tool that teaches kids the basics of programming. You shape a world, fill it with characters and props, and program them in a visual language.

This is an unofficial port of it from XNA 4.0 / .NET Framework 4.0 to **MonoGame 3.8.6.1 / .NET 9**. It is not affiliated with or endorsed by Microsoft.

## Status

| Platform | State |
|---|---|
| Windows | Playable: menus, editor, programming, Play mode, save/load, `.Kodu2` import/export, mouse, keyboard, gamepad and touch |
| Linux | Builds and runs. Tried on Arch-based systems with Hyprland and KDE Plasma, but not yet played through completely |
| macOS | Never run |

## What is different from the original

- Runs on MonoGame DesktopGL (OpenGL) with 64-bit .NET.
- The settings tool is rewritten in Avalonia as **Kodu Settings** (`BokuSettings`).
- PlayStation controllers get PlayStation button icons.
- The right stick camera is inverted compared to the original. The options menu can change it back.
- On Linux and macOS, printing offers a plain list of printers instead of a print dialog.
- Old `.Kodu` (CAB) worlds can't be imported, only `.Kodu2`.
- Two water sounds no longer glide in pitch, and one particle effect has no noise displacement.
- On Linux and macOS, text is drawn with different fonts and a different renderer. Arabic letters are not joined.

The full list is in [PORTING_NOTES.md](PORTING_NOTES.md), sections 5 and 6.

## Building

### Requirements

- [.NET SDK](https://dotnet.microsoft.com/download) 9 or newer
- .NET 8 runtime (the MonoGame content builder runs on it)
- [Git LFS](https://git-lfs.com/), because the game assets are stored in it

### Get the source

```sh
git lfs install
git clone https://github.com/czM1K3/KoduGameLabReborn.git
cd KoduGameLabReborn
```

### Windows

```sh
dotnet build KoduGameLabReborn.slnx
dotnet Boku/bin/Debug/net9.0/Boku.dll
```

The first build also builds all the game content, which takes about a minute. The content uses the fonts that come with Windows.

### Linux

You also need:

- Wine with MonoGame's effect compiler setup, with `MGFXC_WINE_PATH` pointing to it (see the [MonoGame setup docs](https://docs.monogame.net/))
- `fontconfig` (`fc-match`), and preferably the Liberation and Carlito fonts

Then use the same commands as on Windows. A clean content build takes several minutes.

The game opens files and links through the desktop portal (`xdg-desktop-portal` with a backend for your desktop, which most desktops install by default). Without one it uses `zenity` or `kdialog`.

### Standalone release

This includes the .NET runtime, so players don't need to install it:

```sh
dotnet publish Boku/Boku.csproj -c Release -r win-x64 --self-contained
```

Use `linux-x64` or `osx-arm64` for other platforms (macOS is untested). The result is in `Boku/bin/Release/net9.0/<platform>/publish/`.

### Windows installer

With [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or newer installed:

```sh
powershell -File installer/Build-Installer.ps1
```

This publishes the standalone release and packs it into `installer/output/KoduGameLabReborn-<version>-win-x64-setup.exe`. It installs for the current user (no administrator rights needed) or for all users, adds Start menu shortcuts for the game and for its settings ("Configure Kodu Game Lab Reborn", which opens Kodu Settings), and can open `.Kodu2` files. Uninstalling keeps your saved worlds. The installer is not code-signed, so Windows SmartScreen warns about it.

### Linux Flatpak

With `flatpak` and `flatpak-builder` (or `flatpak install flathub org.flatpak.Builder`) installed:

```sh
flatpak/Build-Flatpak.sh
```

This publishes the standalone release and packs it into `flatpak/output/KoduGameLabReborn-<version>-linux-x64.flatpak`. Install and run it with:

```sh
flatpak install --user KoduGameLabReborn-<version>-linux-x64.flatpak
flatpak run io.github.czm1k3.KoduGameLabReborn
```

It adds menu entries for the game and for its settings, and can open `.Kodu2` files. The game runs in a sandbox without access to your files or the network; it only sees the worlds you pick in the import and export dialogs. "Print kode" opens the listing in your text editor, where you can print it.

### CI

The **CI** GitHub Actions workflow runs the unit tests on every push (and on pull requests from forks). If they pass, it builds the Windows installer and the Linux Flatpak and uploads them as the `windows-installer` and `linux-flatpak` artifacts of the run. Pushing a tag such as `v1.7.0` also creates a draft release with both attached.

## Where your files are

| Platform | Saved worlds and settings |
|---|---|
| Windows | `Documents\SavedGames\Boku\Player1` (same as the original) |
| Linux | `~/.local/share/Kodu` (or `$XDG_DATA_HOME/Kodu`) |
| Linux (Flatpak) | `~/.var/app/io.github.czm1k3.KoduGameLabReborn/data/Kodu` |
| macOS | `~/Library/Application Support/Kodu` |

The log file, `Log.txt`, is in the same folder.

## Repository layout

| Folder | Contents |
|---|---|
| `Boku/` | The game. OS-specific code is in `Boku/Platform/`, assets are in `Boku/Content/` |
| `BokuShared/` | Shared library |
| `BokuSettings/` | The Kodu Settings app |
| `Boku.ContentPipeline/` | MonoGame content pipeline extension |
| `tools/` | Content generator, checkers and test scripts |
| `installer/`, `flatpak/` | Windows installer and Linux Flatpak |

## Contributing

Read [CLAUDE.md](CLAUDE.md) for the build commands and conventions, and [PORTING_NOTES.md](PORTING_NOTES.md) for the decisions and open issues. In short: keep the gameplay logic as it is, mark every deviation with `// PORT: <reason>`, and log it in the notes.

"Kodu" and "Boku" both appear in the code. Boku was the original name of the project.

## License

[MIT](LICENSE.TXT). The original Kodu Game Lab is Copyright (c) Microsoft Corporation.
