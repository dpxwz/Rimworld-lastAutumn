using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

public sealed class Alert_RailwayGuns : Alert_Critical
{
    public override string GetLabel()
    {
        var boss = GameComponent_KingdomRailwayGunBoss.Instance;
        if (boss?.Active != true) return string.Empty;
        var a = boss.alpha;
        var b = boss.beta;
        var urgent = !a.Hostile || (b.Hostile && (a.Moving && !b.Moving || a.Moving == b.Moving && b.nextFire < a.nextFire)) ? b : a;
        return urgent.Name + " · " + (urgent.Moving ? "LA_RG_Moving".Translate() : urgent.Countdown);
    }

    public override TaggedString GetExplanation()
    {
        var boss = GameComponent_KingdomRailwayGunBoss.Instance;
        if (boss?.Active != true) return TaggedString.Empty;
        string status = "";
        foreach (var u in boss.Trains)
        {
            status += u.Name + "   " + (u.Moving ? "LA_RG_Moving".Translate() : u.Countdown) + "\n";
            if (u.Hostile) status += (u.retaliating ? "LA_RG_Under" : "LA_RG_Home").Translate() + "\n";
        }
        return status + "\n" + "LA_RG_InterceptDesc".Translate();
    }

    public override AlertReport GetReport()
    {
        var boss = GameComponent_KingdomRailwayGunBoss.Instance;
        if (boss?.Active != true) return false;
        var targets = new List<GlobalTargetInfo>();
        foreach (var u in boss.Trains)
        {
            if (!u.Hostile) continue;
            targets.Add(u.aim.IsValid && boss.Target(u) is { } map
                ? new GlobalTargetInfo(u.aim, map) : new GlobalTargetInfo(u.Fix));
        }
        return AlertReport.CulpritsAre(targets);
    }
}

public sealed class ChoiceLetter_RailwayDemand : ChoiceLetter
{
    private bool answered;
    public override bool CanDismissWithRightClick => false;
    // Present the choice when it arrives. A postponed demand must be allowed to expire.
    public override bool ShouldAutomaticallyOpenLetter => false;
    internal static void Send(Map home)
    {
        var letter = (ChoiceLetter_RailwayDemand)LetterMaker.MakeLetter(
            DefDatabase<LetterDef>.GetNamed("LastAutumn_RailwayDemand"));
        letter.Label = "LA_RG_Order".Translate();
        letter.Text = "LA_RG_Demand".Translate();
        letter.lookTargets = new LookTargets(home.Center, home);
        letter.StartTimeout(2 * GenDate.TicksPerDay);
        Find.LetterStack.ReceiveLetter(letter);
        letter.OpenLetter();
    }

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (ArchivedOnly || answered)
            {
                yield return Option_Close;
                yield break;
            }
            yield return new DiaOption("LA_RG_Refuse".Translate())
            {
                resolveTree = true, action = () => Find.LetterStack.RemoveLetter(this)
            };
            yield return new DiaOption("LA_RG_GiveUp".Translate())
            {
                resolveTree = true, action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "LA_RG_Confirm".Translate(), Surrender, destructive: true))
            };
            yield return Option_Postpone;
        }
    }

    private void Surrender()
    {
        if (answered || ArchivedOnly) return;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null) return;
        answered = true;
        Current.Game.GetComponent<LastAutumnCampaign>().Director?.Surrender();
        Find.LetterStack.RemoveLetter(this);
        var people = new List<Pawn>(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive);
        foreach (var p in people)
            if (!p.Dead && p.RaceProps.Humanlike && (p.Faction == Faction.OfPlayer || p.IsSlaveOfColony))
                p.SetFaction(kingdom);
        Current.Game.gameEnder.CheckOrUpdateGameOver();
        Find.LetterStack.ReceiveLetter("LA_RG_Order".Translate(), "LA_RG_Lost".Translate(), LetterDefOf.GameEnded);
    }

    public override void Removed()
    {
        base.Removed();
        if (answered) return;
        answered = true;
        Chapter5Director.RefuseDemand();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref answered, "answered");
    }
}
