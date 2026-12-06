using CutsceneFramework;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool endingFilmPending;
    private IntVec3 endingFilmLandmark = IntVec3.Invalid;

    private string SignedEndingFilm =>
        crownCharterSigned ? "LastAutumn_CrownEndingFilm" :
        assemblyRatified ? "LastAutumn_RebelEndingFilm" :
        independentCompactSigned ? "LastAutumn_IndependentEndingFilm" : null;

    private void ExposeEndingFilm()
    {
        Scribe_Values.Look(ref endingFilmPending, "endingFilmPending");
        Scribe_Values.Look(ref endingFilmLandmark, "endingFilmLandmark", IntVec3.Invalid);
    }

    internal void QueueEndingFilm(IntVec3 landmark)
    {
        endingFilmLandmark = landmark;
        endingFilmPending = true;
    }

    internal Command_Action EndingFilmCommand(Building_EnergyTower source)
    {
        if (source != tower || source?.Spawned != true || source.Faction != Faction.OfPlayer ||
            SignedEndingFilm == null)
            return null;

        return new Command_Action
        {
            defaultLabel = "LastAutumn_EndingFilmReplay".Translate(),
            defaultDesc = "LastAutumn_EndingFilmReplayDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/EnergyTowerCore"),
            action = () =>
            {
                if (CanPlayEndingFilm() && TryPlayEndingFilm())
                    endingFilmPending = false;
            }
        };
    }

    private bool CanPlayEndingFilm() =>
        Current.ProgramState == ProgramState.Playing && tower?.Spawned == true &&
        tower.Faction == Faction.OfPlayer && Find.CurrentMap == tower.Map &&
        !WorldRendererUtility.WorldSelected && !CutsceneManager.IsPlaying &&
        !WorldComponent_GravshipController.CutsceneInProgress &&
        Find.WindowStack.WindowOfType<Dialog_MessageBox>() == null;

    private bool TryPlayEndingFilm()
    {
        string name = SignedEndingFilm;
        if (name == null)
            return false;
        var def = DefDatabase<CutsceneDef>.GetNamedSilentFail(name);
        if (def == null)
            return false;
        Map map = tower.Map;
        // Upgraded saves have no recorded landmark. Let them replay without inventing
        // a signing event or looking for a building that may have been demolished.
        IntVec3 landmark = endingFilmLandmark.IsValid && endingFilmLandmark.InBounds(map)
            ? endingFilmLandmark : tower.Position;
        var context = new CutsceneContext { TargetMap = map }
            .WithTarget("energyTower", tower)
            .WithTarget("signingSite", landmark);
        return CutsceneManager.Play(def, context);
    }

    private void TryPlayPendingEndingFilm()
    {
        if (endingFilmPending && CanPlayEndingFilm() && TryPlayEndingFilm())
            endingFilmPending = false;
    }
}
