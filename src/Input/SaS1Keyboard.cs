using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ProjectTower.gamestate;
using ProjectTower.menu;
using ProjectTower.menu.levels;
using ProjectTower.player;

namespace SaS1Explorer.Input;

/// <summary>
/// Text entry adapter for Salt and Sanctuary. The game has no PlayerKeyboard
/// class; the vanilla name and seed screens use TextInputEXT plus keyboard
/// polling. This adapter mirrors the SaS2 PlayerKeyboard API
/// (hasKey/curKey/curChar) so the explorer InputField code stays the same.
/// </summary>
public static class SaS1Keyboard
{
    public static bool hasKey;
    public static Keys curKey;
    public static char curChar;

    private static readonly Queue<KeyValuePair<Keys, char>> _queue = new();
    private static int _startRefs;
    private static bool _subscribed;
    private static bool _ownsTextInput;
    private static Keys[] _prevPressed = new Keys[0];

    private static readonly Keys[] PollKeys =
    {
        Keys.Up, Keys.Down, Keys.Left, Keys.Right,
        Keys.Home, Keys.End, Keys.Delete, Keys.Escape
    };

    /// <summary>Starts OS text input. Reference counted across input fields.</summary>
    public static void Start()
    {
        _startRefs++;

        if (!_subscribed)
        {
            try
            {
                TextInputEXT.TextInput += OnTextInput;
                _subscribed = true;
            }
            catch (Exception ex)
            {
                ExplorerCore.LogWarning($"Unable to subscribe to text input: {ex.Message}");
                return;
            }
        }

        // The game's name and seed screens also use TextInputEXT. If one already owns the OS
        // input, subscribe to its events and leave StartTextInput alone.
        if (_ownsTextInput || GameTextInputActive())
            return;

        try
        {
            TextInputEXT.StartTextInput();
            _ownsTextInput = true;
        }
        catch (Exception ex)
        {
            ExplorerCore.LogWarning($"Unable to start text input: {ex.Message}");
        }
    }

    public static void Stop()
    {
        if (_startRefs > 0)
            _startRefs--;

        if (_startRefs > 0 || !_subscribed)
            return;

        try
        {
            // If a game text screen owns the OS input, only remove the explorer handler.
            // Stopping it here would leave the game's field dead because its inputStarted flag
            // stays true and it does not call StartTextInput again.
            if (_ownsTextInput && !GameTextInputActive())
                TextInputEXT.StopTextInput();
            TextInputEXT.TextInput -= OnTextInput;
        }
        catch
        {
            // ignore shutdown races
        }

        _subscribed = false;
        _ownsTextInput = false;
        _queue.Clear();
        hasKey = false;
    }

    /// <summary>Forcibly releases OS text input on explorer close.</summary>
    public static void StopAll()
    {
        _startRefs = 0;
        Stop();
    }

    private static bool GameTextInputActive()
    {
        if (PlayerMgr.player == null)
            return false;

        foreach (Player player in PlayerMgr.player)
        {
            if (player == null)
                continue;
            if (IsTextLevel(player.menuMgr))
                return true;
        }

        return false;
    }

    private static bool IsTextLevel(MenuMgr mgr)
    {
        if (mgr?.menuLevel == null)
            return false;

        int index = mgr.curLev;
        if (index < 0 || index >= mgr.menuLevel.Length)
            return false;

        var level = mgr.menuLevel[index];
        return level is NameCharacter ||
               level != null && level.GetType().Name == "SetRandomizerSeed";
    }

    private static void OnTextInput(char c)
    {
        // Control keys arrive as control characters; map them to game keys.
        switch (c)
        {
            case '\r':
            case '\n':
                _queue.Enqueue(new KeyValuePair<Keys, char>(Keys.Enter, '\0'));
                return;
            case '\b':
                _queue.Enqueue(new KeyValuePair<Keys, char>(Keys.Back, '\0'));
                return;
            case '\t':
                _queue.Enqueue(new KeyValuePair<Keys, char>(Keys.Tab, '\0'));
                return;
            case '\u001b':
                _queue.Enqueue(new KeyValuePair<Keys, char>(Keys.Escape, '\0'));
                return;
        }

        if (c < ' ')
            return;

        _queue.Enqueue(new KeyValuePair<Keys, char>(Keys.None, c));
    }

    /// <summary>Pops one queued key press. Called once per frame by UIManager.</summary>
    public static void Update()
    {
        hasKey = false;
        curKey = Keys.None;
        curChar = '\0';

        if (_queue.Count > 0)
        {
            var next = _queue.Dequeue();
            hasKey = true;
            curKey = next.Key;
            curChar = next.Value;
            // Keep the poll edge state in sync so a held arrow that also
            // produced a control char is not emitted twice.
            _prevPressed = GlobalInputMgr.ks.GetPressedKeys();
            return;
        }

        if (!_subscribed)
            return;

        // The game may have stopped its own text input while the explorer still has a focused
        // field. Reclaim the OS input once no game text screen is active.
        if (!_ownsTextInput && !GameTextInputActive())
        {
            try
            {
                TextInputEXT.StartTextInput();
                _ownsTextInput = true;
            }
            catch
            {
                // try again next frame
            }
        }

        var ks = GlobalInputMgr.ks;
        var pressed = ks.GetPressedKeys();

        for (int i = 0; i < pressed.Length; i++)
        {
            Keys key = pressed[i];
            if (Array.IndexOf(_prevPressed, key) >= 0)
                continue;
            if (Array.IndexOf(PollKeys, key) < 0)
                continue;

            hasKey = true;
            curKey = key;
            curChar = '\0';
            break;
        }

        _prevPressed = pressed;
    }
}
