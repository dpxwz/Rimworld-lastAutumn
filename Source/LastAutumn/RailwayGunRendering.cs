using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

// Keep the original PNG as both the static vehicle and the material for the moving parts.
// Each station is (x, top, bottom) in its 2176 x 640 pixel coordinates. The turntable
// is at (1088,320). Only the surface revealed under the gun uses the repair texture.
[StaticConstructorOnStartup]
internal static class RailwayGunRendering
{
    internal const float Muzzle = (2072 - 1088) / 128f;
    private static readonly Material Deck = MaterialPool.MatFrom(
        "Things/Building/LastAutumn/KingdomRailwayGunLayers/Underlay", ShaderDatabase.Cutout);
    private static readonly Material Flare = MaterialPool.MatFrom(
        "Things/Mote/ExplosionFlash", ShaderDatabase.MoteGlow, new Color(1f, .64f, .21f));
    private static readonly Mesh Cover, Turret, Tube;

    static RailwayGunRendering()
    {
        (int x, int top, int bottom)[] mount =
        {
            (652,268,373), (678,243,397), (763,243,397), (767,215,435),
            (778,192,451), (789,175,451), (801,156,451), (872,156,451),
            (889,174,451), (902,186,451), (936,166,451), (1017,151,451),
            (1050,150,480), (1062,147,493), (1110,147,493), (1125,151,479),
            (1143,154,451), (1187,163,451), (1191,187,451), (1375,187,451),
            (1381,184,454), (1412,184,454), (1416,194,444), (1558,194,444),
            (1577,207,431)
        };
        (int x, int top, int bottom)[] barrel =
        {
            (1193,232,407), (1238,240,399), (1370,240,399), (1382,254,385),
            (1416,254,385), (1428,261,378), (1549,261,378), (1553,253,386),
            (1577,253,386), (1580,263,377), (1623,263,377), (1630,274,367),
            (1969,274,367), (1988,261,380), (2057,261,380), (2072,274,367)
        };
        var silhouette = new List<(int x, int top, int bottom)>(mount);
        foreach (var edge in barrel)
            if (edge.x >= mount[^1].x) silhouette.Add(edge);
        Cover = Strip(silhouette, true);
        Turret = Strip(mount, false);
        Tube = Strip(barrel, false);
    }

    private static Mesh Strip(IList<(int x, int top, int bottom)> edges, bool cover)
    {
        var points = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        void Add(float x, float y)
        {
            points.Add(new Vector3((x - 1088) / 128, 0, (320 - y) / 128));
            // The inpainted deck has 42 extra transparent pixels above the car.
            uv.Add(cover ? new Vector2(x / 2176, 1 - (y + 42) / 725) : new Vector2(x / 2176, 1 - y / 640));
        }
        for (int i = 0; i < edges.Count; i++)
        {
            var e = edges[i];
            int pad = cover ? 3 : 0;
            int x = e.x + (i == 0 ? -pad : i == edges.Count - 1 ? pad : 0);
            Add(x, e.bottom + pad);
            Add(x, e.top - pad);
            if (i == 0) continue;
            int j = 2 * (i - 1);
            triangles.AddRange(new[] { j, j + 1, j + 3, j, j + 3, j + 2 });
        }
        var mesh = new Mesh { name = "LastAutumn_RailwayGun" };
        mesh.SetVertices(points);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    internal static Vector3 Direction(float azimuth)
    {
        Vector2 v = RailwayBallistics.Axis(azimuth);
        return new Vector3(v.x, 0, v.y);
    }

    internal static float Recoil(int age)
    {
        if (age < 0 || age >= 55) return 0;
        if (age < 5) return .105f * age;
        float t = (55 - age) / 50f;
        return .525f * t * t;
    }

    internal static void Draw(Building_KingdomRailwayGun gun, Vector3 pivot, float azimuth, int age)
    {
        gun.Graphic.Draw(pivot, Rot4.North, gun);
        pivot.y += .012f;
        Graphics.DrawMesh(Cover, pivot, Quaternion.identity, Deck, 0);
        // The barrel points east at rest. Positive Y rotation is clockwise on the map.
        var rotation = Quaternion.AngleAxis(azimuth - 90f, Vector3.up);
        var forward = Direction(azimuth);
        pivot.y += .012f;
        Graphics.DrawMesh(Turret, pivot, rotation, gun.Graphic.MatSingle, 0);
        pivot.y += .012f;
        Graphics.DrawMesh(Tube, pivot - forward * Recoil(age), rotation, gun.Graphic.MatSingle, 0);
        if (age < 0 || age >= 16) return;
        float intensity = 1 - age / 16f;
        var flame = pivot + forward * (Muzzle + 1.7f * intensity);
        flame.y = AltitudeLayer.MoteOverhead.AltitudeFor();
        Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(flame, rotation,
            new Vector3(8f * intensity, 1, 3.5f * intensity)), Flare, 0);
    }

    // A small view along the bore keeps recoil and discharge visible when the console
    // covers the map. The close-up samples the same tube as the world-space mesh.
    internal static void DrawDischarge(Rect frame, Building_KingdomRailwayGun gun)
    {
        if (Event.current.type != EventType.Repaint) return;
        int age = gun.ShotAge;
        Color previousColor = GUI.color;
        float scale = frame.width / 1410f;
        float muzzleX = frame.x + 810 * scale - Recoil(age) * 128 * scale;
        float y = frame.center.y;
        Widgets.DrawBoxSolidWithOutline(frame, new Color(.025f, .043f, .05f), new Color(.24f, .35f, .35f));
        void Segment(int left, int right, int halfHeight)
        {
            float x = muzzleX - (2072 - left) * scale;
            float trim = Mathf.Max(0, frame.x + 2 - x) / scale;
            float width = right - left - trim;
            GUI.DrawTextureWithTexCoords(new Rect(x + trim * scale, y - halfHeight * scale,
                width * scale, 2 * halfHeight * scale), gun.Graphic.MatSingle.mainTexture,
                new Rect((left + trim) / 2176, .5f - halfHeight / 640f, width / 2176, halfHeight / 320f));
        }
        Segment(1260, 1370, 78);
        Segment(1370, 1550, 60);
        Segment(1550, 1626, 67);
        Segment(1626, 1980, 46);
        Segment(1980, 2072, 59);
        if (age < 20)
        {
            float k = 1 - age / 20f;
            GUI.color = new Color(1, .51f, .14f, k);
            GUI.DrawTexture(new Rect(muzzleX - 40, y - 34, 178, 68), Flare.mainTexture);
            GUI.color = new Color(1f, .95f, .62f, k);
            GUI.DrawTexture(new Rect(muzzleX - 20, y - 19, 105, 38), Flare.mainTexture);
        }
        for (int i = -2; i <= 2; i++)
        {
            float r = Mathf.Min(32, 7 + age * .52f);
            float x = muzzleX + 10 + age * (1.22f - .23f * Mathf.Abs(i));
            float z = y + i * Mathf.Min(7, age * .22f);
            GUI.color = new Color(.68f, .75f, .76f, Mathf.Clamp01(age / 12f) * (90 - age) / 150f);
            GUI.DrawTexture(new Rect(x - r, z - r * .7f, 2 * r, 1.4f * r), Flare.mainTexture);
        }
        GUI.color = previousColor;
    }

    internal static void Fire(Building_KingdomRailwayGun gun, float azimuth, bool player)
    {
        bool local = gun?.Spawned == true && Find.CurrentMap == gun.Map && WorldRendererUtility.DrawingMap;
        if (player || local || WorldRendererUtility.WorldSelected)
            DefDatabase<SoundDef>.GetNamed("LastAutumn_RailwayGunShot").PlayOneShotOnCamera();
        if (gun?.Spawned != true) return;
        var forward = Direction(azimuth);
        Vector3 muzzle = gun.DrawPos + forward * Muzzle;
        Vector3 side = new(forward.z, 0, -forward.x);
        if (local && Find.CameraDriver.CurrentViewRect.ExpandedBy(4).Contains(muzzle.ToIntVec3()))
            Find.CameraDriver.shaker.DoShake(2.8f);
        FleckMaker.Static(muzzle + forward, gun.Map, FleckDefOf.ExplosionFlash, 7f);
        FleckMaker.ThrowFireGlow(muzzle, gun.Map, 1.6f);
        FleckMaker.ThrowMicroSparks(gun.DrawPos, gun.Map);
        for (int i = -3; i <= 3; i++)
        {
            var cloud = FleckMaker.GetDataStatic(muzzle + side * (.24f * i), gun.Map, FleckDefOf.Smoke,
                3.5f - .32f * Mathf.Abs(i));
            cloud.velocityAngle = azimuth + 22 * i;
            cloud.velocitySpeed = 6.2f - Mathf.Abs(i);
            cloud.rotationRate = 18 * i;
            gun.Map.flecks.CreateFleck(cloud);
        }
        for (int i = -1; i <= 1; i += 2)
            FleckMaker.ThrowDustPuffThick(muzzle + side * (i * 1.8f), gun.Map, 2.4f, new Color(.8f, .87f, .91f));
    }
}
