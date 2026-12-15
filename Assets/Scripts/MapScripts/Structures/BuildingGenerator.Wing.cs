using System.Collections.Generic;
using UnityEngine;

public sealed partial class BuildingGenerator
{
    void BuildWing()
    {
        if (!hasWing)
        {
            return;
        }

        float xa = wingSide > 0 ? x1 : wx0;
        float xb = wingSide > 0 ? wx1 : x0;
        float span = xb - xa;
        float interiorA = wingSide > 0 ? xa : xa + t;
        float interiorB = wingSide > 0 ? xb - t : xb;

        Vector3 baseCentre = new Vector3((xa + xb) * 0.5f, (G - 1.2f) * 0.5f, (wz0 + wz1) * 0.5f);
        Vector3 baseSize = new Vector3(span + 0.06f, G + 1.2f, wz1 - wz0 + 0.12f);
        mesh.Paint(Wall, plinthCol);
        mesh.Face(BuildingMesh.PosY, FloorSub, floorCol);
        mesh.Hide(BuildingMesh.NegY);
        mesh.Box(Matrix4x4.Translate(baseCentre), baseSize, false);
        Solids.Add(new Bounds(baseCentre, baseSize));

        WallRun wingFront = new WallRun { Start = new Vector3(xa, 0f, wz1), Axis = Vector3.right, Normal = Vector3.forward, Length = span };
        WallRun wingBack = new WallRun { Start = new Vector3(xa, 0f, wz0), Axis = Vector3.right, Normal = Vector3.back, Length = span };
        WallRun outer = new WallRun
        {
            Start = new Vector3(wingSide > 0 ? wx1 : wx0, 0f, wz0 + t),
            Axis = Vector3.forward,
            Normal = wingSide > 0 ? Vector3.right : Vector3.left,
            Length = wz1 - wz0 - 2f * t
        };
        WallRun[] walls = { wingFront, wingBack, outer };
        for (int i = 0; i < walls.Length; i++)
        {
            walls[i].Openings = new[] { new List<Opening>() };
        }

        float gateWidth = Mathf.Min(2.4f, span - t - 0.9f);
        float gateCentre = (interiorA + interiorB) * 0.5f - xa;
        if (gateWidth >= 1.3f)
        {
            wingFront.Openings[0].Add(new Opening { Centre = gateCentre, Width = gateWidth, Bottom = 0f, Top = doorH, Kind = Kind.Passage });
        }

        AddColumns(outer);
        float missingGlass = ruin <= 0f ? 0f : 0.3f + 0.7f * ruin;
        for (int c = 0; c < outer.Columns.Count; c++)
        {
            bool blank = rng.NextChance(0.3f);
            float glassRoll = rng.NextFloat();
            if (!blank)
            {
                outer.Openings[0].Add(new Opening { Centre = outer.Columns[c], Width = winW, Bottom = sill, Top = winTop, Kind = Kind.Window, Glazing = glassRoll < missingGlass ? Glazing.Open : Glazing.Glass });
            }
        }

        for (int i = 0; i < walls.Length; i++)
        {
            BuildWallRun(walls[i], 1, wingLow);
            RegisterZones(walls[i], 0);
        }

        WallRun shared = wingSide > 0 ? right : left;
        List<Opening> through = shared.Openings[0];
        for (int i = 0; i < through.Count; i++)
        {
            if (through[i].Kind == Kind.Passage)
            {
                float z = iz0 + through[i].Centre;
                blocked[0].Add(Rect.MinMaxRect(interiorA, z - doorW * 0.5f - 0.2f, interiorB, z + doorW * 0.5f + 0.2f));
            }
        }

        float lift = wingHigh - wingLow;
        float highX = wingSide > 0 ? xa : xb;
        float lowX = wingSide > 0 ? xb : xa;
        if (lift > 0.05f)
        {
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end > 0 ? wz1 : wz0;
                mesh.Prism(new Vector3(highX, wingLow, z), new Vector3(lowX, wingLow, z), new Vector3(highX, wingHigh, z), new Vector3(0f, 0f, -end * t), Wall, wallCol, Plaster, plasterCol);
            }

            float overhang = 0.3f;
            float run = span + overhang;
            float angle = Mathf.Atan2(lift, span);
            float length = run / Mathf.Cos(angle);
            Quaternion rotation = Quaternion.Euler(0f, 0f, wingSide > 0 ? -angle * Mathf.Rad2Deg : angle * Mathf.Rad2Deg);
            Vector3 high = new Vector3(highX, wingHigh, (wz0 + wz1) * 0.5f);
            Vector3 down = new Vector3(wingSide * Mathf.Cos(angle), -Mathf.Sin(angle), 0f);
            Vector3 centre = high + down * (length * 0.5f) + rotation * Vector3.up * 0.06f;
            Vector3 size = new Vector3(length, 0.12f, wz1 - wz0 + 0.5f);
            mesh.Paint(Wood, Shade(timberCol, 0.7f));
            mesh.Face(BuildingMesh.PosY, RoofSub, roofCol);
            mesh.Box(Matrix4x4.TRS(centre, rotation, Vector3.one), size, true);
            AddOriented(centre, rotation, size);
            Vector3 edge = high + down * (length - 0.02f);
            mesh.Box(new Vector3(edge.x, edge.y, edge.z), new Vector3(0.035f, 0.2f, wz1 - wz0 + 0.5f), Trim, trimCol);
        }
        else
        {
            Vector3 centre = new Vector3((xa + xb) * 0.5f + wingSide * 0.05f, wingLow + 0.08f, (wz0 + wz1) * 0.5f);
            Vector3 size = new Vector3(span + 0.1f, 0.16f, wz1 - wz0 + 0.2f);
            mesh.Paint(Wall, trimCol);
            mesh.Face(BuildingMesh.PosY, RoofSub, roofCol);
            mesh.Face(BuildingMesh.NegY, Plaster, ceilingCol);
            mesh.Box(Matrix4x4.Translate(centre), size, false);
            Solids.Add(new Bounds(centre, size));
        }

        if (gateWidth >= 1.3f)
        {
            float pd = porch - 0.04f;
            Platform(xa + gateCentre, wz1 + pd * 0.5f, gateWidth + 0.5f, pd, G);
            Platform(xa + gateCentre, wz1 + pd + 0.15f, gateWidth + 0.2f, 0.3f, G * 0.5f);
        }

        wingRoom = Rect.MinMaxRect(interiorA, wz0 + t, interiorB, wz1 - t);
    }

    Rect wingRoom;

    bool DebrisClear(float x, float z, float radius)
    {
        Rect area = Rect.MinMaxRect(x - radius, z - radius, x + radius, z + radius);
        List<Rect> zones = blocked[Mathf.Clamp(collapseFloor, 0, floors - 1)];
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i].Overlaps(area))
            {
                return false;
            }
        }
        return true;
    }

    void BuildDebris()
    {
        if (ruin <= 0f)
        {
            return;
        }

        int budget = 8;
        if (collapse)
        {
            float cx = collapseX > 0 ? x1 : x0;
            float cz = collapseZ > 0 ? z1 : z0;
            float reach = Mathf.Max(collapseRegion.width, collapseRegion.height);
            int count = 16 + Mathf.RoundToInt(16f * ruin);
            for (int i = 0; i < count; i++)
            {
                float distance = reach * rng.NextFloat() * rng.NextFloat() * 1.1f + 0.2f;
                float bearing = rng.NextFloat() * Mathf.PI * 2f;
                float size = Mathf.Lerp(1.25f, 0.3f, Mathf.Clamp01(distance / reach) * 0.7f + rng.NextFloat() * 0.3f);
                Vector3 extent = new Vector3(size * rng.NextFloat(0.7f, 1.5f), size * rng.NextFloat(0.35f, 0.7f), size);
                Quaternion rotation = Quaternion.Euler(rng.NextFloat(-22f, 22f), rng.NextFloat() * 360f, rng.NextFloat(-22f, 22f));
                bool slab = rng.NextChance(0.3f);
                float x = cx + Mathf.Cos(bearing) * distance;
                float z = cz + Mathf.Sin(bearing) * distance;
                bool inside = x > ix0 && x < ix1 && z > iz0 && z < iz1;
                if (inside && collapseFloor > 0 && !collapseRegion.Contains(new Vector2(x, z)))
                {
                    continue;
                }
                if (Mathf.Abs(x - FrontDoor.x) < 1.4f && z > z1 - 3.4f)
                {
                    continue;
                }
                if (inside && size > 0.6f && !DebrisClear(x, z, size * 0.75f + 0.3f))
                {
                    continue;
                }

                float ground = inside ? Y(collapseFloor) : 0f;
                float mound = Mathf.Max(0f, 0.9f - 0.4f * distance);
                Vector3 centre = new Vector3(x, ground + extent.y * 0.3f + mound * rng.NextFloat(), z);
                mesh.Box(Matrix4x4.TRS(centre, rotation, Vector3.one), extent, slab ? FloorSub : Wall, slab ? floorCol : wallShade);
                if (size > 0.75f && budget > 0)
                {
                    budget--;
                    AddOriented(centre, rotation, extent);
                }
            }

            for (int i = 0; i < 3; i++)
            {
                float along = rng.NextFloat(0.3f, 0.9f);
                float yaw = rng.NextFloat() * 360f;
                float tilt = rng.NextFloat(8f, 38f);
                float length = rng.NextFloat(1.8f, 3.2f);
                Vector3 p = new Vector3(cx - collapseX * collapseRegion.width * along * 0.6f, Y(collapseFloor) + 0.5f, cz - collapseZ * collapseRegion.height * (1f - along) * 0.6f);
                mesh.Box(Matrix4x4.TRS(p, Quaternion.Euler(tilt, yaw, 0f), Vector3.one), new Vector3(0.14f, 0.14f, length), Wood, Shade(timberCol, 0.7f));
            }

            Vector3 lean = new Vector3(cx - collapseX * collapseRegion.width * 0.45f, Y(collapseFloor) + 0.55f, cz - collapseZ * collapseRegion.height * 0.45f);
            Quaternion leanRotation = Quaternion.Euler(collapseZ * 28f, 0f, -collapseX * 24f);
            Vector3 leanSize = new Vector3(Mathf.Min(2.2f, collapseRegion.width * 0.6f), SlabT, Mathf.Min(1.8f, collapseRegion.height * 0.6f));
            if (!(Mathf.Abs(lean.x - FrontDoor.x) < 2.2f && lean.z > z1 - 3.4f) && DebrisClear(lean.x, lean.z, Mathf.Max(leanSize.x, leanSize.z) * 0.5f + 0.3f))
            {
                mesh.Box(Matrix4x4.TRS(lean, leanRotation, Vector3.one), leanSize, FloorSub, floorCol);
                AddOriented(lean, leanRotation, leanSize);
            }
        }

        int loose = Mathf.RoundToInt(style.rubblePerFloor * floors * ruin * 0.5f);
        for (int i = 0; i < loose; i++)
        {
            float size = Mathf.Lerp(0.2f, 0.8f, rng.NextFloat() * rng.NextFloat());
            Vector3 extent = new Vector3(size * rng.NextFloat(0.7f, 1.6f), size * rng.NextFloat(0.35f, 0.8f), size);
            float along = rng.NextFloat();
            int wall = rng.NextInt(0, 4);
            float away = 0.4f + rng.NextFloat() * 1.6f;
            Quaternion rotation = Quaternion.Euler(rng.NextFloat() * 25f, rng.NextFloat() * 360f, rng.NextFloat() * 25f);
            float x = wall < 2 ? Mathf.Lerp(-width * 0.5f, width * 0.5f, along) : (wall == 2 ? -width * 0.5f - away : width * 0.5f + away);
            float z = wall == 0 ? z0 - away : wall == 1 ? z1 + porch + away : Mathf.Lerp(z0, z1, along);
            if (Mathf.Abs(x - FrontDoor.x) < 1.4f && z > z1 - 1f)
            {
                continue;
            }

            Vector3 centre = new Vector3(x, extent.y * 0.3f, z);
            mesh.Box(Matrix4x4.TRS(centre, rotation, Vector3.one), extent, Wall, wallShade);
        }
    }
}
