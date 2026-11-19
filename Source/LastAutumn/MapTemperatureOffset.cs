using Verse;

namespace LastAutumn;

public sealed class MapTemperatureOffset : MapComponent
{
    private float offset;

    public MapTemperatureOffset(Map map) : base(map)
    {
    }

    internal float Offset => offset;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref offset, "offset", 0f);
    }

    internal void Adjust(float change)
    {
        // Rooms store their own temperature, so shift them immediately even when the game is paused.
        map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
        offset += change;
        foreach (Room room in map.regionGrid.AllRooms)
            room.Temperature += change;

        map.mapTemperature.Drawer.SetDirty();
    }
}
