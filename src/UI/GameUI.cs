using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using ProjectTower;
using ProjectTower.hud;

namespace SaS1Explorer.UI;

/// <summary>
/// Adapter between the explorer's virtual 1080p UI and Salt and Sanctuary's
/// HUD drawing primitives. The game text renderer has no inline color markup
/// (unlike Salt and Sacrifice), so markup is parsed here and each run is
/// drawn with its own color. Coordinates passed in are screen pixels; sizes
/// are virtual font sizes.
/// </summary>
public static class GameUI
{
    /// <summary>ProjectTower.hud.Text multiplies the size by 0.8 internally.</summary>
    public const float GLYPH_SCALE = 0.8f;

    // Inline color markup characters used by the SaS2 version. They are kept
    // supported in source strings so ported code keeps working.
    public const char CHAR_YELLOW = '\u02ef';
    public const char CHAR_BLUE = '\u02f2';
    public const char CHAR_GREEN = '\u02f6';
    public const char CHAR_RED = '\u02ec';
    public const char CHAR_GRAY = '\u02f4';
    public const char CHAR_RESET = '\u02f0';

    private struct StyledChar
    {
        public char Ch;
        public Color Color;
    }

    /// <summary>Draws a filled rectangle using the game's 1x1 texture.</summary>
    public static void FillRect(Rectangle screenRect, Color color)
    {
        if (screenRect.Width <= 0 || screenRect.Height <= 0)
            return;
        if (Game1.nullTex == null)
            return;
        if (SpriteTools.sprite == null)
            return;
        SpriteTools.sprite.Draw(Game1.nullTex, screenRect, color);
    }

    /// <summary>Draws the game's 9-slice interface box.</summary>
    public static void DrawRect(Rectangle screenRect, float alpha, int boxIndex = 0, float brite = 1f)
    {
        if (screenRect.Width <= 0 || screenRect.Height <= 0)
            return;
        if (InterfaceRender.interfaceTex == null)
            return;
        if (boxIndex == 0 && ProjectTower.map.LayerTintCatalog.parchmentTex == null)
            return;
        InterfaceRender.DrawRect(screenRect, alpha, boxIndex, brite);
    }

    /// <summary>Virtual width of a (possibly markup-laden) string.</summary>
    public static float GetStringSpace(string text, float size)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;

        var stripped = new StringBuilder(text.Length);
        foreach (var sc in Parse(text, Color.White))
            stripped.Append(sc.Ch);

        return MeasureRaw(stripped.ToString(), size);
    }

    /// <summary>
    /// Measures with the game's font metrics. Falls back to an approximation
    /// while the game is still loading and the glyph tables are null.
    /// </summary>
    private static float MeasureRaw(string text, float size)
    {
        try
        {
            return ProjectTower.hud.Text.GetStringSpace(new StringBuilder(text), size * GLYPH_SCALE, null, 0);
        }
        catch
        {
            return text.Length * 24f * size;
        }
    }

    public static float GetStringSpace(StringBuilder text, float size)
        => GetStringSpace(text?.ToString() ?? "", size);

    /// <summary>Draws one line of markup text at a screen pixel location.</summary>
    public static void DrawText(string text, Vector2 screenLoc, Color baseColor, float size, int align, float scale)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var chars = Parse(text, baseColor);
        if (chars.Count == 0)
            return;

        float width = MeasureChars(chars, size);
        float x = screenLoc.X;
        if (align == 1)
            x -= width * 0.5f * scale;
        else if (align == 2)
            x -= width * scale;

        DrawCharRun(chars, 0, chars.Count, x, screenLoc.Y, size, scale);
    }

    public static void DrawText(StringBuilder text, Vector2 screenLoc, Color baseColor, float size, int align, float scale)
        => DrawText(text?.ToString() ?? "", screenLoc, baseColor, size, align, scale);

    /// <summary>
    /// Draws markup text with word wrapping and \n line breaks. maxWidth and
    /// the return value are in screen pixels; size is a virtual font size.
    /// </summary>
    public static float DrawTextWrapped(string text, Vector2 screenLoc, Color baseColor, float size,
        float maxWidth, float scale, int maxLines = 0)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;

        var chars = Parse(text, baseColor);
        if (chars.Count == 0)
            return 0f;

        float lineHeight = 60f * size * scale;
        float maxVirtual = maxWidth / Math.Max(0.0001f, scale);

        var lines = WrapChars(chars, size, maxVirtual);
        int count = lines.Count;
        if (maxLines > 0 && count > maxLines)
            count = maxLines;

        for (int i = 0; i < count; i++)
        {
            var line = lines[i];
            float y = screenLoc.Y + i * lineHeight;
            DrawCharRun(chars, line.Start, line.Length, screenLoc.X, y, size, scale);
        }

        return count * lineHeight;
    }

    /// <summary>Number of wrapped rows a string occupies.</summary>
    public static int CountWrappedLines(string text, float size, float maxWidth, float scale)
    {
        if (string.IsNullOrEmpty(text))
            return 1;
        var chars = Parse(text, Color.White);
        if (chars.Count == 0)
            return 1;
        float maxVirtual = maxWidth / Math.Max(0.0001f, scale);
        return WrapChars(chars, size, maxVirtual).Count;
    }

    private struct LineSpan
    {
        public int Start;
        public int Length;
    }

    private static List<LineSpan> WrapChars(List<StyledChar> chars, float size, float maxWidth)
    {
        var lines = new List<LineSpan>();

        int lineStart = 0;
        float lineWidth = 0f;
        int lastSpace = -1;
        float widthAtSpace = 0f;

        for (int i = 0; i < chars.Count; i++)
        {
            char c = chars[i].Ch;

            if (c == '\r')
                continue;

            if (c == '\n')
            {
                int end = i;
                lines.Add(new LineSpan { Start = lineStart, Length = Math.Max(0, end - lineStart) });
                lineStart = i + 1;
                lineWidth = 0f;
                lastSpace = -1;
                widthAtSpace = 0f;
                continue;
            }

            float cw = CharWidth(c, size);

            if (c == ' ')
            {
                lastSpace = i;
                widthAtSpace = lineWidth;
            }

            if (lineWidth + cw > maxWidth && i > lineStart)
            {
                if (lastSpace >= lineStart && lastSpace < i)
                {
                    float spaceWidth = CharWidth(chars[lastSpace].Ch, size);
                    lines.Add(new LineSpan { Start = lineStart, Length = lastSpace - lineStart });
                    lineStart = lastSpace + 1;
                    lineWidth = Math.Max(0f, lineWidth - widthAtSpace - spaceWidth);
                    lastSpace = -1;
                    widthAtSpace = 0f;

                    // skip the space we broke at
                    if (lineStart == i && chars[i].Ch == ' ')
                    {
                        lineStart++;
                        lineWidth = 0f;
                    }
                }
                else
                {
                    lines.Add(new LineSpan { Start = lineStart, Length = i - lineStart });
                    lineStart = i;
                    lineWidth = 0f;
                    lastSpace = -1;
                    widthAtSpace = 0f;
                }
            }

            lineWidth += cw;
        }

        if (lineStart < chars.Count || lines.Count == 0)
            lines.Add(new LineSpan { Start = lineStart, Length = Math.Max(0, chars.Count - lineStart) });

        return lines;
    }

    private static float MeasureChars(List<StyledChar> chars, float size)
    {
        float total = 0f;
        foreach (var sc in chars)
            total += CharWidth(sc.Ch, size);
        return total;
    }

    private static float CharWidth(char c, float size)
    {
        if (c == '\n' || c == '\r')
            return 0f;
        var sb = new StringBuilder(1);
        sb.Append(c);
        return MeasureRaw(sb.ToString(), size);
    }

    private static void DrawCharRun(List<StyledChar> chars, int start, int length, float x, float y,
        float size, float scale)
    {
        if (length <= 0)
            return;

        int end = start + length;
        float cursor = x;

        int runStart = start;
        Color runColor = chars[start].Color;

        for (int i = start + 1; i <= end; i++)
        {
            if (i == end || chars[i].Color != runColor)
            {
                DrawSegment(chars, runStart, i - runStart, cursor, y, runColor, size, scale);
                for (int j = runStart; j < i; j++)
                    cursor += CharWidth(chars[j].Ch, size) * scale;

                if (i < end)
                {
                    runStart = i;
                    runColor = chars[i].Color;
                }
            }
        }
    }

    private static void DrawSegment(List<StyledChar> chars, int start, int length, float x, float y,
        Color color, float size, float scale)
    {
        if (length <= 0)
            return;

        var sb = new StringBuilder(length);
        for (int i = start; i < start + length; i++)
        {
            char c = chars[i].Ch;
            if (c < ' ')
                continue;
            sb.Append(c);
        }

        if (sb.Length == 0)
            return;

        ProjectTower.hud.Text.DrawText(sb, new Vector2(x, y), color, size * scale, 0);
    }

    /// <summary>Parses color markup into styled characters.</summary>
    public static List<StyledCharBox> ParseForTest(string text, Color baseColor)
    {
        var src = Parse(text, baseColor);
        var result = new List<StyledCharBox>(src.Count);
        foreach (var c in src)
            result.Add(new StyledCharBox { Ch = c.Ch, Color = c.Color });
        return result;
    }

    public struct StyledCharBox
    {
        public char Ch;
        public Color Color;
    }

    private static List<StyledChar> Parse(string text, Color baseColor)
    {
        var result = new List<StyledChar>(text.Length);
        var stack = new Stack<Color>();
        Color current = baseColor;

        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];

            // Gamepad glyph markup chars used by SaS2 source. Map to colors,
            // except the reset char which restores the base color.
            if (c >= '\u02ec' && c <= '\u02f6')
            {
                switch (c)
                {
                    case CHAR_YELLOW: current = new Color(1f, 0.93f, 0.4f); break;
                    case CHAR_BLUE: current = new Color(0.45f, 0.7f, 1f); break;
                    case CHAR_GREEN: current = new Color(0.5f, 0.9f, 0.5f); break;
                    case CHAR_RED: current = new Color(1f, 0.35f, 0.3f); break;
                    case CHAR_GRAY: current = new Color(0.65f, 0.65f, 0.65f); break;
                    case CHAR_RESET: current = baseColor; break;
                }
                i++;
                continue;
            }

            if (c == '<')
            {
                int close = text.IndexOf('>', i);
                if (close > i)
                {
                    string tag = text.Substring(i + 1, close - i - 1).Trim();

                    if (tag.StartsWith("color=", StringComparison.OrdinalIgnoreCase))
                    {
                        stack.Push(current);
                        current = ParseColor(tag.Substring(6), current);
                        i = close + 1;
                        continue;
                    }

                    if (tag.Equals("/color", StringComparison.OrdinalIgnoreCase))
                    {
                        if (stack.Count > 0)
                            current = stack.Pop();
                        else
                            current = baseColor;
                        i = close + 1;
                        continue;
                    }

                    if (tag.Equals("i", StringComparison.OrdinalIgnoreCase) ||
                        tag.Equals("/i", StringComparison.OrdinalIgnoreCase) ||
                        tag.Equals("b", StringComparison.OrdinalIgnoreCase) ||
                        tag.Equals("/b", StringComparison.OrdinalIgnoreCase))
                    {
                        i = close + 1;
                        continue;
                    }

                    // Unknown tag (for example a generic type name such as
                    // List<int>): keep the '<' literal and continue normally.
                }
            }

            if (c != '\r')
                result.Add(new StyledChar { Ch = c, Color = current });

            i++;
        }

        return result;
    }

    private static Color ParseColor(string value, Color fallback)
    {
        value = value.Trim().Trim('#').ToLowerInvariant();

        switch (value)
        {
            case "grey":
            case "gray":
                return new Color(0.65f, 0.65f, 0.65f);
            case "red":
                return new Color(1f, 0.35f, 0.3f);
            case "cyan":
                return new Color(0.4f, 0.85f, 0.9f);
            case "blue":
                return new Color(0.45f, 0.7f, 1f);
            case "green":
                return new Color(0.5f, 0.9f, 0.5f);
            case "yellow":
                return new Color(1f, 0.93f, 0.4f);
            case "orange":
                return new Color(1f, 0.65f, 0.3f);
            case "white":
                return Color.White;
            case "black":
                return Color.Black;
        }

        if (value.Length == 6)
        {
            try
            {
                byte r = Convert.ToByte(value.Substring(0, 2), 16);
                byte g = Convert.ToByte(value.Substring(2, 2), 16);
                byte b = Convert.ToByte(value.Substring(4, 2), 16);
                return new Color(r, g, b);
            }
            catch
            {
                return fallback;
            }
        }

        if (value.Length == 8)
        {
            try
            {
                byte r = Convert.ToByte(value.Substring(0, 2), 16);
                byte g = Convert.ToByte(value.Substring(2, 2), 16);
                byte b = Convert.ToByte(value.Substring(4, 2), 16);
                byte a = Convert.ToByte(value.Substring(6, 2), 16);
                return new Color(r, g, b, a);
            }
            catch
            {
                return fallback;
            }
        }

        return fallback;
    }
}
