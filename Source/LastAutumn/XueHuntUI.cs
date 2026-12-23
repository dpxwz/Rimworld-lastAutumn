using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class Hediff_EnhancedPhysique
{
    internal void AppendScores(StringBuilder text)
    {
        List<HuntRating> ratings = RateTargets(true);
        ratings.Sort((a, b) => b.rank != a.rank ? b.rank.CompareTo(a.rank) : b.score.CompareTo(a.score));
        text.AppendLine(pawn.LabelShortCap.Colorize(Color.cyan));
        if (quarry != null)
            text.AppendLine("LastAutumn_HuntStatus".Translate(quarry.LabelShortCap,
                Mathf.Max(0, lockedUntil - GenTicks.TicksGame).TicksToSeconds().ToString("0.0")));
        if (ratings.Count == 0)
            text.AppendLine("LastAutumn_HuntEmpty".Translate());
        foreach (HuntRating rating in ratings)
        {
            if (rating.target == quarry)
                text.Append("LastAutumn_HuntLocked".Translate().Colorize(Color.yellow)).Append(' ');
            text.Append(rating.target.LabelShortCap).Append("   ").AppendLine(rating.score.ToString("0.#"));
            text.AppendLine(rating.reasons).AppendLine();
        }
    }
}

public sealed class MapComponent_XueHunt : MapComponent
{
    private readonly List<Hediff_EnhancedPhysique> hunters = new();
    private static readonly Color Red = new(1f, 0.16f, 0.12f);

    public MapComponent_XueHunt(Map map) : base(map) { }

    internal void Track(Hediff_EnhancedPhysique hunter)
    {
        if (!hunters.Contains(hunter))
            hunters.Add(hunter);
    }

    internal static void ShowScores(Map map)
    {
        var text = new StringBuilder();
        foreach (Pawn hunter in map.mapPawns.AllPawnsSpawned)
            if (hunter.Faction?.HostileTo(Faction.OfPlayer) == true &&
                hunter.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_EnhancedPhysique)
                    is Hediff_EnhancedPhysique ai)
                ai.AppendScores(text);
        if (text.Length == 0)
            text.Append("LastAutumn_HuntNoHunter".Translate());
        else
            text.Insert(0, "LastAutumn_HuntOrder".Translate() + "\n\n");
        Find.WindowStack.Add(new Dialog_MessageBox(text.ToString(), title: "LastAutumn_HuntScores".Translate()));
    }

    public override void MapComponentOnGUI()
    {
        if (hunters.Count == 0 || Event.current.type != EventType.Repaint ||
            Find.CurrentMap != map || WorldRendererUtility.WorldSelected)
            return;
        for (int i = hunters.Count - 1; i >= 0; i--)
        {
            var ai = hunters[i];
            Pawn hunter = ai.pawn, target = ai.Quarry;
            if (hunter.MapHeld != map || hunter.Dead || hunter.Downed || hunter.IsPlayerControlled ||
                hunter.Faction?.HostileTo(Faction.OfPlayer) != true || target == null)
            {
                hunters.RemoveAt(i);
                continue;
            }
            if (!target.Spawned || target.Map != map || target.Dead || target.Downed ||
                target.Position.Fogged(map) || target.IsHiddenFromPlayer() || target.IsPsychologicallyInvisible())
                continue;

            Vector2 center = GenMapUI.LabelDrawPosFor(target, 0.9f);
            if (hunter.Spawned && Find.Selector.IsSelected(hunter) && !hunter.IsHiddenFromPlayer())
                Widgets.DrawLine(GenMapUI.LabelDrawPosFor(hunter, 0f), center, Red, 1.5f);
            DrawReticle(center, Color.black, 4f);
            DrawReticle(center, Red, 2f);
        }
    }

    private static void DrawReticle(Vector2 center, Color color, float width)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = i < 2 ? Vector2.right : Vector2.up;
            if (i % 2 != 0)
                dir = -dir;
            Widgets.DrawLine(center + dir * 3f, center + dir * 10f, color, width);
        }
        Widgets.DrawBoxSolid(new Rect(center.x - width / 2f, center.y - width / 2f, width, width), color);
    }
}
