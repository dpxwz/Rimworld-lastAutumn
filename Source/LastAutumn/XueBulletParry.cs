using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;

namespace LastAutumn;

// Intercept the actual bullet hit once, before the base hit, extra damage and stagger.
// Explosion and melee damage never go through this hook.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Bullet), "Impact")]
internal static class XueBulletParry
{
    private static readonly ConditionalWeakTable<Bullet, object> Returned = new();

    static XueBulletParry()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(XueBulletParry)).Patch();
    }

    private static bool Prefix(Bullet __instance, Thing hitThing, bool blockedByShield, Thing ___equipment)
    {
        if (blockedByShield || hitThing is not Pawn { Spawned: true } defender ||
            !defender.health.hediffSet.HasHediff(LastAutumnDefs.LastAutumn_EnhancedPhysique) ||
            defender.Dead || defender.Downed || defender.stances.stunner.Stunned || !defender.Awake() ||
            __instance.DamageDef != DamageDefOf.Bullet || __instance.def.projectile.explosionRadius > 0f ||
            __instance.Launcher == defender || Returned.TryGetValue(__instance, out _) || !Rand.Chance(0.9f))
            return true;

        Map map = defender.Map;
        FleckMaker.ThrowMicroSparks(defender.DrawPos, map);
        SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(new TargetInfo(defender.Position, map));
        Thing shooter = __instance.Launcher;
        if (shooter == null || !shooter.Spawned || shooter.Map != map)
        {
            __instance.Destroy();
            return false;
        }

        // Relaunch the same round, retaining its weapon, damage modifiers and graphic.
        // Vanilla normally skips incidental interception very close to the muzzle.
        Thing aim = shooter;
        foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(defender.Position, shooter.Position))
        {
            if (cell == defender.Position || cell == shooter.Position || cell.CanBeSeenOverFast(map))
                continue;
            if (cell.GetEdifice(map) is Building obstruction)
            {
                aim = obstruction;
                break;
            }
        }
        Returned.Add(__instance, new object());
        __instance.Position = defender.Position;
        __instance.Launch(defender, defender.Position.ToVector3Shifted(), aim, shooter,
            ProjectileHitFlags.All, equipment: ___equipment);
        return false;
    }
}
