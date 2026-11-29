# Kodu Game Lab → MonoGame: Porting Notes

The shared memory between sessions. **Read this first every session; update it before you finish.**

- Source (read-only): `E:\Kodu\KoduOriginal\main` (XNA 4.0, .NET Framework 4.0, x86)
- Reference build (read-only, can't run here): `E:\Kodu\KoduOriginalCompiled`
- Target: `E:\Kodu\KoduGameLabReborn` (MonoGame 3.8.6.1, net9.0, SDK-style)

---

## Current status

**Phase:** 5 (platform code) is done, see the Phase 5 list in §4. Phase 4 (audio) is done, see R2 outcome. Phase 3 (content pipeline) is done: `dotnet build Boku/Boku.csproj` builds all content (about 50 s clean) and gives **0 errors**. `tools/ContentCheck` loads **1232/1232** built assets (1071 textures, 43 effects, 14 fonts, 103 models, Censor DB) through MonoGame's `ContentManager` with the real Boku readers. Plan approved by the user, D1 = DesktopGL.
**Phase 6 (running game) is done** (2026-11-29, all items signed off by the user). The game now runs end to end with the mouse: sign-in dialog → main menu (3D Kodu) → New World → editor (blank world and the sample worlds) → Play mode and back. Terrain, sky, water, roads, skinned and wind-animated models, particles (smoke), blob shadows, the 2D UI and GDI+ text render correctly as far as can be judged from screenshots (no reference screenshots of the original here). The rendering fixes are in R10 "Phase 6 outcome": four MonoGame GL effect bugs worked around at build time by `KoduEffectProcessor`/`MgfxPatcher`, plus one vertex format bug at load time (`ModelFixups`).
Keyboard/text input, mouse wheel, gamepad, the programming UI, save/load, `.Kodu2` export/import and importing a world from the original Kodu now work too (Phase 6 checklist in §4). Closing the window no longer crashes (mouse thread, §5); the user saw no regressions after that fix (2026-11-29).
Running programs, the visual pass, window handling and the old glitches are signed off by the user (2026-11-29). Old `.Kodu` (CAB) support was removed (R7).
Touch works on a real touch laptop through SDL finger events (user, 2026-11-29).
**Phase 7 (cleanup) is done** (2026-11-29): dead stubs removed (§4 Phase 7), stale comments fixed, the known issues are collected in §6 and the Linux/macOS readiness list is §7. The GDI+ text rasterizer interface (D3) is **not** done: it belongs with a second backend, so it moved to §7.
**Phase 8 (Linux/macOS) started** (2026-11-29). Done: §7 items 18, 13, 4, 2, 3, 6, 7 and **1 (system text: FontStashSharp backend, chosen by the user)** and **8 (file pickers through zenity/kdialog/osascript)** (see the **Done** notes in §7). The Windows build behaves as before (all new code returns its input unchanged / calls the old code on Windows, GDI+ text stays the default; checked: build 0 errors, main menu, existing user profile found, `SdlTouch` hooked). The FontStashSharp text path was checked on Windows with `KODU_TEXT_RASTERIZER=fontstash` (main menu, Load World browser, editor help with key caps and outlines). **First Linux run done (2026-11-29, CachyOS/Arch, Hyprland, AMD RX 6600 Mesa radeonsi, .NET 9/10):** the whole solution builds on Linux, content included (effects through MonoGame's Wine `mgfxc` setup, `MGFXC_WINE_PATH`; a clean content build takes about 6 min there), `ContentCheck` loads 1232/1232, and the game starts to the title screen + sign-in dialog with correct rendering, audio banks, SDL touch hook and FontStashSharp text. Four fixes were needed (§8). macOS: nothing has run.
**Next:** the user plays through on Linux (main menu → editor → play, save/load, file dialogs through zenity/kdialog, clipboard); `tools/Drive-Game.ps1` is Windows-only, so the Linux run was only checked to the sign-in screen.
Phase 5 result: file dialogs, machine identity, touch and the x64 CAB import are done and tested where this machine allows; the GDI+ text rasterizer interface was deferred (D3, R3, now §7). Phase 4 result: all 7 prebuilt XACT banks load with the MonoGame runtime and all 366 cues of the Sound Bank can be created and played (`tools/AudioCheck`), see R2.

---

## 1. Original solution survey

### 1.1 Projects in `Boku.sln`

| Project | Kind | What it is | Port decision |
|---|---|---|---|
| **Boku** | WinExe, net40, x86, XNA 4.0 (Reach, with a HiDef path) | The game. 654 compiled `.cs` files (866 on disk; the rest are dead or Xbox-only and not in the csproj) | **Port** |
| **BokuShared** | Class library | `Auth`, `CmdLine`, `Compression` (GZip), `StorageHelper`, `Wire` (XmlSerializer DTOs), `XmlData`. Plain BCL code | **Port as is** (SDK-style lib) |
| **Cab** | Class library | P/Invoke to `cabinet.dll` (FCI/FDI). Used by `LevelPackage` for the legacy `.Kodu` package format | ~~Port behind a platform interface~~ **Removed** in Phase 6 (R7) |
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
- **Phase 3 outcome (DesktopGL):** all 34 Reach + 9 HiDef effects build and load. The Phase 1 estimate ("4 files") was too low; the real edits are below (all marked `// PORT:`, same edits in both shader sets unless stated):
  1. `skin.fx`'s `Skin8` (wind + rest pose) exceeds the vs_2_0 temp-register limit: the `*Wind*` VS techniques in `Standard.fx`, `Aura.fx`, `Distort.fx`, `Standard_SM2.fx`, `Surface_SM2.fx` go to `vs_3_0`/`ps_3_0` (`Road.fx` includes `Standard.fx` and needed nothing else).
  2. Terrain colour/edit shaders (`Terrain_FA_Color`, `Terrain_FA_Edit`, `Terrain_FD_Color`, `Terrain_FD_Edit`) use **shader arrays** (`VertexShader = (ColorVS[VSIndex])`), which the MonoGame effect compiler cannot parse. `#ifndef XBOX` became `#ifdef PORT_SHADER_ARRAYS` (never defined), which selects the fixed SM3 path the Xbox build used (D9). `VSIndex`/`PSIndex` stay declared, so `Terrain.cs` setting them is harmless **if** the compiler keeps them (see R10 below).
  3. `ContentHiDef/Shaders/NoiseParticle2D.fx` uses vertex texture fetch (`tex2Dlod` in vs_3_0); MojoShader fails with "invalid DCL register type". The noise lookup is stubbed (`PORT_NO_VERTEX_TEXTURE_FETCH`, zero displacement). **Visual degradation** of the noise particle effect; revisit in Phase 6 (a vertex-texture-free replacement, or DesktopVK later).
  The MojoShader "TEXLD using undeclared sampler" cases from Phase 1 did not show up.

**R2 — XACT audio.** 374 cues, 9 categories, 8 variables, 3 RPCs, 6 banks (Startup, In Memory ×2, Streaming ~107 MB). MonoGame 3.8.6.1 still has the XACT **runtime** (`AudioEngine`/`SoundBank`/`WaveBank`/`Cue`/`Apply3D`), but mgcb can't build `.xap`. Prebuilt PCM banks (Format Tag 0) are in `Boku/Content/Audio/Win/`. The repo also has `KoduMG.xap`, which drops the "Attenuation" RPC and zeroes some fades, so someone already found MonoGame XACT limits.
*Phase 4 outcome (R2):* **XACT kept, no fallback backend needed.** `AudioEngine`, the 4 wave banks and both sound banks load through MonoGame 3.8.6.1 on DesktopGL, and 366/366 cues of `Sound Bank.xsb` plus `Boku Enter` play, with Apply3D, `SetVariable("Volume")` and the category calls (`Stop`/`Pause`/`Resume`/`SetVolume`) accepted (`tools/AudioCheck`). Three runtime gaps, all handled:
1. **`Set Pitch` clip events** (type 7) make MonoGame throw `NotImplementedException("Pitch event")` and the whole bank is rejected. Kodu.xap has exactly two (slow pitch ramps on UI_Water cues, +0.3/-0.1 over 4 s). `tools/XsbPatch` walks the bank like MonoGame's parser and rewrites them as absolute 0 dB Set Volume events (same 16-byte payload, so offsets stay valid). The patched file is committed as `Boku/Content/Audio/Sound Bank.xsb` (26 KB); `Generate-Mgcb.ps1` uses it in `RawContent.props` in place of the original. **Effect lost:** those two cues no longer glide in pitch.
2. **No XACT streaming on DesktopGL** (`WaveBank.PlatformCreateStream` throws), so every cue from the 107 MB `Streaming Wave Bank.xwb` (104 music/ambience cues) failed. `Audio.cs` now loads it as a normal in-memory bank (about 107 MB RAM, loaded in `LoadContent`).
3. **`TitleContainer` rejects absolute paths** (and drops `..`), so `Audio.cs` uses `Content\Audio\<file>` relative to the exe.
4. **Track-level RPC curves are ignored** (found in Phase 6): MonoGame's `XactSound` reads only a sound's own RPC curve list and skips the per-track lists. 21 sounds attach their "Volume" curve to the track: every `ch_*_Move` loop, `sfx_kodu_rover_drive_loop`, `KA_Say`, `ud_Splash`. The game plays each character's idle and move loops together and fades the move loop with `SetVariable("Volume", speed)` (`AnimationSet.cs`), so the move loops played at full volume all the time (user report: the rover sounded like it was also digging). `tools/XsbPatch` now also merges the track lists into the sound list in the committed `Sound Bank.xsb` (same block size). Verified with `AudioCheck <dir> rpcvolume sfx_kodu_rover_drive_loop`: volume factor 1/1/1 at Volume 0/0.5/1 before, 0.00002/0.63/1 after.
Also: the original swallowed every bank-load exception; `Audio.cs` now logs them with `PortLog`.

*Original proposal:* **keep XACT.** Copy the prebuilt `.xgs/.xsb/.xwb` as raw files and keep `Audio.cs`/`AudioCue.cs` almost unchanged. Fallback if MonoGame's XACT parser chokes on these banks: an `IAudioBackend` that maps cue names to `SoundEffect` instances made from the 602 source `.wav` files (cue→wave table taken from `Kodu.xap`), with categories as volume groups and distance attenuation done in code. Test early in Phase 4.

**R3 — System font text (SysFont/TextBlob).** `Common/SysFont*.cs` renders UI text with GDI+ (`System.Drawing.Graphics.DrawString` into a `Bitmap`, then copied into a `Texture2D`). This covers localization, including CJK. `System.Drawing.Common` is Windows-only on .NET 6+.
*Phase 5 outcome (R3):* **no interface yet, GDI+ stays as it is** (`System.Drawing.Common` 9.0 supports Windows only, which is the only target for now). `SysFont`, `SystemFont`, `TextBlob` and `Ui2d/Shared.cs` use `System.Drawing` types in their public surface (`FontStyle`, `Font`, `RectangleF`, `Graphics`), so an interface with one implementation would only add a layer. It becomes worth doing together with the second backend in Phase 7 (own `FontStyle`/metrics types, Skia or FontStashSharp). Not yet seen running (blocked by the §6 shader issue).

*Original proposal:* an `ISystemFontRasterizer` interface. **Windows:** a GDI+ implementation in `Platform/Windows` (`System.Drawing.Common`), which keeps the look identical. **Linux/macOS later:** SkiaSharp or FontStashSharp. SpriteFont-based text is unaffected.

**R4 — Custom model processors and FBX.** 77 animated + 25 UI models go through custom `ModelProcessor` subclasses written against the XNA 4.0 pipeline and the Autodesk FBX importer from 2010. MonoGame imports FBX through Assimp: bone names, node hierarchy, scale/axis and animation key layout can come out differently.
*Proposal:* port the processors to a `Boku.ContentPipeline` net9 extension that references `MonoGame.Framework.Content.Pipeline`. Diff the vertex/bone counts against the reference `.xnb` in `KoduOriginalCompiled` with a small dump tool. **Fallback:** load the XNA-built `.xnb` models from `KoduOriginalCompiled`. MonoGame reads XNB v5 (with LZX), and the custom readers are in Boku. This only works for models whose materials don't embed compiled D3D9 effects; Kodu replaces effects at runtime, to be confirmed.

*Phase 3 outcome (R4):* **101 of the 103 FBX files are FBX 6.0/6.1** (59 binary 6100, 12 binary 6000, 34 ASCII). MonoGame's importer is Assimp, which only reads FBX 2011+ (7.1+), so they fail with "FBX-DOM unsupported, old format version". A 102nd (`boku_programming_ui-02.fbx`) hits an Assimp pivot-node bug in MonoGame's `FbxImporter` ("Unknown $AssimpFbx$ node"). All 102 use the **fallback**: the XNA-built `.xnb` from `KoduOriginalCompiled` (`Boku/Content/FallbackModels.props`, list in `tools/fbx-xnb-fallback.txt`, plus the split-out `Models\RockIgneous\*_0.xnb` textures). MonoGame loads them fine, including the custom readers: all 77 animated models come back with the `Dictionary` Tag (Animations/SkinInfo) and the 25 UI models with `UIMeshData`. The ported `UIModelProcessor` builds `SoccerBall` identically to the reference (bones, parts, vertices, layout, tag; `tools/ContentCheck --compare`). **`AnimatedModelProcessor` compiles but has never run** (no skinned FBX 7.x to feed it). Getting rid of the fallback means writing an FBX 6.x importer; only worth it if models must be rebuilt or added.

**R5 — WinForms host.** Covered in §1.4. Also: `MessageBox.Show` (about 15 places) → a `IPlatformDialogs.ShowMessage` (Windows: P/Invoke `MessageBoxW`; elsewhere: SDL message box or log). `ErrorForm` crash dialog → log file + message box. Drag-and-drop (commented out) → nothing.

**R6 — Keyboard/text input.** `WinKeyboard` (WndProc + `ToUnicode`/`GetKeyboardState`) → MonoGame `Window.TextInput` + `KeyDown`. `KeyboardInput.FindWindow` → removed. IME/CJK composition will be weaker (logged as a known issue). `PerfTimer` QPC → `Stopwatch`.

**R7 — Level packages.** `.Kodu2` = zip via DotNetZip (`Ionic.Zip.Reduced`) → `System.IO.Compression.ZipArchive` (UTF-8 entry names, Deflate); packages must round-trip with the original. Legacy `.Kodu` = CAB via `cabinet.dll` → `Platform/Windows/CabPackage` (FDI decompress only is enough for import; export of the old format can be dropped). Non-Windows: refuse old `.Kodu` with a message.

*Phase 5 outcome (R7):* the ported `Cab` wrapper was written for x86 and **did not work on x64**: `FDINOTIFICATION.hf` and every FDI file handle (`FdiOpen/Read/Write/Close/Seek`, the `FdiNotify` return value) are `INT_PTR` in `fdi.h` but were `int`. Fixed in `Cabinet.cs`/`Decompressor.cs` (the handle is still an index into the stream list, converted at the callback boundary). Verified with `tools/CabCheck` against a cabinet made by `makecab` (`Level\` and `Stuff\` folders, extracted files byte-identical, 64-bit process). The FCI side (`Compressor`, old-format export) was **not** touched and is still x86-only; it is only used inside `#if WRITE_CAB_FILES`, which is not defined, so export of the old `.Kodu` format stays off. `.Kodu2` import/export already goes through `ZipArchive`/`ZipPackage` (Phase 2).

*Phase 6 decision (R7, 2026-11-29):* **old `.Kodu` (CAB) support removed** at the user's request: `Platform/Windows/Cab/`, `tools/CabCheck/`, `LevelPackage.ImportLevels` (the CAB import), the `Compressor`/`Decompressor` subclasses and the `WRITE_CAB_FILES` export block are gone. `ImportAllLevels` only runs `ImportLevels2` (`.Kodu2`), and the import dialog filter is `*.Kodu2`. A `.Kodu` file dropped into `Imports` is ignored. This also drops the only remaining `cabinet.dll` dependency (one less Linux/macOS item).

**R8 — SpriteFonts need installed fonts.** Calibri and Segoe UI come with Windows; `RequiredFonts/` (Berlin Sans, Creative Block BB, LilyUPC, Segoe UI Light) must be installed on the build machine, or the `.spritefont` files must point to the TTF files by path. *Proposal:* copy the TTFs into `Content/Fonts/` and reference them by file name; check the font licenses before committing (Microsoft fonts can't be redistributed → for Linux, use the XNA-built SpriteFont `.xnb` or a replacement font later).

*Phase 3 outcome (R8):* all 14 built SpriteFonts use Arial, Calibri, Consolas, Segoe UI (stock Windows, found in `C:\Windows\Fonts`) except `LineNumbers` (Berlin Sans FB Demi). MonoGame wants `<FontName>.ttf` next to the spritefont, so the generator writes a copy of `LineNumbers.spritefont` with `FontName=BRLNSDB` and `RequiredFonts\BRLNSDB.ttf` is committed beside it in `Boku/Content/Fonts` (it used to be staged at build time and git-ignored; now in the repo so a clone builds). Fonts are baked into the `.xnb`, so a machine without them can still run the game. Linux/macOS builds still need the Windows fonts or replacements.

**R9 — Storage/paths/identity.** `Storage4` already uses plain files (`Documents\SavedGames\Boku\Player1`), so keep that path on Windows for **compatibility with existing user worlds**. Use `XDG_DATA_HOME`/`~/Library/Application Support` later. XNA `Storage.cs` (StorageContainer/Guide) is only the Xbox path → stub. `SiteID` uses the WMI MAC address + Registry MachineGuid → `IMachineIdentity` (Windows impl; elsewhere a random GUID saved in the user folder). Backslash paths and case sensitivity → normalize in `Storage4` (Linux phase).

*Phase 5 outcome (R9):* `IMachineIdentity` (`Platform/Common/IMachineIdentity.cs`): the Windows implementation reads the Registry `MachineGuid`, then falls back to the WMI MAC address (`Platform/Windows/WindowsMachineIdentity.cs`); other platforms get `FileMachineIdentity` (random GUID in `<UserLocation>\MachineId.txt`). **Bug found on the way:** `Storage4.Init` hashed the id with `string.GetHashCode()`, which is randomized per process on .NET Core and later. The id is part of file names (`OptionsData<id>.Xml`, `AutoSave<id>\`), so every start would have created new options and AutoSave stacks. `Storage4.LegacyStringHash` now reimplements the .NET Framework 4 x86 hash, which should also keep the ids of existing installs (not verified against a real install, there are no reference values here). The old WMI fallback is simplified: it hashes the MAC string once instead of twice.

**R10 — Graphics API differences (XNA 4 → MonoGame).** About 660 `SetData`/`GetData`/RenderTarget/DeviceReset call sites. Known trouble spots: `RenderTargetUsage.PreserveContents`, `GetData` on render targets, `DeviceLost/DeviceReset` events (seldom fire in MonoGame), effect parameter semantics/annotations, half-pixel offsets (D3D9 vs GL), `SurfaceFormat` support, Reach/HiDef detection → always HiDef, so `ContentHiDef` shaders get used. Background-thread texture creation (`LocalLevelBrowser` thumbnails) must go to the main thread on GL/Vulkan.

*Found in Phase 3 (the exe's first real run):* **MonoGame's effect compiler drops uniforms that no shader uses**, while Boku's `EffectCache` (and ~every `*.cs` that drives a shader) looks up every parameter it has in its enum and sets it. First hit: `Billboard.fx` declares `float4x4 WorldMatrix;` without using it, `effect.Parameters["WorldMatrix"]` is `null`, the `Debug.Assert` in `EffectCache.LoadParameters` fires (and `Parameter(...).SetValue` would be a `NullReferenceException`). Expect many more. Candidate fix (Phase 6): in `EffectCache.LoadParameters`, substitute a detached dummy `EffectParameter` (internal constructor, via reflection) for missing names, so `SetValue` calls stay harmless and no call site changes. Alternative: force the parameters to stay (reference them in the shader), which means editing many `.fx` files. Count the missing parameters per effect first (a variant of `tools/ContentCheck` that loads every effect and diffs against the `EffectParams` enums).

*Phase 6 outcome (R10):* the missing parameters were only the first of five MonoGame GL differences. All are fixed without touching the game's shader-driving code:
1. **Dropped uniforms** (above): `Boku.ContentPipeline/Effects/KoduEffectProcessor.cs` (used for every `.fx` through `Generate-Mgcb.ps1`) scans the HLSL source and its includes for top-level uniforms (`HlslUniformScanner`) and `MgfxPatcher` appends the missing ones to the MGFX blob as unbound parameters. Chosen over the reflection dummy: no runtime hack, and the ~55 files that call `effect.Parameters["X"]` directly are covered too.
2. **Initializer defaults are lost on GL** (`shared float3 LightWrap = float3(1, .5, .5);` came out as 0, which made all lit geometry black). The scanner evaluates constant initializers (literals, `floatN(...)`, `+ - * /`) and the patcher writes them into the parameter data.
3. **Trimmed matrices**: fxc allocates only the registers a shader reads (a `float4x4` used as `mul(float4(v,1), M)` gets 3). MonoGame takes the parameter size from one shader and writes that many registers everywhere: `LocalToModel` became "4x3", its 4th register was never written, `w = 0`, and skinned models lost every bone translation; the opposite case (a 4-register write into a 3-register slot) overwrote the next uniform (`BumpToWorld_FA` → `FogColor`). Matrix parameters get their declared size back, truncated arrays their declared length, and every constant buffer is re-laid out so each parameter has room for what MonoGame writes.
4. **GLSL register numbering**: MojoShader compacts `vs_uniforms_vec4`/`ps_uniforms_vec4` (unused registers dropped, relatively addressed arrays moved, see `ARRAYBASE_n`), while MonoGame places parameters at `register * 16`. Every uniform after a gap read a neighbour's value (terrain was orange: `TopEmissive` read `BotColor`). The patcher rewrites every `#define X_cN` and `ARRAYBASE_N` into the new layout.
   Also, MonoGame's offsets are not D3D registers: `ShaderData.CreateGLSL` sorts a shader's uniforms with **every array first** and packs them, while fxc may put an array after scalars. Hit: `PreCursorPS` (Terrain_FD.fx) reads `Inversion[0]` from c4, and MonoGame put `Inversion` at offset 0, so the brush UV used the wrong uniforms and the brush quad drawn over the sky (where there is no terrain to highlight) was invisible (2026-11-29). `D3D9ConstantTable.cs` compiles the effect again through MonoGame's internal `EffectObject.CompileEffect` (reflection), reads each shader's CTAB from the same D3D bytecode, and the patcher maps `X_cN` by parameter name. If that fails it falls back to MonoGame's offsets with a build warning. The build log lists the shaders where the two disagreed (only `PreCursorPS`, in Terrain_FD/_Color/_Edit).
5. **Attribute locations per vertex shader, not per program**: MonoGame caches GL programs per (VS, PS) hash but stores attribute locations on the shared VS object, refreshed only when a new program is linked. A VS used with several pixel shaders kept the locations of the last link; the driver numbers attributes differently when a pixel shader leaves varyings unused, so trees (wind skinning) read the wrong `BlendIndices` and vanished. The patcher gives every (VS, PS) pair its own VS record with a unique tag comment (unique hash, also across effects).
6. **Not an effect bug, but found on the way:** MonoGame GL normalizes byte attributes only when the *usage* is `Color`, so XNA-built models with `BlendWeight0` in `VertexElementFormat.Color` got weights of 0..255 (skinned models exploded). `Platform/Common/ModelFixups.cs`, called from `BokuGame.Load<T>` for every `Model`, rewrites those vertex buffers with `NormalizedShort4` weights.
Tools: `ContentCheck <dir> --fx <asset>` dumps a built effect (parameters with values, constant buffer offsets, shaders with cbuffers/samplers/attributes, techniques). With `KODU_FX_DUMP=<folder>` set during a content build, the processor writes each effect's *unpatched* constant buffers and GLSL to `<folder>/<effect>.txt`. Debugging approach that worked: replace a pixel shader's output with intermediate values in screen regions (split by world position or normal) and compare against the C# values logged with `PortLog`.
Not affected: shared parameters (`shared` in the .fx) are pushed to every registered effect each frame by `ShaderGlobals` (XNA 4 had no effect pools either). Kodu's dark olive face plate is correct (`Face.cs` default background 75/82/62), not a shading bug.

**R11 — Networking/community/instrumentation.** The community server, instrumentation and update check are dead services. *Proposal:* keep the code compiling and turn off network calls with a `// PORT:` flag (`SiteOptions`); no behavior on the local machine depends on them.

**R12 — Settings.** `Properties/Settings` (ApplicationSettingsBase, `MediaPath = "Content\"`) → `System.Configuration.ConfigurationManager` NuGet (cross-platform), or a static class. `BokuSettings`/`XmlOptionsData` are XML files → unchanged.

**R13 — Old C# / .NET Framework APIs.** Expect: `Thread.Abort` (throws on .NET 5+; check level browser abort paths), `BinaryFormatter` (none found), `Process.MainWindowHandle` zombie detection, `Mutex @"Local\Boku"` (fine), `CultureInfo`, `XmlSerializer` (fine), `Assembly` version (set `<Version>` in the csproj).

---

## 3. Decisions

| # | Decision | Status |
|---|---|---|
| D1 | Graphics backend: **DesktopGL first** (switch the csproj to `MonoGame.Framework.DesktopGL` 3.8.6.1 and the mgcb platform to `DesktopGL`). Vulkan may come later as its own shader-rewrite phase | **Decided by the user, 2026-11-27** |
| D2 | Audio: keep XACT using prebuilt banks; SoundEffect fallback only if needed | Proposed |
| D3 | System text: `ISystemFontRasterizer` behind `SysFont`; GDI+ (`Platform/Windows/GdiTextRasterizer`) on Windows, **FontStashSharp** 1.3.10 everywhere else (`Platform/Common/FontStashTextRasterizer`) | **Decided by the user (FontStashSharp), done in Phase 8, 2026-11-29** |
| D4 | Content: build from source with mgcb + ported processors; XNA `.xnb` from the reference build only as a fallback for broken models | **Applied in Phase 3 for 102 of 103 models** (FBX 6.x can't be imported, see R4). Everything else is built from source |
| D8 | Content sources **are in the repo** (since 2026-11-29; first they stayed in `KoduOriginal`). `tools/Import-Assets.ps1` copied what the build uses into `Boku/Content/<same relative path>`: the built assets, the raw files, `Audio/Win` (prebuilt XACT banks) and, in `Boku/Content/Prebuilt/`, the XNA-built model `.xnb` for the FBX 6.x models (R4). Binary types (`.xwb .xgs .dds .tga .png .bmp .jpg .Map .fbx .xnb`) are **Git LFS** (`.gitattributes`), text assets (`.xml .csv .txt .spritefont .xsb`) are plain git with `-text` so line endings stay byte-identical. `Content.mgcb` / `ContentHiDef.mgcb` and the `*.props` files are generated by `tools/Generate-Mgcb.ps1` and now use paths relative to their own folder. **Not copied** (nothing in the build reads them): the 600 XACT source `.wav`, `Kodu.xap`, `.psd/.max/.pdn` art, and the FBX sources of the 102 fallback models. Shaders (`Boku/Content/Shaders`, `Boku/ContentHiDef/Shaders`) and the generated `Fonts/LineNumbers.spritefont` were already in the repo because of their `// PORT:` edits. `BRLNSDB.ttf` (Berlin Sans FB Demi, the only RequiredFonts file the build uses) is now committed in `Boku/Content/Fonts` too (2026-11-29, at the user's request: the repo must hold every file the build needs; the original MIT repo ships it in `RequiredFonts/`). The stock Windows fonts (Arial, Calibri, Consolas, Segoe UI) still come from the build machine (R8) | Done (build, `ContentCheck` 1232/1232 verified after the move) |
| D9 | Terrain shaders always take the fixed SM3 path (no VS/PS permutation arrays) | Decided in Phase 3, see R1 |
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
- [x] User approves the plan

### Phase 2 — Skeleton that compiles with stubs
- [x] csproj setup: `WINDOWS;CLIENT`, `AllowUnsafeBlocks`, `Nullable disable`, `ImplicitUsings disable`, `LangVersion latest`. *Deviation:* default compile globbing instead of `EnableDefaultCompileItems=false` + a list, because only the 654 compiled files were copied (same result)
- [x] BokuShared → SDK-style lib (builds with 2 original warnings)
- [x] Copy the Boku sources (folder structure and MIT headers kept); LICENSE was already there
- [x] `KoduGame : Game` host replaces MainForm/XNAControl/GraphicsDeviceControl/GraphicsDeviceService (`Platform/Common/KoduGame.cs`)
- [x] `Platform/` interfaces (`IHostWindow`, `IPlatformDialogs`, `IPlatformClipboard`, `PlatformServices`) + Windows implementations (`Platform/Windows`)
- [x] XNA-only stubs: `Compat/XnaStubs.cs` (Storage namespace, Net enum). GamerServices needed no stub (the only use is in dead code)
- [x] Fix errors by category; **0 errors**
- [x] File logger: `PortLog` → `Documents\SavedGames\Boku\Player1\Log.txt` (startup checkpoints, unhandled exceptions). Content-load and shader-error logging come with Phase 3

### Phase 3 — Content pipeline (done)
- [x] `Boku.ContentPipeline` extension (net8.0, see §5): Censor, UIModel, AnimatedModel processors and writers. Importers for .X/ASF/AMC/BVH were not ported (the content only uses `FbxImporter`)
- [x] `tools/Generate-Mgcb.ps1` generates `Content.mgcb` (1119 assets) and `ContentHiDef.mgcb` (9) from the original contentprojs, asset names and paths unchanged
- [x] Shaders per D1/D9, HiDef set in `ContentHiDef/` (R1 outcome)
- [x] Fonts (R8), textures (DXT/mipmaps as the original), models (R4: 1 built, 102 from the reference `.xnb`)
- [x] Raw files copied by `Content/RawContent.props` (415 xml, 153 Map, 93 dds, 2 txt) + the 7 prebuilt XACT banks to `Content\Audio\`; `Options\*.opt` copied
- [x] Not needed: **XmlImporter/WavImporter items**. In the original contentproj they are `<None>` items; XNA builds nothing for those (the reference build has no `.xnb` for them), so the 463 xml are only copied (`CopyToOutputDirectory`) and the wavs are only XACT sources
- [x] Model checker + smoke test: `tools/ContentCheck` (`ContentCheck <output dir> [filter]`, or `ContentCheck <output dir> --compare <reference dir> Content/Models/X`)

### Phase 4 — Audio
- [x] Load the prebuilt XACT banks with the MonoGame runtime; log missing cues (`tools/AudioCheck`: 366/366 cues)
- [x] Fallback SoundEffect backend: **not needed** (R2 outcome)
- [x] Heard in the running game (Phase 6, 2026-11-28): the user reports the audio sounds good. Not individually verified: 3D attenuation curves, `Cue.IsPlaying` edge cases, load time and memory of the in-memory streaming bank

### Phase 5 — Platform code (done)
- [x] Text rendering (R3): **deferred**, GDI+ kept without an interface (R3 outcome). Keyboard/text input (R6): `WinKeyboard` bridge from Phase 2; the unused `FindWindow` P/Invoke and the `PerfTimer` QueryPerformanceCounter P/Invokes are gone (Stopwatch). Clipboard: Win32 (Phase 2)
- [x] Message boxes and crash report (Phase 2), machine identity (`IMachineIdentity`, R9 outcome), user paths (unchanged `Documents\SavedGames\Boku\Player1`)
- [x] Level packages: `ZipArchive` import (Phase 2), Windows CAB import fixed for x64 and tested (R7 outcome; removed again in Phase 6), file open/save dialogs through comdlg32 (`Platform/Windows/WindowsFileDialogs.cs`; the open and save dialogs were shown and closed by a test program)
- [x] Touch → `TouchPanel` (`WM_TouchHook.Poll()` called from `Input.Update`). **Not tried with touch hardware**. Replaced in Phase 6: DesktopGL never fills `TouchPanel`, touch now comes from SDL finger events (see the Phase 6 touch item)

### Phase 6 — Running game
- [x] Main menu → new world / sample world → edit → play → edit (mouse only, `tools/Drive-Game.ps1`)
- [x] Rendering fixes (R10 Phase 6 outcome): effect parameters, defaults, matrix sizes, GLSL registers, attribute locations, blend weights
- [x] Input: text entry (sign-in, save dialog description), Tab/Enter/Backspace/arrows/Esc/Home, mouse wheel zoom (fixed), right-click context menu. Gamepad/controller input works (tried by the user, 2026-11-29). IME/dead keys not tried (not testable here)
- [x] Programming UI: Program from the context menu, WHEN/DO pie menus, adding a tile, Esc back to the editor. Writing and running programs in Play mode works (tried by the user, 2026-11-29)
- [x] Audio heard in the game: confirmed by the user ("sounds good"), 2026-11-28
- [x] Save/load: Save my world (thumbnails from the render target are correct, not flipped), Load World browser, load into editor, Export `.Kodu2` through the comdlg32 save dialog (dialog opens in front of the game window), Import from desktop through the open dialog. Same package layout as the original (`Level/ Stuff/ Thumbnail/ Terrain/` + `[Content_Types].xml`); no original-built `.Kodu2` here to compare byte for byte. Importing a world saved by the original Kodu works (tried by the user, 2026-11-29; `.Kodu2`). Old `.Kodu` (CAB) support removed (R7 Phase 6 decision)
- [x] Wider visual pass: built-in worlds, actor types, effects. The user compared with the original and sees no difference, and the earlier graphical glitches are gone (2026-11-29). `NoiseParticle2D` (R1 item 3, no noise displacement) is not visibly different to the user either
- [x] Window: Alt+Enter full screen and back, minimize/restore, resize, export from full screen, options survive a restart (user, 2026-11-29; the full screen fixes are in `KoduGame`). Closing the window no longer crashes (mouse thread, §5)
- [x] Touch: **works on the user's Windows 10 touch laptop** (2026-11-29). **MonoGame 3.8.6.1 DesktopGL has no touch support** (`TouchPanelCapabilities.IsConnected` is always false, `SdlGamePlatform` drops SDL finger events), so the game never switched to touch mode on a touch laptop (user, 2026-11-29). Now `Platform/Common/SdlTouch.cs` adds an `SDL_AddEventWatch` on MonoGame's own SDL2 handle (`Sdl.NativeLibrary`, by reflection) and queues finger events; `WM_TouchHook.Poll()` turns them into TouchDown/Move/Up in client pixels. Availability = hook installed and `SM_MAXIMUMTOUCHES > 0` (SDL only learns about a touch device on its first touch). Tested here with injected touch (`tap:` in `tools/Drive-Game.ps1`): the log shows `Input mode: Touch`, taps hit the right menu items, and the editor shows the touch UI

### Phase 7 — Cleanup (done, 2026-11-29)
- [x] Remove dead stubs: the `Microsoft.Xna.Framework.Net.NetworkSessionEndReason` stub, `Strings.GetNetworkSessionEndReason` (never called) and the 4 `using Microsoft.Xna.Framework.Net;` lines; the `System.Drawing.Printing` code in `Programming/Print.cs` (`PageToPrinter`, `PrintDocumentPrintPage`, unreachable since printing was disabled); the WM_TOUCH-only fields of the `TouchEventArgs` stub. Stale comments that still said touch came from `TouchPanel` fixed. The game builds (0 errors, C# warnings unchanged: 14 CA2022, 4 CS0108, 4 CS8073, all in original code) and starts to the main menu.
- [x] Kept on purpose: the empty `Microsoft.Xna.Framework.Storage` namespace (about 415 copied files import it; removing the lines only makes them differ from the original), the `DialogShims` call-shape shims, `TouchHook` stub types (live code, they carry the SDL touch path), `TouchInput.AltGetTouchContacts` (original, unused, harmless).
- [x] Notes updated, known issues collected (§6)
- [x] Linux/macOS readiness list (§7)

---

## 5. Stubs / TODOs log
(Every `// PORT:` deviation goes here: file — what — why.)

**Project / build**
- `Boku/Boku.csproj` — DesktopGL (D1); `System.Configuration.ConfigurationManager`, `System.Drawing.Common`, `System.Management`, `System.IO.Packaging` packages; `GenerateAssemblyInfo=false` (original AssemblyInfo kept); NoWarn list for the old code's warnings.
- `Boku/Content/Content.mgcb` — generated (Phase 3), see "Content pipeline" below.
- `Boku/Properties/Resources.resx` + `.Designer.cs` — **removed**. Only two unused WinForms bitmaps that pointed at content files.
- `app.config` — **not copied**. Its `ClientSettingsSection` type can't resolve on .NET 9; `Settings.Designer.cs` already has `MediaPath = "Content\\"` as a default.

**Host / window (R5)**
- `Platform/Common/KoduGame.cs` — back buffer `RenderTargetUsage.PlatformContents` through `PreparingDeviceSettings`, as the original's `BokuGame.PreparingDeviceSettingsHandler` did. MonoGame's default `DiscardContents` clears the window on every `SetRenderTarget(null)`, so a mid-frame render-to-texture (toolbar hover animation, help overlay) blanked the frame: black flashes when moving the mouse over the editor toolbar with FSAA off. Measured with a screen-sampling probe: 18 black samples of 2778 before, 0 of 2776 after. With FSAA on MonoGame reports `DiscardContents` anyway but shows no flash (multisampled back buffer path). The startup log line now shows the back buffer usage and MSAA count.
- `Platform/Common/KoduGame.cs` — `PreferHalfPixelOffset = true`: MonoGame GL then rasterizes with D3D9's half-pixel convention, which Kodu's "magical half pixel offset" code (`ScreenSpaceQuad`, `ScreenSpace3PanelQuad`, `HelpOverlay`, `Utils.Draw2DLine`) and its filters assume. Without it the full-screen passes were shifted by half a pixel: last column black and the one before it ~60% bright, bottom rows darkened, and a grey line on the right/bottom edge with post effects on. Edge pixels now match their neighbours with post effects on and off.
- `Scenes/InGame.cs` (`InGame.Clear`) — also clears depth/stencil when the back buffer is the target. Needed since the back buffer keeps its contents (entry above): MonoGame's DiscardContents had been clearing depth implicitly, and the programming pie menu depended on it (broken slices otherwise).
- `Platform/Common/GraphicsResync.cs`, called from `BokuGame.Load<T>` after every load — clears `GraphicsDevice.Textures[0..15]`. MonoGame GL binds a texture it creates on the active unit and leaves it bound, so the device's texture cache no longer matched GL after a mid-frame content load. The next sampler state then went to the wrong texture and the slot was not rebound: with SpriteFont text rendering the key-cap labels ("Tab", "Enter", drawn with the lazily loaded small Calibri font) came out as solid black boxes. Textures created directly with `new Texture2D`/`RenderTarget2D` in mid-frame can hit the same problem; call `GraphicsResync.AfterResourceCreated` there if such a glitch shows up.
- `Content/Shaders/Luz.fx`, `ContentHiDef/Shaders/Luz.fx` (`AverageLuz`) — `accWgt = 1 / max(accWgt, 1e-6)` instead of `accWgt > 0 ? 1 / accWgt : 1`. fxc turns the ternary into `(accWgt > 0) * (1 / accWgt) + ...`, i.e. `0 * inf` on vertices no point light reaches: 0 on D3D9, NaN on GL. A NaN vertex blanked the lighting (and bump detail) of every triangle touching it, so with a point light the terrain showed a lit region with a hard, stepped edge (the flat-terrain optimizer's 4x4 merged quads made the blocks large). Found by probing the pixel shader inputs: the per-vertex light colour was smooth, the light direction was NaN in blocks. General lesson: on GL, look for `0 * inf` in fxc output (`1.0 / x` multiplied by a comparison) when something is black only in some areas.
- `Scenes/InGame.cs` (`InGame.Clear`) — with several render targets bound, each target is cleared on its own and the set rebound. MonoGame 3.8.6 GL narrows `glDrawBuffers` to the outputs of the last shader drawn into a multi-target framebuffer and `Clear` does not reset it, so only the first target was cleared. Only the distortion pass (`DoDistortion`, rt0 + rt1) uses two targets: its offset target never got cleared and the distortion accumulated into a speckled trail behind moving objects with post effects on (measured: non-zero pixels in the offset target grew from 3770 to 4070 in 10 s; 0–8 after the fix). Anything new that renders into several targets at once and clears through `device.Clear` directly needs the same treatment.
- Removed: `MainForm*`, `XNAControl`, `GraphicsDeviceControl`, `GraphicsDeviceService`, `ServiceContainer`, `ErrorForm*`, `Main.cs`.
- `Platform/Common/KoduGame.cs` — new Game host. Always HiDef (`BokuGame.hidef = true`). `BokuGame.DoFrame()` is called from `Draw`, like `XNAControl.Draw` did. Alt+Enter toggles full screen (borderless). Leaving full screen from a maximized window used to give a small window flagged maximized (MonoGame's `SdlGameWindow.EndScreenDeviceChange` clears SDL's full screen flag, then forces the old back buffer size); `ToggleFullScreen` now remembers the maximized state and calls `SDL_RestoreWindow` + `SDL_MaximizeWindow` (P/Invoke into the SDL2 that DesktopGL ships, so not Windows-only). `TopMost` is a no-op flag. Content root is `""` because asset names keep the `Content\...` prefix.
- `BokuGame.cs`, `BokuGame.Designer.cs`, `Common/ContentLoader.cs`, `Common/TouchInput.cs`, `Common/MouseInput.cs`, `Scenes/InGame/InGameRunSim.cs`, `TitleScreen/TitleScreen.cs` — `XNAControl.*`/`MainForm.*`/`Cursor.*`/`Application.Exit` calls now go to `KoduGame.Instance`; `GraphicsAdapter.IsDefaultAdapter` → `== DefaultAdapter`.
- `Program.cs` — `PlatformServices.Init()` and `PortLog` first; `KoduGame.Run()` instead of `Application.Run`; `Application.StartupPath` → `AppContext.BaseDirectory`; crash dialog → log + message box.

**Platform shims**
- Phase 8 (Linux/macOS prep, no-ops on Windows): `Platform/Common/PlatformPath.cs`, `KoduContentManager.cs`, `SdlNative.cs`, `PlatformServices.DefaultUserFolder` and the SDL clipboard/message box defaults; call sites in `Storage4`, `DebugLog`, `PortLog`, `Program.cs` (single instance), `KoduGame.cs`, `SdlTouch.cs`, `InGameLoadSave.cs`, `Print.cs`, `XmlWorldData.cs`, `XmlDataHelper.cs`, `LevelPackage.cs`, `CardSpace.cs`, `Localizer.cs`. Details in §7 items 2–4, 6, 7, 13, 18.
- Phase 8 text (D3, §7 item 1): `Platform/Common/ISystemFontRasterizer.cs` (interface + `Boku.Common.FontStyle`, same values as System.Drawing's), `Platform/Windows/GdiTextRasterizer.cs` (the GDI+ code of `SysFont.DrawIntoBitmap`/`CopyBitmapToTexture` and `SystemFont`, moved unchanged), `Platform/Common/FontStashTextRasterizer.cs`, `FontFileData.cs` (reads hhea/head/OS2 metrics; copies face 0 out of a `.ttc`, which FontStashSharp's stb loader can't open), `SystemFontLocator.cs` + `Platform/Windows/WindowsFontLocator.cs`. Edited: `Common/SysFont.cs` (rasterizer instead of Graphics/Bitmap; cache key uses `Font.Size` instead of `SizeInPoints`, equal for point fonts), `SysFont.BatchEntry.cs`/`CacheEntry.cs` (usings only), `SystemFont.cs` (wraps an `ISystemFontFace`), `Ui2d/Shared.cs` and `TextBlob.cs` (`FontStyle`). `KODU_TEXT_RASTERIZER=fontstash` forces the FontStashSharp path on Windows for testing. `System.Drawing.Common` is now only used by `GdiTextRasterizer`. Phase 8 file pickers: `Platform/Common/UnixFileDialogs.cs`, `PlatformServices.PortablePlatformDialogs`, stale comment in `Scenes/LoadLevelMenu.cs` (§7 item 8).
- Phase 8 Linux run (§8): `.gitattributes` case-insensitive LFS globs, `tools/Stage-BuildFonts.sh` + `KoduStageBuildFonts` target in `Boku.csproj` (SpriteFont substitutes), `BRLNSDB.ttf` renamed, `skin.fx` include case in 5 shaders, MSAA capped at 8 off Windows in `KoduGame.cs`, crash-report message box guard in `PlatformServices.cs`. `Platform/Common/LockKeys.cs` (Caps/Num Lock, used by `Common/KeyboardInput.cs` and `Input/KeyboardCommand.cs`), mouse thread stopped in `KoduGame.Dispose`.
- `Platform/Common/DialogShims.cs` — `MessageBox`/`Clipboard`/`DialogResult` with the WinForms call shape, used by the ~25 original call sites (only their namespace changed, in 14 files). Forward to `PlatformServices`.
- `Platform/Windows/WindowsPlatform.cs` — Win32 `MessageBoxW`, clipboard, `GetSystemMetrics(SM_SWAPBUTTON, SM_MAXIMUMTOUCHES)`; file dialogs forward to `WindowsFileDialogs` (comdlg32, Phase 5).
- ~~`Platform/Windows/Cab/*`~~ — removed in Phase 6 with old `.Kodu` support (R7).
- `Common/WinKeyboard.cs` — rewritten as a bridge to `Window.TextInput` (R6). Dead-key/IME handling now comes from SDL.
- `Compat/TouchHookStubs.cs` — `TouchHook` namespace types kept for `UnityTouchEmulation`; `WM_TouchHook.Poll()` turns the finger events from `Platform/Common/SdlTouch.cs` (SDL event watch, Phase 6) into TouchDown/Move/Up in client pixels; an Up that arrives in the same frame as its Down is held back one frame so a quick tap is still seen as touching. Availability: hook installed and `PlatformServices.MaxTouchPoints > 0` (Windows: `GetSystemMetrics(SM_MAXIMUMTOUCHES)`; 0 elsewhere for now). (Phase 5 used `TouchPanel`, which DesktopGL never fills.)
- `Common/GamePadInput.cs` — `CheckKeyboardMouseActive` logs `Input mode: <mode>` to `Log.txt` when the mode changes (diagnostic only). `Common/UnityTouchEmulation.cs`: `Input.Update` calls `Poll()`, `ScreenToClient` returns the position as is (TouchPanel already gives client coordinates; the original subtracted the window position plus tuned frame margins 28/50) and the `+18,+18` hack that compensated for those margins is commented out.
- `Platform/Common/IMachineIdentity.cs`, `Platform/Windows/WindowsMachineIdentity.cs`, `Common/Storage4.cs` (`Init`, new `LegacyStringHash`, `GetHashedMACAddress` removed) — see R9 outcome.
- `Platform/Windows/WindowsFileDialogs.cs` — comdlg32 pickers behind `IPlatformDialogs` (WinForms filter string converted, multi-select parsed, owner is `GetActiveWindow()`, failures logged with `CommDlgExtendedError`).
- ~~`Platform/Windows/Cab/Cabinet.cs`, `Decompressor.cs`, `tools/CabCheck/`~~ — removed in Phase 6 (R7).
- `Common/LevelPackage.cs` — CAB import (`ImportLevels`), `Compressor`/`Decompressor` and the `WRITE_CAB_FILES` export block removed; `ImportAllLevels` imports `.Kodu2` only. `Scenes/MainMenu.cs` — import filter `*.Kodu2` (R7 Phase 6 decision).
- `Common/PerfTimer.cs` (Stopwatch instead of Kernel32), `Common/KeyboardInput.cs` (unused `FindWindow` removed).
- `Compat/XnaStubs.cs` — empty `Storage` namespace only (the `NetworkSessionEndReason` enum and its one dead user were removed in Phase 7). `Compat/GlobalUsings.cs` — `global using KeyboardInput = Boku.Common.KeyboardInput;` (MonoGame 3.8.6 has its own `Input.KeyboardInput`).

**Audio (Phase 4)**
- `Audio/Audio.cs` — relative `Content\Audio\...` paths, streaming bank loaded in memory (R2 items 2 and 3), exceptions logged instead of swallowed, two `PortLog` lines.
- `Boku/Content/Audio/Sound Bank.xsb` — **patched copy** of the original (R2 item 1), generated by `tools/XsbPatch`; do not replace it with the original. `Generate-Mgcb.ps1` picks it up automatically when a file of the same name exists in `Boku/Content/Audio/`.
- `tools/XsbPatch/` (`XsbPatch <in.xsb> [out.xsb]`, only reports without an output path) and `tools/AudioCheck/` (`AudioCheck <dir with Content\Audio> [probe]`, stages the banks next to itself because of `TitleContainer`). Both are in the solution.

**Other code edits**
- `Common/LevelPackage.cs` — DotNetZip → `ZipArchive` for importing `.Kodu2` (R7). Export still uses `ZipPackage` (`System.IO.Packaging`), so exported files are the same format as before.
- `Programming/Print.cs` — **printing disabled** (logs + message box with the path of the text file, which is still written). The original showed a `PrintDialog`; silent printing would be a behavior change. The `System.Drawing.Printing` code was removed in Phase 7.
- `Scenes/LoadLevelMenu.cs` (export), `Scenes/MainMenu.cs` (import) — WinForms file dialogs → `IPlatformDialogs`.
- `Common/MouseInput.cs` — `Form.ActiveForm`/`SystemInformation.MouseButtonsSwapped` → `KoduGame.IsFocused`/`PlatformServices`. The mouse sampling thread used `Thread.Abort` to stop (throws on .NET 5+, swallowed by `EndRun`'s try/catch), so it outlived the disposed `Game` and crashed with an NRE in `Game.IsActive` when the window was closed. Now it is a background thread that stops on a `volatile` flag, and `StopMouseWorkerThread` joins it (R13).
- `Common/UnityTouchEmulation.cs` — native window handles and frame margins removed.
- `Base/PartInfo.cs` — `GetValueSingleArray(3)` (not in MonoGame) → `GetValueVector3()`.
- `Ui2d/UIGridMaterialElement.cs`, `Ui2d/UIGridWaterElement.cs` — `new Color(…, (int)byteAlpha)` (ctor ambiguity in MonoGame).
- ~~Windows-only inside the shared assembly: `Common/SysFont*.cs`, `SystemFont.cs`, `TextBlob.cs`, `Ui2d/Shared.cs` (GDI+)~~ — fixed in Phase 8 (D3). The Registry/WMI lookups moved out of `Storage4` in Phase 5 (R9).

**Rendering (Phase 6)**
- `Boku.ContentPipeline/Effects/KoduEffectProcessor.cs` (processor + `HlslUniformScanner`), `MgfxPatcher.cs` and `D3D9ConstantTable.cs` (CTAB registers, compiles each effect a second time; uses MonoGame-internal types by reflection, so check it when upgrading MonoGame) — see R10 Phase 6 outcome. `tools/Generate-Mgcb.ps1` maps every `EffectProcessor` item to `KoduEffectProcessor`. The scanner does not evaluate `#if` branches (a uniform in an inactive branch only adds an unused parameter) and skips struct-typed uniforms; `{...}` list initializers are not evaluated (logged at build time).
- `Boku/Platform/Common/ModelFixups.cs`, `BokuGame.Load<T>` — Color-format blend weights → `NormalizedShort4` at load (R10 item 6).
- `tools/Drive-Game.ps1` — starts the game, clicks/keys at window coordinates, saves window screenshots (default `%TEMP%\kodu-shots`). `tools/ContentCheck --fx` — effect dump.

**Content pipeline (Phase 3)**
- `Boku.ContentPipeline/` — new project, **net8.0** (the `dotnet-mgcb` 3.8.6.1 tool runs on .NET 8; only the 8 and 10 runtimes are installed here, and an extension built for net9 fails to load with "Could not load System.Runtime 9.0.0.0"). Output goes to the fixed path `bin/pipeline/` (referenced by the `.mgcb` files); `Boku.csproj` references it with `ReferenceOutputAssembly=false` so it builds first. Sources are the originals from `BokuContentProcessors`, `AnimContentProc`, `TileProcessor` (MIT headers kept), with: processors/writers made `public`, `using ...Storage` removed (`// PORT:`), `UIMeshData.cs` linked from `Boku/TileProcessor`. Namespaces unchanged, so the runtime reader strings (`Boku.Animatics.AnimationReader, Boku` etc.) still resolve.
- `tools/Import-Assets.ps1` — one-off copy of the assets from `KoduOriginal`/`KoduOriginalCompiled` into `Boku/Content` (D8); never overwrites files already in the repo. Run `Generate-Mgcb.ps1` after it.
- `tools/Generate-Mgcb.ps1` — generator (see D8). `Boku/Content/{Content.mgcb,RawContent.props,FallbackModels.props}`, `Boku/ContentHiDef/ContentHiDef.mgcb`, `Boku/Content/Fonts/LineNumbers.spritefont` are its output; do not edit by hand. Global mgcb properties: `/profile:HiDef`, `/platform:DesktopGL`. `Audio\Kodu.xap` is skipped (R2).
- `Boku/Boku.csproj` — `KoduSourceContent`, `KoduReferenceContent` properties, imports the two `.props`. (The `StageRequiredFonts` target is gone: `BRLNSDB.ttf` is committed in `Boku/Content/Fonts`.) The two `.mgcb` files are picked up by the MonoGame builder task automatically; output lands in `Content\` and `ContentHiDef\` next to the exe, as the game expects (`BokuGame.Load` swaps `Content` for `ContentHiDef` for effects).
- `Boku/Content/Shaders/*`, `Boku/ContentHiDef/Shaders/*` — copies of the original shaders with the `// PORT:` edits listed under R1.
- `tools/ContentCheck/` — smoke test / model checker (hidden window, real GL device). Part of the solution.
- Environment quirk: in this Git Bash, `sed`/heredocs can drop backslashes (`'\\'` arrives as `'\'`). Use the Edit tool for any file that contains them. `dotnet mgcb` must run from `Boku/` (tool manifest in `Boku/.config`), with `MSYS2_ARG_CONV_EXCL='*'` in Git Bash.

## 6. Known issues (Windows port, as of Phase 7)
Resolved items from earlier phases (dropped shader parameters, empty language, startup hang without content, mouse wheel, FCI export, content path layout) are gone from this list; their fixes are in R10, §4 and §5.

**Behaviour that differs from the original**
- **Printing is disabled** (`Programming/Print.cs`): the program listing is written to a text file and its path is shown; nothing is sent to a printer.
- **Old `.Kodu` (CAB) worlds can't be imported**, only `.Kodu2` (R7 Phase 6 decision, at the user's request).
- **`NoiseParticle2D` has no noise displacement** (vertex texture fetch stubbed, R1 item 3). The user saw no visible difference.
- **Two UI water cues lose their pitch glide** (XACT `Set Pitch` events patched out, R2 item 1).
- **The streaming wave bank is held in memory** (about 107 MB RAM, R2 item 2).
- **IME composition / dead keys** come from SDL's `TextInput` only; composition text (`TextEditing`) is not shown while typing. Not tried with a CJK IME.

**Not verified (no reference here)**
- **Texture compression:** the 266 `DxtCompressed` textures were built with MonoGame's DXT encoder; not compared with the XNA output pixel by pixel (the user saw no difference in the visual pass).
- **`AnimatedModelProcessor` has never run**: 102 of 103 models come from the reference `.xnb` (FBX 6.x, R4). A new FBX 7.x model will need first-run fixes (Assimp bone naming, animation layout).
- **`Storage4.LegacyStringHash`** is assumed to reproduce the .NET Framework 4 x86 hash, so an existing install keeps its `OptionsData<id>.Xml`/`AutoSave<id>` (R9); not checked against a real install.
- **Exported `.Kodu2`** has the original's layout but was not compared byte for byte with one exported by the original (importing the original's files works).

**Fragile against a MonoGame upgrade** (check these first after changing the MonoGame version)
- `Boku.ContentPipeline/Effects/D3D9ConstantTable.cs` calls MonoGame's internal `EffectObject.CompileEffect` by reflection; it falls back to MonoGame's register offsets with a build warning.
- `MgfxPatcher` reads and rewrites MGFX versions 10 and 11 only (it throws at build time on anything else).
- `Platform/Common/SdlTouch.cs` reads MonoGame's internal `Sdl.NativeLibrary` field (`Log.txt` says `SdlTouch: SDL finger events hooked` when it works).
- The workarounds in §5 "Host / window" and R10 may become unnecessary, or wrong, if MonoGame fixes the underlying GL bugs (glDrawBuffers narrowing, attribute locations per VS, byte weight normalization, texture slot cache).

**Minor / housekeeping**
- **Startup spends about 5 s in `UpdateResources default`** (localization) on every run; probably the original's wait for a community-server answer that never comes (R11). Not investigated.
- **Export dialog default folder** is the original's nonexistent `c:/My Documents/Kodu`, which comdlg32 ignores (opens the last used folder).
- **CA2022 warnings (14):** original code calls `Stream.Read(buf, 0, n)` and assumes a full read (`XmlDataHelper`, `StorageGraphics`, `LocalLevelBrowser`, …). Fine for local files; fix when touching those paths.
- **Build pitfall:** after editing `Boku.ContentPipeline`, build it with `--no-incremental` and delete `Boku/Content*/obj/**/Shaders` (see CLAUDE.md); otherwise the content build silently uses the old processor.
- **Text input control characters:** `WinKeyboard` forwards only non-control characters; Backspace/Tab/Enter/Esc go through `KeyboardInput.OnKey`. A text field that needs `'\t'`/`'\r'` as characters must use `OnKey`.
- **Testing note:** synthesized key presses must be held across a frame and carry a scan code, see `press:` in `tools/Drive-Game.ps1`. Sign-in with a name other than Guest needs a valid PIN (not 1234-like), and "Keep me signed in" decides whether it survives a restart (original behaviour).
- `DeviceResetHandler` is not hooked to `GraphicsDevice.DeviceReset`; the original never hooked it either, and full screen/minimize/resize work.
- `Settings.Default` (ConfigurationManager package) is read at every start and works; `app.config` is not shipped (defaults from `Settings.Designer.cs`).

## 7. Linux/macOS readiness list
Nothing below has been tried; there is no Linux or macOS machine here. Ordered by how surely each item blocks a run. "Status" says what already works without changes.

**Blockers**
1. **Done (Phase 8), FontStashSharp:** `SysFont` keeps its batching, cache and texture upload; only the bitmap drawing goes through `ISystemFontRasterizer` (D3, §5). The FontStashSharp backend rasterizes into CPU-side atlases (custom `ITexture2DManager`/`IFontStashRenderer`, no GPU state touched), blits into a premultiplied BGRA bitmap, and matches GDI+ metrics: em size = points × 96/72 converted to FontStashSharp's ascender−descender size, line spacing from hhea, baseline at OS/2 winAscent (without it Calibri text sat 0.2 em high and key-cap labels were clipped), padding 0. Outlines are a dilation of the glyph coverage (GDI+ strokes a path). Fonts: `SystemFontLocator` (Linux `fc-match` for the family and for sans fallbacks per language: zh-tw, zh-cn, ja, ko, ar, he, th, hi, el, ru; macOS font folders by file name; fallback scan of the font folders). Compared on Windows with GDI+ by screenshots: same layout, glyph widths within about 1 %. **Known gaps:** no hinting (slightly softer small text), no complex-script shaping (GDI+ joined Arabic letter forms through Uniscribe; FontStashSharp draws isolated forms, so Arabic will look wrong; `TextBlob.Bidi` still does the right-to-left ordering), no synthetic bold/italic when a family has no such file, CJK fallback not seen running (no CJK language set here). *Original text:* `Common/SysFont*.cs`, `SystemFont.cs`, `TextBlob.cs`, `Ui2d/Shared.cs` use `System.Drawing` (`Font`, `Graphics.DrawString`, `Bitmap`, `FontStyle`, `RectangleF`) for nearly all UI text, including CJK. `System.Drawing.Common` 9 throws `PlatformNotSupportedException` off Windows. Plan (D3): own `FontStyle`/metrics types in the public surface, an `ISystemFontRasterizer` with the GDI+ implementation moved to `Platform/Windows`, and a SkiaSharp or FontStashSharp implementation. Needs fonts with the same metrics or an acceptance that line breaks move (Segoe UI/Calibri are not on Linux).
2. **Done (Phase 8), items 2 and 3 together:** `Platform/Common/PlatformPath.cs` (`Native` = `\`→`/`, `Resolve` = native path with each existing component matched case-insensitively, components that don't exist kept as given, so it works for writes too; `GetFiles` with a case-insensitive pattern; `GetFileName*` that also split on `\`). Applied in: every user/title space path in `Storage4` (`FullPath`), `Storage4.GetFiles` patterns, `KoduContentManager` (game's `ContentManager`, resolves the `.xnb` path), the `File.Copy` calls in `InGameLoadSave` deep copy, `Print.cs`, and the `Path.GetFileName*` calls on `\`-built names (`XmlWorldData`, `XmlDataHelper`, `LevelPackage`, `CardSpace`, `Localizer`). On Windows all of these are no-ops. Left alone: XACT bank paths (`Audio.cs`, built with `Path.Combine`, casing matches the disk), debug-only writers (`ImportDebug.txt`, `LocalesDebug.txt`, `Analyses/WriteToFile`), `LoadLevelMenu` export name check (`ExportsPath + fileName`, relative to the working directory: an original bug, harmless). Not done: no directory listing cache (a miss lists the parent directory each time; fine unless profiling says otherwise). *Original text:* About 1250 string literals in about 180 files contain `\` path separators (`@"Content\Xml\..."`, `@"SavedGames\Boku\Player1"`, `+ @"\..."`), plus asset names passed to `ContentManager` (`Content\Textures\...`). On Linux/macOS `\` is a normal file name character. Least invasive fix: normalize in the few choke points (`Storage4` open/exists/enumerate, `BokuGame.Load<T>`, `LevelPackage`, `XmlDataHelper`) with `Replace('\\', Path.DirectorySeparatorChar)` rather than editing every literal; then grep for `File.`/`Directory.`/`new FileStream` calls that bypass them.
3. **Case-sensitive file systems** (Linux always, macOS sometimes). Content and XML names mix cases (`sound bank.xsb` vs `Sound Bank.xsb`, `.WAV`, `.Dds`/`.dds`, level GUID file names). Options: a case-insensitive lookup fallback in the same choke points (one directory listing cache), or lower-case the whole output at content build time and normalize names in code. Bank names in `Audio.cs` already use the on-disk casing.
4. **Done (Phase 8):** `PlatformServices.DefaultUserFolder` (Windows: `Documents\SavedGames\Boku\Player1`, unchanged; Linux: `$XDG_DATA_HOME/Kodu`, default `~/.local/share/Kodu`; macOS: `~/Library/Application Support/Kodu`), used by `Storage4.Init`/`ResetUserOverrideLocation`, `DebugLog` and `PortLog`. `Analyses/WriteToFile` (analytics, dev only) still writes to `Personal\analytics`. *Original text:* `Storage4`, `DebugLog`, `PortLog`, `WriteToFile` use `SpecialFolder.Personal` + `SavedGames\Boku\Player1` (D6). On Linux `Personal` is `$HOME`; use `$XDG_DATA_HOME/Kodu` (`~/.local/share/Kodu`) and `~/Library/Application Support/Kodu` on macOS, keeping the Windows path unchanged. Put the choice behind `PlatformServices`.
5. **Done (Linux, 2026-11-29), see §8:** ~~Content build needs Windows.~~ The effect build uses `fxc`/D3DCompiler (MonoGame's effect compiler, and `D3D9ConstantTable` compiles a second time), and the 102 fallback models come from `KoduOriginalCompiled`. Plan: build content on Windows and ship the output folder; the game itself only needs the built `.xnb`/raw files. Building on Linux would need MonoGame's Wine setup for effects.

**Need a Linux/macOS implementation (game runs, feature missing)**
6. **Done (Phase 8):** the non-Windows `NullPlatformClipboard` uses `SDL_Get/SetClipboardText` through `SdlNative`, with the in-process copy as fallback (SDL's clipboard needs the video subsystem). Windows keeps the Win32 clipboard. *Original text:* `NullPlatformClipboard` keeps text inside the process only. SDL has `SDL_GetClipboardText`/`SDL_SetClipboardText` (same SDL2 that MonoGame loads); a common SDL implementation could even replace the Win32 one.
7. **Done (Phase 8):** the non-Windows `PortablePlatformDialogs.ShowMessage` (was `NullPlatformDialogs`) logs to `PortLog` and shows `SDL_ShowSimpleMessageBox` (parented to the game window once it exists). Windows keeps `MessageBoxW`. *Original text:* `NullPlatformDialogs.ShowMessage` only writes to `Debug`. `SDL_ShowSimpleMessageBox` works everywhere; the crash dialog in `Program.cs` goes through the same call.
8. **Done (Phase 8):** `Platform/Common/UnixFileDialogs.cs`, used by the non-Windows `PortablePlatformDialogs` (renamed from `NullPlatformDialogs`). Linux runs `zenity` or `kdialog` (kdialog first when `XDG_CURRENT_DESKTOP` contains KDE; neither installed → a message box asks the player to install one), macOS runs `osascript` (`choose file` with multiple selections, `choose file name`, which confirms overwrites itself). Filters: WinForms form parsed; zenity gets case-insensitive globs (`*.[kK][oO][dD][uU]2`), kdialog the patterns plus lower case, macOS the extensions. zenity 3.x gets `--confirm-overwrite`, zenity 4 confirms by itself. The Windows-style start folder `c:/My Documents/Kodu` falls back to the home folder. Blocks the game loop while open, like comdlg32. Not run here (no Linux/macOS); Windows still uses comdlg32 (import dialog checked). Not done: xdg-desktop-portal (needed only inside a Flatpak sandbox). *Original text:* (import from desktop, export `.Kodu2`): null on other platforms, so those menu items do nothing. Options: xdg-desktop-portal / `zenity` on Linux, `NSOpenPanel` via a small native shim on macOS, or an in-game file browser.
9. **Machine identity:** works (`FileMachineIdentity`, random GUID in the user folder). Status: done.
10. **Touch:** SDL finger events work in principle (`SdlTouch` is not Windows-specific), but `MaxTouchPoints` is 0 off Windows, so `TouchAvailable` is false (only affects the title screen notice). Use `SDL_GetNumTouchDevices` after the first touch, or accept.
11. **Mouse buttons swapped:** Windows only; elsewhere false. Accept.
12. **IME/dead keys:** SDL `TextInput` works on all three; composition display is missing everywhere (§6).

**Probably fine, check on first run**
13. **Done (Phase 8):** `Platform/Common/SdlNative.cs` resolves every SDL call (window flags/maximize, clipboard, message box, and `SdlTouch`'s `SDL_AddEventWatch`) from MonoGame's own handle with `NativeLibrary.TryGetExport` and unmanaged function pointers; the `DllImport("SDL2")` class in `KoduGame.cs` is gone. Same SDL2.dll on Windows (full screen toggle and touch hook checked). *Original text:* use `DllImport("SDL2")`. MonoGame ships `libSDL2-2.0.so.0` (Linux) and `libSDL2-2.0.0.dylib` (macOS), which the default probing may not find under the name `SDL2`. Safer: resolve the functions from the same handle `SdlTouch` gets (`Sdl.NativeLibrary`) with `NativeLibrary.GetExport`.
14. **XACT audio:** the MonoGame XACT runtime is shared code over OpenAL, so the banks should load; the in-memory streaming bank and the patched `Sound Bank.xsb` are platform-neutral. Bank file name casing must match (item 3).
15. **OpenGL version:** macOS caps at GL 4.1 core / deprecated GL; MonoGame DesktopGL handles it, but the MGFX patcher's GLSL output has only been tested on an NVIDIA Windows driver. Mesa drivers are stricter about uniform/attribute declarations; test the effects first (`tools/ContentCheck`, then the main menu).
16. **SpriteFonts:** baked into `.xnb`, no runtime font needed. Building them needs the Windows fonts (R8).
17. **`System.Management`** (WMI) is only reached through `WindowsMachineIdentity`; the package can stay referenced (it throws only when called on Windows-only APIs). `System.IO.Packaging`, `System.Configuration.ConfigurationManager` are cross-platform.
18. **Done (Phase 8):** off Windows a second instance logs and exits; the zombie-kill branch runs on Windows only. *Original text:* `Mutex @"Local\Boku"` works on .NET everywhere (`Local\` prefix is accepted). But `Process.MainWindowHandle` is always 0 off Windows, so the zombie detection would treat a running second instance as hung and **kill it**. Guard that branch with `OperatingSystem.IsWindows()` (or just refuse to start a second instance) before the first Linux run.
19. **App packaging:** `WinExe`/`Icon.ico`/`app.manifest` are Windows bits; a Linux/macOS build needs `dotnet publish -r linux-x64|osx-arm64 --self-contained` and, on macOS, an `.app` bundle.

**Suggested order for a Linux phase:** ~~18 → 13 → 4 → 2/3 (one choke-point pass) → 6/7 (SDL)~~ (done) → ~~1 (text, the big one)~~ (done) → ~~8~~ (done) → the rest.

## 8. Linux run (Phase 8, 2026-11-29)
Machine: CachyOS (Arch), Hyprland (Wayland; SDL2 uses XWayland), AMD RX 6600 with Mesa radeonsi, .NET SDK 8/9/10, Wine with MonoGame's `mgfxc` prefix (`MGFXC_WINE_PATH=~/.winemonogame`). Fixes:
1. **LFS files with upper-case extensions were checked out as pointer text** (65 files: `.DDS`, `.Dds`, `.PNG`, `.BMP`, `.Bmp`, `.TGA`, `.Tga`): git matches `.gitattributes` case-sensitively on Linux (Windows has `core.ignorecase`). The patterns are now case-insensitive globs (`*.[dD][dD][sS]`). Existing Linux clones: `git lfs pull` (or `git lfs checkout`) after pulling the change.
2. **SpriteFonts on Linux:** MonoGame's `FontDescriptionProcessor` asks `fc-match '<FontName>:style=<Style>'` and rejects any other family, so Arial/Calibri/Consolas/Segoe UI fail. `tools/Stage-BuildFonts.sh` (run by the `KoduStageBuildFonts` target in `Boku.csproj`, Linux only) builds `Boku/obj/buildfonts/`: symlinks to the real font if installed, else a substitute (Arial → Liberation Sans/Arimo, Calibri → Carlito, both metric-compatible; Consolas → Inconsolata/Liberation Mono; Segoe UI → Selawik/Open Sans/Noto Sans), plus a `fonts.conf` that renames the substitute's family at scan time and its own cache dir. mgcb runs with `FONTCONFIG_FILE` set through MonoGame's `_Command` property (**fragile against a MonoGame upgrade**: it is the builder task's internal override hook). Regular and Bold faces are both staged, so the Bold spritefonts get the real bold face. The baked glyphs differ from the Windows build (different font files); metric-compatible substitutes keep the layout. `BRLNSDB.TTF` was renamed `BRLNSDB.ttf` (MonoGame only probes lower-case extensions next to the spritefont).
3. **Shader include case:** `#include "Skin.fx"` → `"skin.fx"` in `Standard.fx`, `Distort.fx` (both sets) and `Surface.fx` (`// PORT:`). No other include mismatches.
4. **MSAA:** with `PreferMultiSampling` MonoGame asks SDL for a 32-sample GL context; Mesa refuses (device creation fails with an NRE in `GL.LoadExtensions`), Windows drivers round down. `KoduGame` caps `MultiSampleCount` at 8 off Windows (`PreparingDeviceSettings`). Also `PortablePlatformDialogs.ShowMessage` no longer throws when the crash report comes after the `Game` was disposed (`Game.Window` NRE).
5. **Crash on the first typed letter** (user report): `KeyboardInput.KeyToChar` and `Input/KeyboardCommand` read `Console.CapsLock`/`Console.NumberLock`, which throw `PlatformNotSupportedException` off Windows. They now go through `Platform/Common/LockKeys.cs` (Windows: the Console calls as before; elsewhere MonoGame's `KeyboardState.CapsLock`/`NumLock`). The crash then caused a second one: `Program.Main`'s `using` disposes the `KoduGame` before the crash handler runs, `OnExiting` is skipped, and the mouse sampling thread hit an NRE in `Game.IsActive` (unhandled on a worker thread, so the report never showed). `KoduGame.Dispose` now stops the mouse thread too. Not verified with real key presses here (no input injection tool on this Hyprland); the user should type a name in the sign-in dialog, with and without Caps Lock.
Not changed: the effect build (incl. `D3D9ConstantTable`'s second compile) works unchanged under Wine; the 102 prebuilt model `.xnb` are in the repo (D8), so `KoduOriginalCompiled` is not needed.
