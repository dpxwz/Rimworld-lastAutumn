using System;
using RimWorld;
using UnityEngine;
using Verse;
using static LastAutumn.TowerBlueprint;

namespace LastAutumn;

internal sealed class Dialog_TowerBlueprint : Window
{
    private static readonly Color Paper = new(0.045f, 0.20f, 0.35f);
    private static readonly Color Panel = new(0.06f, 0.27f, 0.45f);
    private static readonly Color Ink = new(0.93f, 0.97f, 1f);
    private static readonly Color Muted = new(0.73f, 0.86f, 0.96f);
    private static readonly Color Gold = new(1f, 0.85f, 0.56f);
    private static readonly Color Benefit = new(0.55f, 1f, 0.8f);
    private static readonly Color Cost = new(1f, 0.65f, 0.5f);

    // Anchors in the 1024 x 1536 drawing space, relative to each stage's centreline.
    private static readonly Vector2[,] Pins =
    {
        {new(-194,866), new(176,759), new(-215,587), new(260,639)},
        {new(-195,980), new(179,888), new(-194,643), new(204,693)},
        {new(-124,746), new(95,611), new(-67,483), new(184,851)},
        {new(-118,948), new(135,494), new(-107,244), new(56,923)},
        {new(-119,999), new(130,559), new(-128,291), new(109,759)}
    };

    private readonly Building_EnergyTower tower;
    private readonly string[] draft;
    private readonly int stage;
    private readonly Texture2D drawing;
    private Summary summary;

    private static Texture2D Art(string name) => ContentFinder<Texture2D>.Get("UI/TowerBlueprint/" + name);
    private static Texture2D ModuleIcon(Slot slot) =>
        ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/TowerModule" + slot.Key);

    public Dialog_TowerBlueprint(Building_EnergyTower tower)
    {
        this.tower = tower;
        stage = Mathf.Clamp(tower.Chapter.number, 1, 5);
        drawing = Art("Stage" + stage);
        draft = (string[])tower.BlueprintPlan.Clone();
        summary = new Summary(draft, stage);
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnCancel = true;
        closeOnAccept = false;
        doCloseX = true;
    }

    public override Vector2 InitialSize => new(
        Mathf.Min(1260f, UI.screenWidth - 24f), Mathf.Min(790f, UI.screenHeight - 24f));

    public override void DoWindowContents(Rect r)
    {
        if (!tower.Spawned || tower.Faction != Faction.OfPlayer || tower.Chapter == null ||
            Mathf.Clamp(tower.Chapter.number, 1, 5) != stage)
        {
            Close();
            return;
        }

        GUI.color = Color.white;
        GUI.DrawTexture(r, Art("Paper"));
        Outline(r.ContractedBy(6f), Muted);
        Outline(r.ContractedBy(10f), new Color(0.65f, 0.84f, 1, 0.45f));

        float pad = Mathf.Round(r.width * 0.041f);
        float side = Mathf.Min(285f, r.width * 0.266f);
        float height = Mathf.Min(r.height - 58f, r.width * 0.67f);
        var plate = new Rect(r.center.x - height / 3f, r.center.y - height / 2f, height * 2f / 3f, height);
        GUI.DrawTexture(plate, drawing);

        GUI.DrawTexture(new Rect(pad, 32f, 56f, 56f), Art("Seal"));
        Write(new Rect(pad + 64f, 28f, side - 42f, 34f), Label("Title"), Ink, GameFont.Medium);
        Write(new Rect(pad + 64f, 62f, side - 42f, 24f), Label("Project"), Muted, GameFont.Tiny);
        Rect chapter = new(pad, 100f, side, 32f);
        Widgets.DrawBoxSolid(chapter, new Color(0.02f, 0.12f, 0.25f, 0.4f));
        Rule(chapter, Muted);
        Write(chapter, $"CH. {stage:00}     /     {tower.Chapter.LabelCap}", Gold, GameFont.Small, TextAnchor.MiddleCenter);
        Rect balance = new(pad, 137, side, 25);
        Write(balance, "LA_Plan_Points".Translate(Math.Floor(tower.ModulePoints).ToString("0"),
            tower.PointsPerDay.ToString("0.#")), Benefit);
        TooltipHandler.TipRegion(balance, Label("PointHelp"));
        DrawSummary(new Rect(r.width - pad - side, 30f, side, r.height * .38f - 36f));

        for (int i = 0; i < Slots.Length; i++)
        {
            bool left = i % 2 == 0;
            float row = i switch { 0 => .65f, 1 => .41f, 2 => .32f, _ => .69f };
            var rect = new Rect(left ? pad : r.width - pad - side, r.height * row,
                side, Mathf.Min(88f, r.height * .128f));
            DrawSlot(i, rect, plate, left);
        }

        float y = r.height - 70f;
        if (Button(new Rect(pad, y, 82, 36), "Close".Translate()))
            Close();
        Write(new Rect(pad + 96, y, r.width - 2 * pad - 340, 36f), Label("Info"), Muted);
        if (stage >= 3)
        {
            float x = r.width - pad;
            if (Button(new Rect(x - 114, y, 114, 36), Label("Save"), true))
            {
                tower.ApplyModules(draft);
                Messages.Message(Label("Saved"), MessageTypeDefOf.TaskCompletion, historical: false);
                Close();
            }
            if (Button(new Rect(x - 213, y, 88, 36), Label("Reset")))
            {
                Array.Copy(tower.BlueprintPlan, draft, draft.Length);
                summary = new Summary(draft, stage);
            }
        }
    }

    private void DrawSlot(int index, Rect rect, Rect plate, bool left)
    {
        Slot slot = Slots[index];
        bool locked = stage < slot.Chapter;
        bool hover = !locked && Mouse.IsOver(rect);
        Color color = locked ? new Color(.66f, .81f, .94f, .78f) : hover ? Gold : Ink;
        Vector2 offset = Pins[stage - 1, index] * (plate.height / 1536f);
        Vector2 pin = new(plate.center.x + offset.x, plate.y + offset.y);
        Vector2 start = new(left ? rect.x : rect.xMax, rect.yMax);
        float edge = left ? rect.xMax : rect.x;
        float diagonal = Mathf.Min(Mathf.Abs(pin.y - start.y), Mathf.Abs(pin.x - edge) * .8f);
        Vector2 elbow = new(pin.x + (left ? -diagonal : diagonal), start.y);
        Widgets.DrawLine(start, elbow, color, 1.5f);
        Widgets.DrawLine(elbow, pin, Paper, 4f);
        Widgets.DrawLine(elbow, pin, color, 1.5f);
        GUI.color = color;
        GUI.DrawTexture(new Rect(pin.x - 8, pin.y - 8, 16, 16), Art("Pin"));
        GUI.color = Color.white;

        float size = Mathf.Min(rect.height - 10f, rect.width * .27f);
        Rect tile = new(rect.x, rect.y, size, size);
        Widgets.DrawBoxSolidWithOutline(tile, hover ? Panel : Paper, color);
        var module = slot.Find(draft[index]);
        if (!locked && module != null)
        {
            Outline(tile.ContractedBy(4), Muted);
            GUI.DrawTexture(tile.ContractedBy(size * .08f), ModuleIcon(slot));
            TooltipHandler.TipRegion(rect, module.Description());
        }
        else if (locked)
        {
            GUI.color = color;
            GUI.DrawTexture(tile.ContractedBy(size * .25f), Art("Lock"));
            GUI.color = Color.white;
        }
        else
        {
            Widgets.DrawBoxSolid(new Rect(tile.center.x - 12, tile.center.y - 1, 24, 2), color);
            Widgets.DrawBoxSolid(new Rect(tile.center.x - 1, tile.center.y - 12, 2, 24), color);
        }
        float x = tile.xMax + 12f;
        Write(new Rect(x, tile.center.y - 28, rect.xMax - x, 30),
            $"0{index + 1}  {Label(slot.Key)}", color, GameFont.Medium);
        string value = locked ? "LA_Plan_Locked".Translate(slot.Chapter).ToString()
            : slot.Tier == 0 ? Label("Preview")
            : !tower.TierAvailable(slot) ? Label("NeedPrevious")
            : module == null ? Label("Fit") : Label(module.Key);
        Write(new Rect(x, tile.center.y + 3, rect.xMax - x, 24), value, locked || module == null ? Muted : Gold);
        if (!locked && Widgets.ButtonInvisible(rect))
            Find.WindowStack.Add(new Picker(this, index));
    }

    private void DrawSummary(Rect r)
    {
        Write(new Rect(r.x, r.y, r.width - 55, 32), Label("Effects"), Ink, GameFont.Medium);
        Write(new Rect(r.xMax - 55, r.y, 55, 32), $"{summary.Count} / {Slots.Length}", Muted,
            GameFont.Small, TextAnchor.MiddleRight);
        float y = r.y + 36;
        Widgets.DrawBoxSolid(new Rect(r.x, y, r.width, 2), Muted);
        y += 6;
        if (summary.Count == 0)
            Write(new Rect(r.x, y, r.width, 26), Label("Empty"), Muted);
        float step = Mathf.Min(26f, (r.height - 42f) / Mathf.Max(1, summary.Totals.Count + summary.Rules.Count));
        foreach (var pair in summary.Totals)
        {
            if (pair.Value == 0)
                continue;
            bool positive = pair.Key == Stat.Output || pair.Key == Stat.Radiation;
            Write(new Rect(r.x, y, r.width - 56, step), Label(pair.Key.ToString()), Ink);
            Write(new Rect(r.xMax - 56, y, 56, step), Percent(pair.Value),
                positive == (pair.Value > 0) ? Benefit : Cost, GameFont.Small, TextAnchor.MiddleRight);
            y += step;
        }
        foreach (var module in summary.Rules)
        {
            string rule = Label(module.Key + "Rule");
            float height = Mathf.Min(Text.CalcHeight(rule, r.width) + 4f, step * 2f);
            GUI.color = Gold;
            Rect row = new(r.x, y, r.width, height);
            Widgets.Label(row, rule);
            TooltipHandler.TipRegion(row, rule);
            GUI.color = Color.white;
            y += height;
        }
    }

    private static void Write(Rect r, string text, Color color, GameFont font = GameFont.Small,
        TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        Text.Font = font;
        if (Text.CalcSize(text).x > r.width && font != GameFont.Tiny)
            Text.Font = font == GameFont.Medium ? GameFont.Small : GameFont.Tiny;
        if (Text.CalcSize(text).x > r.width)
        {
            TooltipHandler.TipRegion(r, text);
            text = text.Truncate(r.width);
        }
        GUI.color = color;
        Text.Anchor = anchor;
        Widgets.Label(r, text);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
    }

    private static void Rule(Rect r, Color color) =>
        Widgets.DrawBoxSolid(new Rect(r.x, r.yMax - 1, r.width, 1), color);

    private static void Outline(Rect r, Color color)
    {
        GUI.color = color;
        Widgets.DrawBox(r);
        GUI.color = Color.white;
    }

    private static bool Button(Rect r, string text, bool primary = false)
    {
        bool hover = Mouse.IsOver(r);
        Widgets.DrawBoxSolidWithOutline(r, primary ? (hover ? Ink : Gold) : hover ? Panel : Paper, Muted);
        Write(r, text, primary ? Paper : Ink, GameFont.Small, TextAnchor.MiddleCenter);
        return Widgets.ButtonInvisible(r);
    }

    private sealed class Picker : Window
    {
        private readonly Dialog_TowerBlueprint owner;
        private readonly int index;

        internal Picker(Dialog_TowerBlueprint owner, int index)
        {
            this.owner = owner;
            this.index = index;
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = closeOnCancel = closeOnClickedOutside = true;
            closeOnAccept = false;
        }

        public override Vector2 InitialSize => new(Mathf.Min(620f, UI.screenWidth - 40f),
            Mathf.Min(610f, UI.screenHeight - 40f));

        public override void DoWindowContents(Rect r)
        {
            Slot slot = Slots[index];
            var tower = owner.tower;
            bool available = tower.TierAvailable(slot);
            Widgets.DrawBoxSolidWithOutline(r, Panel, Muted);
            GUI.DrawTexture(new Rect(14, 6, 38, 38), ModuleIcon(slot));
            Write(new Rect(60, 8, r.width - 92, 36), Label(slot.Key) + "   /   " +
                (slot.Tier == 0 ? Label("Preview") : "LA_Plan_Tier".Translate(slot.Tier).ToString()), Ink, GameFont.Medium);
            string hint = slot.Tier == 0 ? Label("PreviewOnly") : !available ? Label("NeedPrevious") :
                "LA_Plan_Points".Translate(Math.Floor(tower.ModulePoints).ToString("0"), tower.PointsPerDay.ToString("0.#")).ToString()
                + "    " + Label("Spend");
            Write(new Rect(16, 47, r.width - 32, 26), hint, available ? Benefit : Gold);
            float step = (r.height - 138f) / slot.Options.Length;
            for (int i = 0; i < slot.Options.Length; i++)
            {
                Module module = slot.Options[i];
                Rect row = new(14, 78 + i * step, r.width - 28, step - 6);
                bool selected = owner.draft[index] == module.Key;
                bool known = available && tower.Learned(module.Key);
                Widgets.DrawBoxSolidWithOutline(row, Paper, selected ? Gold : Muted);
                if (known && Mouse.IsOver(row))
                    Widgets.DrawHighlight(row);
                Write(new Rect(row.x + 12, row.y + 3, row.width - 170, 26), Label(module.Key), selected ? Gold : Ink);
                Write(new Rect(row.x + 12, row.y + 28, row.width - 24, row.height - 30), module.Description(), Muted);
                Rect action = new(row.xMax - 154, row.y + 4, 144, 25);
                if (known)
                {
                    Write(action, Label(selected ? "Chosen" : "Select"), selected ? Gold : Benefit, GameFont.Small, TextAnchor.MiddleRight);
                    if (Widgets.ButtonInvisible(row))
                        Select(module.Key);
                }
                else if (slot.Tier > 0)
                {
                    string cost = "LA_Plan_Cost".Translate(slot.Cost);
                    if (available && tower.ModulePoints >= slot.Cost)
                    {
                        if (Button(action, cost, true) && tower.Research(slot, module))
                            Select(module.Key);
                    }
                    else
                        Write(action, cost, Muted, GameFont.Small, TextAnchor.MiddleRight);
                }
            }
            if (owner.draft[index] != null && Button(new Rect(14, r.height - 52, r.width - 28, 36), Label("Remove")))
                Select(null);
        }

        private void Select(string key)
        {
            owner.draft[index] = key;
            owner.summary = new Summary(owner.draft, owner.stage);
            Close();
        }
    }
}
