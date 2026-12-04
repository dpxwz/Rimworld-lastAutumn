using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class CompProperties_UseEffectAddResearchProgress : CompProperties_UseEffect
{
    public float researchPoints = 1000f;

    public CompProperties_UseEffectAddResearchProgress()
    {
        compClass = typeof(CompUseEffect_AddResearchProgress);
    }

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (string error in base.ConfigErrors(parentDef))
            yield return error;

        if (researchPoints <= 0f)
            yield return "CompProperties_UseEffectAddResearchProgress requires researchPoints > 0.";
    }
}

public sealed class CompUseEffect_AddResearchProgress : CompUseEffect
{
    private CompProperties_UseEffectAddResearchProgress Props =>
        (CompProperties_UseEffectAddResearchProgress)props;

    public override AcceptanceReport CanBeUsedBy(Pawn p)
    {
        ResearchProjectDef project = Find.ResearchManager?.GetProject();
        if (project == null || project.IsFinished || project.baseCost <= 0f)
            return "LastAutumn_ResearchManualNoActiveProject".Translate();

        return base.CanBeUsedBy(p);
    }

    public override void DoEffect(Pawn usedBy)
    {
        base.DoEffect(usedBy);

        ResearchManager researchManager = Find.ResearchManager;
        ResearchProjectDef project = researchManager?.GetProject();
        if (project == null || project.IsFinished || project.baseCost <= 0f)
            return;

        researchManager.AddProgress(project, Props.researchPoints, usedBy);

        if (project.IsFinished)
        {
            Messages.Message(
                "LastAutumn_ResearchManualFinishedProject".Translate(project.LabelCap),
                usedBy,
                MessageTypeDefOf.PositiveEvent);
        }
        else
        {
            Messages.Message(
                "LastAutumn_ResearchManualAddedProgress".Translate(
                    project.LabelCap,
                    Mathf.RoundToInt(Props.researchPoints)),
                usedBy,
                MessageTypeDefOf.PositiveEvent);
        }
    }
}
