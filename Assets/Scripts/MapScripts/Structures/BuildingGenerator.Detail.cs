using System.Collections.Generic;
using UnityEngine;

public sealed partial class BuildingGenerator
{
    static Matrix4x4 FrameAt(Vector3 origin, Vector3 axis, Vector3 normal)
    {
        Matrix4x4 m = Matrix4x4.identity;
        m.SetColumn(0, axis);
        m.SetColumn(1, Vector3.up);
        m.SetColumn(2, normal);
        m.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
        return m;
    }

    static Matrix4x4 Frame(WallRun wall, float u, float y)
    {
        return FrameAt(wall.Start + wall.Axis * u + Vector3.up * y, wall.Axis, wall.Normal);
    }

    void Piece(Matrix4x4 m, float cx, float cy, float cz, float sx, float sy, float sz, int sub, Color32 colour)
    {
        mesh.Box(m * Matrix4x4.Translate(new Vector3(cx, cy, cz)), new Vector3(sx, sy, sz), sub, colour);
    }

    void SolidIn(Matrix4x4 m, Vector3 centre, Vector3 size)
    {
        Vector3 c = m.MultiplyPoint3x4(centre);
        Vector3 s = m.MultiplyVector(size);
        Solids.Add(new Bounds(c, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z))));
    }

    bool SpanFree(WallRun wall, int level, float u0, float u1, Opening self)
    {
        if (u0 < t + 0.1f || u1 > wall.Length - t - 0.1f)
        {
            return false;
        }

        List<Opening> openings = wall.Openings[level];
        for (int i = 0; i < openings.Count; i++)
        {
            Opening o = openings[i];
            if (o != self && o.Centre + o.Width * 0.5f + 0.1f > u0 && o.Centre - o.Width * 0.5f - 0.1f < u1)
            {
                return false;
            }
        }

        for (int i = 0; i < wall.Blocked.Count; i++)
        {
            Vector3 span = wall.Blocked[i];
            if (span.z < 0f && span.y > u0 && span.x < u1)
            {
                return false;
            }
        }
        return true;
    }

    void DecorateOpening(WallRun wall, Opening o, int level)
    {
        float b = Y(level);
        if (CutAt(wall, o.Centre - o.Width * 0.5f) < b + o.Top + 0.3f || CutAt(wall, o.Centre + o.Width * 0.5f) < b + o.Top + 0.3f)
        {
            return;
        }

        Matrix4x4 m = Frame(wall, o.Centre, b + o.Bottom);
        float w = o.Width;
        float h = o.Top - o.Bottom;
        if (o.Kind == Kind.Window)
        {
            DecorateWindow(m, w, h, wall, o, level);
        }
        else
        {
            DecorateDoor(m, w, h, wall, o, level);
        }
    }

    void DecorateWindow(Matrix4x4 m, float w, float h, WallRun wall, Opening o, int level)
    {
        bool masonry = style.masonryTrim;
        int frameSub = Trim;
        Piece(m, 0f, -0.035f, 0.04f, w + 0.26f, 0.07f, 0.2f, frameSub, trimCol);
        if (masonry)
        {
            Piece(m, 0f, h + 0.09f, 0.02f, w + 0.3f, 0.18f, 0.04f, Trim, trimCol);
        }
        else
        {
            Piece(m, 0f, h + 0.06f, 0.025f, w + 0.22f, 0.12f, 0.05f, Trim, trimCol);
            Piece(m, -(w * 0.5f + 0.045f), h * 0.5f, 0.025f, 0.09f, h, 0.05f, Trim, trimCol);
            Piece(m, w * 0.5f + 0.045f, h * 0.5f, 0.025f, 0.09f, h, 0.05f, Trim, trimCol);
        }

        float zs = -t * 0.45f;
        Color32 sash = masonry ? Rgb(0.2f, 0.21f, 0.22f) : trimCol;
        int sashSub = masonry ? Metal : Trim;

        if (o.Glazing == Glazing.Boarded)
        {
            Color32 board = Shade(timberCol, 0.7f);
            int boards = h > 1.4f ? 4 : 3;
            for (int i = 0; i < boards; i++)
            {
                float angle = Mathf.Sin(o.Centre * 12.9f + level * 4.1f + i * 2.3f) * 5f;
                float y = h * (i + 0.5f) / boards + Mathf.Sin(o.Centre * 7.7f + i) * 0.04f;
                Matrix4x4 plank = m * Matrix4x4.TRS(new Vector3(0f, y, 0.045f), Quaternion.Euler(0f, 0f, angle), Vector3.one);
                mesh.Box(plank, new Vector3(w + 0.34f, h / boards * 0.72f, 0.03f), Wood, board);
            }
            SolidIn(m, new Vector3(0f, h * 0.5f, -t * 0.5f), new Vector3(w, h, 0.08f));
            return;
        }

        Piece(m, 0f, h - 0.025f, zs, w, 0.05f, 0.05f, sashSub, sash);
        Piece(m, 0f, 0.025f, zs, w, 0.05f, 0.05f, sashSub, sash);
        Piece(m, -(w * 0.5f - 0.025f), h * 0.5f, zs, 0.05f, h, 0.05f, sashSub, sash);
        Piece(m, w * 0.5f - 0.025f, h * 0.5f, zs, 0.05f, h, 0.05f, sashSub, sash);
        if (o.Glazing == Glazing.Glass || ruin < 0.5f)
        {
            Piece(m, 0f, h * 0.5f, zs, 0.035f, h, 0.035f, sashSub, sash);
            Piece(m, 0f, h * 0.58f, zs, w, 0.035f, 0.035f, sashSub, sash);
        }

        if (o.Glazing == Glazing.Glass && style.glassMaterial != null)
        {
            mesh.Paint(Glass, glassCol);
            mesh.Hide(BuildingMesh.PosX);
            mesh.Hide(BuildingMesh.NegX);
            mesh.Hide(BuildingMesh.PosY);
            mesh.Hide(BuildingMesh.NegY);
            mesh.Box(m * Matrix4x4.Translate(new Vector3(0f, h * 0.5f, zs)), new Vector3(w - 0.08f, h - 0.08f, 0.012f), true);
        }

        if (shutters && !masonry && o.Exterior)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float inner = o.Centre + s * (w * 0.5f + 0.1f);
                float outer = inner + s * w * 0.5f;
                if (!SpanFree(wall, level, Mathf.Min(inner, outer), Mathf.Max(inner, outer), o))
                {
                    continue;
                }

                float cx = s * (w * 0.5f + 0.1f + w * 0.25f);
                Piece(m, cx, h * 0.5f, 0.03f, w * 0.5f - 0.02f, h, 0.035f, Trim, trimDark);
                Piece(m, cx, h * 0.2f, 0.055f, w * 0.5f - 0.02f, 0.07f, 0.02f, Trim, trimCol);
                Piece(m, cx, h * 0.8f, 0.055f, w * 0.5f - 0.02f, 0.07f, 0.02f, Trim, trimCol);
            }
        }
    }

    void DecorateDoor(Matrix4x4 m, float w, float h, WallRun wall, Opening o, int level)
    {
        bool masonry = style.masonryTrim;
        int casingSub = Trim;
        Piece(m, -(w * 0.5f + 0.05f), (h + 0.1f) * 0.5f, 0.025f, 0.1f, h + 0.1f, 0.05f, casingSub, trimCol);
        Piece(m, w * 0.5f + 0.05f, (h + 0.1f) * 0.5f, 0.025f, 0.1f, h + 0.1f, 0.05f, casingSub, trimCol);
        Piece(m, 0f, h + 0.05f, 0.025f, w + 0.2f, 0.1f, 0.05f, casingSub, trimCol);
        Piece(m, -(w * 0.5f + 0.04f), (h + 0.08f) * 0.5f, -t - 0.012f, 0.08f, h + 0.08f, 0.025f, Trim, trimCol);
        Piece(m, w * 0.5f + 0.04f, (h + 0.08f) * 0.5f, -t - 0.012f, 0.08f, h + 0.08f, 0.025f, Trim, trimCol);
        Piece(m, 0f, h + 0.04f, -t - 0.012f, w + 0.16f, 0.08f, 0.025f, Trim, trimCol);
        Piece(m, 0f, 0.012f, -t * 0.5f, w, 0.025f, t + 0.04f, Wood, Shade(timberCol, 0.6f));

        if (o.Kind != Kind.Door || !o.Leaf)
        {
            return;
        }

        for (int s = 1; s >= -1; s -= 2)
        {
            float a = o.Centre + s * w * 0.5f;
            float c = o.Centre + s * (w * 1.5f + 0.1f);
            if (SpanFree(wall, level, Mathf.Min(a, c), Mathf.Max(a, c), o))
            {
                Leaf(m * Matrix4x4.Translate(new Vector3(s * (w + 0.03f), 0f, -t - 0.04f)), w - 0.04f, h - 0.03f);
                LeafZone(level, Inside(wall, o.Centre + s * (w + 0.03f), w * 0.5f + 0.05f, 0.3f));
                return;
            }
        }

        Matrix4x4 swung = m * Matrix4x4.TRS(new Vector3(w * 0.5f + 0.04f, 0f, -t - w * 0.5f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        Leaf(swung, w - 0.04f, h - 0.03f);
        LeafZone(level, Inside(wall, o.Centre + w * 0.5f + 0.04f, 0.2f, w + 0.1f));
    }

    void LeafZone(int level, Rect zone)
    {
        blocked[level].Add(zone);
        if (level == 0)
        {
            hardZones.Add(zone);
        }
    }

    void Leaf(Matrix4x4 m, float w, float h)
    {
        Color32 face = style.masonryTrim ? Shade(timberCol, 0.9f) : trimDark;
        int sub = style.masonryTrim ? Wood : Trim;
        Piece(m, 0f, h * 0.5f, 0f, w, h, 0.045f, sub, face);
        Color32 inset = Shade(face, 0.8f);
        for (int s = -1; s <= 1; s += 2)
        {
            Piece(m, 0f, h * 0.72f, s * 0.026f, w * 0.72f, h * 0.36f, 0.012f, sub, inset);
            Piece(m, 0f, h * 0.27f, s * 0.026f, w * 0.72f, h * 0.38f, 0.012f, sub, inset);
            Piece(m, w * 0.4f, h * 0.47f, s * 0.045f, 0.035f, 0.13f, 0.05f, Metal, Rgb(0.25f, 0.25f, 0.26f));
        }
    }

    void DecoratePartitionDoor(Part part, float centre, int level)
    {
        bool leafRoll = rng.NextChance(ruin > 0f ? 0.25f : 0.6f);
        Vector3 point = part.AlongX ? new Vector3(centre, Y(level), part.C) : new Vector3(part.C, Y(level), centre);
        if (Collapsed(level) && collapseRegion.Contains(new Vector2(point.x, point.z)))
        {
            return;
        }

        Vector3 axis = part.AlongX ? Vector3.right : Vector3.forward;
        Vector3 normal = part.AlongX ? Vector3.forward : Vector3.right;
        Matrix4x4 m = FrameAt(point + normal * (PartT * 0.5f), axis, normal);
        float w = doorW;
        float h = doorH;
        for (int s = -1; s <= 1; s += 2)
        {
            float z = s > 0 ? 0.012f : -PartT - 0.012f;
            Piece(m, -(w * 0.5f + 0.04f), (h + 0.08f) * 0.5f, z, 0.08f, h + 0.08f, 0.025f, Trim, trimCol);
            Piece(m, w * 0.5f + 0.04f, (h + 0.08f) * 0.5f, z, 0.08f, h + 0.08f, 0.025f, Trim, trimCol);
            Piece(m, 0f, h + 0.04f, z, w + 0.16f, 0.08f, 0.025f, Trim, trimCol);
        }

        if (!leafRoll)
        {
            return;
        }

        for (int s = 1; s >= -1; s -= 2)
        {
            float far = centre + s * (w * 1.5f + 0.15f);
            bool free = far > part.A0 + 0.1f && far < part.A1 - 0.1f;
            for (int d = 0; d < part.Doors.Count && free; d++)
            {
                float other = part.Doors[d];
                free = other == centre || Mathf.Abs(other - (centre + s * w)) > w + 0.2f;
            }
            if (!free)
            {
                continue;
            }

            Leaf(m * Matrix4x4.Translate(new Vector3(s * (w + 0.03f), 0f, 0.04f)), w - 0.04f, h - 0.03f);
            float c = centre + s * (w + 0.03f);
            LeafZone(level, part.AlongX
                ? Rect.MinMaxRect(c - w * 0.5f - 0.05f, part.C, c + w * 0.5f + 0.05f, part.C + PartT * 0.5f + 0.3f)
                : Rect.MinMaxRect(part.C, c - w * 0.5f - 0.05f, part.C + PartT * 0.5f + 0.3f, c + w * 0.5f + 0.05f));
            return;
        }
    }

    void BuildTrim()
    {
        bool masonry = style.masonryTrim;
        int sub = Trim;
        WallRun[] all = { front, back, left, right };

        for (int w = 0; w < all.Length; w++)
        {
            WallRun wall = all[w];
            bool side = wall == left || wall == right;
            float a = side ? -t - 0.05f : -0.05f;
            float b = wall.Length - a;
            for (int f = 1; f <= floors; f++)
            {
                if (f == floors && gable)
                {
                    continue;
                }
                float y = f == floors ? roofY - 0.02f : Y(f) - 0.1f;
                WallBox(wall, a, b, y - 0.08f, y + 0.08f, false, 0.05f, 0.05f, sub, true, false);
            }

            if (!gable)
            {
                WallBox(wall, 0f, wall.Length, roofY, roofY + Parapet, false);
                WallBox(wall, side ? -t - 0.04f : -0.04f, wall.Length + (side ? t + 0.04f : 0.04f), roofY + Parapet, roofY + Parapet + 0.07f, false, t + 0.08f, 0.04f, sub, true, false);
            }
        }

        if (!masonry)
        {
            for (int corner = 0; corner < 4; corner++)
            {
                int sx = (corner & 1) == 0 ? -1 : 1;
                int sz = (corner & 2) == 0 ? -1 : 1;
                float top = collapse && sx == collapseX && sz == collapseZ ? collapseBase : roofY;
                float x = (sx > 0 ? x1 : x0) + sx * 0.03f;
                float z = (sz > 0 ? z1 : z0) + sz * 0.03f;
                mesh.Box(new Vector3(x, (G + top) * 0.5f, z), new Vector3(0.15f, top - G, 0.15f), Trim, trimCol);
            }
        }

        if (!(collapse && collapseX < 0 && collapseZ < 0) && !(hasWing && wingSide < 0))
        {
            float top = roofY - 0.1f;
            Matrix4x4 pipe = Matrix4x4.Translate(new Vector3(x0 - 0.08f, (0.1f + top) * 0.5f, z0 + 0.4f));
            mesh.Cylinder(pipe, 0.05f, top - 0.1f, 6, Metal, Rgb(0.3f, 0.31f, 0.32f));
        }
    }

    void BuildEntrance()
    {
        float pw = Mathf.Min(doorW + 1.9f, front.Length - 0.2f);
        float px = Mathf.Clamp(FrontDoor.x, x0 + pw * 0.5f, x1 - pw * 0.5f);
        float pd = porch - 0.04f;
        Platform(px, z1 + pd * 0.5f, pw, pd, G);
        Platform(px, z1 + pd + 0.15f, pw - 0.3f, 0.3f, G * 0.5f);

        List<Opening> rear = back.Openings[0];
        for (int i = 0; i < rear.Count; i++)
        {
            if (rear[i].Kind == Kind.Door)
            {
                float x = x0 + rear[i].Centre;
                Platform(x, z0 - 0.225f, doorW + 0.6f, 0.45f, G);
                Platform(x, z0 - 0.6f, doorW + 0.3f, 0.3f, G * 0.5f);
            }
        }

        bool masonry = style.masonryTrim;
        float postX = pw * 0.5f - 0.1f;
        if (balcony)
        {
            float top = Y(1);
            Vector3 centre = new Vector3(px, top - 0.08f, z1 + pd * 0.5f);
            Vector3 size = new Vector3(pw, 0.14f, pd);
            mesh.Paint(masonry ? Wall : Wood, masonry ? trimCol : Shade(timberCol, 0.85f));
            mesh.Face(BuildingMesh.PosY, FloorSub, floorCol);
            mesh.Box(Matrix4x4.Translate(centre), size, false);
            Solids.Add(new Bounds(centre, size));

            Railing(new Vector3(px - pw * 0.5f + 0.04f, top, z1 + pd - 0.04f), new Vector3(px + pw * 0.5f - 0.04f, top, z1 + pd - 0.04f), masonry);
            Railing(new Vector3(px - pw * 0.5f + 0.04f, top, z1), new Vector3(px - pw * 0.5f + 0.04f, top, z1 + pd - 0.04f), masonry);
            Railing(new Vector3(px + pw * 0.5f - 0.04f, top, z1), new Vector3(px + pw * 0.5f - 0.04f, top, z1 + pd - 0.04f), masonry);

            float postTop = top - 0.15f;
            for (int s = -1; s <= 1; s += 2)
            {
                AddSolid(new Vector3(px + s * postX, (G + postTop) * 0.5f, z1 + pd - 0.1f), new Vector3(0.13f, postTop - G, 0.13f), masonry ? Wall : Trim, trimCol);
            }
            return;
        }

        float y = G + doorH + 0.42f;
        if (masonry || porch < 1f)
        {
            float reach = Mathf.Min(0.85f, pd);
            mesh.Box(new Vector3(px, y, z1 + reach * 0.5f), new Vector3(pw * 0.8f, 0.12f, reach), masonry ? Wall : Wood, masonry ? trimCol : Shade(timberCol, 0.85f));
            return;
        }

        Matrix4x4 canopy = Matrix4x4.TRS(new Vector3(px, y + 0.02f, z1 + pd * 0.5f + 0.05f), Quaternion.Euler(13f, 0f, 0f), Vector3.one);
        mesh.Paint(Wood, Shade(timberCol, 0.8f));
        mesh.Face(BuildingMesh.PosY, RoofSub, roofCol);
        mesh.Box(canopy, new Vector3(pw + 0.2f, 0.07f, pd + 0.25f), true);
        float beamY = y - pd * 0.5f * Mathf.Tan(13f * Mathf.Deg2Rad) - 0.1f;
        mesh.Box(new Vector3(px, beamY, z1 + pd - 0.1f), new Vector3(pw, 0.12f, 0.1f), Trim, trimCol);
        for (int s = -1; s <= 1; s += 2)
        {
            AddSolid(new Vector3(px + s * postX, (G + beamY) * 0.5f, z1 + pd - 0.1f), new Vector3(0.12f, beamY - G, 0.12f), Trim, trimCol);
        }
    }

    void Platform(float x, float z, float w, float d, float top)
    {
        Vector3 centre = new Vector3(x, (top - 0.6f) * 0.5f, z);
        Vector3 size = new Vector3(w, top + 0.6f, d);
        mesh.Paint(Wall, plinthCol);
        mesh.Face(BuildingMesh.PosY, FloorSub, Shade(floorCol, 1.1f));
        mesh.Hide(BuildingMesh.NegY);
        mesh.Box(Matrix4x4.Translate(centre), size, false);
        Solids.Add(new Bounds(centre, size));
    }

    void Railing(Vector3 a, Vector3 b, bool masonry)
    {
        Vector3 mid = (a + b) * 0.5f;
        bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
        float length = alongX ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.z - a.z);
        if (length < 0.2f)
        {
            return;
        }

        Vector3 solid = alongX ? new Vector3(length, 1f, 0.08f) : new Vector3(0.08f, 1f, length);
        Solids.Add(new Bounds(mid + Vector3.up * 0.5f, solid));
        if (masonry)
        {
            mesh.Box(mid + Vector3.up * 0.5f, solid, Wall, trimCol);
            return;
        }

        Vector3 rail = alongX ? new Vector3(length, 0.06f, 0.07f) : new Vector3(0.07f, 0.06f, length);
        mesh.Box(mid + Vector3.up * 0.98f, rail, Trim, trimCol);
        mesh.Box(mid + Vector3.up * 0.12f, rail, Trim, trimCol);
        int count = Mathf.Max(2, Mathf.RoundToInt(length / 0.16f));
        for (int i = 0; i <= count; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, (float)i / count);
            mesh.Box(p + Vector3.up * 0.55f, new Vector3(0.035f, 0.82f, 0.035f), Trim, trimCol);
        }
    }

    void BuildRoof()
    {
        bool chimneyRoll = rng.NextChance(style.chimneyChance);
        float chimneyPlace = rng.NextChance(0.5f) ? 0.28f : 0.72f;
        int propRoll = rng.NextInt(0, 4);
        if (!gable)
        {
            RooftopProps(propRoll);
            return;
        }

        const float eave = 0.45f;
        const float rake = 0.3f;
        const float thick = 0.14f;
        bool alongX = x1 - x0 >= z1 - z0;
        float span = alongX ? z1 - z0 : x1 - x0;
        float length = (alongX ? x1 - x0 : z1 - z0) + rake * 2f;
        float halfSpan = span * 0.5f;
        float ridge = span * style.gablePitch;
        float angle = Mathf.Atan2(ridge, halfSpan);
        float degrees = angle * Mathf.Rad2Deg;
        float slope = (halfSpan + eave) / Mathf.Cos(angle) + 0.04f;
        float cx = (x0 + x1) * 0.5f;
        float cz = (z0 + z1) * 0.5f;
        Vector3 ridgeMid = new Vector3(cx, roofY + ridge + 0.08f, cz);
        int panels = Mathf.Max(1, Mathf.RoundToInt(length / 2.2f));
        float panelLength = length / panels;
        Color32 under = Shade(timberCol, 0.7f);

        for (int side = -1; side <= 1; side += 2)
        {
            Quaternion rotation = alongX ? Quaternion.Euler(degrees, side > 0 ? 0f : 180f, 0f) : Quaternion.Euler(degrees, side > 0 ? 90f : -90f, 0f);
            Matrix4x4 plane = Matrix4x4.TRS(ridgeMid, rotation, Vector3.one);
            int present = 0;
            for (int i = 0; i < panels; i++)
            {
                Vector3 local = new Vector3(-length * 0.5f + (i + 0.5f) * panelLength, thick * 0.5f, slope * 0.5f - 0.04f);
                Vector3 centre = plane.MultiplyPoint3x4(local);
                Vector2 probe = new Vector2(centre.x, centre.z);
                bool missing = (hasRoofGap && Grow(roofGap, alongX ? 0f : 1.5f, alongX ? 1.5f : 0f).Contains(probe)) || (collapse && Grow(collapseRegion, 0.6f, 0.6f).Contains(probe));
                if (!missing)
                {
                    present++;
                    mesh.Paint(Wood, under);
                    mesh.Face(BuildingMesh.PosY, RoofSub, roofCol);
                    mesh.Box(plane * Matrix4x4.Translate(local), new Vector3(panelLength, thick, slope), true);
                    AddOriented(centre, rotation, new Vector3(panelLength, thick, slope));
                    mesh.Box(plane * Matrix4x4.Translate(new Vector3(local.x, thick * 0.5f - 0.04f, slope - 0.04f)), new Vector3(panelLength, 0.2f, 0.035f), Trim, trimCol);
                }

                for (int r = 0; r < 2; r++)
                {
                    float rx = -length * 0.5f + (i + (r == 0 ? 0.08f : 0.58f)) * panelLength;
                    mesh.Box(plane * Matrix4x4.Translate(new Vector3(rx, -0.07f, slope * 0.5f)), new Vector3(0.07f, 0.14f, slope - 0.08f), Wood, under);
                }
            }

            if (present == panels)
            {
                for (int e = -1; e <= 1; e += 2)
                {
                    mesh.Box(plane * Matrix4x4.Translate(new Vector3(e * (length * 0.5f - 0.018f), thick * 0.5f - 0.03f, slope * 0.5f)), new Vector3(0.035f, 0.2f, slope), Trim, trimCol);
                }
            }
        }

        Vector3 capSize = alongX ? new Vector3(length, 0.08f, 0.32f) : new Vector3(0.32f, 0.08f, length);
        mesh.Box(ridgeMid + Vector3.up * (thick / Mathf.Cos(angle) - 0.02f), capSize, RoofSub, Shade(roofCol, 0.75f));

        float apex = roofY + ridge + 0.06f;
        for (int end = -1; end <= 1; end += 2)
        {
            if (collapse && (alongX ? collapseX : collapseZ) == end)
            {
                continue;
            }

            if (alongX)
            {
                float x = end > 0 ? x1 : x0;
                mesh.Prism(new Vector3(x, roofY, z0), new Vector3(x, roofY, z1), new Vector3(x, apex, cz), new Vector3(-end * t, 0f, 0f), Wall, wallCol, Plaster, plasterCol);
                Solids.Add(new Bounds(new Vector3(x - end * t * 0.5f, roofY + ridge * 0.25f, cz), new Vector3(t, ridge * 0.5f, span * 0.5f)));
                if (!style.masonryTrim)
                {
                    mesh.Box(new Vector3(x + end * 0.02f, roofY + ridge * 0.42f, cz), new Vector3(0.04f, 0.55f, 0.45f), Trim, trimCol);
                }
            }
            else
            {
                float z = end > 0 ? z1 : z0;
                mesh.Prism(new Vector3(x0, roofY, z), new Vector3(x1, roofY, z), new Vector3(cx, apex, z), new Vector3(0f, 0f, -end * t), Wall, wallCol, Plaster, plasterCol);
                Solids.Add(new Bounds(new Vector3(cx, roofY + ridge * 0.25f, z - end * t * 0.5f), new Vector3(span * 0.5f, ridge * 0.5f, t)));
                if (!style.masonryTrim)
                {
                    mesh.Box(new Vector3(cx, roofY + ridge * 0.42f, z + end * 0.02f), new Vector3(0.45f, 0.55f, 0.04f), Trim, trimCol);
                }
            }
        }

        if (chimneyRoll && !collapse && !hasRoofGap && ridge > 1f)
        {
            float along = Mathf.Lerp(-0.5f, 0.5f, chimneyPlace) * (length - rake * 2f - 1.6f);
            Vector3 foot = alongX ? new Vector3(cx + along, 0f, cz - halfSpan * 0.35f) : new Vector3(cx - halfSpan * 0.35f, 0f, cz + along);
            float top = roofY + ridge + 0.75f;
            float bottom = roofY - 0.1f;
            Color32 stack = Rgb(0.62f, 0.5f, 0.45f);
            AddSolid(new Vector3(foot.x, (top + bottom) * 0.5f, foot.z), new Vector3(0.62f, top - bottom, 0.62f), Plaster, stack);
            mesh.Box(new Vector3(foot.x, top + 0.04f, foot.z), new Vector3(0.76f, 0.08f, 0.76f), Plaster, Shade(stack, 0.8f));
            mesh.Cylinder(Matrix4x4.Translate(new Vector3(foot.x, top + 0.22f, foot.z)), 0.12f, 0.3f, 8, Plaster, Rgb(0.55f, 0.33f, 0.25f));
        }
    }

    static Rect Grow(Rect r, float x, float z)
    {
        return Rect.MinMaxRect(r.xMin - x, r.yMin - z, r.xMax + x, r.yMax + z);
    }

    void RooftopProps(int roll)
    {
        Vector2[] anchors =
        {
            new Vector2(Mathf.Lerp(ix0, ix1, 0.27f), Mathf.Lerp(iz0, iz1, 0.7f)),
            new Vector2(Mathf.Lerp(ix0, ix1, 0.73f), Mathf.Lerp(iz0, iz1, 0.68f)),
            new Vector2(Mathf.Lerp(ix0, ix1, 0.5f), Mathf.Lerp(iz0, iz1, 0.4f))
        };
        Rect core = hasCore ? Rect.MinMaxRect(Mathf.Min(coreX0, p3x0) - 1.2f, iz0, Mathf.Max(coreX1, p3x1) + 1.2f, zc + 2.2f) : new Rect(0f, 0f, 0f, 0f);
        Color32 unit = Shade(metalCol, 0.95f);

        for (int i = 0; i < anchors.Length; i++)
        {
            Vector2 p = anchors[i];
            Rect footprint = Rect.MinMaxRect(p.x - 0.9f, p.y - 0.9f, p.x + 0.9f, p.y + 0.9f);
            bool clear = iw > 4.5f && id > 4.5f && !(hasCore && footprint.Overlaps(core)) && !(hasRoofGap && footprint.Overlaps(roofGap)) && !(collapse && footprint.Overlaps(collapseRegion));
            if (!clear)
            {
                continue;
            }

            int kind = (roll + i) % 4;
            if (kind == 0)
            {
                AddSolid(new Vector3(p.x, roofY + 0.4f, p.y), new Vector3(1.1f, 0.7f, 0.75f), Metal, unit);
                mesh.Box(new Vector3(p.x, roofY + 0.025f, p.y), new Vector3(1.25f, 0.05f, 0.9f), Wall, plinthCol);
                mesh.Cylinder(Matrix4x4.Translate(new Vector3(p.x, roofY + 0.77f, p.y)), 0.28f, 0.05f, 10, Metal, Rgb(0.2f, 0.2f, 0.21f));
            }
            else if (kind == 1)
            {
                Solids.Add(new Bounds(new Vector3(p.x, roofY + 0.95f, p.y), new Vector3(1.3f, 1.9f, 1.3f)));
                mesh.Cylinder(Matrix4x4.Translate(new Vector3(p.x, roofY + 1.2f, p.y)), 0.65f, 1.4f, 12, Metal, unit);
                for (int leg = 0; leg < 4; leg++)
                {
                    float lx = (leg & 1) == 0 ? -0.42f : 0.42f;
                    float lz = (leg & 2) == 0 ? -0.42f : 0.42f;
                    mesh.Box(new Vector3(p.x + lx, roofY + 0.25f, p.y + lz), new Vector3(0.08f, 0.5f, 0.08f), Metal, Rgb(0.3f, 0.3f, 0.31f));
                }
            }
            else if (kind == 2)
            {
                mesh.Cylinder(Matrix4x4.Translate(new Vector3(p.x, roofY + 0.45f, p.y)), 0.11f, 0.9f, 8, Metal, unit);
                mesh.Cylinder(Matrix4x4.Translate(new Vector3(p.x, roofY + 0.94f, p.y)), 0.19f, 0.08f, 8, Metal, Rgb(0.3f, 0.3f, 0.31f));
                mesh.Cylinder(Matrix4x4.Translate(new Vector3(p.x + 0.5f, roofY + 0.3f, p.y + 0.2f)), 0.08f, 0.6f, 8, Metal, unit);
            }
        }
    }
}
