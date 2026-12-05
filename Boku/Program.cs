// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

//#define IMPORT_DEBUG

#if EXTERNAL || true
# define GLOBAL_CATCH    // include the global exception handler.
# define GLOBAL_CATCH_PC
#endif

#if EXTERNAL
# define UPDATE_CHECK    // check for new version at startup.
#endif

//#define DISABLE_STUDIOK 

using System;
using System.Net;
using System.Threading;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Reflection;
using System.Xml.Serialization;
using BokuShared.Wire;
using System.Globalization;
using Boku.Platform;   // PORT: was System.Windows.Forms

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Storage;

using Boku.Analyses;
using Boku.Common;
using Boku.Common.Localization;
using Boku.Common.Sharing;
using Boku.Common.Xml;

using BokuShared;

namespace Boku
{
    static partial class Program2
    {
        public static Mutex InstanceMutex;

        public static Version ThisVersion;
        public static string CurrentKCodeVersion="10";  // Version of the KCode.
                                                        // 4 -> 5 : Add local variables and Squash.
                                                        // 5 -> 6 : New movement code.  Make missiles targetable.
                                                        // 6 -> 7 : Add Settings slider tiles as well as some settings as scores.
                                                        // 7 -> 8 : Add naming of characters and the ability to sense named characters.
                                                        // 8 -> 9 : Move linked level target from XmlWorldData to ReflexData.
                                                        // 9 -> 10 : Change terrain files from .Raw to .Map.

        public static CmdLine CmdLine;

        public static SiteOptions SiteOptions;

        public static bool bShowVersionWarning = false;

        static bool localizedFilesUpdated = false;
        static public void langCallback()
        {
            localizedFilesUpdated = true;
        }

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        // Must specify STA threading model to be allowed clipboard access.
        [STAThread]
        static public void Main(string[] args)
        {
#if GLOBAL_CATCH
            try
            {
#endif

                // PORT: register OS-specific services and start the log before anything else.
                PlatformServices.Init();
                PortLog.NewRun();
                PortLog.Write("Startup, version " + Assembly.GetExecutingAssembly().GetName().Version);
                PlatformServices.PrepareSdlVideo();   // PORT: native Wayland on Linux, see PORTING_NOTES §8 item 9

                ThisVersion = Assembly.GetExecutingAssembly().GetName().Version;

                // Fake command line args to test double-click to launch
                //args = new string[3] { args[0], @"/Import", @"C:\Users\scoy\My Documents\New World 3, by Stephen Coy.Kodu2" };

                CmdLine = new CmdLine(args);

                if (CmdLine.Exists("?") || CmdLine.Exists("HELP"))
                {
                    Boku.Platform.MessageBox.Show(
                        "  /FPS \t- display FPS\r\n" +
                        "  /F \t- full screen\r\n" +
                        "  /S \t- sync refresh\r\n" +
                        "  /W 1280 \t- width\r\n" +
                        "  /H 1024 \t- height\r\n" +
                        "  /EFFECTS \t- turn on depth of field and bloom effects\r\n" +
                        "  /NOEFFECTS \t- turn off depth of field and bloom effects\r\n" +
                        "  /NOAUDIO \t- turn off audio\r\n" +
                        "  /PATH <save folder> \t- override save folder\r\n" +
                        "  /IMPORT <filename> \t- unpack the kodu level package to your downloads area\r\n" +
                        "  /LOGON \t- ask player for username\r\n" +
                        "  /ANALYTICS \t- run analytics on game being loaded\r\n" +
                        "  /LOCALIZATION <language> \t- report localization information that is missing in the specified language.\r\n" +
                        "  /PIESIZE <int> \t- pie menu maximum size.\r\n" +
                        "  /TUTORIALDEBUG \t- show the tutorial debugging option in Options.\r\n" +   // PORT: new switch
                        "");

                    return;
                }

                {
                    // Initialize level import/export facility
                    // ====================================================
                    // This is done before preventing multiple instances
                    // so that if an import was specified on the command
                    // line then it will be moved to the imports folder,
                    // allowing the already running instance of Kodu to
                    // pick it up the next time the user enters the load
                    // level menu.
                    PortLog.Write("Storage4.Init");
                    Storage4.Init();
                    Storage4.StartupDir = AppContext.BaseDirectory.TrimEnd('\\', '/');   // PORT: was Application.StartupPath

                    // Note, we need to get the user override location before
                    // import otherwise we send the files to the wrong place.
                    // We don't need to do this for WinRT since we can't change
                    // the user location.
                    BokuSettings settings = BokuSettings.Settings;
                    if (!string.IsNullOrEmpty(settings.UserFolder))
                    {
                        Storage4.UserOverrideLocation = settings.UserFolder;
                    }

                    PortLog.Write("LevelPackage.Initialize");
                    if (!LevelPackage.Initialize(CmdLine))
                    {
                        // Must be bad folder.
                        return;
                    }

                    // Restore default state for now.
                    Storage4.ResetUserOverrideLocation();
                    // ====================================================
                }

                {
                    // Prevent multiple instances of Kodu
                    // ====================================================
                    PortLog.Write("Instance mutex");
                    bool instanceMutexCreated;
                    InstanceMutex = new Mutex(false, @"Local\Boku", out instanceMutexCreated);

                    // If we didn't create the shared mutex, then another
                    // instance of Boku already exists.
                    // PORT: Process.MainWindowHandle is always 0 off Windows, so the zombie check below would
                    // kill a healthy running instance. Elsewhere a second instance just exits.
                    if (!instanceMutexCreated && !OperatingSystem.IsWindows())
                    {
                        PortLog.Write("Another instance is running, exiting");
                        return;
                    }

                    if (!instanceMutexCreated)
                    {
                        // If we get here it's because there is already another version of Kodu
                        // running.  If the current process was launched in response to a 
                        // double-clicked .Kodu2 file, then we've already copied to the imports
                        // folder and will leave it for the currently running process to handle.
                        // This normally works except we occasionally get a zombie Kodu process
                        // stuck running which then prevents a usable Kodu from starting up until
                        // the user reboots.
                        //
                        // So, the plan is to get the info for currently running processes.  There
                        // should be 2, this one and the already existing one.  We can id a zombie
                        // process because it will have 0 for it's MainWindowHandle (as will the 
                        // current process since it hasn't created the window yet).
                        // If the "other" process has a valid MainWindowHandle then it's legit and we should return here.
                        // If the "other" process has a zero MainWindowHandle then it's zombie.  Kill it, recreate the mutex, and fall through.
                        //
                        // Followup note:  I think I found the cause of the zombie kodus.  The call 
                        // to send instrumentation stays "live" until it is sent.  If the internet is
                        // not available, this code just loops forever leaving a thread active.  I've
                        // added some error handling that should catch this and prevent the infinite
                        // loop problem.  Leaving the zombie fix here just in case something else 
                        // turns up that acts like this.

                        int curProcId = Process.GetCurrentProcess().Id;
                        Process[] processes = Process.GetProcessesByName("Boku");
                        for (int i = 0; i < processes.Length; i++)
                        {
                            if (processes[i].MainWindowHandle == IntPtr.Zero && processes[i].Id != curProcId)
                            {
                                // Zombie process.
                                processes[i].Kill();
                                InstanceMutex.Close();
                                InstanceMutex = new Mutex(false, @"Local\Boku", out instanceMutexCreated);
                                Debug.Assert(instanceMutexCreated, "Hmm, shouldn't this always be true?");
                            }
                            else
                            {
                                // Legit other process.  Do nothing
                                return;
                            }
                        }
                    }
                    // ====================================================
                }

                {
                    // Load Site Options
                    // ====================================================
                    PortLog.Write("SiteOptions.Load");
                    SiteOptions = SiteOptions.Load(StorageSource.All);
                    // ====================================================
                }

                {
                    // Load the unique site id.
                    // ====================================================
                    PortLog.Write("SiteID.Initialize");
                    SiteID.Initialize();
                    // ====================================================
                }

                {
                    // Process the Import Directive
                    // ====================================================
                    // We're importing a level from the command line. Do the
                    // import and set it as the startup world so that we can
                    // jump right into it.

                    // First, set the userOverrideLocation so we import to the correct location.
                    BokuSettings settings = BokuSettings.Settings;
                    if (!string.IsNullOrEmpty(settings.UserFolder))
                    {
                        Storage4.UserOverrideLocation = settings.UserFolder;
                    }

                    List<Guid> importedLevels = new List<Guid>();
                    PortLog.Write("ImportAllLevels");
                    bool importOk = LevelPackage.ImportAllLevels(importedLevels);

                    if (!importOk)
                    {
                        bShowVersionWarning = true;
                    }

#if IMPORT_DEBUG
                LevelPackage.DebugPrint("Done importing");
                LevelPackage.DebugPrint("Files imported");
                foreach (Guid guid in importedLevels)
                {
                    LevelPackage.DebugPrint("    " + guid.ToString());
                }
#endif

                    if (importedLevels.Count > 0)
                    {
                        MainMenu.StartupWorldFilename = BokuGame.Settings.MediaPath + BokuGame.DownloadsPath + importedLevels[0].ToString() + ".Xml";
#if IMPORT_DEBUG
                    LevelPackage.DebugPrint("StartupWorldFilename : " + MainMenu.StartupWorldFilename);
#endif
                    }
                    // check here for the Analytics flag
                    if (CmdLine.Exists("ANALYTICS"))
                    {
                        //run my code here?
                        //Console.WriteLine("Begin Analytics");
                        //ObjectAnalysis oa = new ObjectAnalysis();
                        //oa.beginAnalysis(MainMenu.StartupWorldFilename.ToString());
                    }

                }

                {
                    // DebugLog.NewRun();

                    // Initialize Localization Resources.
                    PortLog.Write("Localization init");
                    Unicode.Init(); // Needed for loading localizations.
                    PortLog.Write("LocalizationResourceManager.Init");
                    LocalizationResourceManager.Init();

                    // Update to Latest resources of the Default Language
                    PortLog.Write("UpdateResources default");
                    LocalizationResourceManager.UpdateResources(LocalizationResourceManager.DefaultLanguage);
                    PortLog.Write("UpdateResources default done");

                    // Localization options
                    // ====================================================
                    // Allow command line option to override user choice iff user choise is "".
                    // If XmlOptionsData has a valid choice, always use it.
                    string lang = XmlOptionsData.Language;
                    PortLog.Write("Language: " + lang);
                    string commandLineLang = CmdLine.GetString("LOCALIZATION", "");

                    // If we haven't previously set a language preference, select one 
                    // from the current locale.
                    if (string.IsNullOrEmpty(lang))
                    {
                        if (string.IsNullOrEmpty(commandLineLang))
                        {
                            {
                                try
                                {
                                    // Get current language.
                                    lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

                                    // Verify that it's a supported language.
                                    bool valid = false;
                                    foreach (LocalizationResourceManager.SupportedLanguage supportedLang in LocalizationResourceManager.SupportedLanguages)
                                    {
                                        if (string.Compare(lang, supportedLang.Language, StringComparison.OrdinalIgnoreCase) == 0)
                                        {
                                            valid = true;
                                            break;
                                        }
                                    }

                                    if (!valid)
                                    {
                                        lang = "EN";
                                    }
                                }
                                catch
                                {
                                    lang = "EN";
                                }
                            }
                        }
                        else
                        {
                            lang = commandLineLang;
                        }
                        // Persist language choice.
                        XmlOptionsData.Language = lang;
                    }

                    // Always create missing loc report except when English is the language.
                    if (string.Compare(lang, "EN", true) != 0)
                    {
                        Localizer.ShouldReportMissing = true;
                    }

                    if (!String.IsNullOrEmpty(lang))
                    {
                        Localizer.LocalLanguage = lang;
                        if (lang != LocalizationResourceManager.DefaultLanguage)
                        {
                            localizedFilesUpdated = false;
                            LocalizationResourceManager.UpdateResources(lang, langCallback);

                            while (!localizedFilesUpdated)
                            {
                                Thread.Sleep(10);
                            }
                        }
                    }
                }

                {
                    BokuSettings settings = BokuSettings.Settings;

                    PortLog.Write("Applying command line settings");
                    // Apply Settings from the command Line
                    // ====================================================
                    //XmlOptionsData.ShowFramerate = CmdLine.GetBool("FPS", XmlOptionsData.ShowFramerate);
                    settings.FullScreen = CmdLine.GetBool("F", settings.FullScreen);
                    BokuGame.syncRefresh = CmdLine.GetBool("S", BokuGame.syncRefresh);
                    BokuGame.Logon = CmdLine.GetBool("Logon", SiteOptions.Logon);
                    if (CmdLine.Exists("W"))
                    {
                        settings.ResolutionX = CmdLine.GetInt("W", settings.ResolutionX);
                    }
                    if (CmdLine.Exists("H"))
                    {
                        settings.ResolutionY = CmdLine.GetInt("H", settings.ResolutionY);
                    }
                    settings.PostEffects = CmdLine.GetBool("Effects", settings.PostEffects);
                    settings.PostEffects = !CmdLine.GetBool("NoEffects", !settings.PostEffects);
                    settings.LowModels = CmdLine.GetBool("LowModels", settings.LowModels);
                    settings.Audio = !CmdLine.GetBool("NoAudio", !settings.Audio);


                    // XmlOptionData.CheckForUpdates combines the installer option
                    // as well as any user override.
                    SiteOptions.CheckForUpdates = XmlOptionsData.CheckForUpdates;

#if !UPDATE_CHECK
                    // Internal builds override this.  Why?
                    //SiteOptions.CheckForUpdates = false;
#endif

                    if (XmlOptionsData.SendInstrumentationWasSet)
                    {
                        // Note that this seems inverted because of the stupid naming.
                        SiteOptions.InstrumentationUnchecked = XmlOptionsData.SendInstrumentation;
                    }

                    /// This is fortuitously timed. We have already pulled the settings file
                    /// out of the real user folder (somewhere in Documents\Saved Games\...).
                    /// If we override the user path now to some central shared spot, we
                    /// get individualized settings from BokuSettings, but then shared levels
                    /// from the central source.
                    string userPath = CmdLine.GetString("PATH", "");
                    if (!string.IsNullOrEmpty(userPath))
                    {
                        settings.UserFolder = userPath;
                    }
                    if (!string.IsNullOrEmpty(settings.UserFolder))
                    {
                        Storage4.UserOverrideLocation = settings.UserFolder;
                    }
                    // ====================================================
                }

                {

                    // ====================================================


                    // TODO (****) *** See notes!!!!
                    // Consider starting MainForm here and putting init of BokuGame into XNAControl.
                    // Do we still need/want StartForm?
                    //BokuGame game = new BokuGame();

                    // Move these to be called from XNAControl so that device and content manager exist first?!?
                    //BokuGame.bokuGame.Initialize();
                    //BokuGame.bokuGame.LoadContent();
                    //BokuGame.bokuGame.BeginRun();
                    // PORT: was Application.Run(MainForm.Instance). KoduGame replaces MainForm + XNAControl.
                    PortLog.Write("Starting KoduGame");
                    using (KoduGame host = new KoduGame())
                    {
                        host.Run();
                    }


                    /*
                    using (BokuGame game = new BokuGame())
                    {
                        //try
                        {
                            game.Run();
                        }
                        //catch (Exception ex)
                        {
                        //    Console.WriteLine(ex.InnerException);
                        }
                    }
                    */

                    // ====================================================
                }
#if GLOBAL_CATCH
            }
            catch (Exception ex)
            {
                // Be sure mouse cursor is on regardless of current input mode.
                if (BokuGame.bokuGame != null)
                {
                    BokuGame.bokuGame.IsMouseVisible = true;
                }

                string gfxString;
                try
                {
                    gfxString = String.Format("Adapter: {0}", GraphicsAdapter.DefaultAdapter.Description);
                }
                catch
                {
                    gfxString = "(Error getting graphics adapter information)";
                }

                string errorReport =
                    ex.Message + "\r\n" +
                    (ThisVersion != null ? ThisVersion.ToString() : "") + "\r\n" +
                    gfxString + "\r\n\r\n" +
                    ex.ToString();

                // PORT: always log the crash. The WinForms ErrorForm is replaced by a message box
                // (shown unless a debugger is attached, like the original).
                PortLog.Write("UNHANDLED EXCEPTION\r\n" + errorReport);

                if (!Debugger.IsAttached)
                {
                    PlatformServices.Dialogs.ShowMessage(
                        errorReport + "\r\n\r\nThis report was also written to " + PortLog.FilePath,
                        "Kodu Game Lab has stopped working",
                        MessageIcon.Error);

                    Process.GetCurrentProcess().Kill();
                }
            }
#endif // GLOBAL_CATCH

            // Prevent the garbage collector from optimizing away our shared mutex instance.
            GC.KeepAlive(InstanceMutex);

        }   // end of Main()

        /// <summary>
        /// Copies any files that match the searchPattern string from src to dst.
        /// </summary>
        /// <param name="srcDir"></param>
        /// <param name="dstDir"></param>
        /// <param name="searchPattern"></param>
        static void CopyFiles(string srcDir, string dstDir, string searchPattern)
        {
            try
            {
                string[] filePaths = Directory.GetFiles(srcDir, searchPattern);

                foreach (string srcPath in filePaths)
                {
                    string dstPath = Path.Combine(dstDir, Path.GetFileName(srcPath));
                    File.Copy(srcPath, dstPath);
                }
            }
            catch (Exception e)
            {
                // If the file has already been copied over, this will throw.
                // No worries...
                if (e != null)
                {
                }
            }
        }   // end of CopyFiles()

    }   // end of class Program2

}   // end of namespace Boku
