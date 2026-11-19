using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(RoomTempTracker), "RegenerateEqualizeCells")]
internal static class InsulatedWallTemperature
{
    static InsulatedWallTemperature()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(InsulatedWallTemperature)).Patch();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var matcher = new CodeMatcher(instructions)
            .MatchStartForward(
                new CodeMatch(instruction => instruction.IsLdloc()),
                new CodeMatch(OpCodes.Ldarg_1),
                new CodeMatch(OpCodes.Call, AccessTools.Method(typeof(GenGrid), nameof(GenGrid.InBounds),
                    new[] { typeof(IntVec3), typeof(Map) })))
            .ThrowIfInvalid("Could not find the wall cell in room temperature equalization.");
        CodeInstruction wallCell = matcher.Instruction.Clone();

        return matcher
            .MatchStartForward(
                new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(RoomTempTracker), "equalizeCells")),
                new CodeMatch(instruction => instruction.IsLdloc()),
                new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(List<IntVec3>), nameof(List<IntVec3>.Add))))
            .ThrowIfInvalid("Could not find where the room temperature sample is added.")
            .Advance(2)
            .Set(OpCodes.Call, AccessTools.Method(typeof(InsulatedWallTemperature), nameof(AddEqualizeCell)))
            .Insert(wallCell, new CodeInstruction(OpCodes.Ldarg_1))
            .InstructionEnumeration();
    }

    private static void AddEqualizeCell(List<IntVec3> cells, IntVec3 sample, IntVec3 wall, Map map)
    {
        // Skipping a sample gives the insulated wall a WallEqualizeFactor of zero.
        ThingDef insulatedWall = LastAutumnDefs.LastAutumn_InsulatedWall;
        if (insulatedWall == null ||
            (wall.GetEdifice(map)?.def != insulatedWall && sample.GetEdifice(map)?.def != insulatedWall))
            cells.Add(sample);
    }
}
