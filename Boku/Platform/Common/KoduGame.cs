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

            // PORT: D1 - always HiDef. (Reach/HiDef detection is meaningless on GL.)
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
            };

            // 800x600 is our minimum allowable size.
            graphics.PreferredBackBufferWidth = Math.Max(800, BokuSettings.Settings.ResolutionX);
            graphics.PreferredBackBufferHeight = Math.Max(600, BokuSettings.Settings.ResolutionY);
            graphics.HardwareModeSwitch = false;    // borderless full screen, like the original's maximized borderless form.

            Window.AllowUserResizing = true;
            IsMouseVisible = true;
            IsFixedTimeStep = false;

            Content.RootDirectory = string.Empty;
        }

        protected override void Initialize()
        {
            base.Initialize();   // creates the GraphicsDevice

            PortLog.Write("GraphicsDevice: " + GraphicsDevice.Adapter.Description + ", profile " + GraphicsDevice.GraphicsProfile
                + ", back buffer " + GraphicsDevice.PresentationParameters.RenderTargetUsage
                + ", MSAA " + GraphicsDevice.PresentationParameters.MultiSampleCount);

            BokuGame.hwSupportsReach = true;
            BokuGame.hwSupportsHiDef = true;
            BokuGame.hidef = true;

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
                BokuGame.bokuGame.DoFrame();
            }
            base.Draw(gameTime);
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
                maximizedBeforeFullScreen = Sdl.IsMaximized(Window.Handle);
            }

            graphics.ToggleFullScreen();

            if (leaving && maximizedBeforeFullScreen)
            {
                Sdl.Maximize(Window.Handle);
            }
        }
        bool maximizedBeforeFullScreen = false;

        /// <summary>The few SDL2 calls MonoGame DesktopGL does not expose (SDL2 ships with it on every OS).</summary>
        static class Sdl
        {
            const string Lib = "SDL2";
            const uint WindowMaximized = 0x00000080;   // SDL_WINDOW_MAXIMIZED

            [System.Runtime.InteropServices.DllImport(Lib, CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
            static extern uint SDL_GetWindowFlags(IntPtr window);
            [System.Runtime.InteropServices.DllImport(Lib, CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
            static extern void SDL_RestoreWindow(IntPtr window);
            [System.Runtime.InteropServices.DllImport(Lib, CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
            static extern void SDL_MaximizeWindow(IntPtr window);

            public static bool IsMaximized(IntPtr window)
            {
                try { return (SDL_GetWindowFlags(window) & WindowMaximized) != 0; }
                catch (Exception e) { PortLog.Write("SDL_GetWindowFlags", e); return false; }
            }

            public static void Maximize(IntPtr window)
            {
                try
                {
                    // Restore first: the window still carries the maximized flag, so a plain
                    // SDL_MaximizeWindow would be ignored.
                    SDL_RestoreWindow(window);
                    SDL_MaximizeWindow(window);
                }
                catch (Exception e) { PortLog.Write("SDL_MaximizeWindow", e); }
            }
        }

        public void RequestExit()
        {
            Exit();
        }

        #endregion
    }
}
