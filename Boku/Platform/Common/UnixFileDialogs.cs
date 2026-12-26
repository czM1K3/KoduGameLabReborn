// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (§7 item 8): file open/save pickers off Windows, without a native library.
    /// Linux: the desktop portal (<see cref="XdgPortal"/>); without one, <c>zenity</c> (GNOME/GTK, also on most other
    /// desktops) or <c>kdialog</c> (KDE), whichever is installed, KDE's first on a KDE session. macOS: <c>osascript</c> (choose file / choose file name).
    /// The call blocks the game loop while the dialog is open, like comdlg32 on Windows.
    /// Filters use the WinForms form ("Desc|*.a;*.b|Desc2|*.c") the game passes.
    /// </summary>
    static class UnixFileDialogs
    {
        /// <summary>Multi-select open. Null if cancelled or no dialog is available.</summary>
        public static string[] Open(string title, string filter, string initialDirectory)
        {
            string[] picked;
            if (XdgPortal.TryOpenFiles(title, ParseFilter(filter), ExistingDirectory(initialDirectory), out picked))
            {
                return picked;
            }

            string dir = StartDirectory(initialDirectory);
            List<Filter> filters = ParseFilter(filter);
            try
            {
                string output;
                if (OperatingSystem.IsMacOS())
                {
                    output = RunMacOpen(title, dir, filters);
                }
                else
                {
                    string tool = LinuxTool();
                    if (tool == null) { return null; }
                    output = tool == "kdialog" ? RunKdialog(false, title, dir, null, filters) : RunZenity(false, title, dir, null, filters);
                }
                if (output == null) { return null; }

                string[] files = output.Split('\n').Select(s => s.TrimEnd('\r')).Where(s => s.Length > 0).ToArray();
                return files.Length > 0 ? files : null;
            }
            catch (Exception e)
            {
                PortLog.Write("UnixFileDialogs.Open", e);
                return null;
            }
        }

        /// <summary>Save picker. Null if cancelled or no dialog is available.</summary>
        public static string Save(string title, string filter, string initialDirectory, string defaultFileName)
        {
            string picked;
            if (XdgPortal.TrySaveFile(title, ParseFilter(filter), ExistingDirectory(initialDirectory), defaultFileName, out picked))
            {
                return picked;
            }

            string dir = StartDirectory(initialDirectory);
            List<Filter> filters = ParseFilter(filter);
            try
            {
                string output;
                if (OperatingSystem.IsMacOS())
                {
                    output = RunMacSave(title, dir, defaultFileName);
                }
                else
                {
                    string tool = LinuxTool();
                    if (tool == null) { return null; }
                    output = tool == "kdialog" ? RunKdialog(true, title, dir, defaultFileName, filters) : RunZenity(true, title, dir, defaultFileName, filters);
                }
                if (output == null) { return null; }

                string file = output.Split('\n')[0].TrimEnd('\r');
                return file.Length > 0 ? file : null;
            }
            catch (Exception e)
            {
                PortLog.Write("UnixFileDialogs.Save", e);
                return null;
            }
        }

        /// <summary>One choice from a list, the first preselected on macOS/KDE. Null if cancelled.</summary>
        internal static string ChooseFromList(string title, string column, List<string> items)
        {
            List<string> args = new List<string>();
            string program;
            if (OperatingSystem.IsMacOS())
            {
                program = "osascript";
                args.AddRange(new[]
                {
                    "-e", "on run argv",
                    "-e", "set chosen to choose from list (items 2 thru -1 of argv) with prompt (item 1 of argv) default items {item 2 of argv}",
                    "-e", "if chosen is false then error number -128",
                    "-e", "return item 1 of chosen",
                    "-e", "end run",
                    title,
                });
                args.AddRange(items);
            }
            else if ((program = LinuxTool()) == "kdialog")
            {
                // --menu takes tag/label pairs and prints the tag.
                args.AddRange(new[] { "--title", title, "--default", items[0], "--menu", column });
                foreach (string item in items)
                {
                    args.Add(item);
                    args.Add(item);
                }
            }
            else
            {
                args.AddRange(new[] { "--list", "--title=" + title, "--column=" + column });
                args.AddRange(items);
            }

            string output = Run(program, args);
            string chosen = output == null ? string.Empty : output.Split('\n')[0].TrimEnd('\r');
            return chosen.Length > 0 ? chosen : null;
        }

        #region Filters

        internal class Filter
        {
            public string Name;
            public List<string> Patterns = new List<string>();
        }

        internal static List<Filter> ParseFilter(string filter)
        {
            List<Filter> result = new List<Filter>();
            if (string.IsNullOrEmpty(filter))
            {
                return result;
            }
            string[] parts = filter.Split('|');
            for (int i = 0; i < parts.Length; i += 2)
            {
                // An odd number of parts means the last pattern list has no description (same rule as the Windows dialogs).
                string name = parts[i];
                string patterns = i + 1 < parts.Length ? parts[i + 1] : parts[i];
                Filter f = new Filter { Name = name.Trim() };
                foreach (string p in patterns.Split(';'))
                {
                    if (p.Trim().Length > 0) { f.Patterns.Add(p.Trim()); }
                }
                if (f.Patterns.Count > 0) { result.Add(f); }
            }
            return result;
        }

        /// <summary>"*.Kodu2" → "*.[kK][oO][dD][uU]2": file names on Linux are case-sensitive, Windows filters are not.</summary>
        internal static string CaseInsensitiveGlob(string pattern)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in pattern)
            {
                if (char.IsLetter(c) && char.ToLowerInvariant(c) != char.ToUpperInvariant(c))
                {
                    sb.Append('[').Append(char.ToLowerInvariant(c)).Append(char.ToUpperInvariant(c)).Append(']');
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        /// <summary>"kodu2" from "*.Kodu2", or null for "*.*" and other patterns without a plain extension.</summary>
        internal static string Extension(string pattern)
        {
            if (pattern.StartsWith("*.", StringComparison.Ordinal) && pattern.Length > 2 && pattern.IndexOfAny(new[] { '*', '?', '[' }, 2) < 0)
            {
                return pattern.Substring(2);
            }
            return null;
        }

        #endregion

        #region Linux

        static string linuxTool;
        static bool linuxToolChecked;
        static int zenityMajor;

        /// <summary>"kdialog", "zenity" or null (then the player is told what to install).</summary>
        internal static string LinuxTool()
        {
            if (XdgPortal.InFlatpak)
            {
                // The runtime has zenity, but it would only show the sandbox's own files.
                PlatformServices.Dialogs.ShowMessage(
                    "Kodu could not open a file dialog. Please check that xdg-desktop-portal and a backend for your desktop are installed.",
                    "Kodu Game Lab", MessageIcon.Warning);
                return null;
            }

            if (!linuxToolChecked)
            {
                linuxToolChecked = true;
                bool kde = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty).IndexOf("KDE", StringComparison.OrdinalIgnoreCase) >= 0;
                string[] order = kde ? new[] { "kdialog", "zenity" } : new[] { "zenity", "kdialog" };
                foreach (string tool in order)
                {
                    string version = Run(tool, new[] { "--version" });
                    if (version != null)
                    {
                        linuxTool = tool;
                        if (tool == "zenity")
                        {
                            int.TryParse(version.Trim().Split('.')[0], out zenityMajor);
                        }
                        PortLog.Write("File dialogs: " + tool + " " + version.Trim());
                        break;
                    }
                }
                if (linuxTool == null)
                {
                    PortLog.Write("File dialogs: neither zenity nor kdialog found");
                }
            }

            if (linuxTool == null)
            {
                PlatformServices.Dialogs.ShowMessage(
                    "Kodu needs xdg-desktop-portal, or the \"zenity\" or \"kdialog\" program, to show file dialogs. Please install one of them with your package manager.",
                    "Kodu Game Lab", MessageIcon.Warning);
            }
            return linuxTool;
        }

        static string RunZenity(bool save, string title, string dir, string defaultFileName, List<Filter> filters)
        {
            List<string> args = new List<string> { "--file-selection", "--title=" + (title ?? string.Empty) };
            if (save)
            {
                args.Add("--save");
                // zenity 4 (GTK 4) always asks before overwriting and no longer knows this option.
                if (zenityMajor > 0 && zenityMajor < 4) { args.Add("--confirm-overwrite"); }
                args.Add("--filename=" + Path.Combine(dir, defaultFileName ?? string.Empty));
            }
            else
            {
                args.Add("--multiple");
                args.Add("--separator=\n");
                args.Add("--filename=" + dir.TrimEnd('/') + "/");
            }
            foreach (Filter f in filters)
            {
                args.Add("--file-filter=" + f.Name + " | " + string.Join(" ", f.Patterns.Select(CaseInsensitiveGlob)));
            }
            return Run("zenity", args);
        }

        static string RunKdialog(bool save, string title, string dir, string defaultFileName, List<Filter> filters)
        {
            // kdialog filter: "*.a *.b|Description" entries separated by newlines.
            string filter = string.Join("\n", filters.Select(f =>
                string.Join(" ", f.Patterns.Concat(f.Patterns.Select(p => p.ToLowerInvariant())).Distinct()) + "|" + f.Name));

            List<string> args = new List<string> { "--title", title ?? string.Empty };
            if (save)
            {
                args.Add("--getsavefilename");
                args.Add(Path.Combine(dir, defaultFileName ?? string.Empty));
            }
            else
            {
                args.Add("--getopenfilename");
                args.Add(dir);
            }
            if (filter.Length > 0) { args.Add(filter); }
            if (!save)
            {
                args.Add("--multiple");
                args.Add("--separate-output");
            }
            return Run("kdialog", args);
        }

        #endregion

        #region macOS

        static string RunMacOpen(string title, string dir, List<Filter> filters)
        {
            // Extensions only ("of type" takes extensions or UTIs); "*.*" means no restriction.
            List<string> extensions = filters.SelectMany(f => f.Patterns).Select(Extension).Where(e => e != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            bool any = filters.Count == 0 || filters.SelectMany(f => f.Patterns).Any(p => p == "*" || p == "*.*");

            List<string> args = new List<string>
            {
                "-e", "on run argv",
                "-e", "set chosen to choose file with prompt (item 1 of argv) default location (POSIX file (item 2 of argv))"
                      + (any || extensions.Count == 0 ? "" : " of type (items 3 thru -1 of argv)")
                      + " with multiple selections allowed",
                "-e", "set out to \"\"",
                "-e", "repeat with f in chosen",
                "-e", "set out to out & POSIX path of f & linefeed",
                "-e", "end repeat",
                "-e", "return out",
                "-e", "end run",
                title ?? string.Empty, dir,
            };
            if (!any) { args.AddRange(extensions); }
            return Run("osascript", args);
        }

        static string RunMacSave(string title, string dir, string defaultFileName)
        {
            // choose file name asks before replacing an existing file itself.
            List<string> args = new List<string>
            {
                "-e", "on run argv",
                "-e", "return POSIX path of (choose file name with prompt (item 1 of argv) default name (item 3 of argv) default location (POSIX file (item 2 of argv)))",
                "-e", "end run",
                title ?? string.Empty, dir, defaultFileName ?? string.Empty,
            };
            return Run("osascript", args);
        }

        #endregion

        static string StartDirectory(string initialDirectory)
        {
            // The game passes Windows paths ("c:/My Documents/Kodu"); start in the home folder instead.
            return ExistingDirectory(initialDirectory) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        /// <summary>The directory, or null if it doesn't exist (the portal then opens the last used folder).</summary>
        static string ExistingDirectory(string directory)
        {
            return !string.IsNullOrEmpty(directory) && Directory.Exists(directory) ? directory : null;
        }

        /// <summary>Runs the program and returns its standard output, or null if it failed, was cancelled or is missing.</summary>
        internal static string Run(string program, IEnumerable<string> args)
        {
            ProcessStartInfo info = new ProcessStartInfo(program);
            foreach (string a in args)
            {
                info.ArgumentList.Add(a);
            }
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.CreateNoWindow = true;

            try
            {
                using (Process p = Process.Start(info))
                {
                    // Read both streams to the end so a chatty stderr (GTK warnings) can't block the dialog.
                    var stderr = p.StandardError.ReadToEndAsync();
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        // 1 = cancelled for zenity/kdialog/osascript (error -128); anything else is worth a log line.
                        if (p.ExitCode != 1)
                        {
                            PortLog.Write(program + " exited with " + p.ExitCode + ": " + stderr.Result.Trim());
                        }
                        return null;
                    }
                    return output;
                }
            }
            catch (Exception e)
            {
                // Not installed (Win32Exception "No such file or directory") or not startable.
                PortLog.Write(program + ": " + e.Message);
                return null;
            }
        }
    }
}
