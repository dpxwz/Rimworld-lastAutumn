using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal enum RadioEntrySource
{
    System,
    Rx,
    Tx
}

internal readonly struct RadioTelemetryItem
{
    public readonly string Text;
    public readonly Color Color;

    public RadioTelemetryItem(string text, Color color)
    {
        Text = text;
        Color = color;
    }
}

internal static class RadioTerminalHelper
{
    public const float TelemetryStripHeight = 28f;
    public const float OptionGutterWidth = 18f;
    public const float IdlePromptHeight = 24f;
    public const string TypingCursorGlyph = "█";

    public static readonly Color TelemetryBgColor = new Color(0.082f, 0.106f, 0.122f, 0.98f);
    public static readonly Color TelemetryDividerColor = new Color(0.32f, 0.40f, 0.44f, 0.65f);
    public static readonly Color TelemetrySeparatorCharColor = new Color(0.38f, 0.48f, 0.54f, 0.72f);

    public static readonly Color TextTxColor = new Color(0.76f, 0.90f, 0.97f);
    public static readonly Color InvertedOptionTextColor = new Color(0.04f, 0.06f, 0.08f);
    public static readonly Color IdlePromptTextColor = new Color(0.60f, 0.72f, 0.78f);
    public static readonly Color IdlePromptCursorColor = new Color(0.74f, 0.90f, 0.96f);

    private const string TimestampColorHex = "#687A84";
    private const string SysTagColorHex = "#8DA0AA";
    private const string TxTagColorHex = "#6CC6F0";
    private const string RxTagColorHex = "#72C8A8";
    private const string RxPurpleTagColorHex = "#C084FC";
    private const string RxRedTagColorHex = "#F87171";

    public static string CaptureTimestamp(Map map)
    {
        int dayTick = map != null
            ? GenLocalDate.DayTick(map)
            : GenDate.DayTick(Find.TickManager.TicksAbs, 0f);
        int totalMinutes = Mathf.Clamp(
            Mathf.FloorToInt(dayTick / (float)GenDate.TicksPerDay * 1440f),
            0,
            1439);
        return $"[{totalMinutes / 60:00}:{totalMinutes % 60:00}]";
    }

    public static string FormatMessageLine(string timestamp, RadioEntrySource source, string text,
        string senderTag = null, bool isPurple = false, bool isRed = false)
    {
        string tsPrefix = timestamp.NullOrEmpty()
            ? string.Empty
            : $"<color={TimestampColorHex}>{timestamp}</color> ";

        switch (source)
        {
            case RadioEntrySource.Tx:
                return $"{tsPrefix}<color={TxTagColorHex}>> TX //</color> {text}";

            case RadioEntrySource.Rx:
            {
                string tagColor = isPurple
                    ? RxPurpleTagColorHex
                    : (isRed ? RxRedTagColorHex : RxTagColorHex);
                string tagText = senderTag.NullOrEmpty() ? "[RX]" : $"[RX · {senderTag}]";
                return $"{tsPrefix}<color={tagColor}>{tagText}</color> {text}";
            }

            default:
                return $"{tsPrefix}<color={SysTagColorHex}>[SYS]</color> {text}";
        }
    }

    public static string FormatOptionText(int optionIndex, string text, string disabledReason = null)
    {
        string indexPrefix = optionIndex > 0 ? $"[{optionIndex}] " : string.Empty;
        if (!disabledReason.NullOrEmpty())
            return $"{indexPrefix}{text} ({disabledReason})";
        return indexPrefix + text;
    }

    public static bool BottomButton(Rect rect, string label, bool connected)
    {
        if (connected)
            return Widgets.ButtonText(rect, label);

        // ButtonText still plays hover sounds and draws pressed states when inactive.
        Color color = GUI.color;
        TextAnchor anchor = Text.Anchor;
        GUI.color = new Color(0.62f, 0.62f, 0.62f);
        Widgets.DrawAtlas(rect, Widgets.ButtonBGAtlas);
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, label);
        Text.Anchor = anchor;
        GUI.color = color;
        return false;
    }

    public static void DrawTelemetryStrip(Rect stripRect, IReadOnlyList<RadioTelemetryItem> items, string tooltip = null)
    {
        Widgets.DrawBoxSolid(stripRect, TelemetryBgColor);
        Widgets.DrawBoxSolid(new Rect(stripRect.x, stripRect.yMax - 1f, stripRect.width, 1f), TelemetryDividerColor);

        if (items == null || items.Count == 0)
            return;

        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        const float padX = 12f;
        const float separatorWidth = 18f;
        float availWidth = Mathf.Max(40f, stripRect.width - padX * 2f);

        Text.Font = GameFont.Small;
        float totalSmallWidth = MeasureTelemetryRowWidth(items, separatorWidth);
        if (totalSmallWidth > availWidth)
            Text.Font = GameFont.Tiny;

        Text.Anchor = TextAnchor.MiddleLeft;
        float curX = stripRect.x + padX;
        float maxX = stripRect.xMax - padX;

        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0)
            {
                if (curX + separatorWidth > maxX)
                    break;
                GUI.color = TelemetrySeparatorCharColor;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(curX, stripRect.y, separatorWidth, stripRect.height), "|");
                Text.Anchor = TextAnchor.MiddleLeft;
                curX += separatorWidth;
            }

            RadioTelemetryItem item = items[i];
            float itemWidth = Mathf.Min(Text.CalcSize(item.Text).x + 2f, Mathf.Max(0f, maxX - curX));
            if (itemWidth <= 1f)
                break;

            GUI.color = item.Color;
            Widgets.Label(new Rect(curX, stripRect.y, itemWidth, stripRect.height), item.Text);
            curX += itemWidth;
        }

        if (!tooltip.NullOrEmpty())
            TooltipHandler.TipRegion(stripRect, tooltip);

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;
    }

    private static float MeasureTelemetryRowWidth(IReadOnlyList<RadioTelemetryItem> items, float separatorWidth)
    {
        float total = 0f;
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0)
                total += separatorWidth;
            total += Text.CalcSize(items[i].Text).x + 2f;
        }
        return total;
    }

    public static void DrawIdlePrompt(Rect rowRect, string promptText)
    {
        Color prevColor = GUI.color;
        TextAnchor prevAnchor = Text.Anchor;

        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = IdlePromptTextColor;
        Widgets.Label(rowRect, promptText);

        bool blinkOn = Mathf.FloorToInt(Time.realtimeSinceStartup * 2f) % 2 == 0;
        if (blinkOn)
        {
            float promptWidth = Text.CalcSize(promptText).x;
            float cursorX = Mathf.Min(rowRect.x + promptWidth + 2f, rowRect.xMax - 8f);
            Widgets.DrawBoxSolid(new Rect(cursorX, rowRect.y + 3f, 8f, 15f), IdlePromptCursorColor);
        }

        GUI.color = prevColor;
        Text.Anchor = prevAnchor;
    }

    public static void DrawDashedSeparator(Rect rect, Color color, float revealProgress = 1f)
    {
        const float dashWidth = 10f;
        const float dashGap = 7f;
        const float lineHeight = 1.5f;
        float y = rect.y + (rect.height - lineHeight) * 0.5f;
        float maxX = rect.x + rect.width * Mathf.Clamp01(revealProgress);

        for (float x = rect.x; x < maxX; x += dashWidth + dashGap)
        {
            float w = Mathf.Min(dashWidth, maxX - x);
            if (w <= 0f)
                break;
            Widgets.DrawBoxSolid(new Rect(x, y, w, lineHeight), color);
        }
    }

    public static int CountVisibleChars(string fullText)
    {
        if (fullText.NullOrEmpty())
            return 0;

        int count = 0;
        for (int i = 0; i < fullText.Length; i++)
        {
            if (TryReadRichTextTag(fullText, i, out int tagEnd, out _, out _))
            {
                i = tagEnd;
                continue;
            }

            if (char.IsHighSurrogate(fullText[i]) && i + 1 < fullText.Length)
                i++;
            count++;
        }

        return count;
    }

    public static string SliceRevealText(string fullText, int charCount)
    {
        if (fullText.NullOrEmpty() || charCount <= 0)
            return string.Empty;

        int visible = 0;
        var sb = new StringBuilder(fullText.Length);
        var openTags = new Stack<string>();

        for (int i = 0; i < fullText.Length; i++)
        {
            if (TryReadRichTextTag(fullText, i, out int tagEnd, out bool isClosing, out string closingTag))
            {
                sb.Append(fullText, i, tagEnd - i + 1);
                if (isClosing)
                {
                    if (openTags.Count > 0)
                        openTags.Pop();
                }
                else if (closingTag != null)
                {
                    openTags.Push(closingTag);
                }

                i = tagEnd;
                continue;
            }

            if (visible >= charCount)
                break;

            sb.Append(fullText[i]);
            if (char.IsHighSurrogate(fullText[i]) && i + 1 < fullText.Length)
                sb.Append(fullText[++i]);
            visible++;
        }

        while (openTags.Count > 0)
            sb.Append(openTags.Pop());

        return sb.ToString();
    }

    private static bool TryReadRichTextTag(string text, int startIndex, out int endIndex, out bool isClosing,
        out string closingTag)
    {
        endIndex = -1;
        isClosing = false;
        closingTag = null;

        if (text[startIndex] != '<')
            return false;

        int closeBracket = text.IndexOf('>', startIndex + 1);
        if (closeBracket < 0 || closeBracket - startIndex > 24)
            return false;

        string inner = text.Substring(startIndex + 1, closeBracket - startIndex - 1);
        if (inner == "b")
        {
            endIndex = closeBracket;
            closingTag = "</b>";
            return true;
        }
        if (inner == "/b")
        {
            endIndex = closeBracket;
            isClosing = true;
            return true;
        }
        if (inner == "i")
        {
            endIndex = closeBracket;
            closingTag = "</i>";
            return true;
        }
        if (inner == "/i")
        {
            endIndex = closeBracket;
            isClosing = true;
            return true;
        }
        if (inner.StartsWith("color=", StringComparison.Ordinal))
        {
            endIndex = closeBracket;
            closingTag = "</color>";
            return true;
        }
        if (inner == "/color")
        {
            endIndex = closeBracket;
            isClosing = true;
            return true;
        }

        return false;
    }
}
