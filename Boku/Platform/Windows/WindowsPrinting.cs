// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT: printing of the program listing. comdlg32 PrintDlgW replaces the WinForms PrintDialog; the page
// layout code is the original's (Programming/Print.cs).

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Runtime.InteropServices;

namespace Boku.Platform.Windows
{
    static class WindowsPrinting
    {
        const uint PD_NOSELECTION = 0x00000004;
        const uint PD_NOPAGENUMS = 0x00000008;
        const uint PD_USEDEVMODECOPIESANDCOLLATE = 0x00040000;
        const int ERROR_CANCELLED = 1223;

        // 64 bit layout (the 32 bit struct is packed to 1 byte; there is no x86 build).
        [StructLayout(LayoutKind.Sequential)]
        struct PRINTDLG
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hDevMode;
            public IntPtr hDevNames;
            public IntPtr hDC;
            public uint Flags;
            public ushort nFromPage;
            public ushort nToPage;
            public ushort nMinPage;
            public ushort nMaxPage;
            public ushort nCopies;
            public IntPtr hInstance;
            public IntPtr lCustData;
            public IntPtr lpfnPrintHook;
            public IntPtr lpfnSetupHook;
            public IntPtr lpPrintTemplateName;
            public IntPtr lpSetupTemplateName;
            public IntPtr hPrintTemplate;
            public IntPtr hSetupTemplate;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        static extern bool PrintDlgW(ref PRINTDLG pd);

        [DllImport("comdlg32.dll")]
        static extern uint CommDlgExtendedError();

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr hMem);

        public static PrintResult PrintTextFile(string path, out string error)
        {
            error = null;

            PRINTDLG pd = new PRINTDLG();
            pd.lStructSize = Marshal.SizeOf<PRINTDLG>();
            pd.hwndOwner = GetActiveWindow();
            pd.Flags = PD_NOSELECTION | PD_NOPAGENUMS | PD_USEDEVMODECOPIESANDCOLLATE;
            pd.nCopies = 1;

            try
            {
                if (!PrintDlgW(ref pd))
                {
                    uint code = CommDlgExtendedError();   // 0 when the user just cancelled
                    if (code == 0)
                    {
                        return PrintResult.Cancelled;
                    }
                    error = "print dialog error 0x" + code.ToString("X");
                    return PrintResult.Failed;
                }

                using (StreamReader file = new StreamReader(path))
                using (Font font = new Font("Arial", 10))
                using (PrintDocument document = new PrintDocument())
                {
                    PrinterSettings settings = new PrinterSettings();
                    settings.SetHdevnames(pd.hDevNames);
                    settings.SetHdevmode(pd.hDevMode);
                    document.PrinterSettings = settings;
                    document.DocumentName = Path.GetFileName(path);
                    // This suppresses the status dialog which can cause full screen Kodu to minimize.
                    document.PrintController = new StandardPrintController();
                    document.PrintPage += (sender, e) => PrintPage(file, font, e);
                    document.Print();
                }
                return PrintResult.Sent;
            }
            catch (Win32Exception e) when (e.NativeErrorCode == ERROR_CANCELLED)
            {
                return PrintResult.Cancelled;   // e.g. "Microsoft Print to PDF" file name dialog
            }
            catch (Exception e)
            {
                PortLog.Write("WindowsPrinting", e);
                error = e.Message;
                return PrintResult.Failed;
            }
            finally
            {
                if (pd.hDevMode != IntPtr.Zero) { GlobalFree(pd.hDevMode); }
                if (pd.hDevNames != IntPtr.Zero) { GlobalFree(pd.hDevNames); }
            }
        }

        static void PrintPage(StreamReader file, Font font, PrintPageEventArgs e)
        {
            int count = 0;
            float leftMargin = e.MarginBounds.Left;
            float topMargin = e.MarginBounds.Top;
            float lineHeight = font.GetHeight(e.Graphics);
            float linesPerPage = e.MarginBounds.Height / lineHeight;
            string line = null;
            while (count < linesPerPage)
            {
                line = file.ReadLine();
                if (line == null)
                {
                    break;
                }
                e.Graphics.DrawString(line, font, Brushes.Black, leftMargin, topMargin + count * lineHeight, new StringFormat());
                count++;
            }
            if (line != null)
            {
                e.HasMorePages = true;
            }
        }
    }
}
