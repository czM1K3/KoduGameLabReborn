// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT (R6): the original subclassed the window with a WndProc (WM_KEYDOWN + ToUnicode + Greek/Spanish
// dead-key handling + WM_IME_CHAR). MonoGame's Window.TextInput already delivers composed characters
// (the OS/SDL does the dead-key and IME composition), so this is now a thin bridge that keeps the public
// surface (CharacterEntered etc.) the text dialogs use.
// Known gaps, see PORTING_NOTES.md: no IME composition window; WM_MOUSEWHEEL no longer feeds
// MouseInput.ExternalScrollValue (use Mouse.GetState().ScrollWheelValue, check in Phase 6).

using System;

using Microsoft.Xna.Framework;

namespace Boku.Common
{
    /// <summary>
    /// Reads processed (character) keyboard input from the game window.
    /// </summary>
    public class WinKeyboard
    {
        #region Members

        /// <summary>
        /// Raw key down event handler. (Was never raised by the original either.)
        /// </summary>
        public KeyboardInput.KeyboardKeyEvent KeyPressed;

        /// <summary>
        /// Raw key up event handler. (Was never raised by the original either.)
        /// </summary>
        public KeyboardInput.KeyboardKeyEvent KeyReleased;

        /// <summary>
        /// Processed character event handler.
        /// </summary>
        public KeyboardInput.KeyboardCharEvent CharacterEntered;

        #endregion

        #region Public

        public WinKeyboard(GameWindow window)
        {
            window.TextInput += OnTextInput;
        }

        #endregion

        #region Internal

        void OnTextInput(object sender, TextInputEventArgs e)
        {
            // PORT: MonoGame's SDL backend also raises TextInput for control keys (Backspace, Tab,
            // Enter, Esc, ...) straight from KeyDown. The game handles those keys through
            // KeyboardInput's polled OnKey path; the text handlers ignore them, except the sign-in
            // dialog, which toggled its focus twice on Tab (char + key). Pass only real characters.
            if (char.IsControl(e.Character))
                return;

            if (CharacterEntered != null)
            {
                CharacterEntered(e.Character);
            }
        }

        #endregion
    }   // end of class WinKeyboard
}   // end of namespace Boku.Common
