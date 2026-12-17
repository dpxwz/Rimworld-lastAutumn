using System.Collections.Generic;
using HarmonyLib;

namespace LastAutumn;

// RimWorld exposes mutable lists. Count alone misses replacements and remove/add pairs.
// If the runtime changes its list layout, fall back to refreshing on every query.
internal static class ListRevision<T>
{
    private static readonly AccessTools.FieldRef<List<T>, int> Read =
        AccessTools.Field(typeof(List<T>), "_version") is { FieldType: var type } field && type == typeof(int)
            ? AccessTools.FieldRefAccess<List<T>, int>(field)
            : null;

    internal static bool Changed(List<T> list, ref int? previous)
    {
        if (Read == null)
            return true;

        int current = Read(list);
        if (previous == current)
            return false;

        previous = current;
        return true;
    }
}
