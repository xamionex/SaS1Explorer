using System;
using System.Collections.Concurrent;
using System.Reflection;
using Common.gamestate;
using HarmonyLib;
using Microsoft.Xna.Framework;
using ProjectTower;
using ProjectTower.config;
using ProjectTower.gamestate;
using ProjectTower.hud;
using ProjectTower.menu.levels;
using ProjectTower.menu.levels.options;
using ProjectTower.player;
using SaS1Explorer.Config;
using SaS1Explorer.UI;
using SaS1Explorer.UI.Panels;

namespace SaS1Explorer;

/// <summary>
/// Salt and Sanctuary hooks. The game runs its own update and draw from
/// Game1, so the explorer drives itself from postfixes there instead of the
/// SaS2 GameState/GameDraw hooks.
/// </summary>
[HarmonyPatch]
public static class ExplorerPatches
{
    // Set while the explorer consumes input.
    private static bool _blocking;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputProfile), nameof(InputProfile.Update), new[] { typeof(int) })]
    public static bool InputProfileUpdatePrefix(InputProfile __instance)
    {
        if (!UIManager.ExplorerActive)
        {
            _blocking = false;
            return true;
        }

        // When the explorer is open, do not let the game consume input.
        // Clear pressed states so nothing sticks while the game loop keeps
        // running behind the overlay.
        var mappings = __instance.inputMapping;
        if (mappings != null)
        {
            for (int i = 0; i < mappings.Length; i++)
            {
                mappings[i].pressed = false;
                mappings[i].pressedVal = 0f;
            }
        }

        _blocking = true;
        return false;
    }

    // Update hook: drive the explorer UI every frame.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Game1), "Update", new[] { typeof(GameTime) })]
    public static void Game1UpdatePostfix()
    {
        if (!UIManager.ExplorerActive && !ExplorerCore.Initialized)
            return;

        try
        {
            UIManager.Update();
        }
        catch (Exception ex)
        {
            SafeLogError("explorer update", ex);
        }
    }

    // Draw hook: render the explorer overlay on top of everything, after the
    // game has finished its backbuffer pass.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Game1), "Draw", new[] { typeof(GameTime) })]
    public static void Game1DrawPostfix()
    {
        if (!UIManager.ExplorerActive)
            return;

        try
        {
            UIManager.Draw();
        }
        catch (Exception ex)
        {
            SafeLogError("explorer draw", ex);
        }
    }

    private static int _reportedErrors;

    private static void SafeLogError(string where, Exception ex)
    {
        if (_reportedErrors >= 20)
            return;
        _reportedErrors++;
        ExplorerCore.LogError($"Exception in {where}: {ex}");
        if (_reportedErrors == 20)
            ExplorerCore.LogError("Further explorer exceptions will not be logged.");
    }

    // Take the mouse click away from the game while the explorer is open.
    // MouseMgr.isClick is read directly by menu/inventory draw code, so it has
    // to be cleared before those run. The explorer remembers the raw state and
    // consumes it in UIManager.Update.
    private static bool _lastLeftClick;
    private static bool _lastRightClick;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MouseMgr), nameof(MouseMgr.Update))]
    public static void MouseMgrUpdatePostfix()
    {
        if (!UIManager.ExplorerActive)
        {
            _lastLeftClick = false;
            _lastRightClick = false;
            return;
        }

        _lastLeftClick = MouseMgr.isClick;
        _lastRightClick = MouseMgr.isRightClick;

        // Hide the click and wheel from the game's menus.
        MouseMgr.isClick = false;
        MouseMgr.isRightClick = false;
        MouseMgr.isScrollUp = 0f;
        MouseMgr.isScrollDown = 0f;
    }

    /// <summary>Returns and clears the click captured this frame.</summary>
    public static bool ConsumeLeftClick()
    {
        bool value = _lastLeftClick;
        _lastLeftClick = false;
        return value;
    }

    public static bool ConsumeRightClick()
    {
        bool value = _lastRightClick;
        _lastRightClick = false;
        return value;
    }

    // Menus use Player.key* for navigation. UpdateGamepad computes those from
    // GlobalInputMgr and the gamepad, bypassing InputProfile, so it must be
    // skipped while the explorer is open or arrow keys typed into the explorer
    // would move the game menu behind it.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Player), nameof(Player.UpdateGamepad))]
    public static bool PlayerUpdateGamepadPrefix(Player __instance)
    {
        if (!UIManager.ExplorerActive)
            return true;

        __instance.keyLeft = false;
        __instance.keyRight = false;
        __instance.keyUp = false;
        __instance.keyDown = false;
        __instance.keyAccept = false;
        __instance.keyEscape = false;
        __instance.keyBCancel = false;
        __instance.keyXInfo = false;
        __instance.keyYToggle = false;
        __instance.keyR3Toggle = false;
        __instance.keyL3Toggle = false;
        __instance.keyCatLeft = false;
        __instance.keyCatRight = false;
        __instance.keyStatsLeft = false;
        __instance.keyStatsRight = false;
        __instance.keyScroll = 0f;
        __instance.keyHoldLAnalog = Vector2.Zero;
        __instance.keyLAnalog = Vector2.Zero;
        __instance.keyRAnalog = Vector2.Zero;

        // Clear menu clicks queued by a draw pass while the explorer was open
        // so they cannot fire when the explorer closes.
        __instance.keyQueueAccept = false;
        __instance.keyQueueCancel = false;
        __instance.keyQueueLeft = false;
        __instance.keyQueueRight = false;
        __instance.keyQueueL3 = false;
        __instance.keyQueueR3 = false;
        __instance.keyQueueXOption = false;
        __instance.keyQueueYOption = false;

        __instance.keyXHoldFrame = 0f;
        __instance.keyYHoldFrame = 0f;
        __instance.keyUpHoldFrame = 0f;
        __instance.keyDownHoldFrame = 0f;

        return false;
    }

    // "Press any button" menu states poll gamepad/keyboard directly.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerMgr), "GetAcceptGamepadIdx", new[] { typeof(bool) })]
    public static bool GetAcceptGamepadIdxPrefix(ref int __result)
    {
        if (!UIManager.ExplorerActive)
            return true;
        __result = -1;
        return false;
    }

    // Hide the game's own cursor while the explorer is open; the explorer
    // draws its own cursor with the same tile and rotation.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MouseMgr), nameof(MouseMgr.Draw))]
    public static bool MouseMgrDrawPrefix()
        => !UIManager.ExplorerActive;

    // These menus read the raw keyboard or mouse instead of the InputProfile, so the normal
    // input block does not reach them. Skip their update while the explorer owns input.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(NameCharacter), nameof(NameCharacter.SelectedUpdate))]
    public static bool NameCharacterSelectedUpdatePrefix()
        => !UIManager.ExplorerActive;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SelectName), nameof(SelectName.SelectedUpdate))]
    public static bool SelectNameSelectedUpdatePrefix()
        => !UIManager.ExplorerActive;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RemapKey), nameof(RemapKey.SelectedUpdate))]
    public static bool RemapKeySelectedUpdatePrefix()
        => !UIManager.ExplorerActive;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(InterfaceRender), nameof(InterfaceRender.DrawQuantityBox))]
    public static bool DrawQuantityBoxPrefix()
        => !UIManager.ExplorerActive;

    // The game's text screens subscribe to TextInputEXT directly. While the explorer is open,
    // keep their buffers untouched so typing in an explorer field does not edit the game name
    // or randomizer seed. SaS1Keyboard still receives the same events.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(NameCharacter), "OnTextInput")]
    public static bool NameCharacterOnTextInputPrefix()
        => !UIManager.ExplorerActive;

    // Optional mirror of the game's own file log into the explorer Log tab.
    // SaS2 called this "Log Unity Debug"; Salt and Sanctuary has GameLog.
    // GameLog can be written from worker threads (storage jobs), so the
    // message is queued and drained on the main thread by UIManager.Update.
    private static readonly ConcurrentQueue<string> _gameLogQueue = new();

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameLog), nameof(GameLog.WriteLog))]
    public static void GameLogWriteLogPostfix(string log)
    {
        if (!ConfigManager.Log_Unity_Debug.Value || string.IsNullOrEmpty(log))
            return;

        // Keep the queue bounded if the explorer is closed for a long time.
        while (_gameLogQueue.Count > 2000 && _gameLogQueue.TryDequeue(out _))
        {
        }
        _gameLogQueue.Enqueue("[game] " + log);
    }

    internal static void DrainGameLogQueue()
    {
        while (_gameLogQueue.TryDequeue(out string message))
            LogPanel.Log(message, LogType.Log);
    }

    /// <summary>True while the explorer consumes input.</summary>
    public static bool BlockingInput => _blocking;
}

/// <summary>
/// SetRandomizerSeed is internal, so its update and text handler are patched by type name.
/// Both must be skipped while the explorer owns input, matching the NameCharacter patches.
/// </summary>
[HarmonyPatch]
internal static class RandomizerSeedPatches
{
    private static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
    {
        Type seedType = AccessTools.TypeByName("ProjectTower.menu.levels.SetRandomizerSeed");
        if (seedType == null)
            yield break;

        MethodBase selectedUpdate = AccessTools.Method(seedType, "SelectedUpdate");
        if (selectedUpdate != null)
            yield return selectedUpdate;

        MethodBase onTextInput = AccessTools.Method(seedType, "OnTextInput");
        if (onTextInput != null)
            yield return onTextInput;
    }

    [HarmonyPrefix]
    private static bool Prefix()
        => !UIManager.ExplorerActive;
}
