// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

namespace Boku.Platform
{
    /// <summary>PORT: replaces System.Windows.Forms.Clipboard.</summary>
    public interface IPlatformClipboard
    {
        bool ContainsText();
        string GetText();
        void SetText(string text);
    }
}
