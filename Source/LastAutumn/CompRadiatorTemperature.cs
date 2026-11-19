using RimWorld;

namespace LastAutumn;

public sealed class CompProperties_RadiatorTemperature : CompProperties_TempControl
{
    public CompProperties_RadiatorTemperature()
    {
        compClass = typeof(CompRadiatorTemperature);
    }
}

public sealed class CompRadiatorTemperature : CompTempControl
{
    public override string CompInspectStringExtra()
    {
        return base.CompInspectStringExtra().TrimEnd();
    }
}
