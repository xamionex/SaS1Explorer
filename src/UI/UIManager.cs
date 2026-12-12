using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MapEdit;
using ProjectTower;
using ProjectTower.config;
using ProjectTower.gamestate;
using ProjectTower.hud;
using SaS1Explorer.Config;
using SaS1Explorer.CSConsole;
using SaS1Explorer.Input;
using SaS1Explorer.Inspectors;
using SaS1Explorer.UI.Panels;
using SaS1Explorer.UI.Widgets.AutoComplete;
using Color = Microsoft.Xna.Framework.Color;
using Keys = Microsoft.Xna.Framework.Input.Keys;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace SaS1Explorer.UI;

/// <summary>
/// Central UI manager. Renders a full-screen overlay in virtual 1080p
/// coordinates on top of the game via a Game1.Draw postfix, and processes
/// input from GlobalInputMgr / MouseMgr via a Game1.Update postfix. When the
/// explorer is open, gameplay input is blocked by a prefix on
/// InputProfile.Update.
/// </summary>
public static class UIManager
{
    public static UIObject Root { get; private set; }
    public static bool ExplorerActive { get; private set; }

    public static float VirtualScale = 1f;
    public static int VirtualWidth = 1920;
    public static int VirtualHeight = 1080;

    // Input state (virtual coords)
    public static Vector2 MousePos;
    public static bool Clicked;      // rising edge this frame
    public static bool MouseDown;    // held

    /// <summary>
    /// Marks the current frame's click as handled so a widget that destroys or
    /// relayouts siblings does not cascade the same click into the widget that
    /// shifts into its place.
    /// </summary>
    public static void ConsumeClick() => Clicked = false;
    public static bool ScrolledUp;
    public static bool ScrolledDown;

    /// <summary>Object under the mouse this frame (for hover effects).</summary>
    public static UIObject HoveredObject;

    // Tab bar
    private static readonly List<TabInfo> _tabs = [];
    private static int _selectedTab;

    private sealed class TabInfo
    {
        public string Name;
        public PanelBase Panel;
    }

    public static bool Initialized { get; private set; }

    public static GraphicsDevice Device =>
        Game1.graphics != null ? Game1.graphics.GraphicsDevice : SpriteTools.sprite?.GraphicsDevice;

    public static void InitUI()
    {
        if (Initialized) return;
        Initialized = true;

        Root = new UIObject("SaS1Explorer_Root", null)
        {
            Rect = new UIRect(0, 0, VirtualWidth, VirtualHeight)
        };

        RegisterPanel(new LogPanel(), "Log", true);
        RegisterPanel(new CSConsolePanel(), "Console", false);
        RegisterPanel(new InspectorPanel(), "Inspector", false);
        RegisterPanel(new ObjectExplorerPanel(), "Object Explorer", false);
        RegisterPanel(new MouseInspector(), "Mouse Inspect", false);
        RegisterPanel(new HookManagerPanel(), "Hooks", false);
        RegisterPanel(new OptionsPanel(), "Options", false);

        ConsoleController.Init();

        ExplorerCore.Log("UI created.");
    }

    public static void RegisterPanel(PanelBase panel, string tabName, bool isDefault)
    {
        panel.Name = tabName;
        panel.UIRoot.parent = Root;
        panel.SetPanelRect(new UIRect(0, 40, VirtualWidth, VirtualHeight - 40));
        panel.Construct();
        panel.UIRoot.SetActive(false);
        _tabs.Add(new TabInfo { Name = tabName, Panel = panel });

        if (isDefault)
            _selectedTab = _tabs.Count - 1;
    }

    public static T GetPanel<T>(int index) where T : PanelBase
    {
        if (index < 0 || index >= _tabs.Count) return null;
        return _tabs[index].Panel as T;
    }

    public static T GetPanel<T>() where T : PanelBase
    {
        foreach (var tab in _tabs)
        {
            if (tab.Panel is T t) return t;
        }
        return null;
    }

    public static void SelectTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        if (_selectedTab == index) return;

        _tabs[_selectedTab].Panel.SetActive(false);
        _selectedTab = index;
        _tabs[_selectedTab].Panel.SetActive(true);

        // Mouse inspect auto-starts when its tab is opened and stops when
        // the user leaves the tab.
        var mouse = MouseInspector.Instance;
        if (mouse != null)
        {
            if (_tabs[_selectedTab].Panel == mouse)
                mouse.StartInspect(MouseInspectMode.Entities);
            else
                mouse.StopInspect();
        }
    }

    public static void SetExplorerActive(bool active)
    {
        if (ExplorerActive == active) return;
        ExplorerActive = active;

        if (active)
        {
            InitUI();
            foreach (var tab in _tabs)
                tab.Panel.SetActive(tab.Panel == _tabs[_selectedTab].Panel);
        }
        else
        {
            foreach (var tab in _tabs)
                tab.Panel.SetActive(false);
            // Unfocus any input field so the game does not eat typed keys
            FocusedInputField = null;
            SaS1Keyboard.StopAll();
            CloseAutocomplete();
        }
    }

    public static void ToggleExplorer()
    {
        SetExplorerActive(!ExplorerActive);
    }

    /// <summary>Called each frame from the Game1.Update postfix.</summary>
    public static void Update()
    {
        // Hotkey toggle works before the UI is built (builds it on first toggle).
        // Ignore it only while the Options hotkey field is focused, so F4 can
        // still close the explorer from other text fields.
        bool hotkeyBlocked = _focusedInputField != null && _focusedInputField.blockHotkey;
        if (!hotkeyBlocked && ConfigManager.Toggle_Explorer_Hotkey.Value)
        {
            var key = ParseHotkey(ConfigManager.Explorer_Hotkey.Value);
            if (key != Keys.None && GlobalInputMgr.ks.IsKeyDown(key) && !_hotkeyHeld)
            {
                _hotkeyHeld = true;
                ToggleExplorer();
            }
            else if (!GlobalInputMgr.ks.IsKeyDown(key))
            {
                _hotkeyHeld = false;
            }
        }

        UpdateScrollDelta();
        ExplorerPatches.DrainGameLogQueue();

        if (!Initialized) return;
        if (!ExplorerActive) return;

        var device = Device;
        if (device == null) return;
        var vp = device.Viewport;
        VirtualScale = vp.Height / (float)VirtualHeight;
        var mouse = MouseMgr.mLoc;
        MousePos = new Vector2(mouse.X / VirtualScale, mouse.Y / VirtualScale);

        // Raw click captured by the MouseMgr.Update postfix before the game's
        // menus could see it.
        Clicked = ExplorerPatches.ConsumeLeftClick();
        MouseDown = Mouse.GetState().LeftButton == ButtonState.Pressed;

        if (Clicked)
            HoveredObject = null;

        // Drain one key press for the focused input field this frame.
        SaS1Keyboard.Update();

        // Update widgets (buttons, inputs, dropdowns) and panels
        UpdateWidgets(Root);
        foreach (var tab in _tabs)
            tab.Panel.Update();

        // Mouse inspector runs while it is active, regardless of the selected tab.
        MouseInspector.Instance?.TryUpdate();

        // Console per-frame update (autocomplete suggestions)
        ConsoleController.Update();

        // Autocomplete keyboard navigation
        if (AutocompleteOpen)
        {
            var ks = GlobalInputMgr.ks;
            if (ks.IsKeyDown(Keys.Down) && !_acDownHeld)
            {
                _acDownHeld = true;
                AutocompleteNavigate(1);
            }
            else if (!ks.IsKeyDown(Keys.Down))
            {
                _acDownHeld = false;
            }

            if (ks.IsKeyDown(Keys.Up) && !_acUpHeld)
            {
                _acUpHeld = true;
                AutocompleteNavigate(-1);
            }
            else if (!ks.IsKeyDown(Keys.Up))
            {
                _acUpHeld = false;
            }

            if (ks.IsKeyDown(Keys.Tab) && !_acTabHeld)
            {
                _acTabHeld = true;
                AutocompleteSelect();
            }
            else if (!ks.IsKeyDown(Keys.Tab))
            {
                _acTabHeld = false;
            }
        }
        else
        {
            _acDownHeld = _acUpHeld = _acTabHeld = false;
        }

        // Mouse scroll -> the scroll pool under the cursor (or the focused one)
        if (ScrolledUp || ScrolledDown)
        {
            // Positive scroll moves the content up (reveals later rows), so
            // wheel up is negative.
            var amount = (ScrolledUp ? -1f : 1f) * 40f;
            var target = FindScrollHandlerAt(MousePos);
            target?.OnScroll(amount);
            FocusedScrollView?.HandleScroll(amount);
        }
    }

    private static int _prevScrollValue;

    /// <summary>
    /// Salt and Sanctuary reports the wheel as two decaying timers, which is
    /// awkward for edge detection. Read the raw MouseState delta instead.
    /// </summary>
    private static void UpdateScrollDelta()
    {
        ScrolledUp = false;
        ScrolledDown = false;

        if (!ExplorerActive)
        {
            _prevScrollValue = Mouse.GetState().ScrollWheelValue;
            return;
        }

        int scroll = Mouse.GetState().ScrollWheelValue;
        if (scroll > _prevScrollValue)
            ScrolledUp = true;
        else if (scroll < _prevScrollValue)
            ScrolledDown = true;
        _prevScrollValue = scroll;
    }

    // Scroll pool registry for wheel routing.
    private sealed class ScrollEntry
    {
        public IScrollHandler Handler;
        public UIRect Rect;
        public UIObject Viewport;
    }

    private static readonly List<ScrollEntry> _scrollEntries = [];

    public static void RegisterScrollPool(IScrollHandler handler, UIRect rect, UIObject viewport = null)
    {
        _scrollEntries.RemoveAll(e => e.Handler == handler);
        _scrollEntries.Add(new ScrollEntry { Handler = handler, Rect = rect, Viewport = viewport });
    }

    public static void UnregisterScrollPool(IScrollHandler handler)
        => _scrollEntries.RemoveAll(e => e.Handler == handler);

    private static IScrollHandler FindScrollHandlerAt(Vector2 pos)
    {
        for (int i = _scrollEntries.Count - 1; i >= 0; i--)
        {
            var entry = _scrollEntries[i];
            if (entry.Viewport != null && !entry.Viewport.ActiveInHierarchy())
                continue;
            if (entry.Rect.Contains(pos))
                return entry.Handler;
        }
        return null;
    }

    private static bool _hotkeyHeld;
    private static bool _acDownHeld;
    private static bool _acUpHeld;
    private static bool _acTabHeld;

    private static void UpdateWidgets(UIObject obj)
    {
        // Snapshot the lists: widget updates can destroy objects (e.g. closing
        // an inspector), which mutates children/components mid-iteration.
        foreach (var c in obj.GetComponents().ToArray())
            c.Update();
        foreach (var child in obj.children.ToArray())
            UpdateWidgets(child);
    }

    /// <summary>Called from the Game1.Draw postfix, after the game frame.</summary>
    public static void Draw()
    {
        if (!Initialized || !ExplorerActive) return;
        if (_tabs.Count == 0) return;

        var device = Device;
        if (device == null) return;
        if (SpriteTools.sprite == null) return;
        var vp = device.Viewport;
        VirtualScale = vp.Height / (float)VirtualHeight;
        Root.Rect = new UIRect(0, 0, VirtualWidth, VirtualHeight);

        bool begun = false;
        try
        {
            SpriteTools.BeginAlpha();
            begun = true;

            // Dim background so the game is clearly behind the explorer
            GameUI.FillRect(new Rectangle(0, 0, vp.Width, vp.Height), new Color(0f, 0f, 0f, 0.6f));

            // Draw the tab bar
            DrawTabBar(vp);

            // Rebuild layout then draw the selected panel content
            Root.RebuildLayout();
            Root.Draw(VirtualScale);
            _tabs[_selectedTab].Panel.DrawContent(VirtualScale);
            DrawAutocomplete();

            // Draw our own cursor on top, using the same tile and orientation as
            // the vanilla gameplay cursor (rotation 0.7853982, origin (0, 32)).
            // The vanilla cursor is hidden by a MouseMgr.Draw prefix while the
            // explorer is open. Mirror its visibility timer and fade: after the
            // last mouse or keyboard input activeFrame counts down from 10 and
            // the game passes it as the sprite alpha, so the cursor fades out
            // over the final second and appears again on the next mouse move.
            if (MouseMgr.isActive && InterfaceRender.interfaceTex != null)
            {
                SpriteTools.sprite.Draw(InterfaceRender.interfaceTex, MouseMgr.mLoc,
                    new Rectangle?(new Rectangle(1344, 192, 64, 64)),
                    new Color(1f, 1f, 1f, MouseMgr.activeFrame),
                    0.7853982f, new Vector2(0f, 32f), ScrollManager.GetHdFactor(),
                    SpriteEffects.None, 1f);
            }
        }
        finally
        {
            if (begun)
            {
                try { SpriteTools.End(); }
                catch { /* the batch was already closed */ }
            }
        }
    }

    private static void DrawTabBar(Viewport vp)
    {
        var scale = vp.Height / (float)VirtualHeight;
        const int tabHeight = 30;
        const int tabWidth = 180;
        var x = 10;

        for (var i = 0; i < _tabs.Count; i++)
        {
            var tab = _tabs[i];
            var rect = new Rectangle((int)(x * scale), 5, (int)(tabWidth * scale), (int)(tabHeight * scale));
            var selected = i == _selectedTab;

            GameUI.DrawRect(rect, selected ? 1f : 0.4f, selected ? 8 : 1, selected ? 1f : 0.4f);

            var loc = new Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height * 0.72f);
            GameUI.DrawText(tab.Name, loc, selected ? Color.Yellow : Color.White, 0.55f, 1, scale);

            // Hit-test
            if (MouseOver(rect) && Clicked)
                SelectTab(i);

            x += tabWidth + 6;
        }

        // Close button
        var closeRect = new Rectangle(vp.Width - 60, 5, 50, (int)(tabHeight * scale));
        GameUI.DrawRect(closeRect, MouseOver(closeRect) ? 1f : 0.5f, 8, MouseOver(closeRect) ? 1f : 0.4f);
        GameUI.DrawText("X", new Vector2(closeRect.X + closeRect.Width / 2, closeRect.Y + closeRect.Height * 0.72f),
            Color.White, 0.6f, 1, scale);
        if (MouseOver(closeRect) && Clicked)
            SetExplorerActive(false);
    }

    /// <summary>Mouse position in virtual coords.</summary>
    public static Vector2 GetMousePos()
        => MousePos;

    public static bool MouseOver(UIRect rect)
        => rect.Contains(MousePos);

    public static bool MouseOver(Rectangle rect)
    {
        var sx = MousePos.X * VirtualScale;
        var sy = MousePos.Y * VirtualScale;
        return sx >= rect.X && sx <= rect.Right && sy >= rect.Y && sy <= rect.Bottom;
    }

    private static InputField _focusedInputField;
    public static InputField FocusedInputField
    {
        get => _focusedInputField;
        set
        {
            if (_focusedInputField != null && _focusedInputField != value)
                _focusedInputField.Unfocus();
            _focusedInputField = value;
        }
    }

    private static IScrollHandler _focusedScrollPool;
    public static IScrollHandler FocusedScrollPool
    {
        get => _focusedScrollPool;
        set => _focusedScrollPool = value;
    }

    private static ScrollView _focusedScrollView;
    public static ScrollView FocusedScrollView
    {
        get => _focusedScrollView;
        set => _focusedScrollView = value;
    }

    private static Keys ParseHotkey(string s)
    {
        if (string.IsNullOrEmpty(s)) return Keys.F4;
        try
        {
            return (Keys)Enum.Parse(typeof(Keys), s, true);
        }
        catch
        {
            return Keys.F4;
        }
    }

    public static int ScreenWidth
    {
        get
        {
            var device = Device;
            return device?.Viewport.Width ?? VirtualWidth;
        }
    }

    public static int ScreenHeight
    {
        get
        {
            var device = Device;
            return device?.Viewport.Height ?? VirtualHeight;
        }
    }

    public static void PlaySelectSound()
    {
        // The explorer is not a menu level; no select sound is wired.
    }

    // Autocomplete list
    private static List<Suggestion> _suggestions = [];
    private static int _selectedSuggestion = -1;
    private static ISuggestionProvider _suggestionProvider;

    public static void OpenAutocomplete(ISuggestionProvider provider, List<Suggestion> suggestions)
    {
        _suggestionProvider = provider;
        _suggestions = suggestions;
        _selectedSuggestion = suggestions.Count > 0 ? 0 : -1;
    }

    public static void CloseAutocomplete()
    {
        _suggestionProvider = null;
        _suggestions = [];
        _selectedSuggestion = -1;
    }

    public static bool AutocompleteOpen => _suggestionProvider != null && _suggestions.Count > 0;

    public static void AutocompleteNavigate(int delta)
    {
        if (_suggestions.Count == 0) return;
        _selectedSuggestion = (_selectedSuggestion + delta + _suggestions.Count) % _suggestions.Count;
    }

    public static void AutocompleteSelect()
    {
        if (_selectedSuggestion < 0 || _selectedSuggestion >= _suggestions.Count) return;
        var prov = _suggestionProvider;
        if (prov == null) return;
        prov.OnSuggestionClicked(_suggestions[_selectedSuggestion]);
    }

    private static void DrawAutocomplete()
    {
        if (!AutocompleteOpen || _suggestionProvider == null) return;
        var input = _suggestionProvider.InputField?.InputField;
        if (input == null || !input.focused) return;

        var rect = input.AbsoluteRect;
        var x = rect.X;
        var y = rect.Bottom + 4;

        var itemH = 22;
        var listW = 520;
        var listH = Math.Min(_suggestions.Count * itemH, 220);

        GameUI.DrawRect(new Rectangle((int)(x * VirtualScale), (int)(y * VirtualScale),
            (int)(listW * VirtualScale), (int)(listH * VirtualScale)),
            0.95f, 1, 0.3f);

        for (var i = 0; i < _suggestions.Count && i * itemH < listH; i++)
        {
            var itemY = y + i * itemH;
            if (i == _selectedSuggestion)
            {
                GameUI.DrawRect(new Rectangle((int)(x * VirtualScale), (int)(itemY * VirtualScale),
                    (int)(listW * VirtualScale), (int)(itemH * VirtualScale)),
                    1f, 8, 0.8f);
            }

            GameUI.DrawText(_suggestions[i].DisplayText,
                new Vector2((x + 6) * VirtualScale, (itemY + itemH * 0.72f) * VirtualScale),
                i == _selectedSuggestion ? Color.Yellow : Color.White, 0.45f, 0, VirtualScale);
        }

        // Click selection
        if (UIManager.Clicked)
        {
            var mouse = GetMousePos();
            for (var i = 0; i < _suggestions.Count && i * itemH < listH; i++)
            {
                var itemRect = new UIRect(x, y + i * itemH, listW, itemH);
                if (itemRect.Contains(mouse))
                {
                    _selectedSuggestion = i;
                    AutocompleteSelect();
                    return;
                }
            }
        }
    }

    public static void DestroyUI()
    {
        Root?.Destroy();
        Root = null;
        Initialized = false;
        ExplorerActive = false;
        _tabs.Clear();
    }
}
