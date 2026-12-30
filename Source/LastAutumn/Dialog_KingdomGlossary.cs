using UnityEngine;
using Verse;

namespace LastAutumn;

internal sealed class Dialog_KingdomGlossary : Window
{
    private static readonly Color Accent = new Color(0.36f, 0.72f, 1f);
    private readonly (string title, string body)[] entries =
    {
        Entry("IceAge"),
        Entry("Concealment"),
        Entry("RoyalAcademy"),
        Entry("ColdStress"),
        Entry("IndoorFrost")
    };
    private int selected;
    private Vector2 bodyScroll;

    private static (string title, string body) Entry(string name)
    {
        string key = "LastAutumn_Glossary_" + name;
        return (key.Translate(), (key + "Text").Translate());
    }

    public static void Open() => Find.WindowStack.Add(new Dialog_KingdomGlossary());

    private Dialog_KingdomGlossary()
    {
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

        Text.Font = GameFont.Medium;
        GUI.color = RadioTerminalHelper.TextTxColor;
        Rect titleRect = new Rect(bodyX, inRect.y, inRect.xMax - bodyX - 32f, 36f);
        if (Text.CalcSize(entries[selected].title).x > titleRect.width)
            Text.Font = GameFont.Small;
        Widgets.Label(titleRect, entries[selected].title);
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.DrawBoxSolid(new Rect(bodyX, inRect.y + 46f, inRect.xMax - bodyX, 1f),
            RadioTerminalHelper.TelemetryDividerColor);
        Rect body = new Rect(bodyX, inRect.y + 60f, inRect.xMax - bodyX, inRect.height - 60f);
        Widgets.LabelScrollable(body, entries[selected].body, ref bodyScroll);
    }

    private void DrawList(Rect rect)
    {
        Widgets.DrawBoxSolid(rect, RadioTerminalHelper.TelemetryBgColor);
        float rowHeight = Mathf.Min(56f, rect.height / entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            Rect row = new Rect(rect.x, rect.y + i * rowHeight, rect.width, rowHeight);
            if (Widgets.ButtonInvisible(row) && selected != i)
            {
                selected = i;
                bodyScroll = Vector2.zero;
            }

            if (selected == i)
            {
                Widgets.DrawBoxSolid(row, Accent);
                GUI.color = RadioTerminalHelper.InvertedOptionTextColor;
            }
            else if (Mouse.IsOver(row))
                Widgets.DrawHighlight(row);

            Widgets.Label(new Rect(row.x + 12f, row.y, row.width - 24f, row.height), entries[i].title);
            GUI.color = Color.white;
        }
    }
}
