using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

// The test launcher deploys at the selected cell immediately, bypassing scatter and impact damage.
public sealed class Projectile_Flare : Projectile
{
    public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
        LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
        Thing equipment = null, ThingDef targetCoverDef = null)
    {
        IlluminationFlare.SpawnAt(Map, intendedTarget.Cell);
        Destroy();
    }
}

public sealed class IlluminationFlare : Thing
{
    private const int DescentTicks = 720;
    private const int BurnTicks = 480;
    private const float StartHeight = 16f;
    private const float FullLightRadius = 12f;

    private int age;
    private int lightHandle;

    public static void SpawnAt(Map map, IntVec3 cell)
    {
        GenSpawn.Spawn(LastAutumnDefs.LastAutumn_IlluminationFlare, cell, map);
    }

    // Height is projected north on the map. The light stays directly below the flare.
    public override Vector3 DrawPos => base.DrawPos + Vector3.forward *
        (StartHeight * Mathf.Clamp01(1f - age / (float)DescentTicks));

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        // GlowGrid starts at distance 1, truncates to whole cells and uses a strict < for overlight.
        lightHandle = map.glowGrid.RegisterCustomGlower(Position, FullLightRadius + 4f,
            new ColorInt(255, 220, 160), FullLightRadius + 2f);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map.glowGrid.DeregisterCustomGlower(lightHandle);
        base.DeSpawn(mode);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref age, "age");
    }

    protected override void Tick()
    {
        base.Tick();
        age++;
        if (age >= DescentTicks + BurnTicks)
        {
            Destroy();
            return;
        }

        Vector3 pos = DrawPos;
        if (!pos.ToIntVec3().InBounds(Map))
            return;

        if (age == DescentTicks)
            FleckMaker.ThrowDustPuffThick(pos, Map, 1.3f, new Color(1f, 0.82f, 0.56f, 0.6f));

        if (age % 4 == 0)
        {
            bool falling = age < DescentTicks;
            var ember = FleckMaker.GetDataStatic(pos, Map, LastAutumnDefs.LastAutumn_FlareEmber,
                falling ? 0.65f : 0.38f);
            ember.instanceColor = new Color(1f, 0.52f, 0.15f);
            ember.velocityAngle = Mathf.Sin(age * 0.37f) * (falling ? 15f : 55f);
            ember.velocitySpeed = falling ? 0.65f : 1.2f;
            Map.flecks.CreateFleck(ember);
        }
    }
}
