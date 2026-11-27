// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: replaces System.Windows.Forms.MessageBox. One place for every user-visible OS dialog.
    /// </summary>
    public enum MessageIcon { None, Information, Warning, Error }

    public interface IPlatformDialogs
    {
        /// <summary>Show a modal message box with an OK button.</summary>
        void ShowMessage(string text, string caption, MessageIcon icon);

        /// <summary>Multi-select open-file picker. Returns null if cancelled or unsupported.</summary>
        string[] ShowOpenFilesDialog(string title, string filter, string initialDirectory);

        /// <summary>Save-file picker. Returns null if cancelled or unsupported.</summary>
        string ShowSaveFileDialog(string title, string filter, string initialDirectory, string defaultFileName);
    }
}
