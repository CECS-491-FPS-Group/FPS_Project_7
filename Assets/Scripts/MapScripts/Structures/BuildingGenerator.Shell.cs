using System.Collections.Generic;
using UnityEngine;

public sealed partial class BuildingGenerator
{
    bool hasRoofGap;
    Rect roofGap;

    void AddSolid(Vector3 centre, Vector3 size, int sub, Color32 colour)
    {
        if (size.x < 0.01f || size.y < 0.01f || size.z < 0.01f)
        {
            return;
        }

        mesh.Box(centre, size, sub, colour);
        Solids.Add(new Bounds(centre, size));
    }

    void AddOriented(Vector3 centre, Quaternion rotation, Vector3 size)
    {
        Oriented.Add(new OrientedBox { Centre = centre, Rotation = rotation, Size = size });
    }

    void WallBox(WallRun wall, float u0, float u1, float y0, float y1, bool plasterInside = true, float thickness = -1f, float outset = 0f,
        int sub = Wall, bool useTrim = false, bool solid = true)
    {
        if (u1 - u0 < 0.02f || y1 - y0 < 0.02f)
        {
            return;
        }

        if (wall.CutEnds == null)
        {
            RawWallBox(wall, u0, u1, y0, y1, plasterInside, thickness, outset, sub, useTrim, solid);
            return;
        }

        float sa = (wall.CutFromStart ? u0 : wall.Length - u1) + wall.CutOffset;
        float sb = (wall.CutFromStart ? u1 : wall.Length - u0) + wall.CutOffset;
        float previous = float.MinValue;
        for (int i = 0; i <= wall.CutEnds.Length; i++)
        {
            bool beyond = i == wall.CutEnds.Length;
            float end = beyond ? float.MaxValue : wall.CutEnds[i];
            float a = Mathf.Max(sa, previous);
            float b = Mathf.Min(sb, end);
            previous = end;
            if (b - a < 0.02f)
            {
                continue;
            }

            float top = beyond ? y1 : Mathf.Min(y1, wall.CutHeights[i]);
            if (top - y0 < 0.05f)
            {
                continue;
            }

            float ua = wall.CutFromStart ? a - wall.CutOffset : wall.Length - (b - wall.CutOffset);
            float ub = wall.CutFromStart ? b - wall.CutOffset : wall.Length - (a - wall.CutOffset);
            RawWallBox(wall, ua, ub, y0, top, plasterInside, thickness, outset, sub, useTrim, solid);
        }
    }

    void Skirting(WallRun wall, float u0, float u1, int level)
    {
        if (u1 - u0 < 0.1f || wall.CutEnds != null && level >= collapseFloor)
        {
            return;
        }

        for (int i = 0; i < wall.Blocked.Count; i++)
        {
            Vector3 span = wall.Blocked[i];
            if (span.z < 0f && span.y - span.x > 1f && span.y > u0 && span.x < u1)
            {
                Skirting(wall, u0, Mathf.Min(u1, span.x), level);
                Skirting(wall, Mathf.Max(u0, span.y), u1, level);
                return;
            }
        }

        Vector3 centre = wall.Start + wall.Axis * ((u0 + u1) * 0.5f) + Vector3.up * (Y(level) + 0.05f) - wall.Normal * (t + 0.009f);
        bool alongX = Mathf.Abs(wall.Axis.x) > 0.5f;
        mesh.Box(centre, alongX ? new Vector3(u1 - u0, 0.1f, 0.018f) : new Vector3(0.018f, 0.1f, u1 - u0), Wood, skirtCol);
    }

    void RawWallBox(WallRun wall, float u0, float u1, float y0, float y1, bool plasterInside, float thickness, float outset, int sub, bool useTrim, bool solid)
    {
        float th = thickness > 0f ? thickness : t;
        Vector3 centre = wall.Start + wall.Axis * ((u0 + u1) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f) + wall.Normal * (outset - th * 0.5f);
        bool alongX = Mathf.Abs(wall.Axis.x) > 0.5f;
        Vector3 size = alongX ? new Vector3(u1 - u0, y1 - y0, th) : new Vector3(th, y1 - y0, u1 - u0);

        mesh.Paint(sub, useTrim ? trimCol : wallShade);
        if (!useTrim)
        {
            mesh.Face(BuildingMesh.FaceOf(wall.Normal), sub, wallCol);
            if (plasterInside)
            {
                mesh.Face(BuildingMesh.FaceOf(-wall.Normal), Plaster, plasterCol);
            }
        }
        mesh.Box(Matrix4x4.Translate(centre), size, false);
        if (solid)
        {
            Solids.Add(new Bounds(centre, size));
        }
    }

    void BuildFoundation()
    {
        const float outset = 0.06f;
        Vector3 centre = new Vector3((x0 + x1) * 0.5f, (G - 1.2f) * 0.5f, (z0 + z1) * 0.5f);
        Vector3 size = new Vector3(x1 - x0 + outset * 2f, G + 1.2f, z1 - z0 + outset * 2f);
        mesh.Paint(Wall, plinthCol);
        mesh.Face(BuildingMesh.PosY, FloorSub, floorCol);
        mesh.Hide(BuildingMesh.NegY);
        mesh.Box(Matrix4x4.Translate(centre), size, false);
        Solids.Add(new Bounds(centre, size));
    }

    void BuildWalls()
    {
        BuildWallRun(front, floors, roofY);
        BuildWallRun(back, floors, roofY);
        BuildWallRun(left, floors, roofY);
        BuildWallRun(right, floors, roofY);
    }

    void BuildWallRun(WallRun wall, int levels, float top)
    {
        float bandBottom = G;
        for (int f = 0; f < levels; f++)
        {
            float b = Y(f);
            float sillY = b + sill;
            float headY = b + head;
            List<Opening> openings = wall.Openings[f];

            float cursor = 0f;
            for (int i = 0; i < openings.Count; i++)
            {
                Opening o = openings[i];
                if (o.Kind == Kind.Window)
                {
                    continue;
                }

                float o0 = o.Centre - o.Width * 0.5f;
                float o1 = o.Centre + o.Width * 0.5f;
                WallBox(wall, cursor, o0, bandBottom, sillY);
                Skirting(wall, cursor, o0, f);
                WallBox(wall, o0, o1, bandBottom, b);
                cursor = o1;
            }
            WallBox(wall, cursor, wall.Length, bandBottom, sillY);
            Skirting(wall, cursor, wall.Length, f);

            cursor = 0f;
            for (int i = 0; i < openings.Count; i++)
            {
                Opening o = openings[i];
                float o0 = o.Centre - o.Width * 0.5f;
                float o1 = o.Centre + o.Width * 0.5f;
                WallBox(wall, cursor, o0, sillY, headY);
                WallBox(wall, o0, o1, b + o.Top, headY);
                cursor = o1;
            }
            WallBox(wall, cursor, wall.Length, sillY, headY);

            bandBottom = headY;
            for (int i = 0; i < openings.Count; i++)
            {
                DecorateOpening(wall, openings[i], f);
            }
        }
        WallBox(wall, 0f, wall.Length, bandBottom, top);
    }

    static void Subtract(List<Rect> rects, Rect hole)
    {
        for (int i = rects.Count - 1; i >= 0; i--)
        {
            Rect r = rects[i];
            if (!r.Overlaps(hole))
            {
                continue;
            }

            rects.RemoveAt(i);
            float xa = Mathf.Max(r.xMin, hole.xMin);
            float xb = Mathf.Min(r.xMax, hole.xMax);
            AddPiece(rects, r.xMin, r.yMin, hole.xMin, r.yMax);
            AddPiece(rects, hole.xMax, r.yMin, r.xMax, r.yMax);
            AddPiece(rects, xa, r.yMin, xb, hole.yMin);
            AddPiece(rects, xa, hole.yMax, xb, r.yMax);
        }
    }

    static void AddPiece(List<Rect> rects, float xa, float za, float xb, float zb)
    {
        if (xb - xa > 0.03f && zb - za > 0.03f)
        {
            rects.Add(Rect.MinMaxRect(xa, za, xb, zb));
        }
    }

    void Slab(Rect area, float top, List<Rect> holes, int topSub, Color32 topColour)
    {
        List<Rect> pieces = new List<Rect> { area };
        for (int i = 0; i < holes.Count; i++)
        {
            Subtract(pieces, holes[i]);
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            Rect r = pieces[i];
            Vector3 centre = new Vector3(r.center.x, top - SlabT * 0.5f, r.center.y);
            Vector3 size = new Vector3(r.width, SlabT, r.height);
            mesh.Paint(FloorSub, Shade(floorCol, 0.8f));
            mesh.Face(BuildingMesh.PosY, topSub, topColour);
            mesh.Face(BuildingMesh.NegY, Plaster, ceilingCol);
            mesh.Box(Matrix4x4.Translate(centre), size, false);
            Solids.Add(new Bounds(centre, size));
        }
    }

    void BuildFloors()
    {
        Rect interior = Rect.MinMaxRect(ix0, iz0, ix1, iz1);
        Rect core = Rect.MinMaxRect(coreX0, iz0, coreX1, zc);
        List<Rect> holes = new List<Rect>();

        for (int f = 1; f < floors; f++)
        {
            holes.Clear();
            if (hasCore)
            {
                holes.Add(core);
            }
            if (Collapsed(f))
            {
                holes.Add(collapseA);
                holes.Add(collapseB);
            }
            Slab(interior, Y(f), holes, FloorSub, floorCol);
        }

        PlanRoofGap();
        holes.Clear();
        if (roofAccess)
        {
            holes.Add(core);
        }
        if (collapse)
        {
            holes.Add(collapseA);
            holes.Add(collapseB);
        }
        if (hasRoofGap)
        {
            holes.Add(roofGap);
        }
        Slab(interior, roofY, holes, gable ? FloorSub : RoofSub, gable ? floorCol : roofCol);

        if (hasRoofGap)
        {
            bool alongX = roofGap.width <= roofGap.height;
            float length = alongX ? roofGap.width : roofGap.height;
            float span = alongX ? roofGap.height : roofGap.width;
            int count = Mathf.Max(2, Mathf.FloorToInt(span / 0.7f));
            for (int i = 0; i < count; i++)
            {
                float offset = (i + 0.5f) * span / count;
                Vector3 centre = alongX
                    ? new Vector3(roofGap.center.x, roofY - 0.1f, roofGap.yMin + offset)
                    : new Vector3(roofGap.xMin + offset, roofY - 0.1f, roofGap.center.y);
                Vector3 size = alongX ? new Vector3(length + 0.1f, 0.17f, 0.09f) : new Vector3(0.09f, 0.17f, length + 0.1f);
                if (i % 4 != 2 || ruin < 0.4f)
                {
                    mesh.Box(centre, size, Wood, Shade(timberCol, 0.75f));
                }
            }
        }
    }

    void PlanRoofGap()
    {
        bool roll = rng.NextChance(ruin * 0.9f);
        float sizeRoll = rng.NextFloat(2.2f, 3.4f);
        float placeRoll = rng.NextFloat();
        bool sideRoll = rng.NextChance(0.5f);
        if (ruin <= 0f || !roll)
        {
            return;
        }

        bool ridgeAlongX = x1 - x0 >= z1 - z0;
        Rect core = hasCore ? Rect.MinMaxRect(Mathf.Min(coreX0, p3x0) - 0.3f, iz0, Mathf.Max(coreX1, p3x1) + 0.3f, zc + 0.3f) : new Rect(0f, 0f, 0f, 0f);
        for (int attempt = 0; attempt < 5 && !hasRoofGap; attempt++)
        {
            float place = Mathf.Repeat(placeRoll + attempt * 0.23f, 1f);
            Rect gap;
            if (ridgeAlongX)
            {
                float gx = Mathf.Lerp(ix0 + 0.5f, ix1 - 0.5f - sizeRoll, place);
                float mid = (iz0 + iz1) * 0.5f;
                gap = gable
                    ? (sideRoll ? Rect.MinMaxRect(gx, mid + 0.2f, gx + sizeRoll, iz1 - 0.3f) : Rect.MinMaxRect(gx, iz0 + 0.3f, gx + sizeRoll, mid - 0.2f))
                    : Rect.MinMaxRect(gx, iz0 + 0.5f, gx + sizeRoll, iz1 - 0.5f);
            }
            else
            {
                float gz = Mathf.Lerp(iz0 + 0.5f, iz1 - 0.5f - sizeRoll, place);
                float mid = (ix0 + ix1) * 0.5f;
                gap = gable
                    ? (sideRoll ? Rect.MinMaxRect(mid + 0.2f, gz, ix1 - 0.3f, gz + sizeRoll) : Rect.MinMaxRect(ix0 + 0.3f, gz, mid - 0.2f, gz + sizeRoll))
                    : Rect.MinMaxRect(ix0 + 0.5f, gz, ix1 - 0.5f, gz + sizeRoll);
            }

            if (gap.width < 1.2f || gap.height < 1.2f || (hasCore && gap.Overlaps(core)) || (collapse && gap.Overlaps(collapseRegion)))
            {
                continue;
            }

            hasRoofGap = true;
            roofGap = gap;
        }
    }

    void BuildStairs()
    {
        if (!hasCore)
        {
            return;
        }

        float lane1A = coreSide > 0 ? ix1 - Lane : ix0;
        float lane2A = coreSide > 0 ? coreX0 : ix0 + Lane + Spine;
        float spineA = coreSide > 0 ? ix1 - Lane - Spine : ix0 + Lane;
        Color32 tread = Shade(floorCol, 1.05f);

        for (int f = 0; f < flights; f++)
        {
            float b = Y(f);
            for (int k = 0; k < half - 1; k++)
            {
                float top = b + (k + 1) * rise;
                float bottom = f == 0 ? b : top - rise - 0.1f;
                float zMid = zc - (k + 0.5f) * Tread;
                AddSolid(new Vector3(lane1A + Lane * 0.5f, (top + bottom) * 0.5f, zMid), new Vector3(Lane, top - bottom, Tread), FloorSub, tread);
            }

            float landingTop = b + half * rise;
            AddSolid(new Vector3((coreX0 + coreX1) * 0.5f, landingTop - 0.08f, iz0 + LandingLen * 0.5f), new Vector3(coreW, 0.16f, LandingLen), FloorSub, tread);

            for (int j = 0; j < half - 1; j++)
            {
                float top = b + (half + j + 1) * rise;
                float bottom = top - rise - 0.1f;
                float zMid = iz0 + LandingLen + (j + 0.5f) * Tread;
                AddSolid(new Vector3(lane2A + Lane * 0.5f, (top + bottom) * 0.5f, zMid), new Vector3(Lane, top - bottom, Tread), FloorSub, tread);
            }

            float run = (half - 1) * Tread;
            float climb = (half - 1) * rise;
            float railLength = Mathf.Sqrt(run * run + climb * climb);
            Color32 rail = Shade(timberCol, 0.75f);
            float rail1X = coreSide > 0 ? ix1 - 0.06f : ix0 + 0.06f;
            float rail2X = coreSide > 0 ? coreX0 + 0.06f : coreX1 - 0.06f;
            mesh.Box(Matrix4x4.TRS(new Vector3(rail1X, b + climb * 0.5f + 0.95f, zc - run * 0.5f), Quaternion.LookRotation(new Vector3(0f, climb, -run), Vector3.up), Vector3.one),
                new Vector3(0.05f, 0.06f, railLength), Wood, rail);
            mesh.Box(Matrix4x4.TRS(new Vector3(rail2X, b + half * rise + climb * 0.5f + 0.95f, iz0 + LandingLen + run * 0.5f), Quaternion.LookRotation(new Vector3(0f, climb, run), Vector3.up), Vector3.one),
                new Vector3(0.05f, 0.06f, railLength), Wood, rail);
        }

        if (flights > 0)
        {
            float spineTop = Y(flights) + 1f;
            float spineLen = zc - (iz0 + LandingLen);
            AddSolid(new Vector3(spineA + Spine * 0.5f, (G + spineTop) * 0.5f, iz0 + LandingLen + spineLen * 0.5f), new Vector3(Spine, spineTop - G, spineLen), Plaster, plasterCol);
        }

        float p3End = hallPlan ? zc + PartT : zc;
        float p3Top = roofY - SlabT;
        AddSolid(new Vector3((p3x0 + p3x1) * 0.5f, (G + p3Top) * 0.5f, (iz0 + p3End) * 0.5f), new Vector3(PartT, p3Top - G, p3End - iz0), Plaster, plasterCol);

        if (!roofAccess)
        {
            float y = Y(floors - 1);
            AddSolid(new Vector3(lane1A + Lane * 0.5f, y + 0.5f, zc - 0.05f), new Vector3(Lane, 1f, 0.08f), Trim, trimCol);
        }
        else
        {
            BuildBulkhead(lane1A, lane2A);
        }

        Rect keep = Rect.MinMaxRect(Mathf.Min(coreX0, p3x0), iz0, Mathf.Max(coreX1, p3x1), zc + Lane + 0.3f);
        for (int f = 0; f < floors; f++)
        {
            blocked[f].Add(keep);
        }
    }

    void BuildBulkhead(float lane1A, float lane2A)
    {
        const float height = 2.4f;
        float y0 = roofY;
        float y1 = roofY + height;
        float mid = (y0 + y1) * 0.5f;
        float outerX = coreSide > 0 ? x1 - t * 0.5f : x0 + t * 0.5f;
        float frontZ = zc + PartT * 0.5f;

        AddSolid(new Vector3((Mathf.Min(coreX0, p3x0) + Mathf.Max(coreX1, p3x1)) * 0.5f + coreSide * t * 0.5f, mid, z0 + t * 0.5f),
            new Vector3(coreW + PartT + t, height, t), Wall, wallCol);
        AddSolid(new Vector3(outerX, mid, (iz0 + zc + PartT) * 0.5f), new Vector3(t, height, zc + PartT - iz0), Wall, wallCol);
        AddSolid(new Vector3((p3x0 + p3x1) * 0.5f, mid, (iz0 + zc + PartT) * 0.5f), new Vector3(PartT, height, zc + PartT - iz0), Wall, wallCol);
        AddSolid(new Vector3(lane1A + Lane * 0.5f + (coreSide > 0 ? -Spine * 0.5f : Spine * 0.5f), mid, frontZ), new Vector3(Lane + Spine, height, PartT), Wall, wallCol);
        AddSolid(new Vector3(lane2A + Lane * 0.5f, y0 + (doorH + height) * 0.5f, frontZ), new Vector3(Lane, height - doorH, PartT), Wall, wallCol);

        Vector3 roofCentre = new Vector3((Mathf.Min(coreX0, p3x0) + Mathf.Max(coreX1, p3x1)) * 0.5f + coreSide * t * 0.5f, y1 + 0.07f, (z0 + zc + PartT) * 0.5f);
        Vector3 roofSize = new Vector3(coreW + PartT + t + 0.3f, 0.14f, zc + PartT - z0 + 0.3f);
        mesh.Paint(RoofSub, roofCol);
        mesh.Face(BuildingMesh.NegY, Plaster, ceilingCol);
        mesh.Box(Matrix4x4.Translate(roofCentre), roofSize, false);
        Solids.Add(new Bounds(roofCentre, roofSize));
    }

    void BuildPartitions()
    {
        for (int p = 0; p < parts.Count; p++)
        {
            Part part = parts[p];
            part.Doors.Sort();
            for (int f = 0; f < floors; f++)
            {
                float y0 = Y(f);
                float y1 = Y(f + 1) - SlabT;
                float cursor = part.A0;
                for (int d = 0; d < part.Doors.Count; d++)
                {
                    float centre = part.Doors[d];
                    PartitionSpan(part, cursor, centre - doorW * 0.5f, y0, y1, f);
                    PartitionSpan(part, centre - doorW * 0.5f, centre + doorW * 0.5f, y0 + doorH, y1, f);
                    cursor = centre + doorW * 0.5f;

                    Rect zone = part.AlongX
                        ? Rect.MinMaxRect(centre - doorW * 0.5f - 0.2f, part.C - 1.6f, centre + doorW * 0.5f + 0.2f, part.C + 1.6f)
                        : Rect.MinMaxRect(part.C - 1.6f, centre - doorW * 0.5f - 0.2f, part.C + 1.6f, centre + doorW * 0.5f + 0.2f);
                    blocked[f].Add(zone);
                    DecoratePartitionDoor(part, centre, f);
                }
                PartitionSpan(part, cursor, part.A1, y0, y1, f);
            }
        }
    }

    void PartitionSpan(Part part, float a0, float a1, float y0, float y1, int level)
    {
        if (a1 - a0 < 0.02f || y1 - y0 < 0.02f)
        {
            return;
        }

        if (Collapsed(level))
        {
            Rect r = collapseRegion;
            float c0 = part.AlongX ? r.yMin : r.xMin;
            float c1 = part.AlongX ? r.yMax : r.xMax;
            float r0 = part.AlongX ? r.xMin : r.yMin;
            float r1 = part.AlongX ? r.xMax : r.yMax;
            if (part.C > c0 - 0.1f && part.C < c1 + 0.1f && a1 > r0 && a0 < r1)
            {
                if (a0 < r0 - 0.05f)
                {
                    EmitPartition(part, a0, r0, y0, y1);
                }
                if (a1 > r1 + 0.05f)
                {
                    EmitPartition(part, r1, a1, y0, y1);
                }
                return;
            }
        }

        EmitPartition(part, a0, a1, y0, y1);
    }

    void EmitPartition(Part part, float a0, float a1, float y0, float y1)
    {
        Vector3 centre = part.AlongX ? new Vector3((a0 + a1) * 0.5f, (y0 + y1) * 0.5f, part.C) : new Vector3(part.C, (y0 + y1) * 0.5f, (a0 + a1) * 0.5f);
        Vector3 size = part.AlongX ? new Vector3(a1 - a0, y1 - y0, PartT) : new Vector3(PartT, y1 - y0, a1 - a0);
        AddSolid(centre, size, Plaster, plasterCol);
        if (y1 - y0 > 1.5f)
        {
            Vector3 low = new Vector3(centre.x, y0 + 0.05f, centre.z);
            mesh.Box(low, part.AlongX ? new Vector3(a1 - a0, 0.1f, PartT + 0.036f) : new Vector3(PartT + 0.036f, 0.1f, a1 - a0), Wood, skirtCol);
        }
    }
}
