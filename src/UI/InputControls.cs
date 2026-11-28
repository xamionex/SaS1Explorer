using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ProjectTower.gamestate;
using SaS1Explorer.Input;

namespace SaS1Explorer.UI;

/// <summary>
/// Single-line text entry field. Text comes from TextInputEXT through the
/// SaS1Keyboard adapter. Backspace/Enter/Escape are handled directly, arrow
/// keys move the caret and Delete removes the next char.
/// </summary>
public class InputField : UIBehaviour
{
    public string text = "";
    public string placeholder = "";
    public int fontSize = 14;
    public Color textColor = Color.White;
    public Color placeholderColor = new(0.6f, 0.6f, 0.6f, 1f);
    public int characterLimit = 1024;
    public bool interactable = true;
    public bool focused;

    /// <summary>
    /// When true, the explorer hotkey is ignored while this field has focus.
    /// Used by the Options hotkey field so F4 can be typed as text.
    /// </summary>
    public bool blockHotkey;

    /// <summary>When true, Enter inserts a newline instead of submitting.</summary>
    public bool multiline;

    public int CaretIndex { get; set; }

    /// <summary>Plain multicast delegates (assignable, unlike C# events) so the ref wrapper can rewire them.</summary>
    public Action<string> OnValueChanged;
    public Action<string> OnEndEdit;

    private bool _wasFocused;
    private bool _backHeld;
    private float _backHoldTimer;

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        var rect = AbsoluteRect;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        var bg = focused ? new Color(0.3f, 0.35f, 0.3f, 1f) : new Color(0.18f, 0.18f, 0.18f, 1f);
        GameUI.FillRect(
            new Rectangle((int)(rect.X * scale), (int)(rect.Y * scale),
                Math.Max(1, (int)(rect.Width * scale)), Math.Max(1, (int)(rect.Height * scale))),
            bg);

        var textSize = fontSize / 14f * 0.6f;

        if (string.IsNullOrEmpty(text) && !focused)
        {
            GameUI.DrawText(placeholder,
                new Vector2((rect.X + 8) * scale, (rect.Y + rect.Height * 0.72f + 5f) * scale),
                placeholderColor, textSize, 0, scale);
            return;
        }

        if (multiline)
        {
            GameUI.DrawTextWrapped(text,
                new Vector2((rect.X + 8) * scale, (rect.Y + 11) * scale),
                textColor, textSize, (rect.Width - 16) * scale, scale);
        }
        else
        {
            GameUI.DrawText(text,
                new Vector2((rect.X + 8) * scale, (rect.Y + rect.Height * 0.72f + 5f) * scale),
                textColor, textSize, 0, scale);
        }

        if (focused)
        {
            if (multiline)
            {
                var lineH = 60f * textSize;
                var inkH = 34f * textSize * 0.8f;
                float maxTextW = rect.Width - 16;

                int lineStart = 0;
                int visualRow = 0;
                for (int i = 0; i < text.Length && i < CaretIndex; i++)
                {
                    if (text[i] == '\n')
                    {
                        visualRow += WrappedRowCount(text, lineStart, i, textSize, maxTextW);
                        lineStart = i + 1;
                    }
                }
                visualRow += Math.Max(0, WrappedRowCount(text, lineStart, Math.Min(CaretIndex, text.Length), textSize, maxTextW) - 1);

                var before = text.Substring(lineStart, Math.Min(CaretIndex, text.Length) - lineStart);
                var textLeft = (rect.X + 8) * scale;
                var caretX = textLeft + GameUI.GetStringSpace(before, textSize) * scale;

                // Block caret: cover the character at the caret, using the same
                // measurement the renderer uses, then redraw the glyph on top.
                if (CaretIndex < text.Length && text[CaretIndex] != '\n')
                {
                    float charW = GameUI.GetStringSpace(text[CaretIndex].ToString(), textSize);
                    charW = Math.Max(2f, charW);

                    var lineCenterY = (rect.Y + 11 + visualRow * lineH) * scale;
                    var caretY = lineCenterY - lineH * scale * 0.5f;

                    if ((Environment.TickCount / 400) % 2 == 0)
                    {
                        GameUI.FillRect(
                            new Rectangle((int)caretX, (int)caretY,
                                Math.Max(1, (int)(charW * scale)), Math.Max(1, (int)(lineH * scale))),
                            new Color(0.1f, 0.1f, 0.1f, 1f));

                        GameUI.DrawText(text[CaretIndex].ToString(),
                            new Vector2(caretX, caretY + lineH * scale * 0.5f),
                            Color.White, textSize, 0, scale);
                    }
                }
                else
                {
                    var caretY = (rect.Y + 11 + visualRow * lineH) * scale - inkH * scale * 0.5f;
                    if ((Environment.TickCount / 400) % 2 == 0)
                    {
                        GameUI.FillRect(
                            new Rectangle((int)caretX, (int)caretY, 2, Math.Max(1, (int)(inkH * scale))),
                            new Color(1f, 1f, 1f, 1f));
                    }
                }
            }
            else
            {
                var before = text.Substring(0, Math.Min(CaretIndex, text.Length));
                var caretX = (rect.X + 8) * scale + GameUI.GetStringSpace(before, textSize) * scale;
                if ((Environment.TickCount / 400) % 2 == 0)
                {
                    GameUI.FillRect(
                        new Rectangle((int)caretX, (int)((rect.Y + 6) * scale), 2, Math.Max(1, (int)((rect.Height - 12) * scale))),
                        new Color(1f, 1f, 1f, 1f));
                }
            }
        }
    }

    public override void Update()
    {
        if (!enabled || !ActiveInHierarchy || !interactable) return;

        // Focus by click
        if (UIManager.Clicked)
        {
            var over = UIManager.MouseOver(AbsoluteRect);
            if (over && !focused)
                Focus();
            else if (!over && focused)
                Unfocus();
        }

        if (!focused) return;

        // Keyboard navigation and editing via the TextInputEXT adapter
        if (SaS1Keyboard.hasKey)
        {
            var key = SaS1Keyboard.curKey;
            var c = SaS1Keyboard.curChar;

            if (key == Keys.Back)
            {
                if (CaretIndex > 0 && text.Length > 0)
                {
                    var removeAt = Math.Min(CaretIndex, text.Length) - 1;
                    text = text.Remove(removeAt, 1);
                    CaretIndex = Math.Max(0, CaretIndex - 1);
                    NotifyChanged();
                }
            }
            else if (key == Keys.Delete)
            {
                if (CaretIndex < text.Length)
                {
                    text = text.Remove(CaretIndex, 1);
                    NotifyChanged();
                }
            }
            else if (key == Keys.Enter)
            {
                if (multiline)
                {
                    bool ctrl = GlobalInputMgr.ks.IsKeyDown(Keys.LeftControl) ||
                                GlobalInputMgr.ks.IsKeyDown(Keys.RightControl);
                    if (ctrl && OnSubmit != null)
                    {
                        // Ctrl+Enter compiles a multiline editor without
                        // leaving the field.
                        OnSubmit.Invoke();
                    }
                    else if (text.Length < characterLimit)
                    {
                        text = text.Insert(Math.Min(CaretIndex, text.Length), "\n");
                        CaretIndex++;
                        NotifyChanged();
                    }
                }
                else
                {
                    if (OnSubmit != null)
                        OnSubmit.Invoke();
                    else
                        Unfocus();
                }
            }
            else if (key == Keys.Escape)
            {
                OnEscapePressed?.Invoke();
                Unfocus();
            }
            else if (key == Keys.Up)
            {
                OnArrowUp?.Invoke();
            }
            else if (key == Keys.Down)
            {
                OnArrowDown?.Invoke();
            }
            else if (key == Keys.Left)
            {
                CaretIndex = Math.Max(0, CaretIndex - 1);
            }
            else if (key == Keys.Right)
            {
                CaretIndex = Math.Min(text.Length, CaretIndex + 1);
            }
            else if (key == Keys.Home)
            {
                CaretIndex = 0;
            }
            else if (key == Keys.End)
            {
                CaretIndex = text.Length;
            }
            else if (c != '\0' && !char.IsControl(c) && text.Length < characterLimit)
            {
                text = text.Insert(Math.Min(CaretIndex, text.Length), c.ToString());
                CaretIndex++;
                NotifyChanged();
            }
        }

        // Hold-repeat backspace
        var backDown = GlobalInputMgr.ks.IsKeyDown(Keys.Back);
        if (backDown && !_backHeld)
        {
            _backHeld = true;
            _backHoldTimer = 0f;
        }
        else if (backDown && _backHeld)
        {
            _backHoldTimer += 0.016f;
            if (_backHoldTimer > 0.5f && (int)(_backHoldTimer * 20f) % 3 == 0 && text.Length > 0)
            {
                if (CaretIndex > 0)
                {
                    text = text.Remove(Math.Min(CaretIndex, text.Length) - 1, 1);
                    CaretIndex = Math.Max(0, CaretIndex - 1);
                    NotifyChanged();
                }
            }
        }
        else if (!backDown)
        {
            _backHeld = false;
        }

        if (focused != _wasFocused)
        {
            _wasFocused = focused;
            if (focused)
                CaretIndex = text.Length;
        }
    }

    /// <summary>Optional handlers for Up/Down arrow keys (e.g. console history).</summary>
    public Action OnArrowUp;
    public Action OnArrowDown;

    /// <summary>Fired on Enter; the field keeps focus for consecutive entries.</summary>
    public Action OnSubmit;

    /// <summary>Fired on Escape before unfocusing.</summary>
    public Action OnEscapePressed;

    public void Focus()
    {
        if (focused)
            return;
        focused = true;
        CaretIndex = text.Length;
        UIManager.FocusedInputField = this;
        SaS1Keyboard.Start();
    }

    public void Unfocus()
    {
        if (!focused) return;
        focused = false;
        if (UIManager.FocusedInputField == this)
            UIManager.FocusedInputField = null;
        SaS1Keyboard.Stop();
        OnEndEdit?.Invoke(text);
    }

    /// <summary>Commits without losing focus (used by the console input).</summary>
    public void Submit()
    {
        OnSubmit?.Invoke();
    }

    /// <summary>Number of visual rows [start, end) occupies when wrapped.</summary>
    private static int WrappedRowCount(string text, int start, int end, float size, float maxTextW)
    {
        if (start >= end) return 1;
        if (maxTextW <= 0f) return 1;

        int rows = 1;
        float lineW = 0f;
        int lastSpace = -1;
        float spaceW = 0f;

        for (int i = start; i < end; i++)
        {
            char c = text[i];
            if (c == '\n')
            {
                rows++;
                lineW = 0f;
                lastSpace = -1;
                continue;
            }

            float cw = GameUI.GetStringSpace(c.ToString(), size);

            if (char.IsWhiteSpace(c))
            {
                lastSpace = i;
                spaceW = lineW;
            }

            if (lineW + cw > maxTextW)
            {
                if (lastSpace >= start && lastSpace < i)
                {
                    rows++;
                    lineW = lineW - spaceW;
                    lastSpace = -1;
                }
                else
                {
                    rows++;
                    lineW = 0f;
                }
            }
            lineW += cw;
        }

        return rows;
    }

    private void NotifyChanged()
    {
        OnValueChanged?.Invoke(text);
    }
}

public class Toggle : UIBehaviour
{
    public bool isOn;
    public bool interactable = true;
    public Color onColor = new(0.2f, 0.55f, 0.25f, 1f);
    public Color offColor = new(0.12f, 0.12f, 0.12f, 1f);

    public event Action<bool> OnValueChanged;

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        var rect = AbsoluteRect;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        var bg = isOn ? onColor : offColor;
        if (!interactable)
        {
            bg = new Color(bg.R / 255f * 0.45f, bg.G / 255f * 0.45f, bg.B / 255f * 0.45f, 1f);
        }

        GameUI.FillRect(
            new Rectangle((int)(rect.X * scale), (int)(rect.Y * scale),
                Math.Max(1, (int)(rect.Width * scale)), Math.Max(1, (int)(rect.Height * scale))),
            bg);

        if (isOn)
        {
            GameUI.DrawText("x",
                new Vector2((rect.X + rect.Width / 2f) * scale, (rect.Y + rect.Height * 0.5f + 5f) * scale),
                interactable ? Color.White : new Color(0.6f, 0.6f, 0.6f, 1f), 0.5f, 1, scale);
        }
    }

    public override void Update()
    {
        if (!enabled || !ActiveInHierarchy || !interactable) return;
        if (UIManager.Clicked && UIManager.MouseOver(AbsoluteRect))
        {
            isOn = !isOn;
            OnValueChanged?.Invoke(isOn);
        }
    }
}

public class Dropdown : UIBehaviour
{
    public List<string> options = [];
    public int selectedIndex;
    public bool interactable = true;
    public int fontSize = 14;
    public bool IsOpen { get; private set; }

    private float _openTimer;
    private int _hoverIndex = -1;

    public event Action<int> OnValueChanged;

    public string SelectedOption =>
        selectedIndex >= 0 && selectedIndex < options.Count ? options[selectedIndex] : "";

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        var rect = AbsoluteRect;

        GameUI.DrawRect(
            new Rectangle((int)(rect.X * scale), (int)(rect.Y * scale),
                Math.Max(1, (int)(rect.Width * scale)), Math.Max(1, (int)(rect.Height * scale))),
            0.9f, 1, 0.4f);

        if (!string.IsNullOrEmpty(SelectedOption))
        {
            var size = fontSize / 14f * 0.6f;
            GameUI.DrawText(SelectedOption,
                new Vector2((rect.X + 8) * scale, (rect.Y + rect.Height * 0.72f) * scale),
                Color.White, size, 0, scale);
        }

        GameUI.DrawText("v",
            new Vector2((rect.Right - 14) * scale, (rect.Y + rect.Height * 0.72f) * scale),
            Color.White, 0.5f, 0, scale);

        if (IsOpen)
        {
            var listRect = GetListRect();
            GameUI.DrawRect(
                new Rectangle((int)(listRect.X * scale), (int)(listRect.Y * scale),
                    (int)(listRect.Width * scale), (int)(listRect.Height * scale)),
                0.95f, 1, 0.35f);

            for (var i = 0; i < options.Count; i++)
            {
                var itemY = listRect.Y + i * ItemHeight;
                if (i == _hoverIndex)
                {
                    GameUI.DrawRect(
                        new Rectangle((int)(listRect.X * scale), (int)(itemY * scale),
                            (int)(listRect.Width * scale), (int)(ItemHeight * scale)),
                        1f, 8, 0.8f);
                }

                GameUI.DrawText(options[i],
                    new Vector2((listRect.X + 8) * scale, (itemY + ItemHeight * 0.72f) * scale),
                    i == selectedIndex ? Color.Yellow : Color.White,
                    fontSize / 14f * 0.6f, 0, scale);
            }
        }
    }

    public override void Update()
    {
        if (!enabled || !ActiveInHierarchy || !interactable) return;

        if (IsOpen)
        {
            _openTimer -= 0.016f;

            var listRect = GetListRect();
            if (UIManager.MouseOver(listRect))
            {
                var hov = (int)((UIManager.MousePos.Y - listRect.Y) / ItemHeight);
                _hoverIndex = hov >= 0 && hov < options.Count ? hov : -1;
            }

            if (_openTimer <= 0f && UIManager.Clicked)
            {
                var over = UIManager.MouseOver(listRect);
                if (over)
                {
                    var idx = (int)((UIManager.MousePos.Y - listRect.Y) / ItemHeight);
                    if (idx >= 0 && idx < options.Count)
                    {
                        selectedIndex = idx;
                        OnValueChanged?.Invoke(selectedIndex);
                    }
                }
                Close();
            }
            return;
        }

        if (UIManager.Clicked && UIManager.MouseOver(AbsoluteRect))
            Open();
    }

    private const int ItemHeight = 24;

    private UIRect GetListRect()
    {
        var rect = AbsoluteRect;
        return new UIRect(rect.X, rect.Y, rect.Width, Math.Max(rect.Height, options.Count * ItemHeight));
    }

    public void Open()
    {
        IsOpen = true;
        _openTimer = 0.15f;
        _hoverIndex = selectedIndex;
    }

    public void Close()
    {
        IsOpen = false;
    }
}

public class Slider : UIBehaviour
{
    public float minValue;
    public float maxValue = 1f;
    public float value;
    public bool interactable = true;

    public event Action<float> OnValueChanged;

    public override void Draw(float scale)
    {
        if (!enabled || !ActiveInHierarchy) return;
        var rect = AbsoluteRect;

        GameUI.DrawRect(
            new Rectangle((int)(rect.X * scale), (int)(rect.Y * scale),
                Math.Max(1, (int)(rect.Width * scale)), 6),
            0.5f, 1, 0.5f);

        var t = maxValue > minValue ? (value - minValue) / (maxValue - minValue) : 0f;
        t = Math.Max(0f, Math.Min(1f, t));
        var knobX = (int)((rect.X + rect.Width * t) * scale) - 6;

        GameUI.DrawRect(
            new Rectangle(knobX, (int)((rect.Y - 5) * scale), 12, 16),
            1f, 8, 0.8f);
    }

    public override void Update()
    {
        if (!enabled || !ActiveInHierarchy || !interactable) return;
        var rect = AbsoluteRect;
        if (UIManager.MouseOver(rect) && UIManager.MouseDown)
        {
            var t = (UIManager.MousePos.X - rect.X) / Math.Max(1f, rect.Width);
            t = Math.Max(0f, Math.Min(1f, t));
            var newVal = minValue + (maxValue - minValue) * t;
            if (Math.Abs(newVal - value) > 0.0001f)
            {
                value = newVal;
                OnValueChanged?.Invoke(value);
            }
        }
    }
}
