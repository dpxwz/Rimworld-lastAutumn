using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class Building_OutpostKingdomRadio : Building, IHackable
{
    private bool legacySabotaged;

    public CompHackable HackComp => GetComp<CompHackable>();
    public bool IsIntact => Spawned && !Destroyed;
    public bool IsHacked => HackComp?.IsHacked == true;
    public bool IsFunctional => IsIntact && !IsHacked;

    public void OnHacked(Pawn pawn = null)
    {
        Map?.GetComponent<MapComponent_Project144Raid>()?.OnOutpostRadioHacked(this, pawn);
    }

    public void OnLockedOut(Pawn pawn = null)
    {
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            Scribe_Values.Look(ref legacySabotaged, "sabotaged", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            CompHackable comp = HackComp;
            if (comp != null)
            {
                if (comp.defence <= 0f)
                    comp.defence = comp.Props.defence;
                if (legacySabotaged && !comp.IsHacked)
                    comp.HackNow();
            }

            legacySabotaged = false;
        }
    }
}
