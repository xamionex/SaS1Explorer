using System;
using System.Collections.Generic;
using System.Text;
using ProjectTower.config;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace SaS1Explorer.UI.Panels;

/// <summary>
/// Log panel. Collects explorer log messages and renders them with color
/// coding (white = log, yellow = warning, red = error).
/// </summary>
public class LogPanel : PanelBase
{
    public sealed class LogItem
    {
        public string Message;
        public LogType Type;
        public float Time;
        public int LineCount;

        /// <summary>Font/language generation the cached LineCount was measured with.</summary>
        public int LineCountFontKey = -1;

        /// <summary>Virtual wrap width the cached LineCount was measured with.</summary>
        public float LineCountWidth = -1f;
    }

    private static readonly List<LogItem> Logs = [];
    private static readonly List<LogItem> FilteredLogs = [];

    private static bool _filterLog = true;
    private static bool _filterWarning = true;
    private static bool _filterError = true;
    private static bool _autoScroll = true;
    private static string _search = "";

    private float _scrollOffset;
    private float _contentHeight;

    private const float RowHeight = 20f;
    private const float SearchHeight = 30f;
    private const float FilterHeight = 28f;
    private const float ButtonWidth = 90f;
    private const float Margin = 10f;

    // The game's Text.DrawText advances wrapped lines by 60 * size pixels;
    // at the 0.45 scale used here that is 27px per line.
    private const float LogFontSize = 0.45f;
    private const float LineHeight = 60f * LogFontSize;
    private const float TextMargin = 40f;

    public LogPanel() : base() { }

    private static bool _dirty = true;

    public static void Log(string message, LogType logType)
    {
        Logs.Add(new LogItem
        {
            Message = message,
            Type = logType,
            Time = Environment.TickCount
        });
        if (Logs.Count > 5000)
            Logs.RemoveRange(0, Logs.Count - 5000);

        _dirty = true;
    }

    private static void MarkDirty() => _dirty = true;

    private static void RebuildFiltered()
    {
        if (!_dirty)
            return;
        _dirty = false;

        FilteredLogs.Clear();
        foreach (var item in Logs)
        {
            bool matchesType = (_filterLog && item.Type == LogType.Log) ||
                               (_filterWarning && item.Type == LogType.Warning) ||
                               (_filterError && (item.Type == LogType.Error || item.Type == LogType.Exception));
            if (!matchesType) continue;

            if (!string.IsNullOrEmpty(_search) &&
                item.Message.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            FilteredLogs.Add(item);
        }
    }

    public override void Construct()
    {
        // Search bar
        var searchRow = UIFactory.CreateHorizontalGroup(ContentRoot, "SearchRow", true, false,
            TextAnchor.UpperLeft, new Vector4(Margin, Margin, Margin, 0), 6);
        searchRow.Rect = new UIRect(0, 0, 1920, (int)SearchHeight);

        var searchLabel = UIFactory.CreateLabel(searchRow, "SearchLabel", "Search: ");
        searchLabel.gameObject.Rect = new UIRect(0, 0, 90, (int)SearchHeight);

        var searchInput = UIFactory.CreateInputField(searchRow, "SearchInput", "filter logs...");
        searchInput.GameObject.Rect = new UIRect(96, 0, 500, (int)SearchHeight);
        searchInput.OnValueChanged = s =>
        {
            _search = s;
            MarkDirty();
        };

        // Filter buttons (below the search bar, not over it)
        var filterRow = UIFactory.CreateHorizontalGroup(ContentRoot, "FilterRow", true, false,
            TextAnchor.UpperLeft, new Vector4(Margin, SearchHeight + Margin, Margin, 0), 6);
        filterRow.Rect = new UIRect(0, (int)SearchHeight, 1920, (int)FilterHeight);

        var logBtn = UIFactory.CreateButton(filterRow, "LogBtn", "Log");
        logBtn.GameObject.Rect = new UIRect(0, 0, (int)ButtonWidth, (int)FilterHeight);
        logBtn.OnClick = () => { _filterLog = !_filterLog; MarkDirty(); };

        var warnBtn = UIFactory.CreateButton(filterRow, "WarnBtn", "Warning");
        warnBtn.GameObject.Rect = new UIRect((int)(ButtonWidth + 6), 0, (int)ButtonWidth, (int)FilterHeight);
        warnBtn.OnClick = () => { _filterWarning = !_filterWarning; MarkDirty(); };

        var errBtn = UIFactory.CreateButton(filterRow, "ErrBtn", "Error");
        errBtn.GameObject.Rect = new UIRect((int)((ButtonWidth + 6) * 2), 0, (int)ButtonWidth, (int)FilterHeight);
        errBtn.OnClick = () => { _filterError = !_filterError; MarkDirty(); };

        var clearBtn = UIFactory.CreateButton(filterRow, "ClearBtn", "Clear");
        clearBtn.GameObject.Rect = new UIRect((int)((ButtonWidth + 6) * 3), 0, (int)ButtonWidth, (int)FilterHeight);
        clearBtn.OnClick = () =>
        {
            Logs.Clear();
            MarkDirty();
        };

        // Auto scroll toggle (checkbox + label)
        var autoToggleObj = UIFactory.CreateToggle(filterRow, "AutoScrollToggle", out var autoToggle, out var autoToggleText,
            "Auto Scroll");
        autoToggleObj.Rect = new UIRect((int)((ButtonWidth + 6) * 4) + 20, 5, 18, 18);
        autoToggleText.gameObject.Rect = new UIRect((int)((ButtonWidth + 6) * 4) + 44, 0, 120, (int)FilterHeight);
        autoToggle.isOn = _autoScroll;
        autoToggle.OnValueChanged += v => _autoScroll = v;
    }

    /// <summary>
    /// Generation key for wrapped line counts. The game sets Text.loaded after
    /// its glyph textures and tables are ready; the language selects the glyph
    /// table used for non-Latin text. Rendering scale does not affect the count,
    /// because wrapping is measured in virtual layout units.
    /// </summary>
    private static int GetFontCacheKey()
        => ProjectTower.hud.Text.loaded ? ConfigMgr.language + 1 : 0;

    /// <summary>Wrapped line count cached on the log item.</summary>
    private static int GetLineCount(LogItem item, float wrapWidth)
    {
        if (item == null)
            return 1;

        int fontKey = GetFontCacheKey();
        if (item.LineCount <= 0 || item.LineCountFontKey != fontKey ||
            Math.Abs(item.LineCountWidth - wrapWidth) > 0.5f)
        {
            // Before Text.Init this stores the fallback approximation under key
            // 0; it is replaced by a real measurement once the font is ready.
            item.LineCount = GameUI.CountWrappedLines(item.Message, LogFontSize, wrapWidth, 1f);
            item.LineCountFontKey = fontKey;
            item.LineCountWidth = wrapWidth;
        }
        return item.LineCount;
    }

    public override void Update()
    {
        if (!Enabled) return;
        RebuildFiltered();

        // Content area is below the search + filter rows, inside the panel.
        var contentTop = SearchHeight + FilterHeight + Margin;
        var contentBottom = ContentRoot.Rect.Height - Margin;
        var wrapWidth = ContentRoot.Rect.Width - TextMargin;
        _contentHeight = 0f;
        foreach (var item in FilteredLogs)
            _contentHeight += GetLineCount(item, wrapWidth) * LineHeight;

        var visible = contentBottom - contentTop;
        if (_autoScroll)
        {
            _scrollOffset = Math.Max(0f, _contentHeight - visible);
        }
        else
        {
            _scrollOffset = Math.Max(0f, Math.Min(_scrollOffset, Math.Max(0f, _contentHeight - visible)));
        }

        if (UIManager.ScrolledUp) _scrollOffset = Math.Max(0f, _scrollOffset - 40f);
        if (UIManager.ScrolledDown) _scrollOffset = Math.Min(Math.Max(0f, _contentHeight - visible), _scrollOffset + 40f);
    }

    public override void DrawContent(float scale)
    {
        if (!Enabled) return;

        // Draw in absolute screen space: the panel's ContentRoot is offset by
        // the tab bar, so base the log area on its absolute rect.
        var contentRect = ContentRoot.GetAbsoluteRect();
        var contentTop = SearchHeight + FilterHeight + Margin;
        var contentBottom = contentRect.Height - Margin;
        var wrapWidth = contentRect.Width - TextMargin;

        // Find the first item at/after the scroll offset (variable row heights).
        int first = 0;
        float acc = 0f;
        for (int i = 0; i < FilteredLogs.Count; i++)
        {
            float h = GetLineCount(FilteredLogs[i], wrapWidth) * LineHeight;
            if (acc + h > _scrollOffset)
            {
                first = i;
                break;
            }
            acc += h;
        }
        if (FilteredLogs.Count == 0) return;

        var y = (contentRect.Y + contentTop + acc - _scrollOffset) * scale;

        for (var i = first; i < FilteredLogs.Count; i++)
        {
            var item = FilteredLogs[i];
            if (item == null) continue;

            if (y > (contentRect.Y + contentBottom) * scale)
                break;

            var color = item.Type == LogType.Error || item.Type == LogType.Exception
                ? Color.Red
                : item.Type == LogType.Warning ? Color.Yellow : Color.White;

            var loc = new Vector2((contentRect.X + 20) * scale, y + 14 * scale);
            GameUI.DrawTextWrapped(item.Message, loc, color, LogFontSize, wrapWidth * scale, scale);

            y += GetLineCount(item, wrapWidth) * LineHeight * scale;
        }
    }
}
