// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Diagnostics;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: the MonoGame host. Replaces MainForm + XNAControl + GraphicsDeviceControl + GraphicsDeviceService.
    /// Kodu does not use the Game update/draw split: BokuGame.DoFrame() does both, once per tick,
    /// exactly like XNAControl.Draw() did. BokuGame itself is not a Game subclass and stays as it was.
    /// </summary>
    public class KoduGame : Game, IHostWindow
    {
        public static KoduGame Instance;

        /// <summary>The (single) ContentManager. Asset names keep their original "Content\..." prefix, so the root is "".</summary>
        public static ContentManager ContentManager { get { return Instance.Content; } }

        GraphicsDeviceManager graphics;
        bool bokuGameInitialized = false;
        bool topMost = false;
        KeyboardState prevKeys;

        public KoduGame()
        {
            Instance = this;

            graphics = new GraphicsDeviceManager(this);

            // PORT: D1 - the device is always HiDef (Reach/HiDef detection is meaningless on GL). The Reach
            // preference only picks Kodu's own Reach paths, see Initialize.
            graphics.GraphicsProfile = GraphicsProfile.HiDef;
            graphics.PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8;
            graphics.PreferredBackBufferFormat = SurfaceFormat.Color;
            graphics.SynchronizeWithVerticalRetrace = BokuSettings.Settings.Vsync;
            graphics.PreferMultiSampling = BokuSettings.Settings.AntiAlias;

            // PORT: XNA ran on D3D9, where pixel centres sit half a pixel off GL's. Kodu's screen-space code
            // compensates by hand ("magical half pixel offset" in ScreenSpaceQuad, HelpOverlay, ...), and its
            // filters assume it. Without D3D9 emulation the full-screen passes were shifted by half a
            // pixel: a black/darkened last column and row, and a grey line with post effects on.
            graphics.PreferHalfPixelOffset = true;

            // PORT: the original hooked PreparingDeviceSettings (BokuGame.PreparingDeviceSettingsHandler) to
            // keep the back buffer's contents when switching render targets. Without it MonoGame uses
            // DiscardContents and clears the window to black on every SetRenderTarget(null) in mid-frame,
            // e.g. when a hover label is rendered into a texture (black flash on the toolbar icons).
            graphics.PreparingDeviceSettings += (sender, e) =>
            {
                e.GraphicsDeviceInformation.PresentationParameters.RenderTargetUsage = RenderTargetUsage.PlatformContents;

                // PORT: with PreferMultiSampling MonoGame asks SDL for a 32-sample GL context. The original asked for 4
                // (GraphicsDeviceService: MultiSampleCount = 4 with AntiAlias on). Mesa refuses 32 and device creation
                // fails (NRE in GL.LoadExtensions); a driver that grants 16 or 32 makes every back buffer pass (the
                // post-effect composite, all UI) and the present resolve several times more expensive. Use 4 everywhere.
                var pp = e.GraphicsDeviceInformation.PresentationParameters;
                if (pp.MultiSampleCount > 4)
                    pp.MultiSampleCount = 4;
            };

            // 800x600 is our minimum allowable size.
            graphics.PreferredBackBufferWidth = Math.Max(800, BokuSettings.Settings.ResolutionX);
            graphics.PreferredBackBufferHeight = Math.Max(600, BokuSettings.Settings.ResolutionY);
            graphics.HardwareModeSwitch = false;    // borderless full screen, like the original's maximized borderless form.

            // PORT: the original's InitializeComponent (BokuGame.Designer.cs) always started windowed, and nothing
            // read the FullScreen setting any more. Start in (borderless) full screen when the setting (or /F) asks for it.
            graphics.IsFullScreen = BokuSettings.Settings.FullScreen;

            // PORT (Linux): under gamescope a windowed start shows the saved window size scaled/letterboxed into
            // gamescope's output. Start in (borderless) full screen there, which takes gamescope's own
            // resolution (-w/-h). Alt+Enter still toggles it.
            if (PlatformServices.IsRunningInGamescope)
            {
                PortLog.Write("gamescope detected: starting full screen");
                graphics.IsFullScreen = true;
            }

            Window.AllowUserResizing = true;
            IsMouseVisible = true;
            IsFixedTimeStep = false;

            // PORT: case-insensitive asset lookup off Windows (stock behaviour on Windows).
            Content = new KoduContentManager(Services, string.Empty);
        }

        protected override void Initialize()
        {
            base.Initialize();   // creates the GraphicsDevice

            PortLog.Write("GraphicsDevice: " + GraphicsDevice.Adapter.Description + ", profile " + GraphicsDevice.GraphicsProfile
                + ", back buffer " + GraphicsDevice.PresentationParameters.RenderTargetUsage
                + ", MSAA " + GraphicsDevice.PresentationParameters.MultiSampleCount
                + ", SDL video driver " + SdlNative.CurrentVideoDriver());

            BokuGame.hwSupportsReach = true;
            BokuGame.hwSupportsHiDef = true;
            // PORT: as BokuGame.InitializeComponent did: HiDef unless the user prefers Reach ("Graphics Quality:
            // Standard" in BokuSettings). The device stays on the HiDef profile (D1); only Kodu's own Reach paths
            // (Reach shaders, simpler terrain, no post effects) are selected. BokuSettings.Settings already applied
            // ConstrainToReach when PreferReach is set.
            BokuGame.hidef = !BokuSettings.Settings.PreferReach;
            PortLog.Write("Graphics quality: " + (BokuGame.hidef ? "HiDef" : "Reach (PreferReach)"));

            ShowLoadingScreen();

            BokuGame game = new BokuGame();
            BokuGame.bokuGame.Initialize();
            BokuGame.bokuGame.LoadContent();
            BokuGame.bokuGame.BeginRun();

            bokuGameInitialized = true;
            prevKeys = Keyboard.GetState();
        }

        /// <summary>Grab the Loading texture so we don't show a blank screen. Not fatal if the content is not there yet.</summary>
        void ShowLoadingScreen()
        {
            try
            {
                Texture2D loadingTexture = Content.Load<Texture2D>(@"Content\Textures\Loading");
                GraphicsDevice.Clear(Color.Black);
                Vector2 screenSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
                Vector2 backgroundSize = new Vector2(loadingTexture.Width, loadingTexture.Height);
                using (SpriteBatch batch = new SpriteBatch(GraphicsDevice))
                {
                    batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied);
                    Vector2 position = (screenSize - backgroundSize) / 2.0f;
                    position.X = (int)position.X;
                    position.Y = (int)position.Y;
                    batch.Draw(loadingTexture, position, Color.White);
                    batch.End();
                }
                GraphicsDevice.Present();
            }
            catch (Exception e)
            {
                PortLog.Write("Loading screen skipped", e);
            }
        }

        protected override void Update(GameTime gameTime)
        {
            // Alt+Enter toggles full screen (this used to be MainForm_KeyDown).
            KeyboardState keys = Keyboard.GetState();
            bool alt = keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt);
            if (alt && keys.IsKeyDown(Keys.Enter) && !prevKeys.IsKeyDown(Keys.Enter))
            {
                ToggleFullScreen();
            }
            prevKeys = keys;

            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            // Wraps BokuGame.Update and Draw.
            if (bokuGameInitialized)
            {
                double t0 = perfLog ? perfClock.Elapsed.TotalMilliseconds : 0;
                BokuGame.bokuGame.DoFrame();
                if (perfLog)
                    perfGameTime += perfClock.Elapsed.TotalMilliseconds - t0;
            }
            base.Draw(gameTime);

            if (perfLog)
            {
                LogFrameRate();
            }
        }

        // PORT: KODU_PERF_LOG=1 writes the frame rate and the worst frame time to Log.txt every 2 seconds
        // (for comparing performance between drivers/changes; off by default).
        static readonly bool perfLog = Environment.GetEnvironmentVariable("KODU_PERF_LOG") == "1";
        readonly Stopwatch perfClock = Stopwatch.StartNew();
        double perfLastTime = 0;
        double perfLastCpu = 0;
        double perfGameTime = 0;    // time inside BokuGame.DoFrame (update + draw calls, without Present)
        double perfLastFrame = 0;
        double perfWorstFrame = 0;
        int perfFrames = 0;

        void LogFrameRate()
        {
            double now = perfClock.Elapsed.TotalMilliseconds;
            perfWorstFrame = Math.Max(perfWorstFrame, now - perfLastFrame);
            perfLastFrame = now;
            perfFrames++;
            if (now - perfLastTime >= 2000.0)
            {
                double fps = perfFrames * 1000.0 / (now - perfLastTime);
                // Process CPU time (all threads, including the GL driver's) per frame and as a share of one core:
                // steadier than fps for comparing CPU-side changes when the frame is present/GPU bound.
                double cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds;
                double cpuDelta = cpu - perfLastCpu;
                PortLog.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Perf: {0:F1} fps, avg {1:F2} ms, worst {2:F2} ms, game {5:F3} ms/frame, cpu {3:F2} ms/frame ({4:F0}% of a core)",
                    fps, 1000.0 / fps, perfWorstFrame, cpuDelta / perfFrames, 100.0 * cpuDelta / (now - perfLastTime), perfGameTime / perfFrames));
                perfGameTime = 0;
                perfLastCpu = cpu;
                perfLastTime = now;
                perfFrames = 0;
                perfWorstFrame = 0;
            }
        }

        // PORT: an exception escaping Run() skips OnExiting, and the using block in Program.Main disposes the
        // game before the crash handler runs. The mouse sampling thread then hit an NRE in Game.IsActive
        // (second crash, while the report was shown). Stop it before the platform goes away.
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { Boku.Common.MouseInput.StopMouseWorkerThread(); } catch (Exception) { }
            }
            base.Dispose(disposing);
        }

        protected override void OnExiting(object sender, ExitingEventArgs args)
        {
            try
            {
                if (BokuGame.bokuGame != null)
                {
                    BokuGame.bokuGame.EndRun();
                }
                Boku.Common.MouseInput.StopMouseWorkerThread();
            }
            catch (Exception e)
            {
                PortLog.Write("OnExiting", e);
            }
            base.OnExiting(sender, args);
        }

        #region IHostWindow

        public string Title
        {
            get { return Window.Title; }
            set { Window.Title = value; }
        }

        public bool IsFocused { get { return IsActive; } }

        public int ClientWidth { get { return Window.ClientBounds.Width; } }
        public int ClientHeight { get { return Window.ClientBounds.Height; } }
        public Point Location { get { return Window.Position; } }

        // PORT: no always-on-top in MonoGame. Only TitleScreen used it to pull the window to the front.
        public bool TopMost { get { return topMost; } set { topMost = value; } }

        public bool IsFullScreen { get { return graphics.IsFullScreen; } }

        public void ToggleFullScreen()
        {
            // PORT: MonoGame (SdlGameWindow.EndScreenDeviceChange) leaves borderless full screen by
            // clearing SDL's full screen flag, which brings back a window still flagged maximized,
            // and then forces it to the old back buffer size. The result was a small window in the
            // corner with the "restore" caption button. Remember whether the window was maximized
            // and maximize it again properly.
            bool leaving = graphics.IsFullScreen;
            if (!leaving)
            {
                maximizedBeforeFullScreen = SdlNative.IsMaximized(Window.Handle);
            }

            graphics.ToggleFullScreen();

            if (leaving && maximizedBeforeFullScreen)
            {
                SdlNative.Maximize(Window.Handle);
            }
        }
        bool maximizedBeforeFullScreen = false;

        public void RequestExit()
        {
            Exit();
        }

        #endregion
    }
}
