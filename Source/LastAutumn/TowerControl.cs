using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Building_EnergyTower
{
    private const float HeatPerMaintenance = 1000f;
    private const float MaxRepairHeat = 150f;
    private const float SteamCost = 120000f;
    private const int SteamRadius = 100;
    private const float SteamArcDegrees = 30f;
    private static readonly float SteamHalfAngleCosSquared = Mathf.Pow(Mathf.Cos(SteamArcDegrees * .5f * Mathf.Deg2Rad), 2f);
    private const int SteamWarmup = 120;
    private const int SteamTravel = 60;
    private const int SteamHits = 4;
    private static readonly List<IntVec3>[] SteamRings = BuildSteamRings();
    private float repairHeat;
    private bool suppressorEnabled;
    private int steamReadyTick;
    private int steamReleaseTick = -1;
    private IntVec3 steamDirection;
    private HashSet<int> steamVictims;
    private Sustainer steamSound;

    private string Control => BlueprintPlan[3];
    internal bool Suppressing => Control == "Suppressor" && suppressorEnabled;
    internal float RepairHeatRequest => Control == "AutoRepair" && !maintenanceShutdown
        ? Mathf.Clamp((TargetMaintenance - Maintenance) * HeatPerMaintenance, 0f, MaxRepairHeat)
        : 0f;

    private void ExposeControl()
    {
        Scribe_Values.Look(ref repairHeat, "towerRepairHeat");
        Scribe_Values.Look(ref suppressorEnabled, "towerSuppressorEnabled");
        Scribe_Values.Look(ref steamReadyTick, "towerSteamReadyTick");
        Scribe_Values.Look(ref steamReleaseTick, "towerSteamReleaseTick", -1);
        if (steamReleaseTick >= 0)
        {
            Scribe_Values.Look(ref steamDirection, "towerSteamDirection");
            Scribe_Collections.Look(ref steamVictims, "towerSteamVictims", LookMode.Value);
        }
    }

    private void TriggerFuse()
    {
        Installed(3).Destroy(DestroyMode.Vanish);
        RefreshInstalledModules();
        maintenance = MaintenanceDegradeThreshold;
        maintenanceJobActive = false;
        RefreshHeatingNetworkOverlay();
        if (Faction == Faction.OfPlayer)
            Find.LetterStack.ReceiveLetter(TowerBlueprint.Label("FuseLabel"), TowerBlueprint.Label("FuseText"),
                LetterDefOf.NeutralEvent, this);
    }

    private HeatingNetwork SteamNetwork => Map.GetComponent<HeatingNetwork>();

    private Command_Action SteamCommand()
    {
        float stored = SteamNetwork.AvailableStoredHeat(this);
        var command = new Command_Action
        {
            defaultLabel = TowerBlueprint.Label("SteamRelease"),
            defaultDesc = TowerBlueprint.Label("SteamHelp") + "\n" + SteamBalance(stored),
            icon = Installed(3).def.uiIcon,
            action = AimSteam
        };
        int wait = steamReadyTick - Find.TickManager.TicksGame;
        if (maintenanceShutdown)
            command.Disable(TowerBlueprint.Label("SteamShutdown"));
        else if (wait > 0)
            command.Disable("LA_Plan_SteamCooldown".Translate(wait.ToStringTicksToPeriod()));
        else if (stored < SteamCost)
            command.Disable(TowerBlueprint.Label("SteamShort"));
        return command;
    }

    private static string SteamBalance(float stored) => "LA_Plan_SteamBalance".Translate(
        stored.ToString("N0"), SteamCost.ToString("N0"), Mathf.Max(0f, stored - SteamCost).ToString("N0"));

    // GenRadial's table ends before 100 cells. Bucket each offset once by
    // arrival tick so the preview and the wave cover the same complete disc.
    private static List<IntVec3>[] BuildSteamRings()
    {
        var rings = new List<IntVec3>[SteamTravel];
        for (int i = 0; i < rings.Length; i++)
            rings[i] = new List<IntVec3>();
        for (int z = -SteamRadius; z <= SteamRadius; z++)
        for (int x = -SteamRadius; x <= SteamRadius; x++)
        {
            var offset = new IntVec3(x, 0, z);
            if (offset == IntVec3.Zero || offset.LengthHorizontalSquared > SteamRadius * SteamRadius)
                continue;
            int tick = Mathf.CeilToInt(offset.LengthHorizontal * SteamTravel / SteamRadius) - 1;
            rings[tick].Add(offset);
        }
        return rings;
    }

    private void AimSteam()
    {
        var bands = new[] { new List<IntVec3>(), new List<IntVec3>(), new List<IntVec3>() };
        var colors = new[] { new Color(1f,.28f,.12f), new Color(1f,.58f,.18f), new Color(1f,.87f,.4f) };
        IntVec3 last = IntVec3.Invalid;
        int refresh = -1;
        bool friendly = false;

        bool Valid(LocalTargetInfo target) => Spawned && Map == Find.CurrentMap && target.IsValid &&
            target.Cell.InBounds(Map) && target.Cell != Position;

        void Preview(LocalTargetInfo target)
        {
            if (!Valid(target))
                return;
            if (target.Cell != last || Find.TickManager.TicksGame >= refresh)
            {
                last = target.Cell;
                refresh = Find.TickManager.TicksGame + 6;
                friendly = false;
                foreach (var band in bands)
                    band.Clear();
                IntVec3 direction = last - Position;
                foreach (var ring in SteamRings)
                foreach (IntVec3 offset in ring)
                {
                    if (!SteamReaches(offset, direction))
                        continue;
                    IntVec3 cell = Position + offset;
                    bands[Mathf.Min(2, (int)(offset.LengthHorizontal * 3 / SteamRadius))].Add(cell);
                    foreach (Thing thing in cell.GetThingList(Map))
                        if (thing is Pawn pawn && !pawn.HostileTo(this))
                            friendly = true;
                }
            }
            for (int i = 0; i < bands.Length; i++)
                if (bands[i].Count > 0)
                    GenDraw.DrawFieldEdges(bands[i], colors[i]);
        }

        Find.Targeter.BeginTargeting(new TargetingParameters
        {
            canTargetLocations = true, canTargetBuildings = false, canTargetPawns = false
        }, target => StartSteam(target.Cell - Position), Preview, Valid,
            onGuiAction: target =>
            {
                if (Valid(target))
                    Widgets.MouseAttachedLabel(SteamBalance(SteamNetwork.AvailableStoredHeat(this)) +
                        (friendly ? "\n" + TowerBlueprint.Label("SteamWarning").Colorize(Color.red) : ""));
            });
    }

    private void StartSteam(IntVec3 direction)
    {
        int now = Find.TickManager.TicksGame;
        if (!Spawned || Control != "Defence" || maintenanceShutdown || now < steamReadyTick ||
            direction == IntVec3.Zero || !SteamNetwork.TrySpendStoredHeat(this, SteamCost))
        {
            Messages.Message(TowerBlueprint.Label("SteamUnavailable"), MessageTypeDefOf.RejectInput);
            return;
        }
        steamReadyTick = now + 6 * GenDate.TicksPerHour;
        steamReleaseTick = now + SteamWarmup;
        steamDirection = direction;
        steamVictims = new HashSet<int>();
    }

    // Both preview and wave check shelter only at the destination, never along the path.
    private bool SteamReaches(IntVec3 offset, IntVec3 direction)
    {
        float dot = offset.x * direction.x + offset.z * direction.z;
        if (offset.LengthHorizontalSquared > SteamRadius * SteamRadius ||
            dot <= 0f || dot * dot < SteamHalfAngleCosSquared * offset.LengthHorizontalSquared * direction.LengthHorizontalSquared)
            return false;
        IntVec3 cell = Position + offset;
        return cell.InBounds(Map) && !this.OccupiedRect().Contains(cell) &&
            (cell.GetRoom(Map)?.UsesOutdoorTemperature ?? !cell.Roofed(Map));
    }

    private void TickSteamRelease()
    {
        int age = Find.TickManager.TicksGame - steamReleaseTick;
        if (age == 0)
            StopSteamSound();
        if (steamSound == null || steamSound.Ended)
            steamSound = (age < 0 ? SoundDefOf.HissSmall : SoundDefOf.HissJet)
                .TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
        steamSound?.Maintain();
        if (age < 0)
        {
            if (age % 20 == 0)
                FleckMaker.Static(DrawPos, Map, FleckDefOf.HeatGlow, 4f);
            return;
        }
        if (age == 0)
            FleckMaker.ThrowFireGlow(DrawPos, Map, 3f);
        if (age < SteamTravel)
        {
            var ring = SteamRings[age];
            for (int i = 0; i < ring.Count; i++)
            {
                IntVec3 offset = ring[i];
                if (!SteamReaches(offset, steamDirection))
                    continue;
                IntVec3 cell = Position + offset;
                if (i % 5 == 0)
                {
                    var puff = FleckMaker.GetDataStatic(cell.ToVector3Shifted(), Map, FleckDefOf.AirPuff, 3.5f);
                    puff.velocityAngle = offset.AngleFlat;
                    puff.velocitySpeed = 4f;
                    Map.flecks.CreateFleck(puff);
                }
                var things = cell.GetThingList(Map);
                for (int j = things.Count - 1; j >= 0; j--)
                    if (j < things.Count && things[j] is Pawn pawn && steamVictims.Add(pawn.thingIDNumber))
                        Scald(pawn, offset);
            }
        }
        if (age >= SteamTravel - 1)
        {
            StopSteamSound();
            steamReleaseTick = -1;
            steamVictims = null;
        }
    }

    private void StopSteamSound()
    {
        if (steamSound is { Ended: false })
            steamSound.End();
        steamSound = null;
    }

    private void Scald(Pawn pawn, IntVec3 offset)
    {
        int total = Mathf.RoundToInt(Mathf.Lerp(60f, 12f, offset.LengthHorizontal / SteamRadius));
        // Distribute the remainder so the four independent rolls preserve the original raw damage.
        for (int i = 0; i < SteamHits && pawn.Spawned && !pawn.Dead; i++)
        {
            int amount = total / SteamHits + (i < total % SteamHits ? 1 : 0);
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn, amount, .25f, offset.AngleFlat, this));
        }
    }
}
