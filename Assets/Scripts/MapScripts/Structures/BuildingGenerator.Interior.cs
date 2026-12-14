using System.Collections.Generic;
using UnityEngine;

public sealed partial class BuildingGenerator
{
    enum RoomKind { Living, Kitchen, Bedroom, Office, Storage, Shop, Studio }
    enum Item { Sofa, Armchair, Bookcase, Sideboard, TableSet, Counter, Fridge, Bed, DoubleBed, Wardrobe, Nightstand, Desk, Filing, Rack, Crates, Barrels, Workbench, ShopCounter }

    struct ItemSpec
    {
        public float W, D, H;
        public bool Tall, Solid;

        public ItemSpec(float w, float d, float h, bool tall, bool solid)
        {
            W = w;
            D = d;
            H = h;
            Tall = tall;
            Solid = solid;
        }
    }

    static readonly ItemSpec[] Specs =
    {
        new ItemSpec(2f, 0.9f, 0.8f, false, true),
        new ItemSpec(0.9f, 0.85f, 0.8f, false, true),
        new ItemSpec(1.2f, 0.36f, 1.9f, true, true),
        new ItemSpec(1.5f, 0.45f, 0.85f, false, true),
        new ItemSpec(1.5f, 1.25f, 0.76f, false, true),
        new ItemSpec(2.4f, 0.62f, 0.92f, true, true),
        new ItemSpec(0.72f, 0.7f, 1.8f, true, true),
        new ItemSpec(2.05f, 1f, 0.6f, false, true),
        new ItemSpec(2.05f, 1.45f, 0.6f, false, true),
        new ItemSpec(1.2f, 0.6f, 2f, true, true),
        new ItemSpec(0.5f, 0.42f, 0.52f, false, false),
        new ItemSpec(1.3f, 1.15f, 0.76f, false, true),
        new ItemSpec(1f, 0.6f, 1.3f, true, true),
        new ItemSpec(1.3f, 0.48f, 1.9f, true, true),
        new ItemSpec(1f, 0.9f, 0.8f, false, true),
        new ItemSpec(1.4f, 0.7f, 0.88f, false, true),
        new ItemSpec(1.6f, 0.7f, 0.9f, true, true),
        new ItemSpec(2.2f, 0.65f, 1f, false, true)
    };

    static readonly Item[][] Wishes =
    {
        new[] { Item.Sofa, Item.Bookcase, Item.TableSet, Item.Sideboard, Item.Armchair, Item.Bookcase, Item.Armchair },
        new[] { Item.Counter, Item.Fridge, Item.TableSet, Item.Sideboard, Item.Rack },
        new[] { Item.DoubleBed, Item.Bed, Item.Wardrobe, Item.Nightstand, Item.Desk, Item.Bookcase, Item.Sideboard },
        new[] { Item.Desk, Item.Filing, Item.Desk, Item.Bookcase, Item.Sideboard, Item.Desk, Item.Filing },
        new[] { Item.Rack, Item.Crates, Item.Barrels, Item.Workbench, Item.Rack, Item.Crates },
        new[] { Item.ShopCounter, Item.Rack, Item.Rack, Item.Sideboard, Item.Crates, Item.Rack },
        new[] { Item.Sofa, Item.Counter, Item.TableSet, Item.Fridge, Item.Bookcase, Item.Armchair, Item.Sideboard }
    };

    static readonly Color[] Fabrics =
    {
        new Color(0.5f, 0.2f, 0.18f), new Color(0.22f, 0.32f, 0.45f), new Color(0.3f, 0.42f, 0.3f),
        new Color(0.55f, 0.46f, 0.32f), new Color(0.38f, 0.36f, 0.4f), new Color(0.6f, 0.38f, 0.2f)
    };

    static readonly Color[] Woods =
    {
        new Color(1f, 0.92f, 0.8f), new Color(0.6f, 0.45f, 0.34f), new Color(0.82f, 0.68f, 0.5f), new Color(0.45f, 0.35f, 0.3f)
    };

    readonly List<Rect> hardZones = new List<Rect>();
    Matrix4x4 fm;
    Color32 wood, woodDark, fabric, fabricDark, linen;
    float interiorAge = 1f;

    void F(float cx, float cy, float cz, float sx, float sy, float sz, int sub, Color32 colour)
    {
        mesh.Box(fm * Matrix4x4.Translate(new Vector3(cx, cy, cz)), new Vector3(sx, sy, sz), sub, colour);
    }

    void Cyl(float cx, float cy, float cz, float radius, float height, int sub, Color32 colour, int sides = 10)
    {
        mesh.Cylinder(fm * Matrix4x4.Translate(new Vector3(cx, cy, cz)), radius, height, sides, sub, colour);
    }

    void Furnish()
    {
        interiorAge = 0.86f * (1f - 0.3f * ruin);
        bool secondFront = false;
        for (int i = 0; i < rooms.Count; i++)
        {
            secondFront |= rooms[i].Role == RoleFrontSecond;
        }

        for (int f = 0; f < floors; f++)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                bool commercial = rng.NextChance(style.commercialShare);
                bool alternate = rng.NextChance(0.4f);
                float area = room.Area.width * room.Area.height;
                RoomKind kind;
                switch (room.Role)
                {
                    case RoleFront:
                        kind = f == 0 ? (commercial ? RoomKind.Shop : RoomKind.Living) : (commercial ? RoomKind.Office : RoomKind.Bedroom);
                        break;
                    case RoleFrontSecond:
                        kind = commercial ? RoomKind.Office : f == 0 ? RoomKind.Kitchen : (alternate ? RoomKind.Living : RoomKind.Bedroom);
                        break;
                    case RoleBack:
                        kind = area < 8.5f || commercial ? RoomKind.Storage : f == 0 && !secondFront ? RoomKind.Kitchen : (alternate ? RoomKind.Office : RoomKind.Bedroom);
                        break;
                    case RoleSide:
                        kind = commercial ? RoomKind.Storage : f == 0 ? RoomKind.Kitchen : RoomKind.Bedroom;
                        break;
                    default:
                        kind = commercial ? (f == 0 ? RoomKind.Shop : RoomKind.Office) : f == 0 ? (rooms.Count > 1 ? RoomKind.Living : RoomKind.Studio) : RoomKind.Bedroom;
                        break;
                }
                FurnishRoom(room, kind, f);
            }
        }

        if (hasWing)
        {
            FurnishRoom(new Room { Area = wingRoom, Role = RoleSide }, RoomKind.Storage, 0);
        }
    }

    Vector2 Focus(Room room)
    {
        Rect a = room.Area;
        if (room.Role == RoleOpen && hasCore)
        {
            float xa = coreSide > 0 ? a.xMin : p3x1;
            float xb = coreSide > 0 ? p3x0 : a.xMax;
            if (xb - xa >= 2.4f)
            {
                return new Vector2((xa + xb) * 0.5f, a.center.y);
            }
            return new Vector2(a.center.x, (zc + Lane + a.yMax) * 0.5f);
        }
        return a.center;
    }

    bool Free(Rect r, int level, bool tall)
    {
        if (collapse && level >= collapseFloor && r.Overlaps(collapseRegion))
        {
            return false;
        }

        List<Rect> zones = blocked[level];
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i].Overlaps(r))
            {
                return false;
            }
        }

        Rect grown = Grow(r, 0.06f, 0.06f);
        zones = placed[level];
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i].Overlaps(grown))
            {
                return false;
            }
        }

        if (tall)
        {
            zones = windowZones[level];
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].Overlaps(r))
                {
                    return false;
                }
            }
        }
        return true;
    }

    void FurnishRoom(Room room, RoomKind kind, int level)
    {
        Rect area = room.Area;
        float minDim = Mathf.Min(area.width, area.height);
        float maxDepth = Mathf.Clamp((minDim - 1.3f) * 0.5f, 0f, 1.45f);
        float fill = style.furnishing * (1f - 0.35f * ruin);
        Item[] wish = Wishes[(int)kind];
        bool[] used = new bool[wish.Length];

        Color woodTint = Woods[rng.NextInt(0, Woods.Length)] * interiorAge;
        Color fabricTint = Fabrics[rng.NextInt(0, Fabrics.Length)] * interiorAge;
        wood = woodTint;
        woodDark = woodTint * 0.7f;
        fabric = fabricTint;
        fabricDark = fabricTint * 0.75f;
        linen = new Color(0.9f, 0.88f, 0.82f) * interiorAge;
        int startWall = rng.NextInt(0, 4);
        bool rugRoll = rng.NextChance(0.75f - 0.5f * ruin);
        bool lampRoll = rng.NextChance(1f - 0.5f * ruin);
        bool centreRoll = rng.NextChance(0.85f * fill);
        bool tablePlaced = false;

        for (int k = 0; k < 4 && maxDepth >= 0.35f; k++)
        {
            int side = (startWall + k) % 4;
            float length = side < 2 ? area.width : area.height;
            float cursor = 0.12f + rng.NextFloat() * 0.3f;
            while (cursor < length - 0.5f)
            {
                bool any = false;
                for (int i = 0; i < wish.Length && !any; i++)
                {
                    ItemSpec spec = Specs[(int)wish[i]];
                    if (used[i] || spec.D > maxDepth || cursor + spec.W > length - 0.12f)
                    {
                        continue;
                    }

                    Rect r = ItemRect(area, side, cursor, spec.W, spec.D);
                    if (!Free(r, level, spec.Tall))
                    {
                        continue;
                    }

                    used[i] = true;
                    any = true;
                    bool skip = rng.NextChance(1f - fill);
                    bool tipped = rng.NextChance(ruin * 0.7f);
                    bool fallen = rng.NextChance(0.4f);
                    float skew = rng.NextFloat(-24f, 24f);
                    float pull = rng.NextFloat(0.05f, 0.3f);
                    float gap = rng.NextFloat(0.1f, 0.5f);
                    if (!skip && (!spec.Solid || Solids.Count + Oriented.Count < ColliderBudget))
                    {
                        tablePlaced |= wish[i] == Item.TableSet;
                        PlaceItem(wish[i], spec, area, side, cursor, r, level, tipped, fallen && spec.H <= maxDepth + 0.1f, skew, pull);
                    }
                    cursor += spec.W + gap;
                }

                if (!any)
                {
                    cursor += 0.4f;
                }
            }
        }

        Vector2 focus = Focus(room);
        float top = Y(level + 1) - SlabT;
        bool open = !(collapse && level >= collapseFloor && collapseRegion.Contains(focus));
        if (level == floors - 1 && hasRoofGap && roofGap.Contains(focus))
        {
            open = false;
        }

        if (centreRoll && open)
        {
            CentrePiece(area, kind, level, focus, tablePlaced);
        }

        if (rugRoll && open && minDim >= 3.2f && (kind == RoomKind.Living || kind == RoomKind.Bedroom || kind == RoomKind.Office || kind == RoomKind.Studio))
        {
            float rw = Mathf.Min(2.6f, area.width - 2.2f);
            float rd = Mathf.Min(1.8f, area.height - 2.2f);
            if (rw > 1f && rd > 0.8f)
            {
                mesh.Box(new Vector3(focus.x, Y(level) + 0.008f, focus.y), new Vector3(rw, 0.016f, rd), Plaster, fabric);
                mesh.Box(new Vector3(focus.x, Y(level) + 0.01f, focus.y), new Vector3(rw - 0.3f, 0.016f, rd - 0.3f), Plaster, fabricDark);
            }
        }

        if (lampRoll && open && minDim >= 2.2f)
        {
            Vector3 hook = new Vector3(focus.x, top, focus.y);
            mesh.Cylinder(Matrix4x4.Translate(hook - Vector3.up * 0.2f), 0.012f, 0.4f, 5, Metal, Rgb(0.15f, 0.15f, 0.15f));
            mesh.Cylinder(Matrix4x4.Translate(hook - Vector3.up * 0.47f), 0.2f, 0.15f, 10, Plaster, Rgb(0.95f, 0.88f, 0.7f));
            mesh.Cylinder(Matrix4x4.Translate(hook - Vector3.up * 0.55f), 0.05f, 0.08f, 6, Plaster, Rgb(1f, 1f, 0.95f));
        }
    }

    void CentrePiece(Rect area, RoomKind kind, int level, Vector2 focus, bool tablePlaced)
    {
        float w;
        float d;
        float h;
        switch (kind)
        {
            case RoomKind.Living:
            case RoomKind.Studio:
                w = 1.1f; d = 0.6f; h = 0.42f;
                break;
            case RoomKind.Shop:
                w = 1.5f; d = 0.45f; h = 0.85f;
                break;
            case RoomKind.Storage:
                w = 0.9f; d = 0.9f; h = 0.8f;
                break;
            case RoomKind.Office:
                w = 1.6f; d = 2f; h = 0.76f;
                break;
            case RoomKind.Kitchen:
                if (tablePlaced)
                {
                    return;
                }
                w = 1.6f; d = 2f; h = 0.76f;
                break;
            default:
                return;
        }

        bool turned = area.height > area.width;
        Rect spot = turned
            ? Rect.MinMaxRect(focus.x - d * 0.5f, focus.y - w * 0.5f, focus.x + d * 0.5f, focus.y + w * 0.5f)
            : Rect.MinMaxRect(focus.x - w * 0.5f, focus.y - d * 0.5f, focus.x + w * 0.5f, focus.y + d * 0.5f);
        Rect ring = Grow(spot, 1.2f, 1.2f);
        if (Solids.Count + Oriented.Count >= ColliderBudget || ring.xMin < area.xMin || ring.xMax > area.xMax || ring.yMin < area.yMin || ring.yMax > area.yMax || !Free(spot, level, false))
        {
            return;
        }

        List<Rect> others = placed[level];
        for (int i = 0; i < others.Count; i++)
        {
            if (others[i].Overlaps(ring))
            {
                return;
            }
        }

        placed[level].Add(spot);
        fm = Matrix4x4.TRS(new Vector3(focus.x, Y(level), focus.y), Quaternion.Euler(0f, turned ? 90f : 0f, 0f), Vector3.one) * Matrix4x4.Translate(new Vector3(0f, 0f, -d * 0.5f));
        Vector3 solidSize = new Vector3(w, h, d);
        switch (kind)
        {
            case RoomKind.Living:
            case RoomKind.Studio:
                F(0f, 0.4f, 0.3f, 1.1f, 0.04f, 0.6f, Wood, wood);
                F(0f, 0.16f, 0.3f, 0.96f, 0.025f, 0.46f, Wood, woodDark);
                for (int leg = 0; leg < 4; leg++)
                {
                    F((leg & 1) == 0 ? -0.5f : 0.5f, 0.19f, 0.3f + ((leg & 2) == 0 ? -0.25f : 0.25f), 0.05f, 0.38f, 0.05f, Wood, woodDark);
                }
                F(0.2f, 0.435f, 0.3f, 0.3f, 0.03f, 0.22f, Plaster, fabric);
                Cyl(-0.3f, 0.47f, 0.25f, 0.05f, 0.1f, Plaster, linen, 8);
                break;
            case RoomKind.Shop:
                Sideboard(w, d, h);
                break;
            case RoomKind.Storage:
                solidSize.y = Crates();
                break;
            default:
                F(0f, 0.74f, 1f, 1.6f, 0.04f, 0.9f, Wood, wood);
                for (int leg = 0; leg < 4; leg++)
                {
                    F((leg & 1) == 0 ? -0.72f : 0.72f, 0.36f, 1f + ((leg & 2) == 0 ? -0.38f : 0.38f), 0.06f, 0.72f, 0.06f, Wood, woodDark);
                }
                Chair(-0.4f, 0.4f, -1f);
                Chair(0.4f, 0.4f, -1f);
                Chair(-0.4f, 1.6f, 1f);
                Chair(0.4f, 1.6f, 1f);
                Cyl(0f, 0.82f, 1f, 0.06f, 0.12f, Plaster, fabric, 8);
                solidSize = new Vector3(1.6f, 0.76f, 0.9f);
                break;
        }

        SolidIn(fm, new Vector3(0f, solidSize.y * 0.5f, d * 0.5f), solidSize);
    }

    static Rect ItemRect(Rect area, int side, float cursor, float w, float d)
    {
        switch (side)
        {
            case 0: return Rect.MinMaxRect(area.xMin + cursor, area.yMin, area.xMin + cursor + w, area.yMin + d);
            case 1: return Rect.MinMaxRect(area.xMin + cursor, area.yMax - d, area.xMin + cursor + w, area.yMax);
            case 2: return Rect.MinMaxRect(area.xMin, area.yMin + cursor, area.xMin + d, area.yMin + cursor + w);
            default: return Rect.MinMaxRect(area.xMax - d, area.yMin + cursor, area.xMax, area.yMin + cursor + w);
        }
    }

    void PlaceItem(Item item, ItemSpec spec, Rect area, int side, float cursor, Rect r, int level, bool tipped, bool fallen, float skew, float pull)
    {
        Vector3 inward = side == 0 ? Vector3.forward : side == 1 ? Vector3.back : side == 2 ? Vector3.right : Vector3.left;
        Vector3 origin = side == 0 ? new Vector3(r.center.x, Y(level), area.yMin)
            : side == 1 ? new Vector3(r.center.x, Y(level), area.yMax)
            : side == 2 ? new Vector3(area.xMin, Y(level), r.center.y)
            : new Vector3(area.xMax, Y(level), r.center.y);
        Matrix4x4 m = Matrix4x4.TRS(origin, Quaternion.LookRotation(inward, Vector3.up), Vector3.one);

        Rect footprint = r;
        if (tipped)
        {
            Rect swept = fallen ? ItemRect(area, side, cursor, spec.W, spec.D + spec.H + 0.1f) : Grow(ItemRect(area, side, cursor, spec.W, spec.D + pull), 0.3f, 0.3f);
            tipped = Free(swept, level, spec.Tall) && swept.xMin >= area.xMin && swept.xMax <= area.xMax && swept.yMin >= area.yMin && swept.yMax <= area.yMax;
        }

        if (tipped)
        {
            if (fallen)
            {
                m = m * Matrix4x4.Translate(new Vector3(0f, 0f, spec.D + 0.1f)) * Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)) * Matrix4x4.Translate(new Vector3(0f, 0f, -spec.D));
                footprint = ItemRect(area, side, cursor, spec.W, spec.D + spec.H + 0.1f);
            }
            else
            {
                Vector3 pivot = new Vector3(0f, 0f, spec.D * 0.5f + pull);
                m = m * Matrix4x4.Translate(pivot) * Matrix4x4.Rotate(Quaternion.Euler(0f, skew, 0f)) * Matrix4x4.Translate(new Vector3(0f, 0f, -spec.D * 0.5f));
                footprint = Grow(ItemRect(area, side, cursor, spec.W, spec.D + pull), 0.3f, 0.3f);
            }
        }
        placed[level].Add(footprint);

        fm = m;
        float w = spec.W;
        float d = spec.D;
        float solidHeight = spec.H;
        Vector3 solidCentre = new Vector3(0f, spec.H * 0.5f, d * 0.5f);
        Vector3 solidSize = new Vector3(w, spec.H, d);

        switch (item)
        {
            case Item.Sofa:
            case Item.Armchair:
                Sofa(w, d);
                break;
            case Item.Bookcase:
                Bookcase(w, d, spec.H);
                break;
            case Item.Sideboard:
                Sideboard(w, d, spec.H);
                break;
            case Item.TableSet:
                TableSet();
                solidCentre = new Vector3(0f, 0.38f, 0.42f);
                solidSize = new Vector3(1.4f, 0.76f, 0.78f);
                break;
            case Item.Counter:
                Counter(w, d);
                break;
            case Item.Fridge:
                F(0f, 0.9f, 0.36f, 0.7f, 1.8f, 0.66f, Plaster, linen);
                F(0f, 1.22f, 0.695f, 0.7f, 0.012f, 0.012f, Metal, Rgb(0.2f, 0.2f, 0.2f));
                F(0.27f, 1.45f, 0.71f, 0.03f, 0.3f, 0.035f, Metal, Rgb(0.6f, 0.6f, 0.62f));
                F(0.27f, 0.85f, 0.71f, 0.03f, 0.5f, 0.035f, Metal, Rgb(0.6f, 0.6f, 0.62f));
                break;
            case Item.Bed:
            case Item.DoubleBed:
                Bed(d);
                break;
            case Item.Wardrobe:
                F(0f, 1f, 0.3f, w, 2f, 0.58f, Wood, wood);
                F(0f, 2.02f, 0.31f, w + 0.06f, 0.05f, 0.64f, Wood, woodDark);
                F(-w * 0.25f, 1.02f, 0.596f, w * 0.5f - 0.04f, 1.8f, 0.015f, Wood, Shade(wood, 1.12f));
                F(w * 0.25f, 1.02f, 0.596f, w * 0.5f - 0.04f, 1.8f, 0.015f, Wood, Shade(wood, 1.12f));
                F(-0.05f, 1.05f, 0.615f, 0.025f, 0.18f, 0.03f, Metal, Rgb(0.3f, 0.3f, 0.3f));
                F(0.05f, 1.05f, 0.615f, 0.025f, 0.18f, 0.03f, Metal, Rgb(0.3f, 0.3f, 0.3f));
                break;
            case Item.Nightstand:
                F(0f, 0.27f, 0.21f, 0.5f, 0.5f, 0.42f, Wood, wood);
                F(0f, 0.36f, 0.424f, 0.42f, 0.16f, 0.012f, Wood, woodDark);
                Cyl(0f, 0.63f, 0.21f, 0.06f, 0.22f, Metal, Rgb(0.3f, 0.28f, 0.25f), 6);
                Cyl(0f, 0.8f, 0.21f, 0.13f, 0.16f, Plaster, Rgb(0.95f, 0.88f, 0.7f), 8);
                break;
            case Item.Desk:
                Desk();
                solidCentre = new Vector3(0f, 0.38f, 0.34f);
                solidSize = new Vector3(1.3f, 0.76f, 0.66f);
                break;
            case Item.Filing:
                for (int s = -1; s <= 1; s += 2)
                {
                    F(s * 0.25f, 0.65f, 0.3f, 0.48f, 1.3f, 0.58f, Metal, Rgb(0.5f, 0.54f, 0.5f));
                    for (int k = 0; k < 3; k++)
                    {
                        F(s * 0.25f, 0.43f + k * 0.43f, 0.595f, 0.44f, 0.012f, 0.012f, Metal, Rgb(0.2f, 0.2f, 0.2f));
                        F(s * 0.25f, 0.25f + k * 0.43f, 0.6f, 0.14f, 0.025f, 0.03f, Metal, Rgb(0.75f, 0.75f, 0.75f));
                    }
                }
                break;
            case Item.Rack:
                Rack(w, d, spec.H);
                break;
            case Item.Crates:
                solidHeight = Crates();
                solidCentre = new Vector3(0f, solidHeight * 0.5f, 0.45f);
                solidSize = new Vector3(0.9f, solidHeight, 0.85f);
                break;
            case Item.Barrels:
                for (int s = -1; s <= 1; s += 2)
                {
                    Color32 drum = s < 0 ? Rgb(0.2f, 0.32f, 0.5f) : Rgb(0.5f, 0.24f, 0.16f);
                    Cyl(s * 0.34f, 0.44f, 0.35f, 0.29f, 0.88f, Metal, drum, 12);
                    Cyl(s * 0.34f, 0.3f, 0.35f, 0.3f, 0.03f, Metal, Shade(drum, 0.7f), 12);
                    Cyl(s * 0.34f, 0.6f, 0.35f, 0.3f, 0.03f, Metal, Shade(drum, 0.7f), 12);
                }
                break;
            case Item.Workbench:
                F(0f, 0.87f, 0.35f, w, 0.06f, d, Wood, wood);
                F(0f, 0.25f, 0.35f, w - 0.1f, 0.03f, d - 0.1f, Wood, woodDark);
                for (int leg = 0; leg < 4; leg++)
                {
                    F(((leg & 1) == 0 ? -1f : 1f) * (w * 0.5f - 0.06f), 0.42f, 0.35f + ((leg & 2) == 0 ? -1f : 1f) * (d * 0.5f - 0.06f), 0.08f, 0.84f, 0.08f, Wood, woodDark);
                }
                F(0.4f, 1f, 0.3f, 0.45f, 0.2f, 0.22f, Metal, Rgb(0.6f, 0.15f, 0.12f));
                F(0f, 1.5f, 0.015f, w - 0.1f, 0.7f, 0.02f, Wood, Shade(wood, 1.1f));
                break;
            case Item.ShopCounter:
                F(0f, 0.48f, 0.325f, w, 0.92f, 0.6f, Wood, wood);
                F(0f, 0.97f, 0.325f, w + 0.06f, 0.05f, 0.68f, Wood, woodDark);
                for (int k = 0; k < 4; k++)
                {
                    F(-w * 0.5f + (k + 0.5f) * w / 4f, 0.48f, 0.63f, w / 4f - 0.06f, 0.72f, 0.012f, Wood, Shade(wood, 1.12f));
                }
                F(0.6f, 1.11f, 0.3f, 0.36f, 0.22f, 0.36f, Metal, Rgb(0.22f, 0.22f, 0.24f));
                break;
        }

        if (!spec.Solid)
        {
            return;
        }

        if (tipped)
        {
            AddOriented(m.MultiplyPoint3x4(solidCentre), m.rotation, solidSize);
        }
        else
        {
            SolidIn(m, solidCentre, solidSize);
        }
    }

    void Sofa(float w, float d)
    {
        F(0f, 0.2f, d * 0.5f + 0.02f, w, 0.26f, d - 0.06f, Plaster, fabricDark);
        F(0f, 0.55f, 0.13f, w, 0.6f, 0.22f, Plaster, fabricDark);
        F(-(w * 0.5f - 0.09f), 0.42f, d * 0.5f + 0.02f, 0.18f, 0.44f, d - 0.06f, Plaster, fabricDark);
        F(w * 0.5f - 0.09f, 0.42f, d * 0.5f + 0.02f, 0.18f, 0.44f, d - 0.06f, Plaster, fabricDark);
        int cushions = w > 1.4f ? 2 : 1;
        float seat = (w - 0.4f) / cushions;
        for (int i = 0; i < cushions; i++)
        {
            float x = -(w - 0.4f) * 0.5f + (i + 0.5f) * seat;
            F(x, 0.4f, d * 0.5f + 0.1f, seat - 0.03f, 0.16f, d - 0.3f, Plaster, fabric);
            F(x, 0.68f, 0.28f, seat - 0.06f, 0.36f, 0.12f, Plaster, fabric);
        }
    }

    void Bookcase(float w, float d, float h)
    {
        F(-(w * 0.5f - 0.02f), h * 0.5f, d * 0.5f, 0.04f, h, d, Wood, wood);
        F(w * 0.5f - 0.02f, h * 0.5f, d * 0.5f, 0.04f, h, d, Wood, wood);
        F(0f, h - 0.02f, d * 0.5f, w, 0.04f, d, Wood, wood);
        F(0f, h * 0.5f, 0.012f, w, h, 0.02f, Wood, woodDark);
        for (int shelf = 0; shelf < 5; shelf++)
        {
            float y = 0.06f + shelf * (h - 0.1f) / 5f;
            F(0f, y, d * 0.5f, w - 0.08f, 0.03f, d - 0.02f, Wood, wood);
            float x = -w * 0.5f + 0.08f;
            for (int block = 0; block < 4; block++)
            {
                float bw = rng.NextFloat(0.12f, 0.3f);
                float bh = rng.NextFloat(0.18f, 0.3f);
                bool present = rng.NextChance(0.8f - 0.5f * ruin);
                Color tint = Fabrics[rng.NextInt(0, Fabrics.Length)] * interiorAge;
                if (present && x + bw < w * 0.5f - 0.06f)
                {
                    F(x + bw * 0.5f, y + 0.015f + bh * 0.5f, d * 0.5f + 0.02f, bw, bh, d * 0.6f, Plaster, tint);
                }
                x += bw + 0.02f;
            }
        }
    }

    void Sideboard(float w, float d, float h)
    {
        F(0f, 0.1f + (h - 0.1f) * 0.5f, d * 0.5f, w, h - 0.1f, d, Wood, wood);
        F(0f, h + 0.015f, d * 0.5f + 0.01f, w + 0.05f, 0.03f, d + 0.04f, Wood, woodDark);
        for (int k = 0; k < 3; k++)
        {
            float x = -w * 0.5f + (k + 0.5f) * w / 3f;
            F(x, 0.1f + (h - 0.1f) * 0.5f, d + 0.006f, w / 3f - 0.05f, h - 0.22f, 0.012f, Wood, Shade(wood, 1.12f));
            F(x + w / 6f - 0.08f, h * 0.6f, d + 0.02f, 0.025f, 0.025f, 0.025f, Metal, Rgb(0.3f, 0.3f, 0.3f));
        }
        for (int leg = 0; leg < 4; leg++)
        {
            F(((leg & 1) == 0 ? -1f : 1f) * (w * 0.5f - 0.06f), 0.05f, d * 0.5f + ((leg & 2) == 0 ? -1f : 1f) * (d * 0.5f - 0.06f), 0.05f, 0.1f, 0.05f, Wood, woodDark);
        }
        Cyl(-w * 0.25f, h + 0.14f, d * 0.5f, 0.07f, 0.22f, Plaster, fabric, 8);
        F(w * 0.2f, h + 0.1f, d * 0.5f, 0.32f, 0.14f, 0.2f, Wood, woodDark);
    }

    void Chair(float cx, float cz, float back)
    {
        F(cx, 0.45f, cz, 0.42f, 0.04f, 0.42f, Wood, wood);
        F(cx, 0.72f, cz + back * 0.19f, 0.42f, 0.5f, 0.04f, Wood, wood);
        for (int leg = 0; leg < 4; leg++)
        {
            F(cx + ((leg & 1) == 0 ? -0.18f : 0.18f), 0.22f, cz + ((leg & 2) == 0 ? -0.18f : 0.18f), 0.04f, 0.44f, 0.04f, Wood, woodDark);
        }
    }

    void TableSet()
    {
        F(0f, 0.74f, 0.42f, 1.4f, 0.04f, 0.78f, Wood, wood);
        for (int leg = 0; leg < 4; leg++)
        {
            F((leg & 1) == 0 ? -0.62f : 0.62f, 0.36f, 0.42f + ((leg & 2) == 0 ? -0.32f : 0.32f), 0.06f, 0.72f, 0.06f, Wood, woodDark);
        }
        Chair(-0.36f, 1.0f, 1f);
        Chair(0.36f, 1.0f, 1f);
        Cyl(-0.36f, 0.77f, 0.56f, 0.11f, 0.015f, Plaster, linen, 10);
        Cyl(0.36f, 0.77f, 0.56f, 0.11f, 0.015f, Plaster, linen, 10);
        Cyl(0f, 0.82f, 0.3f, 0.05f, 0.12f, Plaster, fabric, 8);
    }

    void Counter(float w, float d)
    {
        Color32 stone = Rgb(0.3f, 0.3f, 0.32f);
        F(0f, 0.46f, d * 0.5f, w, 0.84f, d - 0.04f, Wood, wood);
        F(0f, 0.9f, d * 0.5f + 0.01f, w + 0.02f, 0.04f, d + 0.02f, Plaster, stone);
        F(0f, 1.2f, 0.008f, w, 0.55f, 0.015f, Plaster, linen);
        F(0f, 1.78f, 0.18f, w, 0.64f, 0.34f, Wood, wood);
        int doors = Mathf.Max(2, Mathf.RoundToInt(w / 0.6f));
        for (int k = 0; k < doors; k++)
        {
            float x = -w * 0.5f + (k + 0.5f) * w / doors;
            F(x, 0.47f, d - 0.012f, w / doors - 0.06f, 0.7f, 0.012f, Wood, Shade(wood, 1.12f));
            F(x, 1.78f, 0.356f, w / doors - 0.06f, 0.56f, 0.012f, Wood, Shade(wood, 1.12f));
        }
        F(-w * 0.25f, 0.925f, d * 0.5f, 0.5f, 0.012f, 0.4f, Metal, Rgb(0.7f, 0.72f, 0.74f));
        Cyl(-w * 0.25f, 1.02f, 0.12f, 0.02f, 0.2f, Metal, Rgb(0.7f, 0.72f, 0.74f), 6);
        F(w * 0.25f, 0.925f, d * 0.5f, 0.56f, 0.012f, 0.5f, Metal, Rgb(0.1f, 0.1f, 0.1f));
        Cyl(w * 0.25f + 0.13f, 0.96f, d * 0.5f, 0.11f, 0.1f, Metal, Rgb(0.45f, 0.45f, 0.47f), 10);
    }

    void Bed(float d)
    {
        float zc2 = d * 0.5f;
        F(0f, 0.22f, zc2, 2f, 0.2f, d - 0.04f, Wood, wood);
        F(0f, 0.41f, zc2, 1.92f, 0.18f, d - 0.1f, Plaster, linen);
        F(0.32f, 0.51f, zc2, 1.25f, 0.04f, d - 0.06f, Plaster, fabric);
        F(-0.72f, 0.54f, zc2, 0.4f, 0.1f, d * 0.62f, Plaster, Shade(linen, 1.08f));
        F(-1f, 0.5f, zc2, 0.06f, 1f, d, Wood, woodDark);
        F(1f, 0.32f, zc2, 0.05f, 0.5f, d, Wood, woodDark);
        for (int leg = 0; leg < 4; leg++)
        {
            F((leg & 1) == 0 ? -0.95f : 0.95f, 0.06f, zc2 + ((leg & 2) == 0 ? -1f : 1f) * (d * 0.5f - 0.08f), 0.07f, 0.12f, 0.07f, Wood, woodDark);
        }
    }

    void Desk()
    {
        F(0f, 0.74f, 0.34f, 1.3f, 0.04f, 0.66f, Wood, wood);
        F(-0.62f, 0.36f, 0.34f, 0.04f, 0.72f, 0.62f, Wood, wood);
        F(0.62f, 0.36f, 0.34f, 0.04f, 0.72f, 0.62f, Wood, wood);
        F(0.38f, 0.5f, 0.34f, 0.42f, 0.44f, 0.6f, Wood, woodDark);
        F(0f, 0.5f, 0.03f, 1.2f, 0.4f, 0.02f, Wood, woodDark);
        F(-0.12f, 1.02f, 0.14f, 0.55f, 0.34f, 0.03f, Metal, Rgb(0.1f, 0.1f, 0.11f));
        F(-0.12f, 0.81f, 0.14f, 0.06f, 0.1f, 0.06f, Metal, Rgb(0.15f, 0.15f, 0.16f));
        F(-0.12f, 0.77f, 0.42f, 0.4f, 0.015f, 0.14f, Metal, Rgb(0.15f, 0.15f, 0.16f));
        Chair(-0.12f, 0.92f, 1f);
    }

    void Rack(float w, float d, float h)
    {
        Color32 post = Rgb(0.28f, 0.3f, 0.33f);
        for (int leg = 0; leg < 4; leg++)
        {
            F(((leg & 1) == 0 ? -1f : 1f) * (w * 0.5f - 0.02f), h * 0.5f, (leg & 2) == 0 ? 0.04f : d - 0.04f, 0.04f, h, 0.04f, Metal, post);
        }
        for (int shelf = 0; shelf < 4; shelf++)
        {
            float y = 0.15f + shelf * 0.55f;
            F(0f, y, d * 0.5f, w - 0.04f, 0.03f, d - 0.04f, Wood, wood);
            for (int slot = 0; slot < 2; slot++)
            {
                float bw = rng.NextFloat(0.3f, 0.5f);
                float bh = rng.NextFloat(0.18f, 0.4f);
                bool present = rng.NextChance(0.75f - 0.4f * ruin);
                if (present)
                {
                    F((slot == 0 ? -1f : 1f) * w * 0.24f, y + 0.015f + bh * 0.5f, d * 0.5f, bw, bh, d * 0.7f, Wood, slot == 0 ? Rgb(0.75f, 0.6f, 0.42f) : Rgb(0.6f, 0.5f, 0.4f));
                }
            }
        }
    }

    float Crates()
    {
        Color32 crate = Rgb(0.8f, 0.66f, 0.46f);
        Color32 slat = Rgb(0.55f, 0.43f, 0.3f);
        F(-0.03f, 0.4f, 0.45f, 0.8f, 0.8f, 0.8f, Wood, crate);
        for (int corner = 0; corner < 4; corner++)
        {
            F(-0.03f + ((corner & 1) == 0 ? -0.4f : 0.4f), 0.4f, 0.45f + ((corner & 2) == 0 ? -0.4f : 0.4f), 0.08f, 0.84f, 0.08f, Wood, slat);
        }
        F(-0.03f, 0.78f, 0.86f, 0.84f, 0.08f, 0.03f, Wood, slat);
        F(-0.03f, 0.04f, 0.86f, 0.84f, 0.08f, 0.03f, Wood, slat);

        bool stacked = rng.NextChance(0.6f);
        float yaw = rng.NextFloat(-25f, 25f);
        if (!stacked)
        {
            return 0.8f;
        }

        Matrix4x4 keep = fm;
        fm = fm * Matrix4x4.TRS(new Vector3(-0.05f, 0.8f, 0.45f), Quaternion.Euler(0f, yaw, 0f), Vector3.one);
        F(0f, 0.25f, 0f, 0.5f, 0.5f, 0.5f, Wood, Shade(crate, 0.9f));
        F(0f, 0.25f, 0.26f, 0.54f, 0.07f, 0.02f, Wood, slat);
        fm = keep;
        return 1.3f;
    }

    bool BodyClear(Rect body)
    {
        float low = G + 0.05f;
        float high = G + 1.85f;
        for (int i = 0; i < Solids.Count; i++)
        {
            Vector3 min = Solids[i].min;
            Vector3 max = Solids[i].max;
            if (max.y > low && min.y < high && max.x > body.xMin && min.x < body.xMax && max.z > body.yMin && min.z < body.yMax)
            {
                return false;
            }
        }

        for (int i = 0; i < Oriented.Count; i++)
        {
            Vector3 centre = Oriented[i].Centre;
            float reach = Oriented[i].Size.magnitude * 0.5f;
            if (centre.y - reach >= high || centre.y + reach <= low || centre.x + reach <= body.xMin || centre.x - reach >= body.xMax || centre.z + reach <= body.yMin || centre.z - reach >= body.yMax)
            {
                continue;
            }

            Quaternion inverse = Quaternion.Inverse(Oriented[i].Rotation);
            Vector3 half = Oriented[i].Size * 0.5f + new Vector3(0.05f, 0.05f, 0.05f);
            for (int k = 0; k < 125; k++)
            {
                Vector3 point = new Vector3(Mathf.Lerp(body.xMin, body.xMax, (k % 5) * 0.25f), Mathf.Lerp(low, high, (k / 5 % 5) * 0.25f), Mathf.Lerp(body.yMin, body.yMax, (k / 25) * 0.25f));
                Vector3 local = inverse * (point - centre);
                if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z)
                {
                    return false;
                }
            }
        }
        return true;
    }

    void FindStandPoints()
    {
        Rect core = hasCore ? Rect.MinMaxRect(Mathf.Min(coreX0, p3x0), iz0, Mathf.Max(coreX1, p3x1), zc + PartT) : new Rect(0f, 0f, 0f, 0f);
        for (int i = 0; i < rooms.Count; i++)
        {
            Rect a = rooms[i].Area;
            int found = 0;
            for (int step = 0; step < 9 && found < 3; step++)
            {
                int[] order = { 4, 1, 7, 3, 5, 0, 2, 6, 8 };
                int cell = order[step];
                float fx = 0.5f + ((cell % 3) - 1) * 0.3f;
                float fz = 0.5f + ((cell / 3) - 1) * 0.3f;
                float x = Mathf.Lerp(a.xMin, a.xMax, fx);
                float z = Mathf.Lerp(a.yMin, a.yMax, fz);
                if (x < a.xMin + 0.7f || x > a.xMax - 0.7f || z < a.yMin + 0.7f || z > a.yMax - 0.7f)
                {
                    continue;
                }

                Rect body = Rect.MinMaxRect(x - 0.55f, z - 0.55f, x + 0.55f, z + 0.55f);
                bool clear = !(hasCore && body.Overlaps(core)) && !(collapse && collapseFloor == 0 && body.Overlaps(collapseRegion));
                for (int k = 0; k < placed[0].Count && clear; k++)
                {
                    clear = !placed[0][k].Overlaps(body);
                }
                for (int k = 0; k < hardZones.Count && clear; k++)
                {
                    clear = !hardZones[k].Overlaps(body);
                }
                clear = clear && BodyClear(body);
                if (clear)
                {
                    StandPoints.Add(new Vector3(x, G, z));
                    found++;
                }
            }
        }

        if (StandPoints.Count == 0)
        {
            StandPoints.Add(Entry);
        }
    }
}
