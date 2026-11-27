# CLAUDE.md — Kodu Game Lab Reborn

Port of Kodu Game Lab (XNA 4.0) to MonoGame 3.8.6.1 / .NET 9.
**Read `PORTING_NOTES.md` first**: it has the current phase, decisions, stubs and open issues. Update it at the end of every session.

## Paths
- `E:\Kodu\KoduGameLabReborn` — this repo, the only place to make changes.
- `E:\Kodu\KoduOriginal\main` — original source. **Read-only.**
- `E:\Kodu\KoduOriginalCompiled` — original binaries/content for reference. **Read-only**, can't be run here.

## Build
```
dotnet build KoduGameLabReborn.slnx            # whole solution
dotnet build Boku/Boku.csproj                  # game only (also builds content via MonoGame.Content.Builder.Task)
dotnet tool restore                            # inside Boku/ if mgcb is missing
dotnet mgcb /@:Content/Content.mgcb            # inside Boku/, content only
```
Git Bash mangles `/@:` arguments: run mgcb from PowerShell, or set `MSYS2_ARG_CONV_EXCL='*'`.

## Layout
- `Boku/` — the game (copied from `KoduOriginal/main/Boku`, same folder structure)
- `Boku/Platform/{Common,Windows}` — all OS-specific code behind interfaces
- `Boku/Content/` — `Content.mgcb` + assets
- `BokuShared/` — shared lib (from the original)
- `Boku.ContentPipeline/` — mgcb extension (ported custom processors)

## Conventions
- Keep the gameplay logic as it is. Only change what the port needs.
- Mark every deviation or stub with `// PORT: <reason>` and log it in PORTING_NOTES.md §5.
- Keep the original MIT copyright headers on copied files.
- Fix build errors in batches by category.
- Commit small logical steps (`Port: <what>`). Never commit bin/obj.
- Don't add new Windows-only dependencies outside `Platform/Windows`.
