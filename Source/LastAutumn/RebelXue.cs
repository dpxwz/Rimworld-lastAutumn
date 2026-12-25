using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

internal static class RebelXueAssault
{
    internal static Pawn Spawn(Map map, Faction attackers)
    {
        if (map == null || attackers?.HostileTo(Faction.OfPlayer) != true ||
            !GameComponent_KingdomCommissarPush.TryFindAssaultEntryCell(map, out IntVec3 cell))
            return null;
        Pawn xue = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
            LastAutumnDefs.LastAutumn_RebelXue, faction: attackers, tile: map.Tile,
            allowDowned: false, mustBeCapableOfViolence: true, developmentalStages: DevelopmentalStage.Adult));
        if (xue == null) return null;

        GenSpawn.Spawn(xue, cell, map, Rot4.FromAngleFlat((map.Center - cell).AngleFlat));
        var team = new List<Pawn> { xue };
        TravelWarmth.Equip(map, team, caravan: false);
        LordMaker.MakeNewLord(attackers, new LordJob_AssaultColony(attackers,
            canKidnap: false, canTimeoutOrFlee: false, canSteal: false), map, team);
        return xue;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) })]
internal static class RebelXueGeneration
{
    static RebelXueGeneration()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RebelXueGeneration)).Patch();
    }

    private static void Prefix(ref PawnGenerationRequest request)
    {
        if (request.KindDef != LastAutumnDefs.LastAutumn_RebelXue)
            return;

        request.ForceGenerateNewPawn = true;
        request.FixedGender = request.KindDef.fixedGender;
        request.FixedBiologicalAge = request.FixedChronologicalAge = request.KindDef.minGenerationAge;
        request.FixedBirthName = "雪";
        request.CanGeneratePawnRelations = false;
        request.AllowPregnant = false;
        request.AllowAddictions = false;
        request.ForceNoGear = true;

        // Let vanilla generate the accompanying Ratkin endogenes before applying Type I.
        if (ModsConfig.BiotechActive && ModsConfig.IsActive("OARK.RatkinFaction.GeneExpand"))
            request.ForcedXenotype = DefDatabase<XenotypeDef>.GetNamed("OAGene_BiochemicalRatkinI");
    }

    private static void Postfix(Pawn __result)
    {
        Pawn pawn = __result;
        if (pawn == null || pawn.kindDef != LastAutumnDefs.LastAutumn_RebelXue)
            return;

        pawn.Name = new NameTriple("瑞莱茵", "雪", "雪");
        TraitSet traits = pawn.story.traits;
        for (int i = traits.allTraits.Count - 1; i >= 0; i--)
        {
            Trait trait = traits.allTraits[i];
            if (trait.sourceGene == null && !pawn.kindDef.forcedTraits.Any(t => t.def == trait.def && t.degree == trait.Degree))
                traits.RemoveTrait(trait);
        }

        foreach (var entry in pawn.kindDef.skills)
        {
            SkillRecord skill = pawn.skills.GetSkill(entry.Skill);
            skill.Level = entry.Range.min - skill.Aptitude;
            skill.xpSinceLastLevel = 0f;
            skill.passion = entry.Skill == SkillDefOf.Melee ? Passion.Major :
                entry.Skill == SkillDefOf.Medicine ? Passion.Minor : Passion.None;
        }

        // Use the elite's required pieces only, without rolling optional apparel or a rifle.
        foreach (ThingDef def in pawn.kindDef.apparelRequired)
            pawn.apparel.Wear((Apparel)MakeGear(def, GenStuff.DefaultStuffFor(def)), false);
        pawn.equipment.AddEquipment(MakeGear(LastAutumnDefs.RK_Dagger, ThingDefOf.Steel));

        ThingWithComps MakeGear(ThingDef def, ThingDef stuff)
        {
            var gear = (ThingWithComps)ThingMaker.MakeThing(def, stuff);
            gear.TryGetComp<CompQuality>()?.SetQuality(pawn.kindDef.itemQuality, ArtGenerationContext.Outsider);
            return gear;
        }
    }
}

public sealed class Hediff_EnhancedHealing : Hediff
{
    public override void PostTickInterval(int delta)
    {
        base.PostTickInterval(delta);
        // Pawn_HealthTracker processes stage regeneration only with Anomaly enabled.
        if (ModsConfig.AnomalyActive || !pawn.IsHashIntervalTick(15, delta))
            return;

        HediffSet set = pawn.health.hediffSet;
        float remaining = CurStage.regeneration * 15f / GenDate.TicksPerDay;
        foreach (Hediff h in set.hediffs)
        {
            if (h is not Hediff_Injury injury)
                continue;
            float healed = Math.Min(remaining, injury.Severity);
            injury.Heal(healed);
            set.Notify_Regenerated(healed);
            remaining -= healed;
            if (remaining <= 0f)
                return;
        }

        // As with ghoul regeneration, regrow one part at a time on a healthy, natural parent.
        foreach (Hediff h in set.hediffs)
        {
            if (h is not Hediff_MissingPart missing || missing.Part.parent is not BodyPartRecord parent ||
                set.GetFirstHediffMatchingPart<Hediff_Injury>(parent) != null ||
                set.GetFirstHediffMatchingPart<Hediff_MissingPart>(parent) != null ||
                set.GetFirstHediffMatchingPart<Hediff_AddedPart>(parent) != null)
                continue;
            BodyPartRecord part = missing.Part;
            pawn.health.RemoveHediff(missing);
            Hediff wound = pawn.health.AddHediff(HediffDefOf.Misc, part);
            float health = set.GetPartHealth(part);
            wound.Severity = Math.Max(health - 1f, health * 0.9f);
            set.Notify_Regenerated(health - wound.Severity);
            return;
        }
    }
}
