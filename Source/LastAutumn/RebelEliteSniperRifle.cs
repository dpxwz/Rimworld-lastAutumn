using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

// The vanilla tooltip otherwise counts the wall next to the target as a chance to miss.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(ShotReport), nameof(ShotReport.HitReportFor))]
internal static class RebelSniperShotReport
{
    private static readonly AccessTools.StructFieldRef<ShotReport, float> BlockChance =
        AccessTools.StructFieldRefAccess<ShotReport, float>("coversOverallBlockChance");

    static RebelSniperShotReport()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RebelSniperShotReport)).Patch();
    }

    private static void Postfix(Verb verb, ref ShotReport __result)
    {
        if (verb is Verb_RebelSniper)
            BlockChance(ref __result) = 0f;
    }
}

public sealed class Verb_RebelSniper : Verb_Shoot
{
    protected override bool TryCastShot()
    {
        if (Projectile == null || !TryFindShootLineFromTo(caster.Position, currentTarget, out ShootLine line))
            return false;

        // Roll aim normally. Cover is rolled once, when the round reaches each building.
        ShotReport report = ShotReport.HitReportFor(caster, this, currentTarget);
        bool onTarget = Rand.Chance(report.AimOnTargetChance_IgnoringPosture);
        if (!onTarget)
        {
            // With a map the vanilla scatter routine clips the trajectory at the first wall.
            line.ChangeDestToMissWild(report.AimOnTargetChance_StandardTarget, false, null);
        }

        ProjectileHitFlags flags = onTarget ? ProjectileHitFlags.IntendedTarget : ProjectileHitFlags.None;
        if (canHitNonTargetPawnsNow && (onTarget || Rand.Chance(0.5f)))
            flags |= ProjectileHitFlags.NonTargetPawns;

        lastShotTick = Find.TickManager.TicksGame;
        var round = (Bullet_RebelSniper)GenSpawn.Spawn(Projectile, line.Source, caster.Map);
        round.Launch(caster, caster.DrawPos, onTarget ? currentTarget : new LocalTargetInfo(line.Dest),
            currentTarget, flags, preventFriendlyFire, EquipmentSource);
        if (CasterIsPawn)
            CasterPawn.records.Increment(RecordDefOf.ShotsFired);
        return true;
    }
}

public sealed class Bullet_RebelSniper : Bullet
{
    private const int HitPointsPerDamage = 40;
    private int initialDamage;
    private int remainingDamage;
    private float initialPenetration;
    private List<int> checkedBuildings;

    public override int DamageAmount => remainingDamage;
    public override float ArmorPenetration =>
        initialDamage > 0 ? initialPenetration * remainingDamage / initialDamage : 0f;

    public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
        LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
        Thing equipment = null, ThingDef targetCoverDef = null)
    {
        base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
        initialDamage = remainingDamage = base.DamageAmount;
        initialPenetration = base.ArmorPenetration;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref initialDamage, "initialDamage");
        Scribe_Values.Look(ref remainingDamage, "remainingDamage");
        Scribe_Values.Look(ref initialPenetration, "initialPenetration");
        Scribe_Collections.Look(ref checkedBuildings, "checkedBuildings", LookMode.Value);
    }

    // Projectile.TickInterval hard-stops on cover and skips interception near the muzzle.
    // This round has no ticking comps. Keep vanilla flight timing, shield checks and final impact.
    protected override void TickInterval(int delta)
    {
        Vector3 from = ExactPosition;
        lifetime -= delta;
        ticksToImpact -= delta;
        Vector3 to = ExactPosition;
        if (Traverse(from, to))
            return;
        Position = to.ToIntVec3();
        if (ticksToImpact <= 0)
            ImpactSomething();
    }

    // Walk the actual grid crossings in order, even when several ticks are batched offscreen.
    private bool Traverse(Vector3 from, Vector3 to)
    {
        IntVec3 cell = from.ToIntVec3();
        IntVec3 end = to.ToIntVec3();
        Vector3 travel = to - from;
        int dx = Math.Sign(travel.x), dz = Math.Sign(travel.z);
        Vector3 previous = from;
        while (cell != end)
        {
            float tx = cell.x == end.x ? float.PositiveInfinity :
                (cell.x + (dx > 0 ? 1 : 0) - from.x) / travel.x;
            float tz = cell.z == end.z ? float.PositiveInfinity :
                (cell.z + (dz > 0 ? 1 : 0) - from.z) / travel.z;
            Vector3 crossing = from + travel * Mathf.Min(tx, tz);
            if (ShieldIntercepted(previous, crossing))
                return true;
            previous = crossing;
            if (tx <= tz)
                cell.x += dx;
            if (tz <= tx)
                cell.z += dz;
            if (!cell.InBounds(Map))
            {
                Destroy();
                return true;
            }
            if (InterceptInCell(cell))
                return true;
        }
        return ShieldIntercepted(previous, to);
    }

    private bool ShieldIntercepted(Vector3 from, Vector3 to)
    {
        if (from == to)
            return false;
        var shields = Map.listerThings.ThingsInGroup(ThingRequestGroup.ProjectileInterceptor);
        for (int i = 0; i < shields.Count; i++)
        {
            if (shields[i].TryGetComp<CompProjectileInterceptor>().CheckIntercept(this, from, to))
            {
                Position = from.ToIntVec3();
                Impact(null, blockedByShield: true);
                return true;
            }
        }
        return false;
    }

    private bool InterceptInCell(IntVec3 cell)
    {
        List<Thing> things = cell.GetThingList(Map);
        // Damage can destroy a building and change the live thing grid under us.
        for (int i = things.Count - 1; i >= 0; i--)
        {
            if (i >= things.Count || things[i] is not Building building ||
                building == launcher || building == usedTarget.Thing ||
                building is Building_Door { Open: true })
                continue;
            if (StrikesBuilding(building) && StoppedByBuilding(building, cell))
                return true;
        }

        // The destination pawn gets the normal posture and hit checks in Bullet.ImpactSomething.
        if (cell == DestinationCell || (HitFlags & ProjectileHitFlags.NonTargetPawns) == 0)
            return false;
        float distanceFactor = VerbUtility.InterceptChanceFactorFromDistance(origin, cell);
        if (distanceFactor <= 0f)
            return false;
        foreach (Thing thing in things)
        {
            if (thing is not Pawn pawn || !CanHit(pawn))
                continue;
            float chance = 0.4f * Mathf.Clamp(pawn.BodySize, 0.1f, 2f) * distanceFactor;
            if (pawn.GetPosture() != PawnPosture.Standing)
                chance *= 0.1f;
            if (pawn.Faction != null && launcher?.Faction != null && !pawn.Faction.HostileTo(launcher.Faction))
                chance *= preventFriendlyFire ? 0f : Find.Storyteller.difficulty.friendlyFireChanceFactor;
            if (Rand.Chance(chance))
            {
                Position = cell;
                Impact(pawn);
                return true;
            }
        }
        return false;
    }

    private bool StrikesBuilding(Building building)
    {
        bool solid = building.def.IsWall || building is Building_Door or Mineable;
        float chance = solid ? 1f : building.BaseBlockChance();
        if (chance <= 0f)
            return false;
        if (building.def.size != IntVec2.One)
        {
            // Remember misses too, so a long table only gets one cover roll.
            checkedBuildings ??= new List<int>();
            if (checkedBuildings.Contains(building.thingIDNumber))
                return false;
            checkedBuildings.Add(building.thingIDNumber);
        }
        return Rand.Chance(chance);
    }

    private bool StoppedByBuilding(Building building, IntVec3 cell)
    {
        if (!building.def.useHitPoints)
        {
            Destroy();
            return true;
        }
        int cost = 1 + (building.MaxHitPoints - 1) / HitPointsPerDamage;
        if (cost >= remainingDamage)
        {
            Position = cell;
            Impact(building);
            return true;
        }

        var damage = new DamageInfo(DamageDef, cost, ArmorPenetration, ExactRotation.eulerAngles.y,
            launcher, null, equipmentDef, DamageInfo.SourceCategory.ThingOrUnknown, intendedTarget.Thing,
            launcher is not Pawn shooter || !shooter.Drafted);
        damage.SetWeaponQuality(equipmentQuality);
        remainingDamage -= cost;
        building.TakeDamage(damage);
        return Destroyed;
    }
}
