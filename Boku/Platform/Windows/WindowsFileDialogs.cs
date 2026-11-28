// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT (Phase 5): comdlg32 GetOpenFileNameW / GetSaveFileNameW, replacing WinForms OpenFileDialog / SaveFileDialog.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Boku.Platform.Windows
{
    static class WindowsFileDialogs
    {
        const int MaxPath = 32768;   // chars, enough for a multi-select result

        const uint OFN_ALLOWMULTISELECT = 0x00000200;
        const uint OFN_EXPLORER = 0x00080000;
        const uint OFN_FILEMUSTEXIST = 0x00001000;
        const uint OFN_PATHMUSTEXIST = 0x00000800;
        const uint OFN_OVERWRITEPROMPT = 0x00000002;
        const uint OFN_NOCHANGEDIR = 0x00000008;
        const uint OFN_HIDEREADONLY = 0x00000004;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OPENFILENAME
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public string lpstrFilter;
            public string lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public string lpstrFileTitle;
            public int nMaxFileTitle;
            public string lpstrInitialDir;
            public string lpstrTitle;
            public uint Flags;
            public short nFileOffset;
            public short nFileExtension;
            public string lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public string lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public uint FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetOpenFileNameW(ref OPENFILENAME ofn);

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetSaveFileNameW(ref OPENFILENAME ofn);

        [DllImport("comdlg32.dll")]
        static extern uint CommDlgExtendedError();

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        /// <summary>
        /// WinForms filter ("Desc|*.a;*.b|Desc2|*.c") to the comdlg32 form (NUL separated, double NUL terminated).
        /// The string is a plain .NET string with embedded NULs, which the marshaller passes through as-is.
        /// </summary>
        internal static string ToNativeFilter(string filter)
        {
            if (string.IsNullOrEmpty(filter))
            {
                filter = "All files (*.*)|*.*";
            }
            // An odd number of parts means the caller gave a pattern list without a description.
            string[] parts = filter.Split('|');
            if (parts.Length % 2 != 0)
            {
                List<string> fixedParts = new List<string>(parts);
                fixedParts.Add(fixedParts[fixedParts.Count - 1]);
                parts = fixedParts.ToArray();
            }
            return string.Join("\0", parts) + "\0\0";
        }

        /// <summary>
        /// Splits the buffer filled in by the dialog. Single selection: "path\0\0".
        /// Multi selection with OFN_EXPLORER: "dir\0name1\0name2\0\0".
        /// </summary>
        internal static string[] ParseResult(string buffer)
        {
            List<string> items = new List<string>();
            int start = 0;
            while (start < buffer.Length)
            {
                int end = buffer.IndexOf('\0', start);
                if (end < 0) { end = buffer.Length; }
                if (end == start) { break; }   // double NUL
                items.Add(buffer.Substring(start, end - start));
                start = end + 1;
            }
            if (items.Count <= 1)
            {
                return items.ToArray();
            }
            string dir = items[0];
            string[] result = new string[items.Count - 1];
            for (int i = 1; i < items.Count; i++)
            {
                result[i - 1] = Path.Combine(dir, items[i]);
            }
            return result;
        }

        static bool Run(bool save, string title, string filter, string initialDirectory, string defaultFileName, bool multi, out string[] files)
        {
            files = null;
            IntPtr buffer = Marshal.AllocHGlobal(MaxPath * 2);
            try
            {
                // Pre-fill the file name edit box.
                string initialName = defaultFileName ?? string.Empty;
                if (initialName.Length >= MaxPath) { initialName = string.Empty; }
                char[] init = (initialName + "\0").ToCharArray();
                Marshal.Copy(init, 0, buffer, init.Length);
                // Zero the rest so the double-NUL termination can be trusted.
                byte[] zeros = new byte[(MaxPath - init.Length) * 2];
                Marshal.Copy(zeros, 0, buffer + init.Length * 2, zeros.Length);

                OPENFILENAME ofn = new OPENFILENAME();
                ofn.lStructSize = Marshal.SizeOf<OPENFILENAME>();
                ofn.hwndOwner = GetActiveWindow();
                ofn.lpstrFilter = ToNativeFilter(filter);
                ofn.nFilterIndex = 1;
                ofn.lpstrFile = buffer;
                ofn.nMaxFile = MaxPath;
                ofn.lpstrTitle = title;
                if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory))
                {
                    ofn.lpstrInitialDir = initialDirectory;
                }
                ofn.Flags = OFN_EXPLORER | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR | OFN_HIDEREADONLY;
                if (save)
                {
                    ofn.Flags |= OFN_OVERWRITEPROMPT;
                }
                else
                {
                    ofn.Flags |= OFN_FILEMUSTEXIST;
                    if (multi) { ofn.Flags |= OFN_ALLOWMULTISELECT; }
                }

                bool ok = save ? GetSaveFileNameW(ref ofn) : GetOpenFileNameW(ref ofn);
                if (!ok)
                {
                    uint error = CommDlgExtendedError();   // 0 when the user just cancelled
                    if (error != 0)
                    {
                        PortLog.Write("File dialog failed, CommDlgExtendedError=0x" + error.ToString("X"));
                    }
                    return false;
                }

                char[] chars = new char[MaxPath];
                Marshal.Copy(buffer, chars, 0, MaxPath);
                files = ParseResult(new string(chars));
                return files.Length > 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public static string[] Open(string title, string filter, string initialDirectory)
        {
            string[] files;
            return Run(false, title, filter, initialDirectory, null, true, out files) ? files : null;
        }

        public static string Save(string title, string filter, string initialDirectory, string defaultFileName)
        {
            string[] files;
            return Run(true, title, filter, initialDirectory, defaultFileName, false, out files) ? files[0] : null;
        }
    }
}
