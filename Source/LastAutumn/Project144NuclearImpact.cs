using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class MapComponent_Project144Raid
{
    private const int CoreRadius = 10, BlastRadius = 22, ShockRadius = 35, HeatRadius = 45;
    private const float WaveSpeed = .5f;
    // Verse expands explosions by propagationSpeed / 1.5 cells per tick.
    private const int WaveTicks = (int)(HeatRadius * 1.5f / WaveSpeed);
    private int impactTick = -1;
    private IntVec3 impactCenter = IntVec3.Invalid;
    private float flashTime = -10f;

    private bool WaveActive => impactTick >= 0 && Find.TickManager.TicksGame - impactTick <= WaveTicks;

    private void NuclearImpact(IntVec3 center, int now)
    {
        impactTick = now;
        impactCenter = center;
        if (Find.CurrentMap == map && !WorldRendererUtility.WorldRendered)
        {
            flashTime = Time.realtimeSinceStartup;
            Find.CameraDriver?.shaker?.DoShake(5f);
        }
        FleckMaker.Static(center.ToVector3Shifted(), map, FleckDefOf.ExplosionFlash, 35f);

        // Non-overlapping rings share a start tick. Verse handles the travelling
        // front, damage, ignition and save/load of cells still awaiting impact.
        int start = 0;
        void Band(int radius, DamageDef type, int damage, float penetration, float fire, bool falloff = false)
        {
            int end = GenRadial.NumCellsInRadius(radius);
            var cells = new List<IntVec3>(end - start);
            for (; start < end; start++)
            {
                var cell = center + GenRadial.RadialPattern[start];
                if (cell.InBounds(map)) cells.Add(cell);
            }
            if (cells.Count == 0) return;
            GenExplosion.DoExplosion(center, map, radius, type, null, damage, penetration,
                chanceToStartFire: fire, damageFalloff: falloff, propagationSpeed: WaveSpeed,
                doVisualEffects: radius <= BlastRadius, doSoundEffects: radius == CoreRadius,
                screenShakeFactor: 0f, overrideCells: cells);
        }
        Band(CoreRadius, DamageDefOf.Bomb, 1200, 3f, .32f);
        Band(BlastRadius, DamageDefOf.Bomb, 220, 1.5f, .18f);
        Band(ShockRadius, DamageDefOf.Bomb, 105, 1f, .04f, true);
        Band(HeatRadius, DamageDefOf.Flame, 12, .25f, .012f);
    }

    private void AdvanceShockFront(int age)
    {
        float radius = age * WaveSpeed / 1.5f;
        if (radius > BlastRadius && radius <= ShockRadius)
        {
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn.Dead || pawn.Downed) continue;
                float distance = pawn.Position.DistanceTo(impactCenter);
                if (distance <= radius && distance > radius - 1f)
                    pawn.stances?.stunner?.StunFor(90, null, addBattleLog: false);
            }
        }
        if (age % 9 != 0 || Find.CurrentMap != map || WorldRendererUtility.WorldRendered) return;
        // Evenly spaced dust clouds follow the expanding front. Do not use combat RNG
        // to determine their placement when players switch between maps.
        Rand.PushState(impactTick + age);
        try
        {
            int count = Mathf.Min(32, Mathf.CeilToInt(radius * 1.4f));
            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * i / count + age * .1f;
                var pos = impactCenter.ToVector3Shifted() +
                    new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (pos.ToIntVec3().InBounds(map))
                    FleckMaker.ThrowDustPuffThick(pos, map, 3.4f, new Color(.94f, .53f, .24f, .68f));
            }
        }
        finally { Rand.PopState(); }
    }

    private static float TintAt(int age) =>
        age < 0 ? 0f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Hour, 7 * Hour, age));

    internal void TintSky(ref SkyTarget sky)
    {
        if (impactTick < 0) return;
        float tint = TintAt(Find.TickManager.TicksGame - impactTick);
        if (tint > 0)
            sky.colors.sky = Color.Lerp(sky.colors.sky, new Color(.99f, .36f, .10f), .72f * tint);
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldRendered) return;
        if (projectTrain is { Hostile: true } train && train.aim.IsValid)
        {
            float pulse = .65f + .28f * Mathf.Sin(Time.realtimeSinceStartup * 5f);
            GenDraw.DrawRadiusRing(train.aim, BlastRadius, new Color(1f, .14f, .04f, pulse));
            GenDraw.DrawRadiusRing(train.aim, HeatRadius, new Color(1f, .56f, .08f, pulse));
        }
        if (!WaveActive) return;
        float radius = (Find.TickManager.TicksGame - impactTick) * WaveSpeed / 1.5f;
        if (radius < 1f) return;
        GenDraw.DrawRadiusRing(impactCenter, radius, new Color(1f, .82f, .44f, 1f - .7f * radius / HeatRadius));
    }

    public override void MapComponentOnGUI()
    {
        if (impactTick < 0 || Find.CurrentMap != map || WorldRendererUtility.WorldRendered ||
            Event.current.type != EventType.Repaint) return;
        float tint = TintAt(Find.TickManager.TicksGame - impactTick);
        if (tint <= 0f) return;
        // Use real time for the flash so a pause can never leave the view washed out.
        float elapsed = Time.realtimeSinceStartup - flashTime;
        Color color = Color.Lerp(new Color(1f, .25f, .015f, .21f * tint),
            new Color(1f, .57f, .16f, .46f), Mathf.Clamp01(1f - elapsed / 2.4f));
        color = Color.Lerp(color, new Color(1f, .97f, .84f, .92f), Mathf.Clamp01(1f - elapsed / .45f));
        Widgets.DrawBoxSolid(new Rect(0, 0, UI.screenWidth, UI.screenHeight), color);
    }
}
