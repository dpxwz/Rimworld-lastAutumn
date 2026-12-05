using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class LastAutumnSettings : ModSettings
{
    public float whiteoutVisualIntensity = 1f;
    public bool whiteoutScreenFrost = true;
    public bool whiteoutGustCameraShake = true;
    public bool whiteoutSnowWallTransition = true;
    public bool whiteoutThermalFogClearing = true;
    public bool whiteoutParticleEffects = true;
    public bool whiteoutIndoorSteam = true;
    public bool whiteoutAirRaidSiren = true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref whiteoutVisualIntensity, "whiteoutVisualIntensity", 1f);
        Scribe_Values.Look(ref whiteoutScreenFrost, "whiteoutScreenFrost", true);
        Scribe_Values.Look(ref whiteoutGustCameraShake, "whiteoutGustCameraShake", true);
        Scribe_Values.Look(ref whiteoutSnowWallTransition, "whiteoutSnowWallTransition", true);
        Scribe_Values.Look(ref whiteoutThermalFogClearing, "whiteoutThermalFogClearing", true);
        Scribe_Values.Look(ref whiteoutParticleEffects, "whiteoutParticleEffects", true);
        Scribe_Values.Look(ref whiteoutIndoorSteam, "whiteoutIndoorSteam", true);
        Scribe_Values.Look(ref whiteoutAirRaidSiren, "whiteoutAirRaidSiren", true);
    }

    public void ResetDefaults()
    {
        whiteoutVisualIntensity = 1f;
        whiteoutScreenFrost = true;
        whiteoutGustCameraShake = true;
        whiteoutSnowWallTransition = true;
        whiteoutThermalFogClearing = true;
        whiteoutParticleEffects = true;
        whiteoutIndoorSteam = true;
        whiteoutAirRaidSiren = true;
    }
}

public sealed class LastAutumnMod : Mod
{
    public static LastAutumnSettings Settings { get; private set; } = new();

    public LastAutumnMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<LastAutumnSettings>();
    }

    public override string SettingsCategory() => "LastAutumn_SettingsTitle".Translate();

    public override void DoSettingsWindowContents(Rect inRect)
    {
        var listing = new Listing_Standard();
        listing.Begin(inRect);

        Text.Font = GameFont.Medium;
        listing.Label("LastAutumn_SettingsWhiteoutHeader".Translate());
        Text.Font = GameFont.Small;
        listing.GapLine();

        Settings.whiteoutVisualIntensity = listing.SliderLabeled(
            "LastAutumn_SettingsWhiteoutIntensity".Translate(Settings.whiteoutVisualIntensity.ToStringPercent("F0")),
            Settings.whiteoutVisualIntensity,
            0.25f,
            1.30f,
            tooltip: "LastAutumn_SettingsWhiteoutIntensityDesc".Translate());
        listing.Gap(6f);

        listing.CheckboxLabeled(
            "LastAutumn_SettingsScreenFrost".Translate(),
            ref Settings.whiteoutScreenFrost,
            "LastAutumn_SettingsScreenFrostDesc".Translate());

        listing.CheckboxLabeled(
            "LastAutumn_SettingsGustShake".Translate(),
            ref Settings.whiteoutGustCameraShake,
            "LastAutumn_SettingsGustShakeDesc".Translate());

        listing.CheckboxLabeled(
            "LastAutumn_SettingsSnowWall".Translate(),
            ref Settings.whiteoutSnowWallTransition,
            "LastAutumn_SettingsSnowWallDesc".Translate());

        listing.CheckboxLabeled(
            "LastAutumn_SettingsThermalClearing".Translate(),
            ref Settings.whiteoutThermalFogClearing,
            "LastAutumn_SettingsThermalClearingDesc".Translate());

        listing.CheckboxLabeled(
            "LastAutumn_SettingsWhiteoutParticles".Translate(),
            ref Settings.whiteoutParticleEffects,
            "LastAutumn_SettingsWhiteoutParticlesDesc".Translate());

        listing.CheckboxLabeled(
            "LastAutumn_SettingsIndoorSteam".Translate(),
            ref Settings.whiteoutIndoorSteam,
            "LastAutumn_SettingsIndoorSteamDesc".Translate());

        listing.CheckboxLabeled(
            "LastAutumn_SettingsWhiteoutSiren".Translate(),
            ref Settings.whiteoutAirRaidSiren,
            "LastAutumn_SettingsWhiteoutSirenDesc".Translate());

        listing.Gap(12f);
        if (listing.ButtonText("LastAutumn_SettingsResetDefaults".Translate(), widthPct: 0.35f))
            Settings.ResetDefaults();

        listing.End();
        Settings.Write();
    }
}
