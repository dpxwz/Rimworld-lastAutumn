using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

internal sealed class Chapter5RoyalParty : IExposable
{
    internal const int RoyalCount = 3, GuardCount = 4;
    private bool announced, arrived;
    private List<Pawn> members = new();
    private List<Pawn> guards = new();

    internal List<Pawn> Members => members;
    internal bool Intact => arrived && members.Count == RoyalCount &&
        members.TrueForAll(p => p is { Dead: false, Destroyed: false });

    internal static bool IsGuest(Pawn p) =>
        p?.health?.hediffSet?.HasHediff(LastAutumnDefs.LastAutumn_RoyalGuest) == true;

    public void ExposeData()
    {
        Scribe_Values.Look(ref announced, "announced");
        Scribe_Values.Look(ref arrived, "arrived");
        Scribe_Collections.Look(ref members, "members", LookMode.Reference);
        Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
    }

    internal void Tick(Map map, IntVec3 tower, int elapsed)
    {
        if (arrived || elapsed < Chapter5Schedule.RelocationDay * GenDate.TicksPerDay) return;
        if (elapsed < Chapter5Schedule.ArrivalDay * GenDate.TicksPerDay)
        {
            if (!announced)
            {
                announced = true;
                Find.LetterStack.ReceiveLetter("LA_C5_Notice".Translate(), "LA_C5_NoticeText".Translate(),
                    LetterDefOf.NeutralEvent, map.Parent);
            }
            return;
        }
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null) return;

        // The underground evacuation surfaces near the tower without using a flying transporter.
        IntVec3 cell = IntVec3.Invalid;
        foreach (var c in GenRadial.RadialCellsAround(tower, 32f, false))
        {
            if (!c.InBounds(map) || !c.Standable(map) || c.Fogged(map) || c.GetFirstPawn(map) != null ||
                c.GetEdifice(map) != null || c.ContainsStaticFire(map)) continue;
            if (!cell.IsValid) cell = c;
            if (c.Roofed(map) && c.GetRoom(map)?.UsesOutdoorTemperature == false)
            {
                cell = c;
                break;
            }
        }
        if (!cell.IsValid && !RCellFinder.TryFindRandomPawnEntryCell(out cell, map,
                CellFinder.EdgeRoadChance_Friendly)) return;

        var party = new List<Pawn>();
        for (int i = 0; i < RoyalCount + GuardCount; i++)
        {
            bool guard = i >= RoyalCount;
            var kind = guard ? LastAutumnDefs.LastAutumn_RoyalGuard :
                i == 0 ? LastAutumnDefs.LastAutumn_RoyalMonarch : LastAutumnDefs.LastAutumn_RoyalHeir;
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction: kingdom, tile: map.Tile,
                forceGenerateNewPawn: true, allowDowned: false, mustBeCapableOfViolence: guard,
                developmentalStages: DevelopmentalStage.Adult));
            if (pawn == null)
            {
                foreach (var generated in party) generated.Destroy(DestroyMode.Vanish);
                return;
            }
            party.Add(pawn);
        }

        arrived = true;
        for (int i = 0; i < party.Count; i++)
        {
            var pawn = party[i];
            if (i < RoyalCount)
            {
                members.Add(pawn);
                var kind = pawn.kindDef;
                pawn.SetFaction(Faction.OfPlayer);
                if (pawn.kindDef != kind) pawn.ChangeKind(kind);
                pawn.health.AddHediff(LastAutumnDefs.LastAutumn_RoyalGuest);
                pawn.workSettings?.EnableAndInitialize();
            }
            else guards.Add(pawn);
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(cell, map, 4), map);
        }
        TravelWarmth.Equip(map, guards, false);
        LordMaker.MakeNewLord(kingdom, new LordJob_RoyalGuard(cell), map, guards);
        Find.LetterStack.ReceiveLetter("LA_C5_Arrived".Translate(), "LA_C5_ArrivedText".Translate(
            members[0].LabelShort, members[1].LabelShort, members[2].LabelShort),
            LetterDefOf.PositiveEvent, new LookTargets(members));
    }

    internal void Release()
    {
        var kingdom = LastAutumnCampaign.FindKingdom();
        var departing = new Dictionary<Map, List<Pawn>>();
        foreach (var p in members)
        {
            if (p == null || p.Dead || p.Destroyed) continue;
            var status = p.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_RoyalGuest);
            if (status != null) p.health.RemoveHediff(status);
            if (p.Spawned && p.Faction == Faction.OfPlayer && !p.IsPrisoner) p.SetFaction(kingdom);
            Depart(p);
        }
        foreach (var p in guards) Depart(p);
        foreach (var pair in departing)
            LordMaker.MakeNewLord(kingdom, new LordJob_ExitMapBest(LocomotionUrgency.Walk,
                canDig: false, canDefendSelf: true), pair.Key, pair.Value);

        void Depart(Pawn p)
        {
            if (p?.Spawned != true || p.Downed || p.IsPrisoner || p.Faction != kingdom) return;
            p.GetLord()?.Notify_PawnLost(p, PawnLostCondition.ForcedByQuest);
            if (!departing.TryGetValue(p.Map, out var group)) departing[p.Map] = group = new();
            group.Add(p);
        }
    }
}

public sealed class Alert_RoyalParty : Alert
{
    private static List<Pawn> Party =>
        Current.Game?.GetComponent<LastAutumnCampaign>()?.Director is { Active: true } d ? d.Court?.Members : null;

    public override string GetLabel()
    {
        var party = Party;
        if (party == null) return string.Empty;
        int alive = 0;
        foreach (var p in party)
            if (p is { Dead: false, Destroyed: false }) alive++;
        return "LA_C5_Alive".Translate(alive);
    }

    public override TaggedString GetExplanation()
    {
        var party = Party;
        if (party == null) return TaggedString.Empty;
        string text = "LA_C5_Protect".Translate();
        foreach (var p in party)
            if (p is { Dead: false, Destroyed: false }) text += "\n• " + p.LabelShort;
        return text;
    }

    public override AlertReport GetReport()
    {
        var party = Party;
        if (party == null || party.Count == 0) return false;
        var targets = new List<GlobalTargetInfo>();
        foreach (var p in party)
            if (p?.Spawned == true) targets.Add(p);
        if (targets.Count == 0) return true;
        return AlertReport.CulpritsAre(targets);
    }
}

public sealed class LordJob_RoyalGuard : LordJob
{
    private IntVec3 post;
    public LordJob_RoyalGuard() { }
    internal LordJob_RoyalGuard(IntVec3 post) => this.post = post;
    public override bool CanAutoAddPawns => false;
    public override StateGraph CreateGraph() => new() { StartingToil = new LordToil_DefendPoint(post) };
    public override void ExposeData() => Scribe_Values.Look(ref post, "post");
}
