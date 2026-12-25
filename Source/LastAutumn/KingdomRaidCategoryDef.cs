using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public enum KingdomLootSpecialKind
{
    None = 0,
    PrefabTechprint,
    DecoderTechprint,
    RandomVanillaTechprint,
    SkillNeurotrainer
}

public sealed class KingdomLootOption
{
    public float weight = 1f;
    public KingdomLootSpecialKind special = KingdomLootSpecialKind.None;
    public ThingDef thingDef;
    public SkillDef skillDef;
    public IntRange countRange = IntRange.One;
    public bool minified;
    public List<ThingDef> allowedStuffs;
    public bool overrideQuality;
    public QualityCategory minQuality = QualityCategory.Normal;
    public QualityCategory maxQuality = QualityCategory.Normal;
    public bool bulkResource;

    internal IEnumerable<string> ConfigErrors(string context)
    {
        if (weight <= 0f)
            yield return $"{context}: option weight must be positive.";
        if (countRange.min < 1 || countRange.max < countRange.min)
            yield return $"{context}: invalid countRange {countRange}.";
        if (overrideQuality && maxQuality < minQuality)
            yield return $"{context}: maxQuality ({maxQuality}) < minQuality ({minQuality}).";
        if (special == KingdomLootSpecialKind.None && thingDef == null)
            yield return $"{context}: standard loot option requires thingDef.";
        if (special == KingdomLootSpecialKind.SkillNeurotrainer && skillDef == null)
            yield return $"{context}: SkillNeurotrainer option requires skillDef.";
        if (minified && thingDef != null && thingDef.minifiedDef == null)
            yield return $"{context}: {thingDef.defName} is marked minified but has no minifiedDef.";
    }
}

public sealed class KingdomLootRule
{
    public float chance = 1f;
    public bool highValueLight;
    public bool bulkResource;
    public bool requireChapter5;
    public List<KingdomLootOption> options = new();
    public List<KingdomLootOption> fallbackOptions = new();

    internal IEnumerable<string> ConfigErrors(string context)
    {
        if (chance <= 0f || chance > 1f)
            yield return $"{context}: chance {chance} must be in (0, 1].";
        if (options.NullOrEmpty())
            yield return $"{context}: options list is empty.";
        else
        {
            for (int i = 0; i < options.Count; i++)
                foreach (string err in options[i].ConfigErrors($"{context}.options[{i}]"))
                    yield return err;
        }
        if (!fallbackOptions.NullOrEmpty())
        {
            for (int i = 0; i < fallbackOptions.Count; i++)
                foreach (string err in fallbackOptions[i].ConfigErrors($"{context}.fallbackOptions[{i}]"))
                    yield return err;
        }
    }
}

public sealed class KingdomRaidCategoryDef : Def
{
    public string outpostLabel;
    public string convoyLabel;
    public float outpostWeight = 1f;
    public float convoyWeight = 1f;
    public float threatPointsFactor = 1f;
    public List<KingdomLootRule> lootRules = new();

    internal string GetBackendLabel(bool isConvoy) =>
        isConvoy ? (convoyLabel ?? label ?? defName) : (outpostLabel ?? label ?? defName);

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string err in base.ConfigErrors())
            yield return err;
        if (outpostWeight < 0f || convoyWeight < 0f)
            yield return "outpostWeight and convoyWeight cannot be negative.";
        if (outpostWeight <= 0f && convoyWeight <= 0f)
            yield return "at least one of outpostWeight or convoyWeight must be positive.";
        if (threatPointsFactor <= 0f)
            yield return "threatPointsFactor must be positive.";
        if (lootRules.NullOrEmpty())
            yield return "lootRules cannot be empty.";
        else
        {
            for (int i = 0; i < lootRules.Count; i++)
                foreach (string err in lootRules[i].ConfigErrors($"lootRules[{i}]"))
                    yield return err;
        }
    }
}

// Backend-only persistence for outpost/convoy site categories. Never surfaced in player UI.
public sealed class KingdomRaidCategoryRegistry : WorldComponent
{
    private Dictionary<int, KingdomRaidCategoryDef> siteCategories = new();
    private List<int> tmpKeys;
    private List<KingdomRaidCategoryDef> tmpValues;

    public KingdomRaidCategoryRegistry(World world) : base(world) { }

    internal static KingdomRaidCategoryRegistry Instance =>
        Find.World?.GetComponent<KingdomRaidCategoryRegistry>();

    internal static void Register(Site site, KingdomRaidCategoryDef category)
    {
        if (site == null || category == null || Instance is not { } reg)
            return;
        reg.siteCategories[site.ID] = category;
    }

    internal static KingdomRaidCategoryDef Get(Site site)
    {
        if (site == null || Instance is not { } reg)
            return null;
        return reg.siteCategories.TryGetValue(site.ID, out KingdomRaidCategoryDef cat) ? cat : null;
    }

    internal static KingdomRaidCategoryDef GetOrRoll(Site site, bool isConvoy)
    {
        if (site != null && Get(site) is { } existing)
            return existing;
        KingdomRaidCategoryDef rolled = KingdomRaidLoot.RollCategory(isConvoy);
        if (site != null && rolled != null)
            Register(site, rolled);
        return rolled;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.Saving && siteCategories != null && Find.WorldObjects != null)
            PruneStaleSites();
        Scribe_Collections.Look(ref siteCategories, "siteCategories", LookMode.Value, LookMode.Def,
            ref tmpKeys, ref tmpValues);
        siteCategories ??= new();
    }

    private void PruneStaleSites()
    {
        var liveIds = new HashSet<int>();
        foreach (WorldObject obj in Find.WorldObjects.AllWorldObjects)
            if (obj is Site)
                liveIds.Add(obj.ID);

        var stale = new List<int>();
        foreach (int id in siteCategories.Keys)
            if (!liveIds.Contains(id))
                stale.Add(id);
        for (int i = 0; i < stale.Count; i++)
            siteCategories.Remove(stale[i]);
    }
}

internal static class KingdomRaidLoot
{
    internal const float ConvoyBulkCountScale = 0.75f;
    internal const float ConvoyHighValueChanceFactor = 1.25f;
    internal const float ConvoyHighValueChanceCap = 0.95f;
    private static readonly IntRange UniversalMealRange = new(6, 10);

    internal static KingdomRaidCategoryDef RollCategory(bool isConvoy)
    {
        List<KingdomRaidCategoryDef> all = DefDatabase<KingdomRaidCategoryDef>.AllDefsListForReading;
        if (all.NullOrEmpty())
            return null;
        return all.RandomElementByWeightWithFallback(
            c => Math.Max(0f, isConvoy ? c.convoyWeight : c.outpostWeight),
            fallback: all[0]);
    }

    internal static List<Thing> GenerateLoot(KingdomRaidCategoryDef category, bool isConvoy)
    {
        var result = new List<Thing>();

        // Universal expedition baseline: survival meals on every raid.
        int baseMeals = ScaleCount(UniversalMealRange.RandomInRange, isConvoy, bulkResource: true);
        AddThings(result, ThingDefOf.MealSurvivalPack, baseMeals, option: null);

        if (category == null || category.lootRules.NullOrEmpty())
            return result;

        ResearchProjectDef prefabProject = LastAutumnDefs.ResolvePrefabricatedMaterialResearch();
        bool needsPrefabPrint = prefabProject != null && !prefabProject.IsFinished && !prefabProject.TechprintRequirementMet;
        ResearchProjectDef decoderProject = LastAutumnDefs.ResolveEnergyTowerDecoderResearch();
        bool needsDecoderPrint = decoderProject != null && !decoderProject.IsFinished && !decoderProject.TechprintRequirementMet;
        bool isChapter5 = (Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter?.number ?? 0) >= 5;

        for (int i = 0; i < category.lootRules.Count; i++)
        {
            KingdomLootRule rule = category.lootRules[i];
            float chance = rule.chance;
            if (chance < 1f && isConvoy && rule.highValueLight)
                chance = Mathf.Min(ConvoyHighValueChanceCap, chance * ConvoyHighValueChanceFactor);
            if (chance < 1f && !Rand.Chance(chance))
                continue;

            KingdomLootOption chosen;
            if (rule.requireChapter5 && !isChapter5)
                chosen = PickOption(rule.fallbackOptions);
            else
                chosen = PickOption(rule.options);

            if (chosen == null)
                continue;

            ThingDef def = ResolveOptionDef(chosen, rule.fallbackOptions, needsPrefabPrint, needsDecoderPrint,
                out KingdomLootOption finalOption);
            if (def == null || finalOption == null)
                continue;

            bool isBulk = rule.bulkResource || finalOption.bulkResource;
            int count = ScaleCount(finalOption.countRange.RandomInRange, isConvoy, isBulk);
            AddThings(result, def, count, finalOption);
        }

        return result;
    }

    private static int ScaleCount(int rawCount, bool isConvoy, bool bulkResource)
    {
        if (!isConvoy || !bulkResource)
            return Math.Max(1, rawCount);
        return Math.Max(1, Mathf.FloorToInt(rawCount * ConvoyBulkCountScale));
    }

    private static KingdomLootOption PickOption(List<KingdomLootOption> options)
    {
        if (options.NullOrEmpty())
            return null;
        if (options.Count == 1)
            return options[0];
        return options.RandomElementByWeight(o => Math.Max(0.0001f, o.weight));
    }

    private static ThingDef ResolveOptionDef(
        KingdomLootOption option,
        List<KingdomLootOption> fallbackOptions,
        bool needsPrefabPrint,
        bool needsDecoderPrint,
        out KingdomLootOption finalOption)
    {
        finalOption = option;
        switch (option.special)
        {
            case KingdomLootSpecialKind.None:
                return option.thingDef;

            case KingdomLootSpecialKind.PrefabTechprint:
                if (needsPrefabPrint && LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef() is { } prefabTp)
                    return prefabTp;
                return ResolveFallback(fallbackOptions, out finalOption);

            case KingdomLootSpecialKind.DecoderTechprint:
                if (needsDecoderPrint && LastAutumnDefs.ResolveEnergyTowerDecoderTechprintDef() is { } decoderTp)
                    return decoderTp;
                return ResolveFallback(fallbackOptions, out finalOption);

            case KingdomLootSpecialKind.RandomVanillaTechprint:
                if (TryPickVanillaTechprint() is { } vanillaTp)
                    return vanillaTp;
                return ResolveFallback(fallbackOptions, out finalOption);

            case KingdomLootSpecialKind.SkillNeurotrainer:
                return ResolveSkillNeurotrainer(option.skillDef);

            default:
                return null;
        }
    }

    private static ThingDef ResolveFallback(List<KingdomLootOption> fallbackOptions, out KingdomLootOption finalOption)
    {
        finalOption = PickOption(fallbackOptions);
        if (finalOption == null)
            return null;
        return finalOption.special == KingdomLootSpecialKind.SkillNeurotrainer
            ? ResolveSkillNeurotrainer(finalOption.skillDef)
            : finalOption.thingDef;
    }

    private static ThingDef TryPickVanillaTechprint()
    {
        var needed = new List<ResearchProjectDef>();
        foreach (ResearchProjectDef proj in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
        {
            if (proj.TechprintCount <= 0 || proj.Techprint == null || proj.techprintCommonality <= 0f)
                continue;
            if (proj.defName == "LastAutumn_PrefabricatedMaterialResearch" ||
                proj.defName == "LastAutumn_EnergyTowerDecoderResearch" ||
                proj.defName == "LastAutumn_GuerrillaExperimentalUniforms")
                continue;
            if (proj.techLevel != TechLevel.Industrial && proj.techLevel != TechLevel.Spacer)
                continue;
            if (!proj.IsFinished && !proj.TechprintRequirementMet)
                needed.Add(proj);
        }
        if (needed.Count == 0)
            return null;
        return needed.RandomElementByWeight(p => p.techprintCommonality).Techprint;
    }

    private static ThingDef ResolveSkillNeurotrainer(SkillDef skill)
    {
        if (skill == null)
            return null;
        string expected = $"{ThingDefGenerator_Neurotrainer.NeurotrainerDefPrefix}_{skill.defName}";
        if (DefDatabase<ThingDef>.GetNamedSilentFail(expected) is { } direct)
            return direct;
        foreach (ThingDef td in DefDatabase<ThingDef>.AllDefsListForReading)
            if (td.GetCompProperties<CompProperties_UseEffect_LearnSkill>()?.skill == skill)
                return td;
        return null;
    }

    private static void AddThings(List<Thing> target, ThingDef def, int count, KingdomLootOption option)
    {
        if (def == null || count <= 0)
            return;

        if (option?.minified == true && def.minifiedDef != null)
        {
            for (int i = 0; i < count; i++)
            {
                Thing building = CreateSingleThing(def, option);
                if (building != null)
                    target.Add(building.MakeMinified());
            }
            return;
        }

        if (def.stackLimit <= 1)
        {
            for (int i = 0; i < count; i++)
            {
                Thing item = CreateSingleThing(def, option);
                if (item != null)
                    target.Add(item);
            }
            return;
        }

        for (int left = count; left > 0; left -= def.stackLimit)
        {
            ThingDef stuff = PickStuff(def, option);
            Thing stack = ThingMaker.MakeThing(def, stuff);
            stack.stackCount = Math.Min(left, def.stackLimit);
            target.Add(stack);
        }
    }

    private static Thing CreateSingleThing(ThingDef def, KingdomLootOption option)
    {
        ThingDef stuff = PickStuff(def, option);
        Thing thing = ThingMaker.MakeThing(def, stuff);
        if (thing.TryGetComp<CompQuality>() is { } quality)
        {
            QualityCategory q = option?.overrideQuality == true
                ? RollQuality(option.minQuality, option.maxQuality)
                : RollQuality(QualityCategory.Normal, QualityCategory.Good);
            quality.SetQuality(q, ArtGenerationContext.Outsider);
        }
        return thing;
    }

    private static ThingDef PickStuff(ThingDef def, KingdomLootOption option)
    {
        if (!def.MadeFromStuff)
            return null;
        if (option?.allowedStuffs is { Count: > 0 } allowed)
        {
            var valid = new List<ThingDef>(allowed.Count);
            for (int i = 0; i < allowed.Count; i++)
            {
                ThingDef candidate = allowed[i];
                if (candidate != null && candidate.IsStuff && candidate.stuffProps?.CanMake(def) == true)
                    valid.Add(candidate);
            }
            if (valid.Count > 0)
                return valid.RandomElement();
        }
        return GenStuff.RandomStuffByCommonalityFor(def);
    }

    private static QualityCategory RollQuality(QualityCategory min, QualityCategory max)
    {
        int lo = (int)min;
        int hi = Math.Max(lo, (int)max);
        return (QualityCategory)Rand.RangeInclusive(lo, hi);
    }
}
