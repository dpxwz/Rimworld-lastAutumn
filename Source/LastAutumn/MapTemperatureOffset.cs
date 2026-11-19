using Verse;

namespace LastAutumn;

// Older saves reference this type. New maps use the world climate component instead.
public sealed class MapTemperatureOffset : CustomMapComponent
{
    public MapTemperatureOffset(Map map) : base(map)
    {
    }
}
