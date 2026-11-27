// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT: call-shape-compatible replacements for System.Windows.Forms.MessageBox / Clipboard / DialogResult,
// so the ~25 original call sites only changed their namespace. They forward to PlatformServices.
// (Kept deliberately thin; if a call site needs more than this, port it properly instead of growing the shim.)

namespace Boku.Platform
{
    public enum MessageBoxButtons { OK }

    public enum MessageBoxIcon { None, Information, Asterisk = Information, Warning, Error }

    public enum DialogResult { None, OK, Cancel }

    public static class MessageBox
    {
        public static DialogResult Show(string text)
        {
            return Show(text, "Kodu", MessageBoxButtons.OK, MessageBoxIcon.None);
        }

        public static DialogResult Show(string text, string caption)
        {
            return Show(text, caption, MessageBoxButtons.OK, MessageBoxIcon.None);
        }

        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            MessageIcon mi = MessageIcon.None;
            switch (icon)
            {
                case MessageBoxIcon.Information: mi = MessageIcon.Information; break;
                case MessageBoxIcon.Warning: mi = MessageIcon.Warning; break;
                case MessageBoxIcon.Error: mi = MessageIcon.Error; break;
            }
            PortLog.Write("MessageBox [" + caption + "]: " + text);
            PlatformServices.Dialogs.ShowMessage(text, caption, mi);
            return DialogResult.OK;
        }
    }

    public static class Clipboard
    {
        public static bool ContainsText() { return PlatformServices.Clipboard.ContainsText(); }
        public static string GetText() { return PlatformServices.Clipboard.GetText(); }
        public static void SetText(string text) { PlatformServices.Clipboard.SetText(text); }
    }
}
