// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

//#define IMPORT_DEBUG

#define USE_UNDO_STACK

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Net;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Storage;

using Boku.Audio;
using Boku.Base;
using Boku.Common;
using Boku.Common.Sharing;
using Boku.Common.TutorialSystem;
using Boku.Common.Xml;
using Boku.Fx;
using Boku.Input;
using Boku.SimWorld;
using Boku.UI;
using Boku.UI2D;

using BokuShared.Wire;

namespace Boku
{
    /// <summary>
    /// This represents the main menu of the game
    /// It is the first screen you see after the title
    /// </summary>
    public class MainMenu : GameObject, INeedsDeviceReset
    {
        public static MainMenu Instance = null;
        public static string KoduGameLabUrl
        {
            get
            {
                return "https://www.kodugamelab.com?ref=client";
            }
        }

        // If set, then jump directly into this level at startup.
        public static string StartupWorldFilename;

        public NewWorldDialog newWorldDialog;

        public class Shared : INeedsDeviceReset
        {
            public Camera camera = new PerspectiveUICamera();
            public Camera bokuCamera = new SimCamera();

            public BokuGreeter boku = null;
            public Texture2D backgroundTexture = null;
            //public Texture2D jplTexture = null;            
            public Texture2D blueArrowTexture = null;
            public Boku.Base.GameTimer timer = null;

            public Button signOutButton = null;

            public Matrix worldMatrix = Matrix.Identity;

            public ModularMenu menu = null;

            public OptionsMenu optionsMenu = null;

            public bool waitingForStorage = false;  // Used w/ trial mode to not display menu.

            public string screenUrl = @"www.KoduGameLab.com";
            public AABB2D urlBox = new AABB2D();
            public TextBlob textBlob = null;

            // c'tor
            public Shared(MainMenu parent)
            {
                // Set up the options menu.
                optionsMenu = new OptionsMenu();

                // Rover greeter used for JPL builds which are not deprecated.  May
                //boku = ActorManager.GetActor("RoverGreeter").CreateNewInstance() as BokuGreeter;
                boku = ActorManager.GetActor("BokuGreeter").CreateNewInstance() as BokuGreeter;
                boku.SetColor(Classification.Colors.White);

                bokuCamera.NearClip = 0.1f;
                bokuCamera.FarClip = 20.0f;
                // These are the values for the model when its translation off the ground has been thrown away (and added back via constant)
                bokuCamera.From = 1.3f * new Vector3(1.5f, 0.3f, 0.5f);
                bokuCamera.At = new Vector3(0.0f, -0.5f, 0.0f);
                // These are the values for a "correct" model - that is raised off the ground in Max and whose translation is intact
                // bokuCamera.From = new Vector3(1.5f, 0.3f, 1.4f);
                // bokuCamera.At = new Vector3(0.0f, -0.5f, 0.7f);

                // Move camera to look at menu from an angle.
                //camera.From = 0.9f * camera.From;
                camera.At = new Vector3(-0.6f, 0, 0);
                Matrix foo = Matrix.CreateRotationY(-0.3f) * Matrix.CreateTranslation(new Vector3(1.0f, 0.0f, -2.0f));
                camera.At = Vector3.Transform(camera.At, foo);
                camera.From = Vector3.Transform(camera.From, foo);

                // We'll be using a 1280x720 rendertarget for all rendering.
                camera.Resolution = new Point(1280, 720);
                bokuCamera.Resolution = new Point(1280, 720);

                timer = new Boku.Base.GameTimer(Boku.Base.GameTimer.ClockType.WallClock, 3.1415927);
                timer.TimerElapsed += ChangeExpression;

                // Create text elements.
                // Start with a blob of common parameters.
                UIGridElement.ParamBlob blob = new UIGridElement.ParamBlob();
                blob.width = 3.4f;
                blob.height = 0.5f;
                blob.edgeSize = 0.06f;
                blob.Font = UI2D.Shared.GetGameFont24Bold;
                blob.textColor = Color.White;
                blob.dropShadowColor = Color.Black;
                blob.useDropShadow = true;
                blob.invertDropShadow = true;
                blob.unselectedColor = new Color(new Vector3(4, 100, 90) / 255.0f);
                blob.selectedColor = new Color(new Vector3(5, 180, 160) / 255.0f);
                blob.normalMapName = @"Slant0Smoothed5NormalMap";
                blob.justify = UIGrid2DTextElement.Justification.Left;

                menu = new ModularMenu(blob, null/*Strings.Localize("mainMenu.mainMenu")*/);
                menu.OnSelect = parent.OnSelect;
                menu.OnCancel = parent.OnCancel;
                menu.UseRtCoords = true;


                menu.AddText(Strings.Localize("mainMenu.new"));
                menu.AddText(Strings.Localize("mainMenu.play"));
                
                // Option to import .Kodu2 files from desktop.
                menu.AddText(Strings.Localize("mainMenu.import"));

                menu.AddText(Strings.Localize("mainMenu.options"));
                menu.AddText(Strings.Localize("mainMenu.help"));
                menu.AddText(Strings.Localize("mainMenu.exit"));

                menu.WorldMatrix = Matrix.CreateScale(0.9f, 1.0f, 1.0f);

                string signOutStr = Strings.Localize("textDialog.signOut");
                signOutButton = new Button( signOutStr, Color.White, null, UI2D.Shared.GetGameFont20);
                
                //Because this button has no texture and we can't set the width of the texture passed in explicitly. Just use the fixed size based on text size.
                UI2D.Shared.GetFont Font = UI2D.Shared.GetGameFont20;
                Vector2 size = (null != Font) ? Font().MeasureString( signOutStr ) : new Vector2( 60.0f, 20.0f );
                signOutButton.FixedSize = size;
                signOutButton.UseFixedSize = true;

                textBlob = new TextBlob(UI2D.Shared.GetGameFont24, "", 340);

            }   // end of Shared c'tor

            private void ChangeExpression(Boku.Base.GameTimer timer)
            {
                int newFace = BokuGame.bokuGame.rnd.Next(6);
                switch (newFace)
                {
                    case 0:
                        boku.DisplayEmotionalState(Face.FaceState.Crazy, (float)(1.0 + BokuGame.bokuGame.rnd.NextDouble()));
                        break;
                    case 1:
                        boku.DisplayEmotionalState(Face.FaceState.Happy, (float)(1.0 + BokuGame.bokuGame.rnd.NextDouble()));
                        break;
                    case 2:
                        boku.DisplayEmotionalState(Face.FaceState.Mad, (float)(1.0 + BokuGame.bokuGame.rnd.NextDouble()));
                        break;
                    case 3:
                        boku.DisplayEmotionalState(Face.FaceState.Remember, (float)(1.0 + BokuGame.bokuGame.rnd.NextDouble()));
                        break;
                    case 4:
                        boku.DisplayEmotionalState(Face.FaceState.Sad, (float)(1.0 + BokuGame.bokuGame.rnd.NextDouble()));
                        break;
                    case 5:
                        boku.DisplayEmotionalState(Face.FaceState.Squint, (float)(1.0 + BokuGame.bokuGame.rnd.NextDouble()));
                        break;
                }

                timer.Reset(4.0 + 4.0 * BokuGame.bokuGame.rnd.NextDouble());
            }   // end of ChangeExpression()


            public void LoadContent(bool immediate)
            {
                if (backgroundTexture == null)
                {
                    backgroundTexture = BokuGame.Load<Texture2D>(BokuGame.Settings.MediaPath + @"Textures\MainMenuWidescreen");
                }

                if (blueArrowTexture == null)
                {
                    blueArrowTexture = BokuGame.Load<Texture2D>(BokuGame.Settings.MediaPath + @"Textures\GridElements\BlueArrow");
                }

                BokuGame.Load(boku, immediate);
                BokuGame.Load(menu, immediate);
                BokuGame.Load(optionsMenu, immediate);
            }   // end of MainMenu Shared LoadContent()

            public void InitDeviceResources(GraphicsDevice device)
            {
                optionsMenu.InitDeviceResources(device);
            }

            public void UnloadContent()
            {
                BokuGame.Release(ref backgroundTexture);
                BokuGame.Release(ref blueArrowTexture);

                BokuGame.Unload(boku);
                BokuGame.Unload(menu);
                BokuGame.Unload(optionsMenu);
            }   // end of MainMenu Shared UnloadContent()

            /// <summary>
            /// Recreate render targets
            /// </summary>
            /// <param name="graphics"></param>
            public void DeviceReset(GraphicsDevice device)
            {
                BokuGame.DeviceReset(boku, device);
                BokuGame.DeviceReset(menu, device);
                BokuGame.DeviceReset(optionsMenu, device);
            }

        }   // end of class Shared

        protected class UpdateObj : UpdateObject
        {
            private MainMenu parent = null;
            private Shared shared = null;

#if DEBUG
            private string TrialModeLevelName = "fd144670-3d81-4d42-8653-10f4a0192565.Xml";
#endif

            public UpdateObj(MainMenu parent, Shared shared)
            {
                this.parent = parent;
                this.shared = shared;

#if DEBUG
                Debug.Assert(Storage4.FileExists(BokuGame.Settings.MediaPath + BokuGame.BuiltInWorldsPath + TrialModeLevelName, StorageSource.TitleSpace), "Trial mode level does not exist");
#endif
            }

            public override void Update()
            {
                shared.timer.Update();

                // Keep Kodu animating even if a dialog is active.
                shared.boku.UpdateFace();
                shared.boku.UpdateAnimations();

                if (AuthUI.IsModalActive)
                {
                    return;
                }

                if (parent.newWorldDialog.Active)
                {
                    parent.newWorldDialog.Update();
                    return;
                }

                // If not modal, always show status.
                AuthUI.ShowStatusDialog();

                // Don't do anything else until the user reads and dismisses the dialogs.
                if (parent.exitingKodu)
                {
                    return;
                }

                // Update the options menu.  Do this first so that if it is active it can steal input.
                shared.optionsMenu.Update();

                // Main menu should always be active.
                shared.menu.Active = true;

                // If OptionsMenu is active, don't look at input.  This is a problem for touch input
                // which doesn't support any kind of "ClearAllWasPressedState" functionality.
                if (!shared.optionsMenu.Active)
                {

                    // Check for click on signOut tile or url.
                    if (MouseInput.Left.WasPressed || Actions.Select.WasPressed || TouchInput.WasTouched )
                    {
                        TouchContact touch = TouchInput.GetOldestTouch();
                        if (touch != null)
                        {
                            touch.position = ScreenWarp.ScreenToRT(touch.position);
                        }
                        Vector2 mouseHit = MouseInput.GetMouseInRtCoords();

                        // url is in rt coords.
                        if (shared.urlBox.Contains(mouseHit) ||
                            (null != touch && shared.urlBox.Contains(touch.position)))
                        {

                            Boku.Platform.PlatformServices.OpenUrl(KoduGameLabUrl);   // PORT: Process.Start(url) throws on .NET 5+
                            MouseInput.Left.ClearAllWasPressedState();
                        }

                    }

                    // Enable resume option if we have something to resume to.
                    if (InGame.UnDoStack.HaveResume() && (shared.menu.Item(0) != Strings.Localize("mainMenu.resume")))
                    {
                        shared.menu.InsertText(Strings.Localize("mainMenu.resume"), 0);
                    }

                    if (!UpdateNonMenuItems())
                    {
                        // JW - Only update the menu and process input if the interactive non-menu
                        // items didn't already handle the input.
                        int curIndex = shared.menu.CurIndex;
                        shared.menu.Update(shared.camera, ref shared.worldMatrix);
                        int newIndex = shared.menu.CurIndex;

                        // If the user made a menu change, have boku glance over.
                        if (curIndex != newIndex)
                        {
                            shared.boku.DirectGaze(new Vector3(0.2f, -0.4f, 0.08f - 0.05f * newIndex), 0.5f);
                        }
                    }
                }

                if (Actions.MiniHub.WasPressed && InGame.XmlWorldData != null)
                {
                    parent.Deactivate();
                    InGame.inGame.SwitchToMiniHub();
                    return;
                }

#if IMPORT_DEBUG
                if (!string.IsNullOrEmpty(StartupWorldFilename))
                {
                    LevelPackage.DebugPrint("MainMenu");
                    LevelPackage.DebugPrint("    StartupWorldFilename : " + StartupWorldFilename);
                }
#endif
                // Jump into the startup world, if it was specified.
                if (!String.IsNullOrEmpty(StartupWorldFilename))
                {
                    if (Storage4.FileExists(StartupWorldFilename, StorageSource.All))
                    {
#if IMPORT_DEBUG
                        LevelPackage.DebugPrint("    level exists, trying to load and run");
#endif
                        if (BokuGame.bokuGame.inGame.LoadLevelAndRun(StartupWorldFilename, keepPersistentScores: false, newWorld: false, andRun: true))
                        {
#if IMPORT_DEBUG
                            LevelPackage.DebugPrint("    success on load and run");
#endif
                            parent.Deactivate();
                        }
#if IMPORT_DEBUG
                        else
                        {
                            LevelPackage.DebugPrint("    fail to load and run");
                        }
#endif
                        shared.waitingForStorage = false;
                    }
#if IMPORT_DEBUG
                    else
                    {
                        LevelPackage.DebugPrint("    level not found");
                    }
#endif

                    StartupWorldFilename = null;
                }
            }   // end of Update()

            private bool UpdateNonMenuItems()
            {
                bool inputHandled = false;

                // Check for click on signOut tile or url.
                if (MouseInput.Left.WasPressed || Actions.Select.WasPressed || TouchInput.WasTouched || TouchInput.WasLastReleased)
                {
                    TouchContact touch = TouchInput.GetOldestTouch();
                    Vector2 touchHit = new Vector2(-1, -1); // touch off screen if no touch was found

                    // url is in rt coords.
                    if (touch != null)
                    {
                        touchHit = ScreenWarp.ScreenToRT(touch.position);
                    }
                    Vector2 mouseHit = MouseInput.GetMouseInRtCoords();

                    if (shared.urlBox.Contains(mouseHit) || (shared.urlBox.Contains(touchHit) && TouchInput.WasLastReleased))
                    {

                        Boku.Platform.PlatformServices.OpenUrl(KoduGameLabUrl);   // PORT: Process.Start(url) throws on .NET 5+
                        MouseInput.Left.ClearAllWasPressedState();
                        inputHandled = true;
                    }
                }

                return inputHandled;
            }

            public override void Activate()
            {
                // Start showing the current, signed-in creator.
                AuthUI.ShowStatusDialog();
            }
            
            public override void Deactivate()
            {
                AuthUI.HideAllDialogs();
            }

        }   // end of class MainMenu UpdateObj  
        protected class RenderObj : RenderObject
        {
            private MainMenu parent;
            private Shared shared;
            private int skipFrames = 3; // Hack to allow us to skip a few frames to prevent ugliness for trial mode.

            public RenderObj(MainMenu parent, Shared shared)
            {
                this.parent = parent;
                this.shared = shared;
            }

            public float fVal = -10.0f;
            public override void Render(Camera camera)
            {
                GraphicsDevice device = BokuGame.bokuGame.GraphicsDevice;

                HelpOverlay.RefreshTexture();

                RenderTarget2D rt = UI2D.Shared.RenderTargetDepthStencil1280_720;
                Vector2 screenSize = BokuGame.ScreenSize;
                Vector2 rtSize = new Vector2(rt.Width, rt.Height);

                if (skipFrames > 0 || shared.waitingForStorage)
                {
                    InGame.Clear(Color.Black);
                    --skipFrames;
                    return;
                }
                // PORT: the original drew the whole menu, background included, into the 720p target and
                // stretched that to the window, so a high resolution background lost its detail. The
                // target now only holds the 2D overlay (url or dialogs) on a transparent background.
                InGame.SetRenderTarget(rt);

                // Clear the screen & z-buffer.
                InGame.Clear(Color.Transparent);

                ScreenSpaceQuad quad = ScreenSpaceQuad.GetInstance();

                bool showMenu = !parent.newWorldDialog.Active && !shared.optionsMenu.Active;

                Color textColor = new Color(21, 125, 178);

                if (parent.newWorldDialog.Active)
                {
                    // Hide the dialog if auth UI is active.  Just keeps things cleaner.
                    if (!AuthUI.IsModalActive)
                    {
                        // If options menu is active, render instead of main menu.
                        parent.newWorldDialog.Render(new Vector2(rt.Width, rt.Height));
                    }
                }
                else if (shared.optionsMenu.Active)
                {
                    // Hide the menu if auth UI is active.  Just keeps things cleaner.
                    if (!AuthUI.IsModalActive)
                    {
                        // If options menu is active, render instead of main menu.
                        shared.optionsMenu.Render();
                    }
                }
                else
                {
                    // Render url
                    SpriteBatch batch = UI2D.Shared.SpriteBatch;
                    UI2D.Shared.GetFont Font = UI2D.Shared.GetGameFont24;
                    Vector2 size = Font().MeasureString(shared.screenUrl);
                    Vector2 pos = new Vector2(rt.Width / 2 - size.X / 2, 586);
                    batch.Begin();
                    TextHelper.DrawString(Font, shared.screenUrl, pos, textColor);
                    batch.End();
                    shared.urlBox.Set(pos, pos + size);
                }

                InGame.RestoreRenderTarget();

                InGame.Clear(new Color(20, 20, 20));
                InGame.SetViewportToScreen();

                ScreenWarp.FitRtToScreen(rtSize);

                // PORT: background straight to the backbuffer at window resolution, overlay on top.
                quad.Render(shared.backgroundTexture, ScreenWarp.RenderPosition, ScreenWarp.RenderSize, @"TexturedNoAlpha");
                quad.Render(rt, ScreenWarp.RenderPosition, ScreenWarp.RenderSize, @"TexturedPreMultAlpha");

                if (showMenu)
                {
                    // PORT: menu and Boku also go straight to the backbuffer, in the area the 720p
                    // target is stretched to, so their cameras and the mouse coordinates still match.
                    Viewport screenViewport = device.Viewport;
                    device.Viewport = new Viewport(
                        screenViewport.X + (int)ScreenWarp.RenderPosition.X,
                        screenViewport.Y + (int)ScreenWarp.RenderPosition.Y,
                        (int)ScreenWarp.RenderSize.X,
                        (int)ScreenWarp.RenderSize.Y);

                    // Hide the menu if auth UI is active.  Just keeps things cleaner.
                    if (!AuthUI.IsModalActive)
                    {
                        // Render menu using local cameras.
                        ShaderGlobals.SetCamera(shared.camera);
                        shared.menu.WorldMatrix = Matrix.CreateTranslation(0.0f, -0.3f, 0.0f);
                        shared.menu.Render(shared.camera);
                    }

                    // Render Boku.
                    ShaderGlobals.SetCamera(shared.bokuCamera);
                    string oldRig = BokuGame.bokuGame.shaderGlobals.PushLightRig(ShaderGlobals.GreeterRigName);

                    // TODO (****) How to temporarily disable point lights???
                    // Do we really need to?
                    //Luz.SetToEffect(true); // disable scene point lights

                    // If using the RoverGreeter use these settings.
                    //shared.boku.Movement.Position = new Vector3(-0.0f, 0.25f, -0.5f);
                    //shared.boku.ReScale = 0.50f;
                    shared.boku.Movement.Position = new Vector3(0.0f, 0.0f, 0.0f);

                    fVal += 0.01f;

                    // Be sure to set the right camera so the env map looks correct.
                    ShaderGlobals.SetCamera(shared.bokuCamera);

                    shared.boku.RenderObject.Render(shared.bokuCamera);

                    // TODO (****) How to temporarily disable point lights???
                    //Luz.SetToEffect(false); // re-enable scene point lights
                    BokuGame.bokuGame.shaderGlobals.PopLightRig(oldRig);

                    device.Viewport = screenViewport;
                }

                // Hide overlay if auth UI is active.
                if (!AuthUI.IsModalActive)
                {
                    HelpOverlay.Render();
                }

                // Render text dialogs if being shown by OptionsMenu.
                // TODO (****) Need to get rid of rendering to RTs where possible.
                // TODO (****) Need to split OptionsMenu from MainMenu.
                if (shared.optionsMenu.Active)
                {
                    InGame.inGame.shared.smallTextDisplay.Render();
                    InGame.inGame.shared.scrollableTextDisplay.Render();
                }

            }   // end of Render()  
            
            public override void Activate()
            {
            }
            
            public override void Deactivate()
            {
            }

        }   // end of class MainMenu RenderObj     


        // List objects.
        public Shared shared = null;
        protected RenderObj renderObj = null;
        protected UpdateObj updateObj = null;

        private enum States
        {
            Inactive,
            Active,
        }


        private States state = States.Inactive;
        private States pendingState = States.Inactive;

        private CommandMap commandMap = new CommandMap("App.TitleMenu");   // Placeholder for stack.

        private bool exitingKodu = false;   // Flag set when the user chooses to exit Kodu 
                                            // from the above dialogs.  This flags allows us
                                            // to exit more cleanly.  Without it we flash the
                                            // storage selection dialog as we exit.

        #region Accessors

        public bool Active
        {
            get { return (state == States.Active); }
        }

        public bool OptionsActive
        {
            get { return shared.optionsMenu.Active; }
        }

        public Texture2D BackgroundTexture
        {
            get { return shared.backgroundTexture; }
        }

        public Button SignOutButton
        {
            get { return shared.signOutButton; }
        }

        #endregion

        // c'tor
        public MainMenu()
        {
            MainMenu.Instance = this;

            shared = new Shared(this);

            // Create the RenderObject and UpdateObject parts of this mode.
            updateObj = new UpdateObj(this, shared);
            renderObj = new RenderObj(this, shared);

            NewWorldDialog.OnAction OnSelectWorld = delegate(string level) 
            {
                // Deactivate main menu and go into editor with empty level.
                string levelFilename = Path.Combine(BokuGame.Settings.MediaPath, BokuGame.BuiltInWorldsPath, level + ".Xml");
                if (BokuGame.bokuGame.inGame.LoadLevelAndRun(levelFilename, keepPersistentScores: false, newWorld: true, andRun: false))
                {
                    Deactivate();
                    InGame.inGame.Activate();
                    InGame.inGame.CurrentUpdateMode = InGame.UpdateMode.ToolMenu;
                }
                else
                {
                    shared.menu.Active = true;
                }
            };
            NewWorldDialog.OnAction OnCancel = delegate(string level) 
            {
                shared.menu.Active = true;
            };
            newWorldDialog = new NewWorldDialog(OnSelectWorld, OnCancel);

        }   // end of MainMenu c'tor

        public void OnSelect(ModularMenu menu)
        {
            menu.Active = false;
            string cur = menu.CurString;

            // RESUME
            if (cur == Strings.Localize("mainMenu.resume"))
            {
                if (InGame.CurrentWorldId == Guid.Empty)
                {
                    if (InGame.UnDoStack.Resume())
                    {
                        Deactivate();

                        // Force resume to go into Edit mode.
                        InGame.inGame.CurrentUpdateMode = InGame.UpdateMode.MouseEdit;
                    }
                    else
                    {
                        //Debug.Assert(false, "Resume should not be enabled unless there is something to resume from");

                        // We had some error in trying to resume.  So, remove the resume
                        // option from the menu and soldier on.
                        shared.menu.DeleteText(Strings.Localize("mainMenu.resume"));
                        shared.menu.Active = true;
                        XmlOptionsData.LastAutoSave = -1;
                    }
                }
                else
                {
                    Deactivate();
                    // Just reactivate the existing game.
                    BokuGame.bokuGame.inGame.Activate();
                }
            }

            // NEW WORLD
            if (cur == Strings.Localize("mainMenu.new") || cur == "CREATE")
            {
                newWorldDialog.Active = true;
            }

            // PLAY
            if (cur == Strings.Localize("mainMenu.play") )
            {
                Deactivate();
                BokuGame.bokuGame.loadLevelMenu.LocalLevelMode = LoadLevelMenu.LocalLevelModes.General;
                BokuGame.bokuGame.loadLevelMenu.ReturnToMenu = LoadLevelMenu.ReturnTo.MainMenu;
                BokuGame.bokuGame.loadLevelMenu.Activate();
            }

            // IMPORT
            if (cur == Strings.Localize("mainMenu.import"))
            {
                // Note this also switches to the LoadLevelMenu if any worlds are imported.
                bool levelImported = PickImportFiles();
                if (levelImported)
                {
                    Deactivate();
                    // Switch to LoadLevelMenu which should also trigger a loading of the files in the Imports dir.
                    BokuGame.bokuGame.loadLevelMenu.LocalLevelMode = LoadLevelMenu.LocalLevelModes.General;
                    BokuGame.bokuGame.loadLevelMenu.ReturnToMenu = LoadLevelMenu.ReturnTo.MainMenu;
                    BokuGame.bokuGame.loadLevelMenu.Activate();
                }
                else
                {
                    menu.Active = true;
                }
            }

            // OPTIONS
            if (cur == Strings.Localize("mainMenu.options"))
            {
                // Reactivate the menu since we want it alive when the options menu comes back.
                // Need to do this before activating the options menu in order to keep the stacks correct.
                menu.Active = true;
                shared.optionsMenu.Activate();
            }

            // HELP
            if (cur == Strings.Localize("mainMenu.help"))
            {
                Deactivate();
                BokuGame.bokuGame.helpScreens.Activate();
            }

            // QUIT
            if (cur == Strings.Localize("mainMenu.exit"))
            {

                //GamePadInput.stopActiveInputTimer();

                //deactivate the menu on exit to stop the timer
                Deactivate();

                // Wave bye, bye.
                BokuGame.bokuGame.Exit();
            }
        }   // end of OnSelect

        private bool PickImportFiles()
        {
            bool levelsImported = false;

            // PORT: was a WinForms OpenFileDialog. Now goes through IPlatformDialogs.
            // PORT: old .Kodu (CAB) packages are no longer supported, so the filter is .Kodu2 only.
            string[] fullPaths = Boku.Platform.PlatformServices.Dialogs.ShowOpenFilesDialog(
                "Import Kodu Levels", "Kodu Levels|*.Kodu2", null);

            if (fullPaths != null)
            {
                // Copy the selected files to the imports folder.
                for(int i=0; i<fullPaths.Length; i++)
                {
                    if(File.Exists(fullPaths[i]))
                    {
                        string destFilename = Path.Combine(Storage4.UserLocation, LevelPackage.importsPath, Path.GetFileName(fullPaths[i]));
                        File.Copy(fullPaths[i], destFilename);

                        levelsImported = true;
                    }
                }
            }
            return levelsImported;
        }   // end of PickImportFiles()

        public void OnCancel(ModularMenu menu)
        {
            // Nothing to see here, move along.  Just be sure the menu remains active.
            menu.Active = true;

            // Make "Quit" the selected menu item.
            int quitIdx = menu.Index(Strings.Localize("mainMenu.exit"));
            if (quitIdx >= 0)
            {
                menu.CurIndex = quitIdx;
            }

        }   // end of MainMenu OnCancel()


        public override bool Refresh(List<UpdateObject> updateList, List<RenderObject> renderList)
        {
            bool result = false;

            if (state != pendingState)
            {
                if (pendingState == States.Active)
                {
                    updateList.Add(updateObj);
                    updateObj.Activate();
                    renderList.Add(renderObj);
                    renderObj.Activate();

                    shared.menu.Active = true;
                    shared.timer.Reset(BokuGame.bokuGame.rnd.NextDouble());
                }
                else
                {
                    shared.menu.Active = false;

                    renderObj.Deactivate();
                    renderList.Remove(renderObj);
                    updateObj.Deactivate();
                    updateList.Remove(updateObj);
                }

                state = pendingState;
            }

            return result;
        }   // end of MainMenu Refresh()

        override public void Activate()
        {
            if (state != States.Active)
            {
                // If we're in a tutorial and we get to the MainMenu, kill the tutorial.
                TutorialManager.Deactivate();

                // Do stack handling here.  If we do it in the update object we have no
                // clue which order things get pushed and popped and madness ensues.
                CommandStack.Push(commandMap);
                shared.menu.Active = true;

                pendingState = States.Active;
                BokuGame.objectListDirty = true;

                // Restore the default texture map for UI use.
                BokuGame.bokuGame.shaderGlobals.EnvTextureName = null;

                // Not persisting, make sure it's empty.
                XmlOptionsData.WebUserSecret = String.Empty;

                Foley.PlayMenuLoop();
            }
        }   // end of MainMenu Activate()

        override public void Deactivate()
        {
            if (state != States.Inactive)
            {
                // Do stack handling here.  If we do it in the update object we have no
                // clue which order things get pushed and popped and madness ensues.
                shared.menu.Active = false;
                CommandStack.Pop(commandMap);

                shared.menu.DeleteText(Strings.Localize("mainMenu.resume"));
                shared.menu.Active = false;

                // Just to be sure.
                shared.optionsMenu.Deactivate();

                pendingState = States.Inactive;
                BokuGame.objectListDirty = true;

                GamePadInput.IgnoreUntilReleased(Buttons.A);

                Foley.StopMenuLoop();
            }
        }   // end of MainMenu Deactivate()

        public void LoadContent(bool immediate)
        {
            BokuGame.Load(shared, immediate);
            BokuGame.Load(newWorldDialog, immediate);
        }   // end of MainMenu LoadContent()

        public void InitDeviceResources(GraphicsDevice device)
        {
        }

        public void UnloadContent()
        {
            BokuGame.Unload(shared);
            BokuGame.Unload(newWorldDialog);
        }   // end of MainMenu UnloadContent()

        /// <summary>
        /// Recreate render targets
        /// </summary>
        /// <param name="graphics"></param>
        public void DeviceReset(GraphicsDevice device)
        {
            BokuGame.DeviceReset(shared, device);
        }


    }   // end of class MainMenu

}   // end of namespace Boku
    

