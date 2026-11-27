# Kodu Game Lab → MonoGame: Porting Notes

The shared memory between sessions. **Read this first every session; update it before you finish.**

- Source (read-only): `E:\Kodu\KoduOriginal\main` (XNA 4.0, .NET Framework 4.0, x86)
- Reference build (read-only, can't run here): `E:\Kodu\KoduOriginalCompiled`
- Target: `E:\Kodu\KoduGameLabReborn` (MonoGame 3.8.6.1, net9.0, SDK-style)

---

## Current status

**Phase:** 1 (analysis and plan) is done. D1 is settled (DesktopGL first). **Waiting for the user to review and approve the plan before Phase 2.**

---

## 1. Original solution survey

### 1.1 Projects in `Boku.sln`

| Project | Kind | What it is | Port decision |
|---|---|---|---|
| **Boku** | WinExe, net40, x86, XNA 4.0 (Reach, with a HiDef path) | The game. 654 compiled `.cs` files (866 on disk; the rest are dead or Xbox-only and not in the csproj) | **Port** |
| **BokuShared** | Class library | `Auth`, `CmdLine`, `Compression` (GZip), `StorageHelper`, `Wire` (XmlSerializer DTOs), `XmlData`. Plain BCL code | **Port as is** (SDK-style lib) |
| **Cab** | Class library | P/Invoke to `cabinet.dll` (FCI/FDI). Used by `LevelPackage` for the legacy `.Kodu` package format | **Port behind a platform interface** (Windows only) |
| **TouchHook** | Class library | WinForms + Win32 hooks for WM_TOUCH/WM_GESTURE/mouse | **Drop.** Replace with MonoGame `TouchPanel`, stub the hooks |
| **BokuContent** (`Boku/Content/BokuContent.contentproj`) | XNA content project | All game content (Reach) | **Convert to `.mgcb`** |
| **ContentHiDef** | XNA content project | HiDef variants of 9 shaders, built in a post-build step | **Convert to `.mgcb`** (HiDef shaders) |
| **BokuContentProcessors** | Pipeline extension | `CensorContent` importer/processor/writer (profanity DB) | **Port** into a MonoGame pipeline extension |
| **AnimContentProc** | Pipeline extension | `AnimatedModelProcessor : ModelProcessor`, skin/palette/animation writers, ASF/AMC, BVH and .X importers | **Port** (only what the content uses) |
| **AnimWindows** | Runtime lib (used by the content build only) | Animation runtime types used at build time | **Port the minimal part** needed by the processor |
| **TileProcessor** | Pipeline extension | `UIModelProcessor`, `UIMeshData` writer | **Port** |
| BokuPreBoot | WinForms launcher/settings tool | — | Skip |
| Surfacer, SurfacerContent | Separate editor tool | — | Skip |
| BokuSrvShared, ContentLib, ContentMaker, DesktopAppConverter, Documents, SourceArt, RequiredFonts, Anim360, XboxBoku.csproj | Server, tools, docs, art sources, Xbox builds | — | Skip (RequiredFonts is needed on the **build machine** for SpriteFonts, see R8) |
| `Boku/Content/Content.contentproj` | Old XNA 3.1 duplicate of BokuContent | — | Skip (not referenced by `boku.csproj`) |

### 1.2 Dependency map (Boku)

```
Boku.exe (XNA 4.0)
├── BokuShared ............ plain BCL                    -> port as is
├── Cab ................... cabinet.dll P/Invoke         -> Platform/Windows
├── TouchHook ............. Win32 hooks + WinForms       -> drop (MonoGame TouchPanel)
├── Ionic.Zip.Reduced ..... DotNetZip binary (.Kodu2)    -> System.IO.Compression (see R7)
├── XNA: Framework, Game, Graphics                       -> MonoGame
├── XNA: Xact (AudioEngine/SoundBank/WaveBank/Cue)       -> MonoGame XACT runtime (it exists in 3.8.6.1)
├── XNA: Input.Touch                                     -> MonoGame TouchPanel
├── XNA: Storage, GamerServices (Guide)                  -> stub; the PC path already uses plain files (Storage4)
├── XNA: Net, Media, Video, Avatar                       -> mostly unused `using`s; Strings.cs uses NetworkSessionEndReason -> stub enum
├── System.Windows.Forms (29 files)                      -> MonoGame window + Platform/Windows helpers
├── System.Drawing (15 files)                            -> SysFont text rendering, see R3
├── System.Management (WMI MAC address), Microsoft.Win32 (Registry MachineGuid) -> SiteID, Platform/Windows
├── System.Configuration (Properties/Settings)           -> System.Configuration.ConfigurationManager NuGet, or a hard-coded "Content\" MediaPath
└── content build: BokuContentProcessors, AnimContentProc, AnimWindows, TileProcessor
```

### 1.3 Content (BokuContent.contentproj)

| Importer → Processor | Count | Plan |
|---|---|---|
| TextureImporter → TextureProcessor | 1182 | mgcb as is |
| XmlImporter → PassThroughProcessor | 463 | mgcb (IntermediateSerializer XML; check the type names resolve) |
| WavImporter → SoundEffectProcessor | 252 | mgcb as is |
| FbxImporter → AnimatedModelProcessor | 77 | ported custom processor (**R4**) |
| FbxImporter → UIModelProcessor | 25 | ported custom processor (**R4**) |
| FbxImporter → ModelProcessor | 1 | mgcb as is |
| EffectImporter → EffectProcessor | 34 Reach + 9 HiDef | **R1** |
| FontDescriptionImporter → FontDescriptionProcessor | 14 | mgcb (fonts must be installed, **R8**) |
| CensorContentImporter → CensorContentProcessor | 1 | ported custom processor |
| XactImporter → XactProcessor (`Audio/Kodu.xap`) | 1 | **no MonoGame importer**; use the prebuilt banks in `Content/Audio/Win/*.xwb/.xsb/.xgs` (**R2**) |

Raw files copied next to the exe (not built): `Content/Xml/**` (levels, settings, localization), terrain `*.Map`, some `.dds`, `Options/*.opt`.

Runtime type readers already live in the Boku assembly (`Boku.Animatics.AnimationReader`, `Boku.Animatics.SkinDataReader`, `TileProcessor.UIMeshDataReader`, `Boku.Common.CensorContentReader`), so the writers' `GetRuntimeReader` strings only need the assembly name checked.

### 1.4 App architecture (important)

Kodu does **not** use `Microsoft.Xna.Framework.Game`. `Program.Main` → `Application.Run(MainForm)` → `XNAControl : GraphicsDeviceControl` (the WinForms XNA sample). It creates `BokuGame` and calls `Initialize()`, `LoadContent()` and `BeginRun()` by hand, then calls `BokuGame.DoFrame()` from `Application.Idle`/`Invalidate`. Text input comes from `WinKeyboard : NativeWindow` (WndProc, `ToUnicode`). Alt+Enter full screen is done in `MainForm`.

**Port:** a thin `KoduGame : Microsoft.Xna.Framework.Game` host that does the same steps (`Initialize`/`LoadContent`/`BeginRun` → `DoFrame` once per tick, `EndRun` on exit). `MainForm`/`XNAControl` turn into a small `IHostWindow` facade (title, full screen toggle, size changes). This keeps `BokuGame` logic as it is.

---

## 2. Risky areas and proposed solutions

**R1 — Shaders (HIGHEST RISK).** 110 `.fx` files on disk; 43 are built (34 Reach + 9 HiDef), the rest are includes. They are XNA-style FX: `sampler2D`/`samplerCUBE` with `sampler_state`, `tex2D`, `compile vs_2_0/ps_2_0/vs_3_0/ps_3_0`, D3D9 semantics.
*Tested on this machine with mgcb 3.8.6.1:*
- **DesktopVK:** 0 of 43 compile. The Vulkan profile needs `vs_6_0`/`ps_6_0` (DXC). After changing the profile, DXC rejects `sampler2D`/`samplerCUBE`/`tex2D`. **Every shader needs rewriting** to SM4+ syntax (`Texture2D` + `SamplerState`, `.Sample()`, `SV_Position`/`SV_Target`, sampler state moved to C#/the effect).
- **DesktopGL:** the original files compile **unchanged** except for 4: `Standard.fx` and `Road.fx` (Reach + HiDef: `skin.fx` hits the vs_2_0 temp-register limit, so raise those techniques to vs_3_0), `NoiseParticle2D.fx` (HiDef, invalid DCL register), and 2 MojoShader "TEXLD using undeclared sampler" cases.
- Proposal: see decision **D1**. Either way: add a `Shaders/Compat.fxh` macro header, keep the original math, mark each edit with `// PORT:`, and log shader compile errors to file.

**R2 — XACT audio.** 374 cues, 9 categories, 8 variables, 3 RPCs, 6 banks (Startup, In Memory ×2, Streaming ~107 MB). MonoGame 3.8.6.1 still has the XACT **runtime** (`AudioEngine`/`SoundBank`/`WaveBank`/`Cue`/`Apply3D`), but mgcb can't build `.xap`. Prebuilt PCM banks (Format Tag 0) are in `Boku/Content/Audio/Win/`. The repo also has `KoduMG.xap`, which drops the "Attenuation" RPC and zeroes some fades, so someone already found MonoGame XACT limits.
*Proposal:* **keep XACT.** Copy the prebuilt `.xgs/.xsb/.xwb` as raw files and keep `Audio.cs`/`AudioCue.cs` almost unchanged. Fallback if MonoGame's XACT parser chokes on these banks: an `IAudioBackend` that maps cue names to `SoundEffect` instances made from the 602 source `.wav` files (cue→wave table taken from `Kodu.xap`), with categories as volume groups and distance attenuation done in code. Test early in Phase 4.

**R3 — System font text (SysFont/TextBlob).** `Common/SysFont*.cs` renders UI text with GDI+ (`System.Drawing.Graphics.DrawString` into a `Bitmap`, then copied into a `Texture2D`). This covers localization, including CJK. `System.Drawing.Common` is Windows-only on .NET 6+.
*Proposal:* an `ISystemFontRasterizer` interface. **Windows:** a GDI+ implementation in `Platform/Windows` (`System.Drawing.Common`), which keeps the look identical. **Linux/macOS later:** SkiaSharp or FontStashSharp. SpriteFont-based text is unaffected.

**R4 — Custom model processors and FBX.** 77 animated + 25 UI models go through custom `ModelProcessor` subclasses written against the XNA 4.0 pipeline and the Autodesk FBX importer from 2010. MonoGame imports FBX through Assimp: bone names, node hierarchy, scale/axis and animation key layout can come out differently.
*Proposal:* port the processors to a `Boku.ContentPipeline` net9 extension that references `MonoGame.Framework.Content.Pipeline`. Diff the vertex/bone counts against the reference `.xnb` in `KoduOriginalCompiled` with a small dump tool. **Fallback:** load the XNA-built `.xnb` models from `KoduOriginalCompiled`. MonoGame reads XNB v5 (with LZX), and the custom readers are in Boku. This only works for models whose materials don't embed compiled D3D9 effects; Kodu replaces effects at runtime, to be confirmed.

**R5 — WinForms host.** Covered in §1.4. Also: `MessageBox.Show` (about 15 places) → a `IPlatformDialogs.ShowMessage` (Windows: P/Invoke `MessageBoxW`; elsewhere: SDL message box or log). `ErrorForm` crash dialog → log file + message box. Drag-and-drop (commented out) → nothing.

**R6 — Keyboard/text input.** `WinKeyboard` (WndProc + `ToUnicode`/`GetKeyboardState`) → MonoGame `Window.TextInput` + `KeyDown`. `KeyboardInput.FindWindow` → removed. IME/CJK composition will be weaker (logged as a known issue). `PerfTimer` QPC → `Stopwatch`.

**R7 — Level packages.** `.Kodu2` = zip via DotNetZip (`Ionic.Zip.Reduced`) → `System.IO.Compression.ZipArchive` (UTF-8 entry names, Deflate); packages must round-trip with the original. Legacy `.Kodu` = CAB via `cabinet.dll` → `Platform/Windows/CabPackage` (FDI decompress only is enough for import; export of the old format can be dropped). Non-Windows: refuse old `.Kodu` with a message.

**R8 — SpriteFonts need installed fonts.** Calibri and Segoe UI come with Windows; `RequiredFonts/` (Berlin Sans, Creative Block BB, LilyUPC, Segoe UI Light) must be installed on the build machine, or the `.spritefont` files must point to the TTF files by path. *Proposal:* copy the TTFs into `Content/Fonts/` and reference them by file name; check the font licenses before committing (Microsoft fonts can't be redistributed → for Linux, use the XNA-built SpriteFont `.xnb` or a replacement font later).

**R9 — Storage/paths/identity.** `Storage4` already uses plain files (`Documents\SavedGames\Boku\Player1`), so keep that path on Windows for **compatibility with existing user worlds**. Use `XDG_DATA_HOME`/`~/Library/Application Support` later. XNA `Storage.cs` (StorageContainer/Guide) is only the Xbox path → stub. `SiteID` uses the WMI MAC address + Registry MachineGuid → `IMachineIdentity` (Windows impl; elsewhere a random GUID saved in the user folder). Backslash paths and case sensitivity → normalize in `Storage4` (Linux phase).

**R10 — Graphics API differences (XNA 4 → MonoGame).** About 660 `SetData`/`GetData`/RenderTarget/DeviceReset call sites. Known trouble spots: `RenderTargetUsage.PreserveContents`, `GetData` on render targets, `DeviceLost/DeviceReset` events (seldom fire in MonoGame), effect parameter semantics/annotations, half-pixel offsets (D3D9 vs GL), `SurfaceFormat` support, Reach/HiDef detection → always HiDef, so `ContentHiDef` shaders get used. Background-thread texture creation (`LocalLevelBrowser` thumbnails) must go to the main thread on GL/Vulkan.

**R11 — Networking/community/instrumentation.** The community server, instrumentation and update check are dead services. *Proposal:* keep the code compiling and turn off network calls with a `// PORT:` flag (`SiteOptions`); no behavior on the local machine depends on them.

**R12 — Settings.** `Properties/Settings` (ApplicationSettingsBase, `MediaPath = "Content\"`) → `System.Configuration.ConfigurationManager` NuGet (cross-platform), or a static class. `BokuSettings`/`XmlOptionsData` are XML files → unchanged.

**R13 — Old C# / .NET Framework APIs.** Expect: `Thread.Abort` (throws on .NET 5+; check level browser abort paths), `BinaryFormatter` (none found), `Process.MainWindowHandle` zombie detection, `Mutex @"Local\Boku"` (fine), `CultureInfo`, `XmlSerializer` (fine), `Assembly` version (set `<Version>` in the csproj).

---

## 3. Decisions

| # | Decision | Status |
|---|---|---|
| D1 | Graphics backend: **DesktopGL first** (switch the csproj to `MonoGame.Framework.DesktopGL` 3.8.6.1 and the mgcb platform to `DesktopGL`). Vulkan may come later as its own shader-rewrite phase | **Decided by the user, 2026-11-27** |
| D2 | Audio: keep XACT using prebuilt banks; SoundEffect fallback only if needed | Proposed |
| D3 | System text: interface + GDI+ on Windows now; Skia/FontStash later | Proposed |
| D4 | Content: build from source with mgcb + ported processors; XNA `.xnb` from the reference build only as a fallback for broken models | Proposed |
| D5 | Zip: System.IO.Compression instead of DotNetZip | Proposed |
| D6 | User data folder stays `Documents\SavedGames\Boku\Player1` on Windows (compatible with existing worlds) | Proposed |
| D7 | Project layout: `Boku/` (game), `BokuShared/` (lib), `Boku.ContentPipeline/` (mgcb extension), platform code in `Boku/Platform/{Common,Windows}` | Proposed |

---

## 4. Phased plan

### Phase 1 — Analysis and plan
- [x] Survey the solution, dependencies, content, shaders, audio and platform APIs
- [x] Shader feasibility test (DesktopVK vs DesktopGL)
- [x] Write PORTING_NOTES.md, CLAUDE.md, .gitignore
- [x] D1 settled: DesktopGL
- [ ] User approves the plan

### Phase 2 — Skeleton that compiles with stubs
- [ ] csproj setup: `<DefineConstants>WINDOWS;CLIENT</DefineConstants>`, `AllowUnsafeBlocks`, `Nullable disable`, `ImplicitUsings disable`, `LangVersion latest`, `EnableDefaultCompileItems=false` + an explicit file list taken from `boku.csproj` (only the 654 compiled files)
- [ ] BokuShared → SDK-style lib
- [ ] Copy the Boku sources (keep the folder structure and the MIT headers); add LICENSE
- [ ] `KoduGame : Game` host replaces MainForm/XNAControl/GraphicsDeviceControl
- [ ] `Platform/` interfaces + Windows implementations, stubs elsewhere
- [ ] XNA-only stubs: `Compat/XnaStubs.cs` (Storage, GamerServices.Guide, Net enum)
- [ ] Fix errors by category; reach 0 errors
- [ ] File logger (`Log.txt` in the user folder): startup, content loads, shader errors, unhandled exceptions

### Phase 3 — Content pipeline
- [ ] `Boku.ContentPipeline` extension: Censor, UIModel, AnimatedModel processors and writers
- [ ] Generate `Content.mgcb` from `BokuContent.contentproj` with a script (keep asset names and paths)
- [ ] Shaders per D1; HiDef set in `ContentHiDef/`
- [ ] Fonts (R8), textures, XML passthrough, WAV
- [ ] Copy raw files (Xml, Map, Audio banks, Options) to output
- [ ] Model checker: compare against the reference `.xnb`

### Phase 4 — Audio
- [ ] Load the prebuilt XACT banks with the MonoGame runtime; log missing cues
- [ ] Fallback SoundEffect backend if needed (R2)

### Phase 5 — Platform code
- [ ] Text rendering (R3), keyboard/text input (R6), clipboard (Windows: Win32; later SDL)
- [ ] Message boxes, crash report, machine identity, user paths (R9)
- [ ] Level packages: ZipArchive + Windows CAB import (R7)
- [ ] Touch → TouchPanel

### Phase 6 — Running game
- [ ] Main menu → load level → edit → play
- [ ] Rendering fixes (R10), input (mouse/keyboard/gamepad)
- [ ] Save/load: round-trip original levels and `.Kodu2` packages

### Phase 7 — Cleanup
- [ ] Remove dead stubs, update notes, list known issues
- [ ] Linux/macOS readiness list (path case, fonts, CAB, clipboard, IME)

---

## 5. Stubs / TODOs log
(Every `// PORT:` deviation goes here: file — what — why.)

- _none yet_

## 6. Open issues
- The user is reviewing the plan (not approved yet).
