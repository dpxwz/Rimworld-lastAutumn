using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class Hediff_EnhancedPhysique
{
    private Pawn quarry;
    private Pawn stalled;
    private int nextScan, lockedUntil, progressTick, stalledUntil, nextTravelJump;
    private float closestDistance;
    internal Pawn Quarry => quarry;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref counterReadyTick, "counterReadyTick");
        Scribe_Values.Look(ref weakPointReadyTick, "weakPointReadyTick");
        Scribe_References.Look(ref counterTarget, "counterTarget");
        Scribe_Values.Look(ref dangerOrigin, "dangerOrigin");
        Scribe_Values.Look(ref regroupUntil, "regroupUntil");
        Scribe_References.Look(ref quarry, "quarry");
        Scribe_References.Look(ref stalled, "stalled");
        Scribe_Values.Look(ref lockedUntil, "lockedUntil");
        Scribe_Values.Look(ref progressTick, "progressTick");
        Scribe_Values.Look(ref closestDistance, "closestDistance");
        Scribe_Values.Look(ref stalledUntil, "stalledUntil");

        // Vanilla saves the hediff's instantiated abilities, including their cooldowns.
        if (Scribe.mode == LoadSaveMode.PostLoadInit && pawn != null)
        {
            List<Ability> powers = AllAbilitiesForReading;
            int oldCount = powers.Count;
            foreach (AbilityDef power in def.abilities)
            {
                if (!powers.Any(a => a.def == power))
                    powers.Add(AbilityUtility.MakeAbility(power, pawn));
            }
            if (powers.Count != oldCount)
                pawn.abilities?.Notify_TemporaryAbilitiesChanged();
        }
    }

    // The hunt is independent of mindState.enemyTarget, which vanilla can replace
    // whenever a melee attacker interrupts pursuit.
    private bool UpdateHunt()
    {
        int now = GenTicks.TicksGame;
        // Knockback temporarily despawns the victim. Keep the lock through
        // the flight, but only issue orders against a spawned pawn.
        if (quarry is { Spawned: false, Dead: false, Downed: false, ParentHolder: PawnFlyer flyer } &&
            flyer.Map == pawn.Map)
            return false;
        bool lost = quarry != null && !XueStrike.Enemy(pawn, quarry);
        if (!lost && now < nextScan)
            return false;
        nextScan = now + 60;
        if (now >= stalledUntil)
            stalled = null;
        if (!lost && quarry != null)
        {
            float distance = pawn.Position.DistanceTo(quarry.Position);
            if (distance < closestDistance - 0.5f || XueStrike.InReach(pawn, pawn.Position, quarry))
            {
                closestDistance = distance;
                progressTick = now;
            }
            else if (now - progressTick >= 300)
            {
                stalled = quarry;
                stalledUntil = now + 600;
                closestDistance = distance;
                progressTick = now;
            }
        }

        List<HuntRating> ratings = RateTargets(false);
        HuntRating best = default, current = default;
        foreach (HuntRating rating in ratings)
        {
            if (rating.target == quarry)
                current = rating;
            if (best.target == null || rating.BetterThan(best))
                best = rating;
        }
        if (current.target != null && (now < lockedUntil ||
            (best.rank == current.rank && best.score - current.score < 20f)))
            best = current;
        if (best.target != null)
            pawn.Map.GetComponent<MapComponent_XueHunt>()?.Track(this);
        PlanDoorApproach(best.target);
        if (best.target == quarry)
            return false;

        if (pawn.mindState.enemyTarget == quarry)
            pawn.mindState.enemyTarget = null;
        quarry = best.target;
        lockedUntil = now + 180;
        progressTick = now;
        nextWallSearch = nextTravelJump = 0;
        if (quarry != null)
        {
            closestDistance = pawn.Position.DistanceTo(quarry.Position);
            pawn.mindState.enemyTarget = quarry;
        }
        return true;
    }

    private readonly struct HuntRating
    {
        internal readonly Pawn target;
        internal readonly float score;
        internal readonly int rank;
        internal readonly string reasons;

        internal HuntRating(Pawn target, float score, string reasons)
        {
            this.target = target;
            this.score = score;
            this.reasons = reasons;
            rank = target.RaceProps.Humanlike ? 2 : target.RaceProps.Animal ? 0 : 1;
        }

        internal bool BetterThan(HuntRating other) => rank != other.rank ? rank > other.rank :
            score != other.score ? score > other.score : target.thingIDNumber < other.target.thingIDNumber;
    }

    private List<HuntRating> RateTargets(bool explain)
    {
        var results = new List<HuntRating>();
        Map map = pawn.Map;
        var snow = map.GetComponent<MapComponent_DeepSnow>();
        var jump = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueWallJump, true);
        var search = jump != null && jump.CanCast ? new WallJumpSearch(pawn) : null;
        foreach (Pawn target in map.mapPawns.AllPawnsSpawned)
        {
            if (!XueStrike.Enemy(pawn, target))
                continue;
            float distance = pawn.Position.DistanceTo(target.Position);
            bool adjacent = XueStrike.InReach(pawn, pawn.Position, target);
            bool canJump = false, covered = XueSnowVeil.Covered(snow, target.Position);
            foreach (IntVec3 offset in GenAdj.AdjacentCells)
            {
                IntVec3 cell = target.Position + offset;
                if (!cell.InBounds(map))
                    continue;
                covered |= XueSnowVeil.Covered(snow, cell);
                if (!canJump && !adjacent && search != null && distance <= WallRoute.MaxRange + 1.5f &&
                    XueStrike.InReach(pawn, cell, target) && search.Best(cell, out _))
                    canJump = true;
            }
            // Even while the jump recharges, a closed door need not cut off a hunt.
            if (!adjacent && !canJump && !pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly,
                mode: jump != null ? TraverseMode.PassDoors : TraverseMode.ByPawn))
                continue;
            results.Add(Rate(target, distance, canJump, covered, explain));
        }
        return results;
    }

    private HuntRating Rate(Pawn target, float distance, bool canJump, bool snow, bool explain)
    {
        float score = 0f;
        StringBuilder reasons = explain ? new StringBuilder() : null;
        void Add(string key, float points)
        {
            score += points;
            if (reasons != null && points != 0f)
                reasons.Append(("LastAutumn_Hunt" + key).Translate()).Append(' ')
                    .Append(points.ToString("+0.#;-0.#;0")).Append("   ");
        }

        float health = target.health.summaryHealth.SummaryHealthPercent;
        Add("Injury", (1f - health) * 50f);
        if (target.health.hediffSet.BleedRateTotal > 0.25f) Add("Bleeding", 15f);
        if (target.health.capacities.GetLevel(PawnCapacityDefOf.Moving) < 0.7f) Add("Moving", 20f);
        if (target.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < 0.7f) Add("Consciousness", 20f);
        if (target.stances.stunner.Stunned) Add("Stun", 15f);
        if (!target.Awake()) Add("Sleeping", 25f);
        if (target.WorkTagIsDisabled(WorkTags.Violent)) Add("Nonviolent", 40f);
        if (target.RaceProps.Humanlike && target.equipment?.Primary == null) Add("Unarmed", 25f);
        if (Ranged(target)) Add("Ranged", 20f);
        if (target.skills?.GetSkill(SkillDefOf.Melee) is SkillRecord skill)
            Add("Melee", skill.Level < 5 ? 25f : skill.Level < 10 ? 10f : skill.Level >= 15 ? -20f : 0f);
        if (target.story?.traits is TraitSet traits)
            foreach (Trait trait in traits.allTraits)
                if (!trait.Suppressed)
                {
                    if (trait.def.defName == "Tough") Add("Tough", -20f);
                    if (trait.def == TraitDefOf.Wimp) Add("Wimp", 25f);
                }
        float armor = SharpArmor(target);
        Add("Armor", armor < 0.25f ? 20f : armor >= 0.8f ? -30f : 0f);
        if (DangerousWeapon(target)) Add("Weapon", -20f);

        int allies = 0, guards = 0;
        // Only inspect the target's neighborhood, even during large raids.
        int count = GenRadial.NumCellsInRadius(5f);
        for (int i = 0; i < count; i++)
        {
            IntVec3 cell = target.Position + GenRadial.RadialPattern[i];
            if (!cell.InBounds(pawn.Map))
                continue;
            foreach (Thing thing in cell.GetThingList(pawn.Map))
            {
                if (thing is not Pawn other || other == target || !XueStrike.Enemy(pawn, other) ||
                    other.HostileTo(target) || !Active(other) || !GenSight.LineOfSight(cell, target.Position, pawn.Map))
                    continue;
                allies++;
                if (DangerousWeapon(other) || (!Ranged(other) && other.skills?.GetSkill(SkillDefOf.Melee).Level >= 15))
                    guards++;
            }
        }
        if (allies == 0) Add("Isolated", 35f);
        else Add("Support", -8f * allies);
        if (guards > 0) Add("Guards", -15f * guards);
        if (canJump) Add("Jump", 20f);
        if (snow) Add("Snow", 10f);
        Add("Distance", -distance * 0.5f);
        if (target == quarry && health < 0.5f) Add("Finish", 25f);
        if (target == stalled && GenTicks.TicksGame < stalledUntil) Add("Stalled", -80f);
        return new HuntRating(target, score, reasons?.ToString());
    }

    private static bool DangerousWeapon(Pawn target) =>
        target.equipment?.Primary is Thing weapon && weapon.def.IsMeleeWeapon &&
        weapon.GetStatValue(StatDefOf.MeleeWeapon_AverageDPS) >= 12f;

    // Match the gear tab: combine overlapping layers per body part before weighting coverage.
    private static float SharpArmor(Pawn target)
    {
        float bare = 1f - Mathf.Clamp01(target.GetStatValue(StatDefOf.ArmorRating_Sharp) * 0.5f);
        var apparel = target.apparel?.WornApparel;
        if (apparel == null || apparel.Count == 0)
            return 2f * (1f - bare);
        var exposure = new float[apparel.Count];
        for (int i = 0; i < apparel.Count; i++)
            exposure[i] = 1f - Mathf.Clamp01(apparel[i].GetStatValue(StatDefOf.ArmorRating_Sharp) * 0.5f);
        float total = 0f;
        foreach (BodyPartRecord part in target.RaceProps.body.AllParts)
        {
            float exposed = bare;
            for (int i = 0; i < apparel.Count; i++)
                if (apparel[i].def.apparel.CoversBodyPart(part))
                    exposed *= exposure[i];
            total += part.coverageAbs * (1f - exposed);
        }
        return Mathf.Clamp(total * 2f, 0f, 2f);
    }
}
