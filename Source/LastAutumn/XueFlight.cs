using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

// Keep vanilla's pawn holder, job queue, draft state and save format. The actual landing
// cell is known only after the last collision, so don't run PawnFlyer's radial retargeting.
public abstract class XueFlight : PawnFlyer
{
    private static readonly AccessTools.FieldRef<PawnFlyer, IntVec3> Destination =
        AccessTools.FieldRefAccess<PawnFlyer, IntVec3>("destCell");

    protected IntVec3 origin;
    protected IntVec3 safeCell;
    private IntVec3 previousCell;
    protected Vector3 ground;
    protected float height;
    protected float tilt;
    protected bool trail;

    public override Vector3 DrawPos => ground + Vector3.forward * height + Altitudes.AltIncVect * height;

    protected static T Launch<T>(Pawn pawn, ThingDef def) where T : XueFlight
    {
        Map map = pawn.Map;
        IntVec3 start = pawn.Position;
        bool selected = Find.Selector.IsSelected(pawn);
        // A flyer is no longer standing in the snow, even before the next health tick.
        XueSnowVeil.Clear(pawn);
        T flyer = (T)MakeFlyer(def, pawn, start, null, null, flyWithCarriedThing: true);
        flyer.origin = flyer.safeCell = flyer.previousCell = start;
        flyer.ground = flyer.startVec;
        GenSpawn.Spawn(flyer, start, map);
        // Flight is terminated by the motion below. Keep the contents ticking until then.
        flyer.ticksFlightTime = 600;
        if (selected)
            Find.Selector.Select(pawn, playSound: false, forceDesignatorDeselect: false);
        return flyer;
    }

    internal static bool Free(IntVec3 cell, Map map, Pawn except = null)
    {
        if (!cell.InBounds(map) || !cell.Walkable(map) || cell.GetEdifice(map) is Building_Door { Open: false })
            return false;
        Pawn occupant = cell.GetFirstPawn(map);
        return occupant == null || occupant == except;
    }

    protected void RememberLanding(IntVec3 cell)
    {
        if (cell == safeCell)
            return;
        previousCell = safeCell;
        safeCell = cell;
    }

    protected void Move(Vector3 pos, float lift, float angle)
    {
        ground = pos;
        height = lift;
        tilt = angle;
        IntVec3 c = pos.ToIntVec3();
        if (c.InBounds(Map))
            Position = c;
    }

    protected override void TickInterval(int delta)
    {
        for (int i = 0; i < delta && Spawned; i++)
        {
            ticksFlying++;
            if (FlyingPawn == null || FlyingPawn.Dead || !Advance())
            {
                if (FlyingThing != null)
                {
                    // Someone may have occupied the final cell between entering it and landing.
                    if (!Free(safeCell, Map) && Free(previousCell, Map))
                        safeCell = previousCell;
                    Destination(this) = safeCell;
                    Position = safeCell;
                    Pawn pawn = FlyingPawn;
                    RespawnPawn();
                    if (pawn != null && pawn.Spawned && !pawn.Dead)
                        OnLanded(pawn);
                }
                Destroy();
                return;
            }
        }
    }

    protected abstract bool Advance();
    protected abstract void OnLanded(Pawn pawn);

    public override void DynamicDrawPhaseAt(DrawPhase phase, Vector3 drawLoc, bool flip = false)
    {
        Pawn pawn = FlyingPawn;
        if (pawn == null)
            return;
        // PawnRenderNode.Init registers apparel parent tags on the pawn's renderer.
        // A separate tree cannot find those parents when attaching worn graphics.
        PawnRenderer renderer = pawn.Drawer.renderer;
        if (phase == DrawPhase.EnsureInitialized)
            renderer.EnsureGraphicsInitialized();
        if (phase != DrawPhase.Draw || pawn.IsHiddenFromPlayer())
            return;
        PawnRenderTree tree = renderer.renderTree;
        if (!tree.Resolved)
            renderer.EnsureGraphicsInitialized();
        if (!tree.Resolved)
            return;

        float width = Mathf.Lerp(1f, 0.6f, height);
        Vector3 shadow = ground;
        shadow.y = AltitudeLayer.MoteLow.AltitudeFor();
        Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(shadow, Quaternion.identity,
            new Vector3(width, 1f, width)), def.pawnFlyer.ShadowMaterial, 0);

        Vector3 pos = DrawPos + (pawn.ageTracker.CurLifeStage?.bodyDrawOffset ?? Vector3.zero);
        pos.y = def.Altitude;
        Quaternion rotation = Quaternion.AngleAxis(tilt, Vector3.up);
        if (trail)
            DrawBody(pos - Rotation.FacingCell.ToVector3() * 0.42f, new Color(0.5f, 0.8f, 1f, 0.28f));
        DrawBody(pos, Color.white);
        if (CarriedThing != null)
            PawnRenderUtility.DrawCarriedThing(pawn, DrawPos, CarriedThing);

        void DrawBody(Vector3 at, Color color)
        {
            PawnDrawParms parms = PawnDrawParms.DefaultFor(pawn);
            parms.matrix = Matrix4x4.TRS(at, rotation, Vector3.one);
            parms.facing = Rotation;
            parms.flags |= PawnRenderFlags.Clothes | PawnRenderFlags.Headgear | PawnRenderFlags.NeverAimWeapon;
            parms.tint = color;
            parms.crawling = parms.swimming = false;
            tree.ParallelPreDraw(parms);
            tree.Draw(parms);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref origin, "origin");
        Scribe_Values.Look(ref safeCell, "safeCell");
        Scribe_Values.Look(ref previousCell, "previousCell");
        Scribe_Values.Look(ref ground, "ground");
        Scribe_Values.Look(ref height, "height");
        Scribe_Values.Look(ref tilt, "tilt");
        Scribe_Values.Look(ref trail, "trail");
    }
}
