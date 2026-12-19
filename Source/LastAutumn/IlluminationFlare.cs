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
    private const int StartHeight = 48;
    private const int DescentTicks = StartHeight * 45;
    private const int BurnTicks = 480;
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

        bool falling = age < DescentTicks;
        if (age % (falling ? 4 : 7) == 0)
            EmitSmoke(pos, falling);
    }

    private void EmitSmoke(Vector3 pos, bool falling)
    {
        // Neighboring puffs share a changing drift so the trail bends as it rises.
        float phase = age * 0.042f + thingIDNumber % 97;
        float drift = -16f + 12f * Mathf.Sin(phase) + 5f * Mathf.Sin(phase * 2.7f);
        var smoke = FleckMaker.GetDataStatic(pos, Map, LastAutumnDefs.LastAutumn_FlareSmoke,
            Rand.Range(0.35f, 0.52f));
        smoke.instanceColor = new Color(0.91f, 0.90f, 0.88f, falling ? 0.47f : 0.33f);
        smoke.velocityAngle = drift + Rand.Range(-4f, 4f);
        smoke.velocitySpeed = (falling ? 0.69f : 0.94f) + Rand.Range(-0.06f, 0.06f);
        smoke.rotation = Rand.Range(0f, 360f);
        smoke.rotationRate = Rand.Range(-35f, 35f);
        Map.flecks.CreateFleck(smoke);
    }
}
