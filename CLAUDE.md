# CLAUDE.md — Kodu Game Lab Reborn

Port of Kodu Game Lab (XNA 4.0) to MonoGame 3.8.6.1 / .NET 9.
**Read `PORTING_NOTES.md` first**: it has the current phase, decisions, stubs and open issues. Update it at the end of every session.

## Paths
- `E:\Kodu\KoduGameLabReborn` — this repo, the only place to make changes.
- `E:\Kodu\KoduOriginal\main` — original source. **Read-only.** The build does not need it (the repo is self-contained, including `Boku/Content/Fonts/BRLNSDB.ttf`); only `tools/Generate-Mgcb.ps1` and `Import-Assets.ps1` read it.
- `E:\Kodu\KoduOriginalCompiled` — original binaries/content for reference. **Read-only**, can't be run here.

## Build
```
dotnet build KoduGameLabReborn.slnx            # whole solution
dotnet build Boku/Boku.csproj                  # game only; also builds the pipeline extension and all content (~50 s clean)
dotnet test tests/Kodu.Tests/Kodu.Tests.csproj # unit tests for the port's own code (no window or content needed)
dotnet tool restore                            # inside Boku/ if mgcb is missing
dotnet mgcb /@:Content/Content.mgcb            # inside Boku/, content only (add /platform:DesktopGL /outputDir:... to run by hand)
powershell -File tools/Generate-Mgcb.ps1       # regenerate the .mgcb/.props files after changing mapping rules
dotnet tools/ContentCheck/bin/Debug/net9.0/ContentCheck.dll Boku/bin/Debug/net9.0   # load every built asset
dotnet tools/ContentCheck/bin/Debug/net9.0/ContentCheck.dll Boku/bin/Debug/net9.0 --fx ContentHiDef/Shaders/Standard   # dump one effect
powershell -File tools/Drive-Game.ps1 -Steps "start;wait:22;click:648,495;wait:6;shot:menu;kill"   # run the game, click, screenshot
```
Linux: the same `dotnet build` works (effects need MonoGame's Wine `mgfxc` setup, `MGFXC_WINE_PATH`; SpriteFonts get substitutes from `tools/Stage-BuildFonts.sh`, needs `fc-match` and e.g. Liberation + Carlito fonts). Run with `dotnet Boku/bin/Debug/net9.0/Boku.dll`. Release with the runtime included: `dotnet publish Boku/Boku.csproj -c Release -r linux-x64 --self-contained` → `Boku/bin/Release/net9.0/linux-x64/publish/Boku` (same with `win-x64`, `osx-arm64`). `Drive-Game.ps1` is Windows-only. See PORTING_NOTES §8.
Windows installer: `powershell -File installer/Build-Installer.ps1` (Inno Setup; CI: `.github/workflows/ci.yml`, PORTING_NOTES §10).
Linux Flatpak: `flatpak/Build-Flatpak.sh` (needs `flatpak-builder` or `org.flatpak.Builder`), then `flatpak/Test-Flatpak.sh <bundle>` (PORTING_NOTES §11).
After changing `Boku.ContentPipeline`: build it with `dotnet build Boku.ContentPipeline --no-incremental` (the incremental build has skipped it), then delete `Boku/Content/obj/**/Shaders` and `Boku/ContentHiDef/obj/**/Shaders`, because mgcb does not rebuild content when only the processor changed. `KODU_FX_DUMP=<folder>` during a content build writes each effect's unpatched layout and GLSL.
The game log is `Documents\SavedGames\Boku\Player1\Log.txt` (`PortLog`; Linux `~/.local/share/Kodu/Log.txt`, macOS `~/Library/Application Support/Kodu/Log.txt`).
Paths built with `\` and mixed-case file names are fine as long as file access goes through `Storage4`, `BokuGame.Load<T>` or `Platform/Common/PlatformPath` (new direct `File.*`/`Directory.*` calls must use `PlatformPath.Resolve`).
Git Bash mangles `/@:` arguments: run mgcb from PowerShell, or set `MSYS2_ARG_CONV_EXCL='*'`.
Git Bash `sed` and heredocs can also drop backslashes: use the Edit tool on files that contain them.
`dotnet-mgcb` runs on .NET 8, so `Boku.ContentPipeline` targets net8.0 (the game is net9.0 with `RollForward=Major`).

## Layout
- `Boku/` — the game (copied from `KoduOriginal/main/Boku`, same folder structure)
- `Boku/Platform/{Common,Windows}` — all OS-specific code behind interfaces
- `Boku/Content/`, `Boku/ContentHiDef/` — generated `.mgcb`/`.props` files (do not edit) + the shaders. The asset sources are in `Boku/Content/**` themselves (imported by `tools/Import-Assets.ps1`, binary types in **Git LFS**, run `git lfs install` once and clone with LFS; PORTING_NOTES D8). `Boku/Content/Prebuilt/` = XNA-built model `.xnb` for the FBX 6.x models
- `BokuShared/` — shared lib (from the original)
- `BokuSettings/` — the "Kodu Settings" app (Avalonia, replaces BokuPreBoot). Builds/publishes into Boku's output folder together with the game; links `Boku/BokuSettings.cs`, `PlatformPath.cs`, `UserFolders.cs` (keep those three free of MonoGame/game dependencies)
- `Boku.ContentPipeline/` — mgcb extension (ported custom processors, and `Effects/` = `KoduEffectProcessor`/`MgfxPatcher`, which make MonoGame GL effects behave like XNA's; PORTING_NOTES R10)
- `flatpak/` — Linux Flatpak: manifest, desktop/MIME/AppStream files, build and test scripts (PORTING_NOTES §11)
- `tools/` — `Generate-Mgcb.ps1` (content generator), `ContentCheck/` (content smoke test, model checker, `--fx` effect dump), `Drive-Game.ps1` (scripted clicks/keys/touch taps/screenshots of the running game), `AudioCheck/` (loads the XACT banks and plays every cue), `XsbPatch/` (makes `Boku/Content/Audio/Sound Bank.xsb` loadable by MonoGame)

## Conventions
- Keep the gameplay logic as it is. Only change what the port needs.
- Mark every deviation or stub with `// PORT: <reason>` and log it in PORTING_NOTES.md §5.
- Keep the original MIT copyright headers on copied files.
- Fix build errors in batches by category.
- Commit small logical steps (`Port: <what>`). Never commit bin/obj.
- Don't commit large binary assets outside the LFS patterns in `.gitattributes`; check `git lfs ls-files` after adding assets. Don't add new Windows-only dependencies outside `Platform/Windows`.
- Generated files (`*.mgcb`, `*.props` in `Boku/Content*`) change only through `tools/Generate-Mgcb.ps1`.
