using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal sealed class Dialog_CampLauncher : Window
{
    private const float Row = 36f;
    private readonly Building_CampLauncher station;
    private readonly List<ThingDef> catalog = new();
    private readonly Dictionary<ThingDef, int> stock = new();
    private readonly List<ThingDefCountClass> order = new();
    private readonly List<string> quantities = new();
    private List<ThingDef> filtered;
    private WorldObject_RefugeeCamp camp;
    private int days;
    private bool late;
    private string dayText, search = "", route;
    private Vector2 catalogScroll, orderScroll;

    public override Vector2 InitialSize => new(900f, 680f);

    internal Dialog_CampLauncher(Building_CampLauncher station)
    {
        this.station = station;
        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        days = station.IntervalDays;
        dayText = days.ToString();
        late = station.SendLate;
        if (station.Destination?.Spawned == true) SelectCamp(station.Destination);
        foreach (var line in station.Manifest) Add(line.thingDef, line.count);

        // Keep temporarily unavailable goods selectable for recurring shipments.
        foreach (Thing item in station.Map.listerThings.AllThings)
            if (item.def.category == ThingCategory.Item && !item.Position.Fogged(station.Map) &&
                !item.IsForbidden(Faction.OfPlayer) && item.GetRotStage() == RotStage.Fresh)
                stock[item.def] = Stock(item.def) + item.stackCount;
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            if (def.category == ThingCategory.Item && def.EverHaulable && def.EverStorable(false) &&
                !def.IsCorpse && !def.destroyOnDrop && !typeof(MinifiedThing).IsAssignableFrom(def.thingClass))
                catalog.Add(def);
        catalog.Sort((a, b) => (Stock(a) > 0) == (Stock(b) > 0)
            ? string.Compare(a.label, b.label, StringComparison.CurrentCulture)
            : (Stock(a) > 0 ? -1 : 1));
        filtered = catalog;
    }

    private int Stock(ThingDef def) => stock.TryGetValue(def, out int count) ? count : 0;

    private void Add(ThingDef def, int count)
    {
        if (order.Exists(x => x.thingDef == def)) return;
        order.Add(new ThingDefCountClass(def, count));
        quantities.Add(count.ToString());
    }

    private void SelectCamp(WorldObject_RefugeeCamp value)
    {
        camp = value;
        var report = station.Route(camp, out float fuel, false);
        route = report ? "LA_CampPod_Fuel".Translate(fuel.ToString("0.##")) : report.Reason;
    }

    internal static void ChooseCamp(Building_CampLauncher station, Action<WorldObject_RefugeeCamp> choose, bool manual)
    {
        var options = new List<FloatMenuOption>();
        foreach (var camp in LastAutumnRefugeeSystem.GetAllPlayerCamps())
        {
            var report = station.Route(camp, out float fuel, manual);
            string info = report ? "LA_CampPod_Fuel".Translate(fuel.ToString("0.##")) : report.Reason;
            options.Add(new FloatMenuOption(camp.Label + " · " + info, report ? () => choose(camp) : null));
        }
        if (options.Count == 0) options.Add(new FloatMenuOption("LA_CampPod_NoDestination".Translate(), null));
        Find.WindowStack.Add(new FloatMenu(options));
    }

    public override void DoWindowContents(Rect rect)
    {
        if (!station.Spawned || station.Faction != Faction.OfPlayer) { Close(); return; }
        var oldAnchor = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleLeft;
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(0, 0, rect.width - 40, 36), "LA_CampPod_Set".Translate());
        Text.Font = GameFont.Small;
        float w = rect.width, split = Mathf.Floor(w * 0.46f);
        if (Widgets.ButtonText(new Rect(0, 46, split - 8, 32), camp?.Label ?? "LA_CampPod_Select".Translate()))
            ChooseCamp(station, SelectCamp, false);
        Widgets.Label(new Rect(split + 8, 46, 160, 32), "LA_CampPod_Interval".Translate());
        Widgets.TextFieldNumeric(new Rect(split + 170, 46, 70, 32), ref days, ref dayText, 1, 9999);
        if (route != null) Widgets.Label(new Rect(split + 252, 46, w - split - 252, 32), route);
        if (Widgets.RadioButtonLabeled(new Rect(0, 88, split - 8, 30), "LA_CampPod_Full".Translate(), !late))
            late = false;
        if (Widgets.RadioButtonLabeled(new Rect(split + 8, 88, w - split - 8, 30), "LA_CampPod_Late".Translate(), late))
            late = true;
        Widgets.Label(new Rect(0, 121, w, 44), "LA_CampPod_Hint".Translate());
        Widgets.Label(new Rect(0, 173, 148, 30), "LA_CampPod_Search".Translate());
        string input = Widgets.TextField(new Rect(148, 173, split - 156, 30), search);
        if (input != search)
        {
            search = input;
            catalogScroll = Vector2.zero;
            filtered = search.NullOrEmpty() ? catalog : catalog.FindAll(def =>
                def.label.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                def.defName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        Widgets.Label(new Rect(split + 8, 173, w - split - 8, 30), "LA_CampPod_Manifest".Translate());
        DrawCatalog(new Rect(0, 210, split - 8, rect.height - 310));
        DrawOrder(new Rect(split + 8, 210, w - split - 8, rect.height - 310));

        float mass = 0f;
        foreach (var line in order)
            mass += line.thingDef.GetStatValueAbstract(StatDefOf.Mass) * line.count;
        bool heavy = mass > Building_CampLauncher.Capacity + 0.0001f;
        var summary = "LA_CampPod_Mass".Translate(mass.ToString("0.##"), Building_CampLauncher.Capacity);
        Widgets.Label(new Rect(split + 8, rect.height - 95, w - split - 8, 32),
            heavy ? summary.Colorize(ColorLibrary.RedReadable) : summary.ToString());
        if (Widgets.ButtonText(new Rect(0, rect.height - 44, 180, 38), "LA_CampPod_Clear".Translate()))
        {
            station.Configure(null, days, late, new());
            Close();
        }
        if (Widgets.ButtonText(new Rect(w - 306, rect.height - 44, 146, 38), "Cancel".Translate())) Close();
        if (Widgets.ButtonText(new Rect(w - 150, rect.height - 44, 150, 38), "LA_CampPod_Save".Translate()))
        {
            var report = station.Route(camp, out _, false);
            if (!report || heavy || order.Count == 0)
                Messages.Message(!report ? report.Reason : heavy ? "TooBigTransporterSingleMassUsage".Translate() :
                    "LA_CampPod_Empty".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            else
            {
                station.Configure(camp, days, late, order);
                Close();
            }
        }
        Text.Anchor = oldAnchor;
    }

    private static void ItemLabel(ThingDef def, float y, float width)
    {
        Widgets.DefIcon(new Rect(3, y + 3, 30, 30), def);
        var rect = new Rect(39, y, width - 39, Row);
        Widgets.Label(rect, def.LabelCap.ToString().Truncate(rect.width));
        TooltipHandler.TipRegion(rect, def.LabelCap);
    }

    private void DrawCatalog(Rect rect)
    {
        Widgets.DrawMenuSection(rect);
        rect = rect.ContractedBy(4);
        float width = rect.width - 18;
        Widgets.BeginScrollView(rect, ref catalogScroll, new Rect(0, 0, width, filtered.Count * Row));
        int start = Math.Max(0, (int)(catalogScroll.y / Row));
        for (int i = start; i < filtered.Count && i * Row < catalogScroll.y + rect.height; i++)
        {
            ThingDef def = filtered[i];
            float y = i * Row;
            var row = new Rect(0, y, width, Row);
            Widgets.DrawHighlightIfMouseover(row);
            ItemLabel(def, y, width - 102);
            Widgets.Label(new Rect(width - 98, y, 63, Row), Stock(def).ToString());
            bool selected = order.Exists(x => x.thingDef == def);
            Widgets.Label(new Rect(width - 25, y, 25, Row), selected ? "✓" : "+");
            if (!selected && Widgets.ButtonInvisible(row))
            {
                Add(def, 1);
                orderScroll.y = Mathf.Max(0, order.Count * Row - rect.height);
            }
        }
        Widgets.EndScrollView();
    }

    private void DrawOrder(Rect rect)
    {
        Widgets.DrawMenuSection(rect);
        rect = rect.ContractedBy(4);
        float width = rect.width - 18;
        Widgets.BeginScrollView(rect, ref orderScroll, new Rect(0, 0, width, order.Count * Row));
        for (int i = 0; i < order.Count; i++)
        {
            var line = order[i];
            float y = i * Row;
            ItemLabel(line.thingDef, y, width - 176);
            Widgets.Label(new Rect(width - 172, y, 62, Row), station.Loaded(line.thingDef) + " /");
            string input = quantities[i];
            Widgets.TextFieldNumeric(new Rect(width - 108, y + 3, 70, 30), ref line.count, ref input, 1, 999999);
            quantities[i] = input;
            if (Widgets.ButtonText(new Rect(width - 32, y + 3, 30, 30), "×"))
            {
                order.RemoveAt(i);
                quantities.RemoveAt(i);
                break;
            }
        }
        Widgets.EndScrollView();
    }
}
