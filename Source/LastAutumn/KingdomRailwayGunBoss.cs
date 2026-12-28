using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using static LastAutumn.RailwayTuning;

namespace LastAutumn;

public sealed class GameComponent_KingdomRailwayGunBoss : GameComponent
{
    public GameComponent_KingdomRailwayGunBoss(Game game) { }
    internal static GameComponent_KingdomRailwayGunBoss Instance =>
        Current.Game?.GetComponent<GameComponent_KingdomRailwayGunBoss>();
    internal static int Now => Find.TickManager.TicksGame;
    internal bool Active => alpha != null && !resolved;
    internal RailwayGunUnit Unit(bool flagship) => flagship ? beta : alpha;
    internal IEnumerable<RailwayGunUnit> Trains { get { yield return alpha; yield return beta; } }

    internal RailwayGunUnit alpha;
    internal RailwayGunUnit beta;
    internal Map home;
    internal bool resolved;
    internal float points;
    internal float windSpeed;
    internal float windDir;
    internal float speedError;
    internal float dirError;
    internal int nextWind;
    internal FactionPowerShift shift;
    internal List<PendingRailwayShell> shells = new();
    internal List<int> ambushers = new();

    public override void ExposeData()
    {
        Scribe_Deep.Look(ref alpha, "alpha");
        Scribe_Deep.Look(ref beta, "beta");
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref resolved, "resolved");
        Scribe_Values.Look(ref points, "points");
        Scribe_Values.Look(ref windSpeed, "windSpeed");
        Scribe_Values.Look(ref windDir, "windDir");
        Scribe_Values.Look(ref speedError, "speedError");
        Scribe_Values.Look(ref dirError, "dirError");
        Scribe_Values.Look(ref nextWind, "nextWind");
        Scribe_Values.Look(ref shift, "shift");
        Scribe_Collections.Look(ref shells, "shells", LookMode.Deep);
        Scribe_Collections.Look(ref ambushers, "ambushers", LookMode.Value);
    }

    internal bool Start(Map map, bool forDebug)
    {
        if (alpha != null || map == null || LastAutumnCampaign.GetOrCreateKingdom() == null ||
            !RailwayGunRoutePlanner.TryPlan(map.Tile, out alpha, out beta))
        {
            Messages.Message("LA_RG_Failed".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
        home = map;
        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        shift = campaign.Project144KingdomPowerShift;
        points = LastAutumnThreatPoints.EvaluateChapter5WavePoints(home, WaveMultiplier,
            LastAutumnThreatPoints.GetPowerShiftMultiplier(shift), out _);
        if (forDebug && !LastAutumnCampaign.KingdomIsHostile)
            Faction.OfPlayer.TryAffectGoodwillWith(LastAutumnCampaign.GetOrCreateKingdom(), -200);
        windSpeed = Rand.Range(12f, 24f);
        windDir = Rand.Range(0f, 360f);
        ShiftWind();
        GameComponent_KingdomCounterBattery.SpawnKingdomWaveFlares(map);
        Find.LetterStack.ReceiveLetter("LA_RG_Title".Translate(), "LA_RG_Start".Translate(),
            LetterDefOf.ThreatBig, new GlobalTargetInfo(alpha.Fix));
        return true;
    }

    private void ShiftWind()
    {
        nextWind = Now + WindPeriod;
        windSpeed = Mathf.Clamp(windSpeed * Rand.Range(.9f, 1.1f), 6, 36);
        windDir = Mathf.Repeat(windDir + Rand.Range(-12f, 12f), 360);
        speedError = Rand.Range(-1f, 1f);
        dirError = Rand.Range(-1f, 1f);
    }

    internal void Measurement(RailwayGunUnit u, out float speed, out float degrees, out bool precise)
    {
        precise = home?.listerBuildings.allBuildingsColonist.Exists(b => b.def == LastAutumnDefs.LastAutumn_WeatherProbe &&
            b.TryGetComp<CompWeatherProbe>()?.IsPowered == true) == true ||
            u.site.Map.mapPawns.FreeColonistsSpawned.Exists(p => RailwayGunUnit.CanOperate(p) &&
            (p.skills?.GetSkill(SkillDefOf.Shooting)?.Level >= 12 || p.skills?.GetSkill(SkillDefOf.Intellectual)?.Level >= 12));
        speed = windSpeed * (1 + speedError * (precise ? .05f : .12f));
        degrees = Mathf.Repeat(windDir + dirError * (precise ? 5 : 10), 360);
    }

    public override void GameComponentTick()
    {
        if (alpha == null) return;
        if (Active && Now >= nextWind) ShiftWind();
        for (int i = shells.Count - 1; i >= 0; --i)
        {
            if (shells[i].impactTick > Now) continue;
            var shell = shells[i];
            shells.RemoveAt(i);
            Arrive(shell);
        }
        if (!Active) return;
        TickTrain(alpha, beta);
        TickTrain(beta, alpha);
    }

    private void TickTrain(RailwayGunUnit u, RailwayGunUnit other)
    {
        u.heat = Mathf.Max(0, u.heat - CoolingPerTick);
        if (u.heat < Unlock) u.overheated = false;
        if (!u.Hostile) return;
        u.Move(Now);
        if (Now % 30 == 0)
        {
            if (!u.Locked)
            {
                if (u.EnsureFreeTile()) Contact(u, ambushers);
            }
            else if (u.site.HasMap)
            {
                CheckDamage(u);
                if (!u.Hostile) return;
                if (u.beta && shift == FactionPowerShift.Empowered && !u.reinforced &&
                    u.site.Map.mapPawns.FreeColonistsSpawned.Count > 0)
                {
                    u.reinforced = true;
                    int budget = Math.Max(SubterraneanAssaultTuning.MinDrillBudget, (int)(points * .1f));
                    MapComponent_KingdomSubterraneanAssault.GetOrCreate(u.site.Map).TryTriggerWithBudget(
                        points, 1, 1, budget, budget, 1, false, out _, out _);
                }
            }
        }
        if (u.Moving) return;
        if (u.retaliating && (!other.captured || !other.Ready || other.site.Map.mapPawns.FreeColonistsSpawned.Count == 0))
            Retarget(u, false);
        if (u.gun?.Spawned == true && Target(u) is { } destination)
            u.azimuth = Mathf.MoveTowardsAngle(u.azimuth, u.Tile.Layer.GetHeadingFromTo(u.Tile, destination.Tile),
                1f / TraverseTicksPerDegree);
        if (Now >= u.nextFire - CounterBatteryTuning.TelegraphLeadTicks && !u.aim.IsValid)
            Telegraph(u, other);
        if (Now >= u.nextFire && u.aim.IsValid)
            Barrage(u);
    }

    internal Command_Toggle AmbushCommand(Caravan caravan)
    {
        if (!Active || !((alpha.Hostile && !alpha.Locked && alpha.route.Contains(caravan.Tile)) ||
            (beta.Hostile && !beta.Locked && beta.route.Contains(caravan.Tile)))) return null;
        return AmbushCommand(caravan, ambushers, Trains);
    }

    internal static Command_Toggle AmbushCommand(Caravan caravan, List<int> ambushers, IEnumerable<RailwayGunUnit> trains)
    {
        return new Command_Toggle
        {
            defaultLabel = "LA_RG_Ambush".Translate(), defaultDesc = "LA_RG_AmbushDesc".Translate(),
            icon = Settlement.AttackCommand, isActive = () => ambushers.Contains(caravan.ID),
            toggleAction = () =>
            {
                if (ambushers.Remove(caravan.ID)) return;
                caravan.pather.StopDead();
                ambushers.Add(caravan.ID);
                foreach (var u in trains) if (u.Tile == caravan.Tile) u.declined = -1;
            }
        };
    }

    internal static void Contact(RailwayGunUnit u, List<int> ambushers)
    {
        float distance = float.MaxValue;
        Caravan contact = null;
        foreach (var c in Find.WorldObjects.Caravans)
        {
            if (!c.IsPlayerControlled || c.Tile.Layer != u.Tile.Layer) continue;
            if (c.pather.Moving) ambushers.Remove(c.ID);
            distance = Mathf.Min(distance, u.Tile.Layer.ApproxDistanceInTiles(u.Tile, c.Tile));
            if (c.Tile == u.Tile && !c.AllOwnersDowned && (!u.Moving || ambushers.Contains(c.ID)))
                contact = c;
        }
        u.radius = u.Nuclear || Now < u.flashUntil || distance < 1.6f ? 0 : distance < 4 ? 1 : 2;
        if (u.radius == 0 || Now - u.fixTick >= FixInterval || !u.fix.Valid ||
            u.Tile.Layer.ApproxDistanceInTiles(u.Tile, u.fix) > u.radius + .2f)
        {
            u.fix = u.radius == 0 ? u.Tile : u.route[Mathf.Clamp(u.index + Rand.RangeInclusive(-1, 1), 0, u.route.Count - 1)];
            u.fixTick = Now;
        }
        if (contact == null || u.declined == contact.ID || Find.WorldObjects.AnyMapParentAt(u.Tile)) return;
        u.declined = contact.ID;
        bool ambush = ambushers.Contains(contact.ID);
        Find.WindowStack.Add(new Dialog_MessageBox("LA_RG_Contact".Translate(contact.Label, u.Name),
            (ambush ? "LA_RG_Ambush" : "LA_RG_Assault").Translate(), () =>
            {
                if (!u.Hostile || !contact.Spawned || !contact.IsPlayerControlled || u.Locked || !u.EnsureFreeTile() || contact.Tile != u.Tile) return;
                ambushers.Remove(contact.ID);
                contact.pather.StopDead();
                u.Lock(ambush);
                new CaravanArrivalAction_VisitSite(u.site).Arrived(contact);
            }, "LA_RG_Pass".Translate(), title: u.Name));
    }

    internal Map Target(RailwayGunUnit u) => u.retaliating ? Unit(!u.beta).site?.Map : home;

    private void Retarget(RailwayGunUnit u, bool retaliate)
    {
        u.retaliating = retaliate;
        u.aim = IntVec3.Invalid;
        u.nextFire = Math.Max(u.nextFire, Now + CounterBatteryTuning.TelegraphLeadTicks);
        Messages.Message((retaliate ? "LA_RG_Retaliate" : "LA_RG_Back").Translate(u.Name),
            new GlobalTargetInfo(u.Tile), MessageTypeDefOf.ThreatBig);
    }

    private void Telegraph(RailwayGunUnit u, RailwayGunUnit other)
    {
        Map map = Target(u);
        if (map == null || !Find.Maps.Contains(map)) return;
        if (u.retaliating)
        {
            u.aim = Rand.Chance(.7f) ? other.gun.Position : other.terminal.Position;
            if (Rand.Chance(.2f))
                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                    if (!pawn.Position.Roofed(map)) { u.aim = pawn.Position; break; }
        }
        else
        {
            var avoid = new List<IntVec3>();
            if (other.aim.IsValid && !other.retaliating) avoid.Add(other.aim);
            u.aim = GameComponent_KingdomCounterBattery.SelectTargetCellForSite(map, avoid);
            if (!u.aim.IsValid) u.aim = GameComponent_KingdomCounterBattery.SelectBlindFireEmptyCell(map, avoid);
        }
        if (u.aim.IsValid)
            Messages.Message("LA_RG_Warning".Translate(u.Name, u.Countdown),
                new TargetInfo(u.aim, map), MessageTypeDefOf.ThreatBig);
    }

    internal void DrawWarnings(Map map)
    {
        if (!Active) return;
        foreach (var u in Trains)
            if (u.Hostile && u.aim.IsValid && Target(u) == map)
                GenDraw.DrawRadiusRing(u.aim, HeRadius + CounterBatteryTuning.ShellScatterRadius,
                    new Color(1f, .18f, .08f, .65f + .3f * Mathf.Sin(Time.realtimeSinceStartup * 5)));
    }

    private void Barrage(RailwayGunUnit u)
    {
        Map map = Target(u);
        if (map == null) return;
        u.azimuth = u.Tile.Layer.GetHeadingFromTo(u.Tile, map.Tile);
        for (int i = 0; i < (u.beta ? 2 : 1); i++)
        {
            var cell = MapComponent_CounterBatteryVisuals.PickScatteredCell(map, u.aim, CounterBatteryTuning.ShellScatterRadius);
            RailwayGunIncomingShell.Drop(map, cell, RailwayShellKind.HE, u.azimuth, false, false, u.Tile, i + 1);
        }
        if (u.gun?.Spawned == true) u.gun.Flash(u.azimuth, false);
        else RailwayGunRendering.Fire(null, u.azimuth, false);
        u.aim = IntVec3.Invalid;
        u.flashUntil = Now + FixInterval / 2;
        u.fix = u.Tile;
        u.fixTick = Now;
        u.radius = 0;
        u.nextFire = Now + Math.Max(CounterBatteryTuning.GetNextRoundIntervalTicks(++u.round),
            u.beta ? CounterBatteryTuning.MinRoundIntervalTicks : CounterBatteryTuning.ThirdRoundIntervalTicks);
        if (!u.Locked && u.round % 2 == 1) u.movement = TrainMovement.Moving;
    }

    internal void CheckDamage(RailwayGunUnit u)
    {
        if (u == null || !u.generated || u.site?.HasMap != true || u.site.saving ||
            u.control == TrainControl.Neutralized) return;
        if (u.Ready && (u.captured || u.gunners.Exists(p =>
            CounterBatterySiteRecord.IsGunnerQualified(p, u.site.Faction, u.site.Map, true)))) return;
        u.control = TrainControl.Neutralized;
        u.aim = IntVec3.Invalid;
        u.loadRemaining = 0;
        FleckMaker.ThrowDustPuffThick(u.site.Map.Center.ToVector3Shifted(), u.site.Map, 8, Color.white);
        if (u.Nuclear)
        {
            Messages.Message(u.Name + " · " + u.Countdown, u.site, MessageTypeDefOf.PositiveEvent);
            return;
        }
        Find.LetterStack.ReceiveLetter(u.Name, "LA_RG_Kill".Translate(u.Name),
            u.captured ? LetterDefOf.NegativeEvent : LetterDefOf.PositiveEvent, u.site);
        CheckVictory();
    }

    internal void CheckVictory()
    {
        if (!Active || alpha.Hostile || beta.Hostile) return;
        resolved = true;
        ambushers.Clear();
        Find.LetterStack.ReceiveLetter("LA_RG_Title".Translate(), "LA_RG_Won".Translate(), LetterDefOf.PositiveEvent, home?.Parent);
    }

    internal bool Incoming(bool toBeta) => shells.Exists(s => s.fromBeta != toBeta);

    internal void Shoot(RailwayGunUnit u)
    {
        var shot = RailwayBallistics.Solve(u.charge, u.elevation, u.bearing, u.site.Map.mapTemperature.OutdoorTemp,
            u.heat, windSpeed, windDir);
        Vector2 point = shot.Point + Rand.InsideUnitCircle * (30 + 550 * RailwayBallistics.Excess(u.heat));
        shells.Add(new PendingRailwayShell
        {
            origin = u.Tile, launchTick = Now,
            fromBeta = u.beta, number = ++u.shots, kind = u.kind, impactTick = Now + shot.Ticks,
            high = u.elevation > 45, east = point.x, north = point.y, azimuth = u.bearing,
            charge = u.charge, elevation = u.elevation
        });
        u.heat = Mathf.Min(100, u.heat + RailwayBallistics.Heat(u.charge, u.kind));
        u.overheated = u.heat >= 100;
        u.gun.Flash(u.azimuth, true);
    }

    private void Arrive(PendingRailwayShell shell)
    {
        RailwayGunUnit source = Unit(shell.fromBeta), target = Unit(!shell.fromBeta);
        bool available = target.EnsureFreeTile();
        PlanetTile origin = shell.origin.Valid ? shell.origin : source.Tile;
        Vector2 center = target.PositionFrom(origin);
        Vector2 point = shell.guaranteed ? center : new Vector2(shell.east, shell.north);
        Vector2 error = point - center;
        bool hit = available && RailwayBallistics.OnMap(error);
        float noise = shell.kind == RailwayShellKind.Spotting ? 20 : 60;
        Vector2 report = error + Rand.InsideUnitCircle * noise;
        Vector2 axis = center.normalized;
        source.lastAlong = Vector2.Dot(report, axis);
        source.lastRight = Vector2.Dot(report, new Vector2(axis.y, -axis.x));
        source.lastRange = center.magnitude;
        source.lastCharge = shell.charge;
        source.lastElevation = shell.elevation;
        var entry = new RailwayShotReport
        {
            number = shell.number, kind = shell.kind, hit = hit,
            targetEast = center.x, targetNorth = center.y, east = center.x + report.x, north = center.y + report.y,
            along = source.lastAlong, right = source.lastRight
        };
        source.logs.Insert(0, entry);
        if (!hit)
        {
            Messages.Message(entry.Text, MessageTypeDefOf.NeutralEvent);
            return;
        }
        target.Lock();
        Map map = target.site.Load();
        var cell = RailwayBallistics.Cell(error, map.Center, map.Size);
        target.site.Reveal(cell);
        var where = new GlobalTargetInfo(cell, map);
        if (source.autoWatch)
        {
            Find.WindowStack.WindowOfType<Dialog_RailwayGunFireControl>()?.Close();
            CameraJumper.TryJump(where);
        }
        Messages.Message(entry.Text, where, MessageTypeDefOf.NeutralEvent);
        RailwayGunIncomingShell.Drop(map, cell, shell.kind, shell.azimuth, shell.high, true, origin, shell.number, point);
    }

    internal void DebugTest(string test)
    {
        if (alpha == null)
        {
            if (test != "Take")
            {
                Messages.Message("LA_RG_DebugStart".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            if (!Start(GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(), true)) return;
        }
        if (!Active)
        {
            Messages.Message("LA_RG_Won".Translate(), MessageTypeDefOf.RejectInput);
            return;
        }
        switch (test)
        {
            case "Take":
                if (!alpha.EnsureFreeTile())
                {
                    Messages.Message("LA_RG_Failed".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }
                alpha.Lock(true);
                var map = alpha.site.Load();
                if (!alpha.Ready)
                {
                    Messages.Message("LA_RG_Damaged".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }
                foreach (var p in new List<Pawn>(map.mapPawns.AllPawnsSpawned))
                    if (p.Faction == alpha.site.Faction) p.Destroy();
                alpha.terminal.Capture();
                if (!alpha.HasCrew)
                {
                    var op = PawnGenerator.GeneratePawn(LastAutumnDefs.RatkinColonist, Faction.OfPlayer);
                    GenSpawn.Spawn(op, CellFinder.RandomClosewalkCellNear(alpha.terminal.Position, map, 3), map);
                    SnowpiercerUtility.ApplyHandWarmerWarmth(op);
                }
                alpha.site.Reveal(map.Center);
                CameraJumper.TryJump(new GlobalTargetInfo(map.Center, map));
                alpha.terminal.Open();
                break;
            case "Wind":
                var v = beta.PositionFrom(alpha.Tile);
                float bearing = RailwayBallistics.Bearing(v);
                float temperature = (alpha.site?.Map ?? home).mapTemperature.OutdoorTemp;
                float best = float.MaxValue;
                string setting = "";
                for (int charge = 1; charge <= 4; charge++)
                for (int step = 1500; step <= 6500; step++)
                {
                    float elevation = step * .01f;
                    float az = bearing;
                    for (int j = 0; j < 3; j++)
                    {
                        var solution = RailwayBallistics.Solve(charge, elevation, az, temperature, alpha.heat, windSpeed, windDir);
                        az = Mathf.Repeat(az + Mathf.DeltaAngle(RailwayBallistics.Bearing(solution.Point), bearing), 360);
                    }
                    var result = RailwayBallistics.Solve(charge, elevation, az, temperature, alpha.heat, windSpeed, windDir);
                    float error = (result.Point - v).magnitude;
                    if (error >= best) continue;
                    best = error;
                    setting = $"C{charge}   AZ {az:F2}°   EL {elevation:F2}°   Δ {error:F1} m";
                }
                Find.WindowStack.Add(new Dialog_MessageBox($"α → β    {v.magnitude:F1} m   {bearing:F2}°\n" +
                    $"W   {windSpeed:F2} m/s   {windDir:F2}°    T {temperature:F1}°C\n{setting}"));
                break;
            case "Hit":
                var debugPoint = beta.PositionFrom(alpha.Tile);
                alpha.azimuth = RailwayBallistics.Bearing(debugPoint);
                alpha.gun?.Flash(alpha.azimuth, true);
                shells.Add(new PendingRailwayShell
                {
                    origin = alpha.Tile, launchTick = Now, east = debugPoint.x, north = debugPoint.y,
                    guaranteed = true, kind = RailwayShellKind.AP, high = true, impactTick = Now + MinFlightTicks,
                    number = ++alpha.shots, azimuth = alpha.azimuth
                });
                break;
            default:
                foreach (var u in Trains)
                {
                    if (!u.Hostile) continue;
                    if (u.Moving)
                    {
                        u.index = u.direction > 0 ? u.route.Count - 1 : 0;
                        u.direction *= -1;
                        u.travel = 0;
                        u.movement = TrainMovement.Anchored;
                    }
                    u.aim = IntVec3.Invalid;
                    u.nextFire = Now + (test == "Warn" ? CounterBatteryTuning.TelegraphLeadTicks : 1);
                }
                break;
        }
    }

    internal void Impact(RailwayGunUnit target)
    {
        CheckDamage(target);
        if (target.Hostile && !target.retaliating) Retarget(target, true);
    }
}
