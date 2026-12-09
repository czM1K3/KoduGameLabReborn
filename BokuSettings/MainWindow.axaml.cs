// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;

using Boku.Common;

namespace Boku.SettingsApp
{
    /// <summary>
    /// PORT: the Avalonia version of BokuPreBoot's MainWindow. Differences from the original:
    /// - "Show Community on Main Menu" (SiteOptions.CommunityEnabled) is gone: the community server is dead (R11).
    /// - "Graphics Quality" has no hardware check: every GL device the port runs on counts as HiDef, so both
    ///   choices are always available (the original disabled Advanced on Reach-only hardware).
    /// - "Fullscreen" is new (BokuSettings.FullScreen, which KoduGame reads at start).
    /// - The unwired Launch() (start Boku.exe after saving) is not ported; OK saves and closes, as before.
    /// </summary>
    public partial class MainWindow : Window
    {
        const string SettingsFile = @"Content\Xml\Boku Settings.xml";

        readonly bool settingsFound;

        public MainWindow()
        {
            InitializeComponent();

            OkBtn.Click += OkBtn_Click;
            CancelBtn.Click += (s, e) => Close();
            BrowseBtn.Click += BrowseBtn_Click;
            ShadMod2RB.IsCheckedChanged += (s, e) => GraphicsQualityChanged();
            SavePath.LostFocus += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(SavePath.Text))
                    SavePath.Text = DefaultUserFolder();
            };

            // BokuSettings.Settings asserts when neither the user copy nor the factory defaults exist
            // (which ends the process in a Debug build), so check first.
            settingsFound = Storage4.FileExists(SettingsFile, StorageSource.All);
            if (settingsFound)
            {
                CopySettingsToUI();
                ShowStatus("Kodu reads these settings when it starts, so changes take effect the next time you start Kodu.", false);
            }
            else
            {
                ShowStatus("Kodu's settings file (" + SettingsFile.Replace('\\', Path.DirectorySeparatorChar) +
                    ") was not found. Run Kodu Settings from the folder Kodu is installed in.", true);
                foreach (Control c in new Control[] { PostFXCk, AntiAliasCk, AnimationCk, VsyncCk, AudioCk, FullScreenCk, SpriteFontCk, SavePath, BrowseBtn, OkBtn })
                {
                    c.IsEnabled = false;
                }
            }
        }

        void ShowStatus(string text, bool error)
        {
            StatusText.Text = text;
            if (error)
                StatusText.Foreground = Brushes.Red;
            else
                StatusText.ClearValue(TextBlock.ForegroundProperty);
        }

        /// <summary>Change UI state to match the settings.</summary>
        void CopySettingsToUI()
        {
            BokuSettings settings = BokuSettings.Settings;

            PostFXCk.IsChecked = settings.PostEffects;
            AntiAliasCk.IsChecked = settings.AntiAlias;
            AnimationCk.IsChecked = settings.Animation;
            VsyncCk.IsChecked = settings.Vsync;

            AudioCk.IsChecked = settings.Audio;
            FullScreenCk.IsChecked = settings.FullScreen;
            SpriteFontCk.IsChecked = !settings.UseSystemFontRendering;

            // Setting a radio button runs GraphicsQualityChanged, which applies the Reach constraint to the UI.
            if (settings.PreferReach)
                ShadMod2RB.IsChecked = true;
            else
                ShadMod3RB.IsChecked = true;
            GraphicsQualityChanged();

            SavePath.Text = string.IsNullOrEmpty(settings.UserFolder) ? DefaultUserFolder() : settings.UserFolder;
        }

        void CopyUIToSettings()
        {
            BokuSettings settings = BokuSettings.Settings;

            settings.PreferReach = ShadMod2RB.IsChecked == true;
            settings.PostEffects = PostFXCk.IsChecked == true;
            settings.AntiAlias = AntiAliasCk.IsChecked == true;
            settings.Animation = AnimationCk.IsChecked == true;
            settings.Vsync = VsyncCk.IsChecked == true;

            settings.Audio = AudioCk.IsChecked == true;
            settings.FullScreen = FullScreenCk.IsChecked == true;
            settings.UseSystemFontRendering = SpriteFontCk.IsChecked != true;

            settings.UserFolder = GetUserFolder();
        }

        /// <summary>
        /// As the original's ShadMod2RB_CheckedChanged: Standard (Reach) has no post effects, so the box is
        /// cleared and disabled. The previous value comes back when Advanced (HiDef) is picked again.
        /// </summary>
        void GraphicsQualityChanged()
        {
            bool reach = ShadMod2RB.IsChecked == true;
            if (reach && PostFXCk.IsEnabled)
            {
                postFXBeforeReach = PostFXCk.IsChecked == true;
                PostFXCk.IsChecked = false;
                PostFXCk.IsEnabled = false;
            }
            else if (!reach && !PostFXCk.IsEnabled)
            {
                PostFXCk.IsEnabled = true;
                PostFXCk.IsChecked = postFXBeforeReach;
            }
        }

        bool postFXBeforeReach = false;

        void OkBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!settingsFound)
                return;

            try
            {
                CopyUIToSettings();
                BokuSettings.Save();
                Close();
            }
            catch (Exception ex)
            {
                ShowStatus("Could not save " + Storage4.UserPath(SettingsFile) + ": " + ex.Message, true);
            }
        }

        #region User Folder Override

        /// <summary>Default value for the user folder. This is never written, just stored as empty string.</summary>
        static string DefaultUserFolder()
        {
            return Storage4.UserLocation;
        }

        /// <summary>Either a folder if different from the default, or empty string for the default.</summary>
        string GetUserFolder()
        {
            string folder = (SavePath.Text ?? string.Empty).Trim();
            if (folder.Length == 0 || SamePath(folder, DefaultUserFolder()))
                return "";
            return folder;
        }

        static bool SamePath(string a, string b)
        {
            try
            {
                a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a));
                b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
            }
            catch
            {
                // Not a valid path; compare as typed.
            }
            return string.Equals(a, b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        async void BrowseBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!StorageProvider.CanPickFolder)
            {
                ShowStatus("No folder picker is available on this system; type the folder path instead.", true);
                return;
            }

            try
            {
                var options = new FolderPickerOpenOptions
                {
                    Title = "Optional save folder override",
                    AllowMultiple = false,
                };
                string current = (SavePath.Text ?? string.Empty).Trim();
                if (current.Length > 0 && Directory.Exists(current))
                {
                    options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(current);
                }

                IReadOnlyList<IStorageFolder> result = await StorageProvider.OpenFolderPickerAsync(options);
                if (result.Count > 0)
                {
                    string path = result[0].TryGetLocalPath();
                    if (!string.IsNullOrEmpty(path))
                        SavePath.Text = path;
                }
            }
            catch (Exception ex)
            {
                ShowStatus("Could not open the folder picker: " + ex.Message, true);
            }
        }

        #endregion User Folder Override
    }
}
