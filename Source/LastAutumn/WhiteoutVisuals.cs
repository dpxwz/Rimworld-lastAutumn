using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class MapComponent_WhiteoutVisuals : MapComponent
{
    private const int MaxHeatZones = 12;
    private const int ArrivalSweepTicks = 360;
    private const int RetreatSweepTicks = 300;
    private const int HeatRefreshInterval = 30;
    private const int ForcedGustDurationTicks = 720;

    private const string SirenClipPath = "LastAutumn/WhiteoutAirRaidSiren";
    private const string SirenEnvelopeParam = "SirenEnvelope";
    private const float DefaultSirenClipDuration = 46.56f;
    private const float SirenOverlapSeconds = 8.5f;
    private const float SirenRound1FadeDelayAfterOverlap = 0.5f;
    private const float SirenRound1EndMargin = 0.6f;
    private const float SirenRound2FadeDuration = 10.5f;
    private const float SirenRound2EndMargin = 1.0f;

    private bool arrivalSweepComplete;
    private bool arrivalSweepActive;
    private int arrivalSweepElapsed;
    private int forcedGustTicksLeft;

    private bool sirenPendingPlayback;
    private bool sirenSequenceActive;
    private bool sirenRound2Started;
    private float sirenClipDuration = DefaultSirenClipDuration;
    private float sirenRound1StartTime;
    private float sirenRound2StartTime;
    private float sirenLastUpdateTime;
    private float sirenMapBlend;
    private Sustainer sirenRound1;
    private Sustainer sirenRound2;

    private float animTime;
    private float currentGust = 0.25f;
    private float smoothedWallActive;
    private float wallFrontX = -9999f;
    private float wallDirection = 1f;

    private Vector2 veilPan0;
    private Vector2 veilPan1;
    private Vector2 streakPan0;
    private Vector2 streakPan1;
    private Vector2 screenStreakPan;

    private int lastHeatRefreshTick = -9999;
    private float frostGrowth;
    public float FrostGrowth => frostGrowth;
    public float Melt { get; private set; }
    private readonly Vector4[] heatTargets = new Vector4[MaxHeatZones];
    private readonly Vector4[] heatZones = new Vector4[MaxHeatZones];
    private readonly List<HeatZoneCandidate> heatCandidates = new();

    private readonly struct HeatZoneCandidate
    {
        public readonly Vector4 Data;
        public readonly int Priority;
        public readonly float DistSqToCamera;

        public HeatZoneCandidate(Vector4 data, int priority, float distSqToCamera)
        {
            Data = data;
            Priority = priority;
            DistSqToCamera = distSqToCamera;
        }
    }

    public MapComponent_WhiteoutVisuals(Map map) : base(map)
    {
    }

    public float CurrentGust => currentGust;
    public float AnimTime => animTime;
    public bool IsArrivalSweepActive => arrivalSweepActive;
    public Vector2 VeilPan0 => veilPan0;
    public Vector2 VeilPan1 => veilPan1;
    public Vector2 StreakPan0 => streakPan0;
    public Vector2 StreakPan1 => streakPan1;
    public Vector2 ScreenStreakPan => screenStreakPan;
    public Vector4 SnowWallVector => new(wallFrontX, 24f, smoothedWallActive, wallDirection);
    public Vector4[] HeatZones => heatZones;

    public float EffectiveVisualAlpha(float weatherLerpFactor, bool isCurrentWeather)
    {
        if (!isCurrentWeather)
            return Mathf.Clamp01(weatherLerpFactor);

        if (arrivalSweepActive)
            return Mathf.Clamp01(arrivalSweepElapsed / 20f);

        // Once the snow wall has swept in, keep full whiteout strength instead of waiting 3000 ticks for vanilla weather fade
        return arrivalSweepComplete ? 1f : Mathf.Clamp01(weatherLerpFactor);
    }

    public float ScreenFrostSweepFactor()
    {
        if (smoothedWallActive <= 0.001f || Find.CameraDriver == null)
            return 1f;

        float camX = Find.CameraDriver.MapPosition.x;
        float signedDist = wallDirection >= 0f ? (camX - wallFrontX) : (wallFrontX - camX);
        float swept = Mathf.InverseLerp(-18f, 22f, signedDist);
        return Mathf.Lerp(1f, swept, smoothedWallActive);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref arrivalSweepComplete, "whiteoutArrivalSweepComplete", false);
        Scribe_Values.Look(ref arrivalSweepActive, "whiteoutArrivalSweepActive", false);
        Scribe_Values.Look(ref arrivalSweepElapsed, "whiteoutArrivalSweepElapsed", 0);
    }

    public void StartArrivalSweep()
    {
        if (!LastAutumnMod.Settings.whiteoutSnowWallTransition)
        {
            arrivalSweepActive = false;
            arrivalSweepComplete = true;
            smoothedWallActive = 0f;
            wallFrontX = -9999f;
            wallDirection = 1f;
            return;
        }

        arrivalSweepComplete = false;
        arrivalSweepActive = true;
        arrivalSweepElapsed = 0;
        smoothedWallActive = 1f;
        wallDirection = 1f;
        wallFrontX = map.Size.x + 26f;
    }

    public void ResetForWhiteoutEnd()
    {
        arrivalSweepComplete = false;
        arrivalSweepActive = false;
        arrivalSweepElapsed = 0;
        forcedGustTicksLeft = 0;
        smoothedWallActive = 0f;
        wallFrontX = -9999f;
        wallDirection = 1f;
        frostGrowth = Melt = 0f;
        StopTrackingWind();
        heatBuildings.Clear();
        buildingRevision = null;
        lastHeatRefreshTick = -9999;
        Array.Clear(heatZones, 0, MaxHeatZones);
        StopAirRaidSiren();
    }

    public void StartAirRaidSiren(bool waitForUnpause = true)
    {
        if (!LastAutumnMod.Settings.whiteoutAirRaidSiren || map == null || !map.IsPlayerHome)
            return;

        StopAirRaidSiren();

        if (waitForUnpause)
        {
            // IncidentWorker_MakeGameCondition registers the condition before firing its ThreatBig letter,
            // which may synchronously auto-pause the game. Defer actual playback to MapComponentUpdate so
            // we only start once the game is unpaused.
            sirenPendingPlayback = true;
            return;
        }

        BeginAirRaidSirenNow();
    }

    private void BeginAirRaidSirenNow()
    {
        if (!LastAutumnMod.Settings.whiteoutAirRaidSiren || map == null || !map.IsPlayerHome)
            return;

        SoundDef soundDef = ResolveSirenSoundDef();
        if (soundDef == null)
            return;

        AudioClip clip = ContentFinder<AudioClip>.Get(SirenClipPath, reportFailure: false);
        sirenClipDuration = clip != null && clip.length > 2f ? clip.length : DefaultSirenClipDuration;

        float now = Time.realtimeSinceStartup;
        sirenMapBlend = Find.CurrentMap == map ? 1f : 0f;
        sirenRound1 = SpawnSirenSustainer(soundDef, sirenMapBlend);
        if (sirenRound1 == null)
            return;

        sirenRound1StartTime = now;
        sirenRound2StartTime = -1f;
        sirenLastUpdateTime = now;
        sirenRound2Started = false;
        sirenSequenceActive = true;
    }

    public void StopAirRaidSiren()
    {
        sirenPendingPlayback = false;

        if (sirenRound1 != null)
        {
            if (!sirenRound1.Ended)
                sirenRound1.End();
            sirenRound1 = null;
        }

        if (sirenRound2 != null)
        {
            if (!sirenRound2.Ended)
                sirenRound2.End();
            sirenRound2 = null;
        }

        sirenSequenceActive = false;
        sirenRound2Started = false;
    }

    public override void MapComponentUpdate()
    {
        base.MapComponentUpdate();
        UpdateAirRaidSiren();
    }

    public override void MapRemoved()
    {
        StopTrackingWind();
        base.MapRemoved();
        if (windField != null)
            UnityEngine.Object.Destroy(windField);
        StopAirRaidSiren();
    }

    private static SoundDef ResolveSirenSoundDef() =>
        LastAutumnDefs.LastAutumn_WhiteoutAirRaidSiren
        ?? DefDatabase<SoundDef>.GetNamedSilentFail("LastAutumn_WhiteoutAirRaidSiren");

    private static Sustainer SpawnSirenSustainer(SoundDef soundDef, float initialEnvelope)
    {
        SoundInfo info = SoundInfo.OnCamera(MaintenanceType.PerFrame);
        info.SetParameter(SirenEnvelopeParam, Mathf.Clamp01(initialEnvelope));
        Sustainer sustainer = soundDef.TrySpawnSustainer(info);
        if (sustainer != null)
            sustainer.externalParams[SirenEnvelopeParam] = Mathf.Clamp01(initialEnvelope);
        return sustainer;
    }

    private void UpdateAirRaidSiren()
    {
        if (sirenPendingPlayback)
        {
            if (!LastAutumnMod.Settings.whiteoutAirRaidSiren || map == null || !map.IsPlayerHome)
            {
                sirenPendingPlayback = false;
                return;
            }

            if (Current.ProgramState != ProgramState.Playing ||
                Find.TickManager == null ||
                Find.TickManager.Paused ||
                (Find.WindowStack != null && Find.WindowStack.WindowsForcePause))
            {
                return;
            }

            sirenPendingPlayback = false;
            BeginAirRaidSirenNow();
        }

        if (!sirenSequenceActive)
            return;

        if (!LastAutumnMod.Settings.whiteoutAirRaidSiren)
        {
            StopAirRaidSiren();
            return;
        }

        float now = Time.realtimeSinceStartup;
        float dt = Mathf.Clamp(now - sirenLastUpdateTime, 0f, 0.25f);
        sirenLastUpdateTime = now;

        float targetBlend = Find.CurrentMap == map ? 1f : 0f;
        sirenMapBlend = Mathf.MoveTowards(sirenMapBlend, targetBlend, dt * 3.5f);

        float overlap = Mathf.Min(SirenOverlapSeconds, sirenClipDuration * 0.25f);
        float round2Delay = Mathf.Max(0.5f, sirenClipDuration - overlap);
        float round1FadeStart = Mathf.Min(round2Delay + SirenRound1FadeDelayAfterOverlap, sirenClipDuration * 0.85f);
        float round1FadeEnd = Mathf.Max(round1FadeStart + 0.5f, sirenClipDuration - SirenRound1EndMargin);

        float round2FadeDuration = Mathf.Min(SirenRound2FadeDuration, sirenClipDuration * 0.30f);
        float round2FadeEnd = Mathf.Max(1.0f, sirenClipDuration - SirenRound2EndMargin);
        float round2FadeStart = Mathf.Max(0.5f, round2FadeEnd - round2FadeDuration);

        if (sirenRound1 != null)
        {
            if (sirenRound1.Ended)
            {
                sirenRound1 = null;
            }
            else
            {
                float elapsed1 = now - sirenRound1StartTime;
                if (elapsed1 >= round1FadeEnd)
                {
                    sirenRound1.externalParams[SirenEnvelopeParam] = 0f;
                    sirenRound1.End();
                    sirenRound1 = null;
                }
                else
                {
                    float env1 = 1f;
                    if (elapsed1 > round1FadeStart)
                    {
                        float u = Mathf.Clamp01((elapsed1 - round1FadeStart) / (round1FadeEnd - round1FadeStart));
                        env1 = Mathf.Pow(1f - u, 1.8f);
                    }
                    sirenRound1.externalParams[SirenEnvelopeParam] = env1 * sirenMapBlend;
                    sirenRound1.Maintain();
                }
            }
        }

        if (!sirenRound2Started && now - sirenRound1StartTime >= round2Delay)
        {
            sirenRound2Started = true;
            sirenRound2StartTime = now;
            SoundDef soundDef = ResolveSirenSoundDef();
            if (soundDef != null)
                sirenRound2 = SpawnSirenSustainer(soundDef, sirenMapBlend);
        }

        if (sirenRound2 != null)
        {
            if (sirenRound2.Ended)
            {
                sirenRound2 = null;
            }
            else
            {
                float elapsed2 = now - sirenRound2StartTime;
                if (elapsed2 >= round2FadeEnd)
                {
                    sirenRound2.externalParams[SirenEnvelopeParam] = 0f;
                    sirenRound2.End();
                    sirenRound2 = null;
                }
                else
                {
                    float env2 = 1f;
                    if (elapsed2 > round2FadeStart)
                    {
                        float u = Mathf.Clamp01((elapsed2 - round2FadeStart) / (round2FadeEnd - round2FadeStart));
                        env2 = Mathf.Pow(1f - u, 2.0f);
                    }
                    sirenRound2.externalParams[SirenEnvelopeParam] = env2 * sirenMapBlend;
                    sirenRound2.Maintain();
                }
            }
        }

        if (sirenRound1 == null && sirenRound2Started && sirenRound2 == null)
            sirenSequenceActive = false;
    }

    public void TriggerForcedGustSurge()
    {
        forcedGustTicksLeft = ForcedGustDurationTicks;
    }

    internal void TickVisuals(float weatherLerpFactor, bool isCurrentWeather)
    {
        float dt = (1f / 60f) * Mathf.Clamp(Find.TickManager.TickRateMultiplier, 0.25f, 4f);
        animTime += dt;

        UpdateGustState();
        UpdateSnowWallState();
        UpdatePanOffsets(dt);
        RefreshHeatZonesIfNeeded();
        AnimateHeatAndFrost();

        float effectiveLerp = EffectiveVisualAlpha(weatherLerpFactor, isCurrentWeather);
        if (effectiveLerp > 0.10f)
        {
            ApplyPeakGustCameraShake(effectiveLerp);
            SpawnViewportParticles(effectiveLerp);
            SpawnIndoorSteamParticles(effectiveLerp);
        }
    }

    private void AnimateHeatAndFrost()
    {
        float warmth = 0f;
        Vector3 camera = Find.CurrentMap == map && Find.CameraDriver != null ? Find.CameraDriver.MapPosition.ToVector3Shifted() : Vector3.zero;
        for (int i = 0; i < MaxHeatZones; i++)
        {
            Vector4 target = heatTargets[i];
            Vector4 h = heatZones[i];
            if (target.z > 0f && (target.x != h.x || target.y != h.y))
                h = new Vector4(target.x, target.y, target.z * 0.45f, 0f);
            h.z = Mathf.Lerp(h.z, target.z, 0.025f);
            h.w = Mathf.MoveTowards(h.w, target.w, 0.008f);
            heatZones[i] = h;
            if (h.w > 0f && h.z > 3f)
            {
                float dx = camera.x - h.x, dz = camera.z - h.y;
                warmth = Mathf.Max(warmth, h.w * Mathf.Clamp01(1f - (dx * dx + dz * dz) / (h.z * h.z)));
            }
        }
        if (!LastAutumnMod.Settings.whiteoutThermalFogClearing)
            warmth = 0f;
        float cold = Mathf.Clamp01(0.66f + currentGust * 0.34f - warmth);
        Melt = Mathf.MoveTowards(Melt, cold < frostGrowth - 0.02f ? 1f : 0f, 0.012f);
        frostGrowth = Mathf.MoveTowards(frostGrowth, cold, cold < frostGrowth ? 0.005f : 0.0016f);
    }

    private void UpdateGustState()
    {
        // Multi-harmonic organic wind cycle: ~60% bleak steady lull (0.15..0.38), periodic howling surges (0.78..1.0)
        float slowSwell = 0.5f + 0.5f * Mathf.Sin(animTime * 0.145f);
        float mediumGust = 0.5f + 0.5f * Mathf.Sin(animTime * 0.34f + 1.37f);
        float fastFlutter = 0.5f + 0.5f * Mathf.Sin(animTime * 1.08f + 0.61f);

        float surgeEnvelope = Mathf.Pow(slowSwell * 0.65f + mediumGust * 0.35f, 2.15f);
        float targetGust = Mathf.Clamp01(0.16f + surgeEnvelope * 0.72f + fastFlutter * 0.12f);

        if (arrivalSweepActive)
            targetGust = Mathf.Max(targetGust, 0.88f);

        if (forcedGustTicksLeft > 0)
        {
            forcedGustTicksLeft--;
            float fade = Mathf.Clamp01(forcedGustTicksLeft / 90f);
            targetGust = Mathf.Max(targetGust, Mathf.Lerp(0.35f, 1f, fade));
        }

        currentGust = Mathf.Lerp(currentGust, targetGust, 0.08f);
    }

    private void UpdateSnowWallState()
    {
        if (!LastAutumnMod.Settings.whiteoutSnowWallTransition)
        {
            arrivalSweepActive = false;
            arrivalSweepComplete = true;
            smoothedWallActive = 0f;
            wallFrontX = -9999f;
            wallDirection = 1f;
            return;
        }

        float mapWidth = map.Size.x;

        if (arrivalSweepActive)
        {
            arrivalSweepElapsed++;
            float t = Mathf.Clamp01((float)arrivalSweepElapsed / ArrivalSweepTicks);
            // Smooth acceleration at start, steady sweeping front across the map
            float eased = t * t * (3f - 2f * t);
            wallFrontX = Mathf.Lerp(mapWidth + 28f, -38f, eased);
            wallDirection = 1f;
            smoothedWallActive = t < 0.86f ? 1f : Mathf.InverseLerp(1f, 0.86f, t);

            if (arrivalSweepElapsed >= ArrivalSweepTicks)
            {
                arrivalSweepActive = false;
                arrivalSweepComplete = true;
                smoothedWallActive = 0f;
                wallFrontX = -9999f;
            }
            return;
        }

        // Check if GameCondition_Whiteout is approaching its natural end to play the retreat sweep
        GameCondition_Whiteout condition = map.gameConditionManager?.GetActiveCondition<GameCondition_Whiteout>();
        if (condition != null && !condition.Permanent && condition.TicksLeft > 0 && condition.TicksLeft <= RetreatSweepTicks)
        {
            float t = 1f - Mathf.Clamp01((float)condition.TicksLeft / RetreatSweepTicks);
            float eased = t * t * (3f - 2f * t);
            wallFrontX = Mathf.Lerp(mapWidth + 32f, -38f, eased);
            wallDirection = -1f;
            smoothedWallActive = t < 0.12f ? Mathf.InverseLerp(0f, 0.12f, t) : 1f;
            return;
        }

        // Fallback steady state
        if (!arrivalSweepComplete)
            arrivalSweepComplete = true;

        smoothedWallActive = Mathf.MoveTowards(smoothedWallActive, 0f, 0.05f);
        if (smoothedWallActive <= 0.001f)
            wallFrontX = -9999f;
    }

    private void UpdatePanOffsets(float dt)
    {
        // Wind blows strongly East -> West with a slight southern slant (-X, -Z),
        // so positive UV offsets slide the texture smoothly toward -X, -Z in world space.
        float gustSpeedMult = Mathf.Lerp(0.85f, 1.85f, currentGust);

        veilPan0 += new Vector2(0.165f, 0.032f) * (dt * gustSpeedMult);
        veilPan1 += new Vector2(0.095f, 0.015f) * (dt * gustSpeedMult);

        streakPan0 += new Vector2(0.58f, 0.095f) * (dt * gustSpeedMult);
        streakPan1 += new Vector2(0.92f, 0.165f) * (dt * gustSpeedMult);

        screenStreakPan += new Vector2(1.35f, 0.22f) * (dt * gustSpeedMult);

        veilPan0 = WrapOffset(veilPan0);
        veilPan1 = WrapOffset(veilPan1);
        streakPan0 = WrapOffset(streakPan0);
        streakPan1 = WrapOffset(streakPan1);
        screenStreakPan = WrapOffset(screenStreakPan);
    }

    private static Vector2 WrapOffset(Vector2 v) =>
        new(v.x - Mathf.Floor(v.x), v.y - Mathf.Floor(v.y));

    private readonly List<Building> heatBuildings = new();
    private int? buildingRevision;

    // Both effects use the same ordered subset. Power, fuel, rooms and visibility remain live.
    private List<Building> GetHeatBuildings()
    {
        List<Building> buildings = map.listerBuildings.allBuildingsColonist;
        if (ListRevision<Building>.Changed(buildings, ref buildingRevision))
        {
            heatBuildings.Clear();
            foreach (Building building in buildings)
            {
                if (building is Building_EnergyTower or Building_SteamHub or Building_Radiator ||
                    building?.GetComp<CompHeatPusher>() != null)
                    heatBuildings.Add(building);
            }
        }
        return heatBuildings;
    }

    private void RefreshHeatZonesIfNeeded()
    {
        int now = Find.TickManager.TicksGame;
        if (now - lastHeatRefreshTick < HeatRefreshInterval && lastHeatRefreshTick >= 0)
            return;
        lastHeatRefreshTick = now;

        for (int i = 0; i < MaxHeatZones; i++)
            heatTargets[i] = Vector4.zero;

        if (!LastAutumnMod.Settings.whiteoutThermalFogClearing)
            return;

        heatCandidates.Clear();

        Vector3 camPos = Find.CurrentMap == map && Find.CameraDriver != null
            ? Find.CameraDriver.MapPosition.ToVector3Shifted()
            : map.Center.ToVector3Shifted();

        List<Building> buildings = GetHeatBuildings();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building b = buildings[i];
            if (b == null || !b.Spawned || b.Destroyed)
                continue;

            if (b is Building_EnergyTower tower)
            {
                float maxHeat = tower.MaxHeatOutputPerSecond;
                float available = tower.AvailableHeatOutputPerSecond;
                if (maxHeat > 0.1f && available > 0.1f)
                {
                    float load = Mathf.Clamp01(Mathf.Max(tower.CurrentHeatOutputPerSecond, available * 0.35f) / maxHeat);
                    float radius = Mathf.Lerp(12.5f, 21f, load);
                    float intensity = Mathf.Lerp(0.80f, 1.0f, load);
                    AddHeatCandidate(tower.TrueCenter(), radius, intensity, priority: 0, camPos);
                }
                continue;
            }

            if (b is Building_SteamHub hub)
            {
                if (hub.IsActive)
                {
                    bool overloaded = hub is Building_OverloadedSteamHub;
                    float radius = overloaded ? 12.5f : 9.8f;
                    float intensity = overloaded ? 1.0f : 0.90f;
                    AddHeatCandidate(hub.TrueCenter(), radius, intensity, priority: 1, camPos);
                }
                continue;
            }

            // Secondary outdoor campfires / fueled heat pushers fill any remaining slots
            if (b.Position.UsesOutdoorTemperature(map))
            {
                CompHeatPusher heatPusher = b.GetComp<CompHeatPusher>();
                if (heatPusher != null && heatPusher.Props.heatPerSecond > 4f && heatPusher.ShouldPushHeatNow)
                {
                    float radius = Mathf.Clamp(3.8f + heatPusher.Props.heatPerSecond * 0.12f, 4.5f, 7.5f);
                    AddHeatCandidate(b.TrueCenter(), radius, intensity: 0.65f, priority: 2, camPos);
                }
            }
        }

        heatCandidates.Sort((a, b) =>
        {
            int cmp = a.Priority.CompareTo(b.Priority);
            return cmp != 0 ? cmp : a.DistSqToCamera.CompareTo(b.DistSqToCamera);
        });

        int count = Math.Min(MaxHeatZones, heatCandidates.Count);
        // Keep live zones in their slots when camera distance changes their priority.
        // Reserve fading slots until all empty slots have been used.
        for (int i = 0; i < count; i++)
        {
            Vector4 target = heatCandidates[i].Data;
            for (int j = 0; j < MaxHeatZones; j++)
            {
                if (heatZones[j].x == target.x && heatZones[j].y == target.y)
                {
                    heatTargets[j] = target;
                    break;
                }
            }
        }
        for (int i = 0; i < count; i++)
        {
            Vector4 target = heatCandidates[i].Data;
            int slot = -1;
            for (int j = 0; j < MaxHeatZones; j++)
            {
                if (heatTargets[j].x == target.x && heatTargets[j].y == target.y)
                {
                    slot = -1;
                    break;
                }
                if (heatTargets[j].z == 0f && (slot < 0 || heatZones[j].w < heatZones[slot].w))
                    slot = j;
            }
            if (slot >= 0)
                heatTargets[slot] = target;
        }
    }

    private void AddHeatCandidate(Vector3 center, float radius, float intensity, int priority, Vector3 camPos)
    {
        float dx = center.x - camPos.x;
        float dz = center.z - camPos.z;
        heatCandidates.Add(new HeatZoneCandidate(
            new Vector4(center.x, center.z, radius, intensity),
            priority,
            dx * dx + dz * dz));
    }

    private void ApplyPeakGustCameraShake(float weatherLerpFactor)
    {
        if (!LastAutumnMod.Settings.whiteoutGustCameraShake ||
            Find.CurrentMap != map ||
            Find.TickManager.Paused ||
            Find.CameraDriver?.shaker == null)
        {
            return;
        }

        float threshold = arrivalSweepActive ? 0.55f : 0.72f;
        if (currentGust <= threshold)
            return;

        float peak = Mathf.InverseLerp(threshold, 1f, currentGust);
        float orthoSize = Find.Camera != null ? Find.Camera.orthographicSize : 24f;
        float zoomScale = Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(12f, 38f, orthoSize));
        float shakeMag = (arrivalSweepActive ? 0.022f : 0.015f) * peak * zoomScale * weatherLerpFactor;
        if (shakeMag > 0.001f)
            Find.CameraDriver.shaker.SetMinShake(shakeMag);
    }

    private void SpawnViewportParticles(float weatherLerpFactor)
    {
        if (!LastAutumnMod.Settings.whiteoutParticleEffects ||
            Find.CurrentMap != map ||
            Find.CameraDriver == null ||
            Find.TickManager.Paused)
        {
            return;
        }

        FleckDef driftDef = LastAutumnDefs.LastAutumn_Fleck_Snowdrift;
        FleckDef breathDef = LastAutumnDefs.LastAutumn_Fleck_FrostBreath;
        if (driftDef == null && breathDef == null)
            return;

        CellRect viewRect = Find.CameraDriver.CurrentViewRect.ExpandedBy(4);
        viewRect.ClipInsideMap(map);
        if (viewRect.IsEmpty)
            return;

        int tick = Find.TickManager.TicksGame;
        float intensity = LastAutumnMod.Settings.whiteoutVisualIntensity;

        RefreshWind();
        if (tick % 4 == 0)
            SpawnDoorSnow(viewRect, tick, weatherLerpFactor * intensity);

        // 1. Ground-blowing snowdrift bands outdoors (accelerated during gusts & along snow-wall crest)
        if (driftDef != null && tick % 4 == 0)
        {
            int attempts = Mathf.RoundToInt(Mathf.Lerp(2f, 7f, currentGust) * Mathf.Clamp(intensity, 0.4f, 1.25f));
            if (arrivalSweepActive)
                attempts += 5;

            for (int i = 0; i < attempts; i++)
            {
                IntVec3 cell;
                if (arrivalSweepActive && i < 4 && wallFrontX > 0f && wallFrontX < map.Size.x)
                {
                    int x = Mathf.Clamp(Mathf.RoundToInt(wallFrontX + Rand.Range(-8f, 10f)), viewRect.minX, viewRect.maxX);
                    int z = Rand.RangeInclusive(viewRect.minZ, viewRect.maxZ);
                    cell = new IntVec3(x, 0, z);
                }
                else
                {
                    cell = viewRect.RandomCell;
                }

                if (!IsCellBehindSnowWall(cell) || !IsCellExposedOutdoors(cell) || IsInsideActiveHeatCore(cell))
                    continue;

                SpawnSnowdriftAt(cell, driftDef, weatherLerpFactor);
            }
        }

        // 2. Exposed outdoor pawns: visible icy breath / wind-swept snow spray downwind
        if (breathDef != null && tick % 18 == 0)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (pawn == null || !pawn.Spawned || pawn.Dead || !viewRect.Contains(pawn.Position))
                    continue;

                if (pawn.health?.hediffSet?.HasHediff(LastAutumnDefs.LastAutumn_HowlingWind) != true)
                    continue;

                if (!IsCellBehindSnowWall(pawn.Position) || !Rand.Chance(0.45f))
                    continue;

                SpawnPawnFrostBreath(pawn, breathDef);
            }
        }
    }

    private bool IsCellBehindSnowWall(IntVec3 cell)
    {
        if (smoothedWallActive <= 0.05f)
            return true;

        float front = wallFrontX + cell.z * 0.16f;
        return wallDirection >= 0f ? cell.x >= front - 6f : cell.x <= front + 6f;
    }

    private bool IsCellExposedOutdoors(IntVec3 cell)
    {
        if (!cell.InBounds(map) || cell.Fogged(map))
            return false;

        Room room = cell.GetRoom(map);
        return room != null ? room.UsesOutdoorTemperature : !cell.Roofed(map);
    }

    private bool IsInsideActiveHeatCore(IntVec3 cell)
    {
        if (!LastAutumnMod.Settings.whiteoutThermalFogClearing)
            return false;

        for (int i = 0; i < MaxHeatZones; i++)
        {
            Vector4 h = heatZones[i];
            if (h.z <= 0.1f || h.w <= 0.01f)
                continue;

            float coreRadius = h.z * 0.52f;
            float dx = cell.x + 0.5f - h.x;
            float dz = cell.z + 0.5f - h.y;
            if (dx * dx + dz * dz < coreRadius * coreRadius)
                return true;
        }
        return false;
    }

    private void SpawnSnowdriftAt(IntVec3 cell, FleckDef def, float weatherLerpFactor)
    {
        Color32 wind = flow[cell.z * map.Size.x + cell.x];
        if (wind.r > 95 || wind.b > 0)
            return;
        float bend = (wind.g - 128) / 127f;
        Vector3 pos = cell.ToVector3Shifted() + new Vector3(Rand.Range(-0.45f, 0.45f), 0f, Rand.Range(-0.45f, 0.45f));
        float scale = Rand.Range(1.05f, 2.25f) * Mathf.Lerp(0.85f, 1.30f, currentGust);
        FleckCreationData data = FleckMaker.GetDataStatic(pos, map, def, scale);
        // Velocity angle: RimWorld uses 0° = +Z (North), 90° = +X (East), 270° = -X (West)
        data.velocityAngle = Rand.Range(254f, 266f) + bend * 30f;
        data.velocitySpeed = Rand.Range(7.5f, 12.5f) * (1f + wind.a / 510f) * Mathf.Lerp(0.85f, 1.35f, currentGust);
        data.rotation = Rand.Range(5f, 14f);
        data.rotationRate = Rand.Range(-4f, 4f);
        float alpha = Rand.Range(0.22f, 0.44f) * Mathf.Lerp(0.75f, 1.25f, currentGust) * weatherLerpFactor;
        data.instanceColor = new Color(0.88f, 0.94f, 1f, Mathf.Clamp(alpha, 0.12f, 0.55f));
        map.flecks.CreateFleck(data);
    }

    private void SpawnPawnFrostBreath(Pawn pawn, FleckDef def)
    {
        Vector3 pos = pawn.DrawPos + new Vector3(Rand.Range(-0.14f, 0.14f), 0f, Rand.Range(0.18f, 0.36f));
        FleckCreationData data = FleckMaker.GetDataStatic(pos, map, def, Rand.Range(0.60f, 1.05f));
        data.velocityAngle = Rand.Range(248f, 272f);
        data.velocitySpeed = Rand.Range(3.2f, 6.2f) * Mathf.Lerp(0.85f, 1.30f, currentGust);
        data.rotation = Rand.Range(0f, 360f);
        data.rotationRate = Rand.Range(-70f, 70f);
        data.instanceColor = new Color(0.86f, 0.94f, 1f, Rand.Range(0.32f, 0.56f));
        map.flecks.CreateFleck(data);
    }

    private void SpawnIndoorSteamParticles(float weatherLerpFactor)
    {
        if (!LastAutumnMod.Settings.whiteoutIndoorSteam ||
            Find.CurrentMap != map ||
            Find.CameraDriver == null ||
            Find.TickManager.Paused)
        {
            return;
        }

        FleckDef steamDef = LastAutumnDefs.LastAutumn_Fleck_IndoorSteam;
        FleckDef largeSteamDef = LastAutumnDefs.LastAutumn_Fleck_IndoorSteamLarge;
        FleckDef radiatorSteamDef = LastAutumnDefs.LastAutumn_Fleck_RadiatorSteam;
        if (steamDef == null && radiatorSteamDef == null)
            return;

        CellRect viewRect = Find.CameraDriver.CurrentViewRect.ExpandedBy(3);
        viewRect.ClipInsideMap(map);
        if (viewRect.IsEmpty)
            return;

        int tick = Find.TickManager.TicksGame;
        float intensity = Mathf.Clamp(LastAutumnMod.Settings.whiteoutVisualIntensity, 0.25f, 1.30f);
        float orthoSize = Find.Camera != null ? Find.Camera.orthographicSize : 24f;
        // Soften slightly when zoomed all the way in so indoor micro-building stays crisp
        float zoomAlphaScale = Mathf.Lerp(0.72f, 1.05f, Mathf.InverseLerp(11f, 32f, orthoSize));

        // 1. Slow breathing ambient indoor steam / chill-mist haze (clipped strictly to enclosed rooms via IndoorMask stencil)
        if (steamDef != null && tick % 20 == 0)
        {
            int attempts = Mathf.RoundToInt(Mathf.Lerp(4f, 7f, Mathf.InverseLerp(14f, 44f, orthoSize)));
            int spawned = 0;
            for (int i = 0; i < attempts && spawned < 2; i++)
            {
                IntVec3 cell = viewRect.RandomCell;
                if (!cell.InBounds(map) || cell.Fogged(map) || !IsCellBehindSnowWall(cell))
                    continue;

                Room room = cell.GetRoom(map);
                if (room == null || room.UsesOutdoorTemperature || room.CellCount < 6)
                    continue;

                SpawnAmbientIndoorSteamAt(cell, room, steamDef, largeSteamDef, weatherLerpFactor * intensity * zoomAlphaScale);
                spawned++;
            }
        }

        // 2. Gentle warm rising steam wisps around active radiators & indoor heat sources
        if (radiatorSteamDef != null && tick % 32 == 0)
        {
            List<Building> buildings = GetHeatBuildings();
            int spawned = 0;
            for (int i = 0; i < buildings.Count && spawned < 5; i++)
            {
                Building b = buildings[i];
                if (b == null || !b.Spawned || b.Destroyed || !viewRect.Contains(b.Position))
                    continue;

                if (!IsCellBehindSnowWall(b.Position))
                    continue;

                Room room = b.Position.GetRoom(map);
                if (room == null || room.UsesOutdoorTemperature)
                    continue;

                if (b is Building_Radiator radiator)
                {
                    if (!radiator.IsHotAndSupplied)
                        continue;

                    float chance = radiator.IsActivelyHeating ? 0.55f : 0.22f;
                    if (!Rand.Chance(chance))
                        continue;

                    SpawnRadiatorSteamAt(radiator.TrueCenter(), radiator.IsActivelyHeating, radiatorSteamDef, weatherLerpFactor * intensity * zoomAlphaScale);
                    spawned++;
                    continue;
                }

                // Also let indoor campfires / braziers / heaters emit a subtle cozy vapor wisp
                CompHeatPusher heatPusher = b.GetComp<CompHeatPusher>();
                if (heatPusher != null && heatPusher.Props.heatPerSecond >= 6f && heatPusher.ShouldPushHeatNow && Rand.Chance(0.28f))
                {
                    SpawnRadiatorSteamAt(b.TrueCenter(), activelyHeating: true, radiatorSteamDef, weatherLerpFactor * intensity * zoomAlphaScale);
                    spawned++;
                }
            }
        }
    }

    private void SpawnAmbientIndoorSteamAt(IntVec3 cell, Room room, FleckDef regularDef, FleckDef largeDef, float alphaScale)
    {
        float temp = room.Temperature;
        bool useLarge = largeDef != null && room.CellCount >= 60 && Rand.Chance(0.32f);
        FleckDef chosenDef = useLarge ? largeDef : regularDef;

        float roomSizeFactor = Mathf.InverseLerp(6f, 80f, room.CellCount);
        float scale = useLarge
            ? Rand.Range(0.90f, 1.42f)
            : Rand.Range(0.75f, 1.25f) * Mathf.Lerp(0.82f, 1.18f, roomSizeFactor);

        Vector3 pos = cell.ToVector3Shifted() + new Vector3(Rand.Range(-0.4f, 0.4f), 0f, Rand.Range(-0.4f, 0.4f));
        FleckCreationData data = FleckMaker.GetDataStatic(pos, map, chosenDef, scale);

        // Warm heated rooms: cozy ivory-amber steam drifting gently upward;
        // Transitional rooms (0..8°C): pale damp mist;
        // Freezing rooms (<= 0°C): cool glacial cyan chill-mist.
        Color tint;
        float baseAlpha;
        if (temp >= 6f)
        {
            float warmth = Mathf.InverseLerp(6f, 20f, temp);
            tint = Color.Lerp(new Color(0.93f, 0.94f, 0.94f), new Color(1.00f, 0.93f, 0.82f), warmth);
            baseAlpha = Rand.Range(0.13f, 0.22f) * Mathf.Lerp(0.90f, 1.12f, warmth);
            // Warm steam rises lazily northward/upward with gentle swirl
            data.velocityAngle = Rand.Chance(0.65f) ? Rand.Range(-55f, 55f) : Rand.Range(0f, 360f);
            data.velocitySpeed = Rand.Range(0.08f, 0.17f);
        }
        else if (temp > 0f)
        {
            float t = temp / 6f;
            tint = Color.Lerp(new Color(0.76f, 0.89f, 0.99f), new Color(0.93f, 0.94f, 0.94f), t);
            baseAlpha = Rand.Range(0.12f, 0.20f);
            data.velocityAngle = Rand.Range(0f, 360f);
            data.velocitySpeed = Rand.Range(0.07f, 0.13f);
        }
        else
        {
            float freeze = Mathf.InverseLerp(0f, -25f, temp);
            tint = Color.Lerp(new Color(0.76f, 0.89f, 0.99f), new Color(0.62f, 0.83f, 1.00f), freeze);
            baseAlpha = Rand.Range(0.15f, 0.25f) * Mathf.Lerp(0.95f, 1.22f, freeze);
            data.velocityAngle = Rand.Range(0f, 360f);
            data.velocitySpeed = Rand.Range(0.06f, 0.12f);
        }

        if (useLarge)
            baseAlpha *= 0.82f;

        data.rotation = Rand.Range(0f, 360f);
        data.rotationRate = Rand.Range(-2.5f, 2.5f);
        data.instanceColor = new Color(tint.r, tint.g, tint.b, Mathf.Clamp(baseAlpha * alphaScale, 0.06f, 0.32f));
        map.flecks.CreateFleck(data);
    }

    private void SpawnRadiatorSteamAt(Vector3 center, bool activelyHeating, FleckDef def, float alphaScale)
    {
        Vector3 pos = center + new Vector3(Rand.Range(-0.35f, 0.35f), 0f, Rand.Range(-0.20f, 0.35f));
        float scale = Rand.Range(0.78f, 1.28f) * (activelyHeating ? 1.05f : 0.82f);
        FleckCreationData data = FleckMaker.GetDataStatic(pos, map, def, scale);
        data.velocityAngle = Rand.Range(-42f, 42f);
        data.velocitySpeed = Rand.Range(0.16f, 0.34f) * (activelyHeating ? 1.15f : 0.80f);
        data.rotation = Rand.Range(0f, 360f);
        data.rotationRate = Rand.Range(-8f, 8f);
        float baseAlpha = activelyHeating ? Rand.Range(0.18f, 0.28f) : Rand.Range(0.11f, 0.18f);
        data.instanceColor = new Color(1.00f, 0.94f, 0.84f, Mathf.Clamp(baseAlpha * alphaScale, 0.06f, 0.34f));
        map.flecks.CreateFleck(data);
    }
}

[StaticConstructorOnStartup]
public sealed class WeatherOverlay_Whiteout : SkyOverlay
{
    private const int MaxHeatZones = 12;

    private static readonly int WindId = Shader.PropertyToID("_Wind");
    private static readonly int IceId = Shader.PropertyToID("_Ice");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int WarmColorId = Shader.PropertyToID("_WarmColor");
    private static readonly int Pan0Id = Shader.PropertyToID("_Pan0");
    private static readonly int Pan1Id = Shader.PropertyToID("_Pan1");
    private static readonly int GustParamsId = Shader.PropertyToID("_GustParams");
    private static readonly int SnowWallId = Shader.PropertyToID("_SnowWall");
    private static readonly int FrostParamsId = Shader.PropertyToID("_FrostParams");
    private static readonly int StreakPanId = Shader.PropertyToID("_StreakPan");
    private static readonly int MainTex2Id = Shader.PropertyToID("_MainTex2");
    private static readonly int StreakTexId = Shader.PropertyToID("_StreakTex");
    private static readonly int[] HeatZoneIds = BuildHeatZoneIds();

    private static readonly Material VeilMat;
    private static readonly Material StreaksMat;
    private static readonly Material ScreenFrostMat;

    private Color overlayColor = Color.white;
    private float currentLerpFactor = 1f;

    static WeatherOverlay_Whiteout()
    {
        Texture2D mistTex = ContentFinder<Texture2D>.Get("Weather/LastAutumn/WhiteoutMist", reportFailure: true);
        Texture2D streaksTex = ContentFinder<Texture2D>.Get("Weather/LastAutumn/WhiteoutStreaks", reportFailure: true);
        Texture2D frostTex = ContentFinder<Texture2D>.Get("Weather/LastAutumn/ScreenFrost", reportFailure: true);

        Shader veilShader = ShaderDatabase.LoadShader("LastAutumn_WhiteoutVeil");
        Shader streaksShader = ShaderDatabase.LoadShader("LastAutumn_WhiteoutStreaks");
        Shader screenShader = ShaderDatabase.LoadShader("LastAutumn_WhiteoutScreen");

        VeilMat = new Material(veilShader) { mainTexture = mistTex };
        VeilMat.SetTexture(MainTex2Id, mistTex);
        VeilMat.SetColor(WarmColorId, new Color(1f, 0.66f, 0.30f, 1f));

        StreaksMat = new Material(streaksShader) { mainTexture = streaksTex };
        StreaksMat.SetTexture(MainTex2Id, streaksTex);

        ScreenFrostMat = new Material(screenShader) { mainTexture = frostTex };
        ScreenFrostMat.SetTexture(StreakTexId, streaksTex);
    }

    private static int[] BuildHeatZoneIds()
    {
        var ids = new int[MaxHeatZones];
        for (int i = 0; i < MaxHeatZones; i++)
            ids[i] = Shader.PropertyToID("_Heat" + i);
        return ids;
    }

    public override void SetOverlayColor(Color color)
    {
        overlayColor = color;
    }

    public override void TickOverlay(Map map, float lerpFactor)
    {
        currentLerpFactor = Mathf.Clamp01(lerpFactor);
        if (map == null)
            return;

        bool isCurrentWeather = map.weatherManager?.curWeather == LastAutumnDefs.LastAutumn_Whiteout;
        map.GetComponent<MapComponent_WhiteoutVisuals>()?.TickVisuals(currentLerpFactor, isCurrentWeather);
    }

    public override void DrawOverlay(Map map)
    {
        if (map == null)
            return;

        MapComponent_WhiteoutVisuals state = map.GetComponent<MapComponent_WhiteoutVisuals>();
        if (state == null)
            return;

        LastAutumnSettings settings = LastAutumnMod.Settings;
        float userIntensity = Mathf.Clamp(settings.whiteoutVisualIntensity, 0.25f, 1.30f);

        bool isCurrentWeather = map.weatherManager?.curWeather == LastAutumnDefs.LastAutumn_Whiteout;
        float effectiveLerp = state.EffectiveVisualAlpha(currentLerpFactor, isCurrentWeather);
        if (effectiveLerp <= 0.001f)
            return;

        // Keep whiteout visibly icy-pale even during late Ice Age (low sky glow), without harsh pure-white glare
        float sunGlow = GenCelestial.CurCelestialSunGlow(map);
        float lum = 0.56f + 0.34f * sunGlow;

        float orthoSize = Find.Camera != null ? Find.Camera.orthographicSize : 24f;
        float zoomOutFactor = Mathf.InverseLerp(12f, 44f, orthoSize);
        float veilZoomScale = Mathf.Lerp(0.76f, 1.06f, zoomOutFactor);

        float gust = state.CurrentGust;
        float heatEnabled = settings.whiteoutThermalFogClearing ? 1f : 0f;
        Vector4 snowWall = state.SnowWallVector;

        // 1. Outdoor Whiteout Veil (stencil-masked by IndoorMask so enclosed rooms remain crisp!)
        Color veilTint = new(
            Mathf.Lerp(overlayColor.r, 0.85f, 0.45f) * lum,
            Mathf.Lerp(overlayColor.g, 0.91f, 0.45f) * lum,
            Mathf.Lerp(overlayColor.b, 0.97f, 0.45f) * lum,
            0.54f * effectiveLerp);
        Texture2D wind = state.WindField;
        VeilMat.SetTexture(WindId, wind);
        StreaksMat.SetTexture(WindId, wind);
        VeilMat.SetColor(ColorId, veilTint);
        VeilMat.SetVector(Pan0Id, new Vector4(state.VeilPan0.x, state.VeilPan0.y, 0.028f, 0.038f));
        VeilMat.SetVector(Pan1Id, new Vector4(state.VeilPan1.x, state.VeilPan1.y, 0.016f, 0.021f));
        VeilMat.SetVector(GustParamsId, new Vector4(gust, state.AnimTime, userIntensity * veilZoomScale, heatEnabled));
        VeilMat.SetVector(SnowWallId, snowWall);

        Vector4[] heatZones = state.HeatZones;
        for (int i = 0; i < MaxHeatZones; i++)
            VeilMat.SetVector(HeatZoneIds[i], heatZones[i]);

        float baseAlt = AltitudeLayer.Weather.AltitudeFor();
        DrawWorldOverlay(map, VeilMat, baseAlt + 0.008f);

        // 2. High-Speed Horizontal Wind-Sheared Snow Streaks (outdoors only)
        Color streakTint = new(
            0.90f * Mathf.Lerp(0.70f, 1f, sunGlow),
            0.95f * Mathf.Lerp(0.74f, 1f, sunGlow),
            1.00f * Mathf.Lerp(0.78f, 1f, sunGlow),
            0.46f * effectiveLerp);
        StreaksMat.SetColor(ColorId, streakTint);
        StreaksMat.SetVector(Pan0Id, new Vector4(state.StreakPan0.x, state.StreakPan0.y, 0.052f, 0.068f));
        StreaksMat.SetVector(Pan1Id, new Vector4(state.StreakPan1.x, state.StreakPan1.y, 0.088f, 0.112f));
        StreaksMat.SetVector(GustParamsId, new Vector4(gust, state.AnimTime, userIntensity, heatEnabled));
        StreaksMat.SetVector(SnowWallId, snowWall);
        for (int i = 0; i < MaxHeatZones; i++)
            StreaksMat.SetVector(HeatZoneIds[i], heatZones[i]);

        DrawWorldOverlay(map, StreaksMat, baseAlt + 0.016f);

        // 3. Screen-Space Breathing Frost Vignette + Subtle Foreground Wind Streaks
        if (settings.whiteoutScreenFrost && Find.CurrentMap == map)
        {
            float sweepFactor = state.ScreenFrostSweepFactor();
            float frostZoomAlpha = Mathf.Lerp(0.22f, 0.88f, zoomOutFactor);
            float frostGustPulse = Mathf.Lerp(0.78f, 1.15f, gust);
            float frostOpacity = frostZoomAlpha * frostGustPulse * userIntensity * sweepFactor;
            float fgStreakOpacity = Mathf.Lerp(0.10f, 0.28f, zoomOutFactor) * userIntensity * sweepFactor;

            Color screenTint = new(
                0.86f * Mathf.Lerp(0.72f, 1f, sunGlow),
                0.93f * Mathf.Lerp(0.78f, 1f, sunGlow),
                1.00f * Mathf.Lerp(0.84f, 1f, sunGlow),
                0.82f * effectiveLerp);

            ScreenFrostMat.SetVector(IceId, new Vector4(state.AnimTime, state.FrostGrowth, Find.Camera.aspect, state.Melt));
            ScreenFrostMat.SetColor(ColorId, screenTint);
            ScreenFrostMat.SetVector(FrostParamsId, new Vector4(frostOpacity, gust, gust * zoomOutFactor, fgStreakOpacity));
            ScreenFrostMat.SetVector(StreakPanId, new Vector4(state.ScreenStreakPan.x, state.ScreenStreakPan.y, 1.35f, 1.05f));

            DrawScreenOverlay(ScreenFrostMat, baseAlt + 0.042f);
        }
    }
}
