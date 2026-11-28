using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using SaS1Explorer.Utility;

namespace SaS1Explorer.UI;

public enum TextAnchor
{
    UpperLeft,
    UpperCenter,
    UpperRight,
    MiddleLeft,
    MiddleCenter,
    MiddleRight,
    LowerLeft,
    LowerCenter,
    LowerRight
}

public enum HorizontalWrapMode
{
    Wrap,
    Overflow
}

public enum FontStyle
{
    Normal,
    Bold,
    Italic,
    BoldAndItalic
}

/// <summary>
/// Glyph-text label rendered with the game's Text renderer through GameUI.
/// Text may contain &lt;color=...&gt; markup or the legacy SaS2 color chars.
/// </summary>
public class Text : UIBehaviour
{
    public string text = "";
    public int fontSize = 14;
    public TextAnchor alignment = TextAnchor.UpperLeft;
    public Color color = Color.White;
    public FontStyle fontStyle = FontStyle.Normal;
    public HorizontalWrapMode horizontalOverflow = HorizontalWrapMode.Overflow;

    private const float LINE_HEIGHT = 34f; // glyph row height at scale 1

    /// <summary>
    /// Keeps color tags and drops bold/italic tags. Unknown tags are removed
    /// so they never reach the glyph renderer.
    /// </summary>
    public static string ConvertRichText(string input)
    {
        if (string.IsNullOrEmpty(input) || input.IndexOf('<') < 0)
            return input;

        var sb = new StringBuilder(input.Length);
        int i = 0;
        while (i < input.Length)
        {
            char c = input[i];
            if (c == '<')
            {
                int end = input.IndexOf('>', i);
                if (end < 0)
                {
                    sb.Append(input, i, input.Length - i);
                    break;
                }
                string tag = input.Substring(i + 1, end - i - 1).Trim();
                string lower = tag.ToLowerInvariant();
                if (lower.StartsWith("color=") || lower == "/color")
                    sb.Append('<').Append(tag).Append('>');
                else if (lower == "i" || lower == "/i" || lower == "b" || lower == "/b")
                {
                    // formatting tags are unsupported; drop them
                }
                else
                {
                    // Unknown tags might be generic type names; keep literal.
                    sb.Append('<').Append(tag).Append('>');
                }
                i = end + 1;
            }
            else
            {
                sb.Append(c);
                i++;
            }
        }
        return sb.ToString();
    }

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        if (string.IsNullOrEmpty(text)) return;

        var rect = AbsoluteRect;
        var sb = ConvertRichText(text);

        var size = fontSize / 14f * 0.6f;
        var lineH = LINE_HEIGHT * size;
        var loc = new Vector2(rect.X * scale, rect.Y * scale);
        var w = rect.Width * scale;
        var h = rect.Height * scale;

        // Screen-pixel width, ignoring markup
        var width = GameUI.GetStringSpace(sb, size) * scale;

        switch (alignment)
        {
            case TextAnchor.UpperCenter:
            case TextAnchor.MiddleCenter:
            case TextAnchor.LowerCenter:
                loc.X += (w - width) / 2f;
                break;
            case TextAnchor.UpperRight:
            case TextAnchor.MiddleRight:
            case TextAnchor.LowerRight:
                loc.X += w - width;
                break;
        }

        switch (alignment)
        {
            case TextAnchor.UpperLeft:
            case TextAnchor.UpperCenter:
            case TextAnchor.UpperRight:
                loc.Y += 0f;
                break;
            // Middle anchors place the glyph center at 72% of the row height,
            // matching the buttons/inputs next to them.
            case TextAnchor.MiddleLeft:
            case TextAnchor.MiddleCenter:
            case TextAnchor.MiddleRight:
                loc.Y += h * 0.72f;
                break;
            case TextAnchor.LowerLeft:
            case TextAnchor.LowerCenter:
            case TextAnchor.LowerRight:
                loc.Y += h - lineH * scale;
                break;
        }

        bool hasNewline = text.IndexOf('\n') >= 0;
        if (hasNewline)
        {
            // Multi-line labels start at the top of the rect. loc.Y is the
            // glyph center, so use half a line height below the top edge.
            loc.Y = rect.Y * scale + 30f * size * scale;
        }

        if (hasNewline || (rect.Width > 0 && horizontalOverflow == HorizontalWrapMode.Wrap))
        {
            float wrapWidth = rect.Width > 0 ? rect.Width * scale : 100000f;
            GameUI.DrawTextWrapped(sb, loc, color, size, wrapWidth, scale);
        }
        else
            GameUI.DrawText(sb, loc, color, size, 0, scale);
    }
}

/// <summary>Filled rect drawn with the game's interface atlas box.</summary>
public class Image : UIBehaviour
{
    public Color color = Color.White;
    public int boxIndex = 0; // 0 = BOX_WOOD, 3 = BOX_DIAMONDS, 8 = BOX_SQUARE_ELEGANT
    public float alpha = 1f;

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        var rect = AbsoluteRect;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        var brite = color.R / 255f;
        GameUI.DrawRect(
            new Rectangle((int)(rect.X * scale), (int)(rect.Y * scale),
                Math.Max(1, (int)(rect.Width * scale)), Math.Max(1, (int)(rect.Height * scale))),
            alpha, boxIndex, brite);
    }
}

/// <summary>
/// Clickable button. Drawn as a flat fill with a centered label. Handles hover
/// and click via the UIManager's input state.
/// </summary>
public class Button : UIBehaviour
{
    public string label = "";
    public Color normalColor = new(0.25f, 0.25f, 0.25f, 1f);
    public Color highlightColor = new(0.45f, 0.45f, 0.45f, 1f);
    public Color textColor = Color.White;
    public int fontSize = 14;
    public bool interactable = true;

    /// <summary>9-slice border scale; smaller for compact row buttons.</summary>
    public float boxScale = 0.25f;

    /// <summary>When true, the label scales down to fit inside the frame.</summary>
    public bool fitTextToBox = true;

    public event Action OnClick;

    public bool Hovered { get; private set; }

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        var rect = AbsoluteRect;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        Hovered = UIManager.MouseOver(rect);

        // Flat fill keeps small row buttons inside their row; the game's
        // 9-slice borders draw outside the rect.
        var bg = Hovered ? highlightColor : normalColor;
        GameUI.FillRect(
            new Rectangle((int)(rect.X * scale), (int)(rect.Y * scale),
                Math.Max(1, (int)(rect.Width * scale)), Math.Max(1, (int)(rect.Height * scale))),
            bg);

        if (!string.IsNullOrEmpty(label))
        {
            var sb = new StringBuilder(label);
            var size = fontSize / 14f * 0.6f;
            // Shrink the label if it would overflow the frame.
            if (fitTextToBox)
            {
                float textW = GameUI.GetStringSpace(sb, size);
                float boxW = rect.Width;
                if (boxW > 10f && textW > boxW)
                    size *= boxW / textW;
            }
            // loc.Y is the glyph center; 0.72 keeps the text inside the box.
            var loc = new Vector2((rect.X + rect.Width / 2f) * scale, (rect.Y + rect.Height * 0.72f) * scale);
            GameUI.DrawText(sb, loc, textColor, size, 1, scale);
        }
    }

    public override void Update()
    {
        if (!enabled || !ActiveInHierarchy || !interactable) return;
        // Compute hover directly instead of relying on the previous frame's
        // Draw pass, so clicks register reliably.
        if (UIManager.MouseOver(AbsoluteRect) && UIManager.Clicked)
        {
            UIManager.ConsumeClick();
            OnClick?.Invoke();
        }
    }
}
