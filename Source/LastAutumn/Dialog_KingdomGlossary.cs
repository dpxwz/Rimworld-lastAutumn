using UnityEngine;
using Verse;

namespace LastAutumn;

internal sealed class Dialog_KingdomGlossary : Window
{
    private static readonly Color Accent = new Color(0.36f, 0.72f, 1f);
    private readonly KingdomGlossary glossary;
    private readonly KingdomGlossary.Entry[] entries;
    private readonly float[] rowHeights;
    private int selected = -1;
    private Vector2 listScroll;
    private Vector2 bodyScroll;

    internal static void DrawUnreadDot(float x, float y)
    {
        Color previous = GUI.color;
        GUI.color = new Color(1f, 0.15f, 0.12f);
        GUI.DrawTexture(new Rect(x - 6f, y - 6f, 12f, 12f), TexUI.DotHighlight);
        GUI.color = previous;
    }

    public static void Open() => Find.WindowStack.Add(new Dialog_KingdomGlossary());

    private Dialog_KingdomGlossary()
    {
        glossary = Current.Game.GetComponent<LastAutumnCampaign>().Glossary;
        entries = glossary.Entries;
        rowHeights = new float[entries.Length];
        if (!glossary.IsUnread(entries[0]))
            selected = 0;
        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnClickedOutside = true;
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(880f, UI.screenWidth - 40f), Mathf.Min(560f, UI.screenHeight - 40f));

    public override void DoWindowContents(Rect inRect)
    {
        float listWidth = Mathf.Min(230f, inRect.width * 0.30f);
        float bodyX = inRect.x + listWidth + 20f;
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(inRect.x, inRect.y, listWidth, 36f), "LastAutumn_KingdomRadioGlossary".Translate());
        Text.Font = GameFont.Small;
        DrawList(new Rect(inRect.x, inRect.y + 46f, listWidth, inRect.height - 46f));

        if (selected < 0)
        {
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(bodyX, inRect.y + 60f, inRect.xMax - bodyX, inRect.height - 60f),
                "LastAutumn_Glossary_Select".Translate());
            return;
        }

        Text.Font = GameFont.Medium;
        GUI.color = RadioTerminalHelper.TextTxColor;
        Rect titleRect = new Rect(bodyX, inRect.y, inRect.xMax - bodyX - 32f, 36f);
        if (Text.CalcSize(entries[selected].Title).x > titleRect.width)
            Text.Font = GameFont.Small;
        Widgets.Label(titleRect, entries[selected].Title);
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.DrawBoxSolid(new Rect(bodyX, inRect.y + 46f, inRect.xMax - bodyX, 1f),
            RadioTerminalHelper.TelemetryDividerColor);
        Rect body = new Rect(bodyX, inRect.y + 60f, inRect.xMax - bodyX, inRect.height - 60f);
        Widgets.LabelScrollable(body, entries[selected].Body, ref bodyScroll);
    }

    private void DrawList(Rect rect)
    {
        Widgets.DrawBoxSolid(rect, RadioTerminalHelper.TelemetryBgColor);
        float width = rect.width - 18f;
        float textWidth = width - 32f;
        float height = 0f;
        for (int i = 0; i < entries.Length; i++)
        {
            rowHeights[i] = Mathf.Max(32f, Text.CalcHeight(entries[i].Title, textWidth) + 8f);
            height += rowHeights[i];
        }

        Widgets.BeginScrollView(rect, ref listScroll, new Rect(0f, 0f, width, height));
        float y = 0f;
        for (int i = 0; i < entries.Length; i++)
        {
            Rect row = new Rect(0f, y, width, rowHeights[i]);
            y += row.height;
            if (Widgets.ButtonInvisible(row) && selected != i)
            {
                selected = i;
                glossary.MarkRead(entries[i]);
                bodyScroll = Vector2.zero;
            }

            if (selected == i)
            {
                Widgets.DrawBoxSolid(row, Accent);
                GUI.color = RadioTerminalHelper.InvertedOptionTextColor;
            }
            else if (Mouse.IsOver(row))
                Widgets.DrawHighlight(row);

            Widgets.Label(new Rect(row.x + 10f, row.y, textWidth, row.height), entries[i].Title);
            GUI.color = Color.white;
            if (glossary.IsUnread(entries[i]))
                DrawUnreadDot(row.xMax - 11f, row.center.y);
        }
        Widgets.EndScrollView();
    }
}
