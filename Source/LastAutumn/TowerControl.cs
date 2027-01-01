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
    private const int SteamRadius = 50;
    private const int SteamWarmup = 120;
    private const int SteamTravel = 60;
    private const int SteamHits = 4;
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
                int count = GenRadial.NumCellsInRadius(SteamRadius);
                for (int i = 1; i < count; i++)
                {
                    IntVec3 offset = GenRadial.RadialPattern[i];
                    if (!SteamReaches(offset, last - Position))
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

    // Both preview and wave use the same half-angle, room and obstruction tests.
    private bool SteamReaches(IntVec3 offset, IntVec3 direction)
    {
        float dot = offset.x * direction.x + offset.z * direction.z;
        if (offset.LengthHorizontalSquared > SteamRadius * SteamRadius ||
            dot <= 0f || dot * dot < .75f * offset.LengthHorizontalSquared * direction.LengthHorizontalSquared)
            return false;
        IntVec3 cell = Position + offset;
        if (!cell.InBounds(Map) || this.OccupiedRect().Contains(cell) ||
            !(cell.GetRoom(Map)?.UsesOutdoorTemperature ?? !cell.Roofed(Map)))
            return false;
        foreach (var step in GenSight.PointsOnLineOfSight(Position, cell))
            if (step.GetEdifice(Map) is Building b && b != this &&
                (b is Building_Door door ? !door.Open : b.def.Fillage == FillCategory.Full && !b.def.IsWall))
                return false;
        return true;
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
            int first = GenRadial.NumCellsInRadius(SteamRadius * age / (float)SteamTravel);
            int end = GenRadial.NumCellsInRadius(SteamRadius * (age + 1) / (float)SteamTravel);
            for (int i = first; i < end; i++)
            {
                IntVec3 offset = GenRadial.RadialPattern[i];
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
