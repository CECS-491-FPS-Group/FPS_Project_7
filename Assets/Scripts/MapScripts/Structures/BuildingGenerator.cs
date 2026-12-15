using System.Collections.Generic;
using UnityEngine;

/// <summary>Plans and builds one building: massing, stair core, rooms, shell, roof, trim, furniture and damage. All geometry is in the building's local space with +Z as the front.</summary>
public sealed partial class BuildingGenerator
{
    const int Wall = 0, FloorSub = 1, RoofSub = 2, Plaster = 3, Trim = 4, Wood = 5, Metal = 6, Glass = 7;

    public const float GroundOffset = 0.3f;
    const float G = GroundOffset;
    const float SlabT = 0.2f;
    const float PartT = 0.12f;
    const float Lane = 1.3f;
    const float Spine = 0.12f;
    const float LandingLen = 1.1f;
    const float Tread = 0.28f;
    const float MaxRise = 0.24f;
    const float Corridor = 1.4f;
    const float Parapet = 0.75f;
    const int ColliderBudget = 260;

    enum Kind { Window, Door, Passage }
    enum Glazing { Glass, Open, Boarded }

    sealed class Opening
    {
        public float Centre, Width, Bottom, Top;
        public Kind Kind;
        public Glazing Glazing;
        public bool Leaf;
        public bool Exterior = true;
    }

    sealed class WallRun
    {
        public Vector3 Start, Axis, Normal;
        public float Length;
        public readonly List<float> Columns = new List<float>();
        public readonly List<Vector3> Blocked = new List<Vector3>();
        public float[] CutEnds, CutHeights;
        public bool CutFromStart;
        public float CutOffset;
        public List<Opening>[] Openings;
    }

    sealed class Part
    {
        public bool AlongX;
        public float C, A0, A1;
        public readonly List<float> Doors = new List<float>();
    }

    struct Room
    {
        public Rect Area;
        public int Role;
    }

    const int RoleFront = 0, RoleFrontSecond = 1, RoleBack = 2, RoleSide = 3, RoleOpen = 4;

    readonly BuildingStyle style;
    readonly BuildingMesh mesh;
    DeterministicRandom rng;

    public readonly List<Bounds> Solids = new List<Bounds>();
    public readonly List<OrientedBox> Oriented = new List<OrientedBox>();
    public int WallMaterialIndex { get; private set; }
    public int Floors { get { return floors; } }
    public bool Ruined { get { return ruin > 0.2f; } }
    public Vector3 FrontDoor { get; private set; }
    public Vector3 Entry { get; private set; }
    public float DoorWidth { get { return doorW; } }
    public float DoorHeight { get { return doorH; } }
    public readonly List<Vector3> StandPoints = new List<Vector3>();

    float width, depth, t, storey, ruin, porch;
    float x0, x1, z0, z1, ix0, ix1, iz0, iz1, iw, id;
    int floors;
    float roofY;
    bool gable, roofAccess, hasCore, hallPlan, balcony, shutters;
    int coreSide, risers, half, flights;
    float rise, coreLen, coreW, coreX0, coreX1, zc, p3x0, p3x1;
    bool hasWing;
    int wingSide;
    float wx0, wx1, wz0, wz1, wingLow, wingHigh;
    float sill, winTop, winW, doorW, doorH, head;
    int frontDoorColumn = -1;
    float frontDoorU;

    bool collapse;
    int collapseX, collapseZ, collapseFloor;
    float collapseBase;
    Rect collapseRegion, collapseA, collapseB;

    WallRun front, back, left, right;
    readonly List<Part> parts = new List<Part>();
    readonly List<Room> rooms = new List<Room>();
    List<Rect>[] blocked;
    List<Rect>[] windowZones;
    List<Rect>[] placed;

    Color32 wallCol, wallShade, plinthCol, trimCol, trimDark, plasterCol, ceilingCol, floorCol, roofCol, timberCol, skirtCol, metalCol, glassCol;

    public BuildingGenerator(BuildingStyle style, uint seed, bool renders)
    {
        this.style = style;
        rng = new DeterministicRandom(seed);
        mesh = new BuildingMesh(renders, style.textureScale, style.detailTextureScale);
    }

    public Mesh ToMesh(List<int> usedSubs)
    {
        return mesh.ToMesh("Building", usedSubs);
    }

    public int VertexCount { get { return mesh.VertexCount; } }
    public int TriangleCount { get { return mesh.TriangleCount; } }

    float Y(int level)
    {
        return G + level * storey;
    }

    public void Generate(Vector2 footprint)
    {
        width = Mathf.Max(4.5f, footprint.x);
        depth = Mathf.Max(4.5f, footprint.y);
        t = Mathf.Clamp(style.wallThickness, 0.15f, 0.4f);
        storey = Mathf.Max(2.7f, style.floorHeight);
        ruin = Mathf.Clamp01(style.ruin * rng.NextFloat(0.7f, 1.25f));
        WallMaterialIndex = rng.NextInt(0, Mathf.Max(1, style.wallMaterials != null ? style.wallMaterials.Length : 0));

        PlanMassing();
        PickPalette();
        PlanCollapse();
        SetupWalls();
        PlanRooms();
        PlaceOpenings();

        BuildFoundation();
        BuildWalls();
        BuildFloors();
        BuildStairs();
        BuildPartitions();
        BuildRoof();
        BuildTrim();
        BuildEntrance();
        BuildWing();
        Furnish();
        BuildDebris();
        FindStandPoints();
    }

    void PlanMassing()
    {
        porch = depth >= 7f ? 1f : 0.5f;
        float bodyX0 = -width * 0.5f;
        float bodyX1 = width * 0.5f;

        bool wingRoll = rng.NextChance(style.wingChance);
        int sideRoll = rng.NextChance(0.5f) ? 1 : -1;
        float wingDepthRoll = rng.NextFloat();
        hasWing = width >= 11.5f && wingRoll;
        if (hasWing)
        {
            float wingW = Mathf.Clamp(width * 0.3f, 3.4f, 4.8f);
            wingSide = sideRoll;
            if (wingSide > 0)
            {
                wx1 = bodyX1;
                wx0 = bodyX1 - wingW;
                bodyX1 = wx0;
            }
            else
            {
                wx0 = bodyX0;
                wx1 = bodyX0 + wingW;
                bodyX0 = wx1;
            }
        }

        x0 = bodyX0;
        x1 = bodyX1;
        z0 = -depth * 0.5f;
        z1 = depth * 0.5f - porch;
        ix0 = x0 + t;
        ix1 = x1 - t;
        iz0 = z0 + t;
        iz1 = z1 - t;
        iw = ix1 - ix0;
        id = iz1 - iz0;

        sill = Mathf.Clamp(style.windowSill, 0.5f, 1.2f);
        winW = Mathf.Clamp(style.windowSize.x, 0.6f, 2.2f);
        winTop = Mathf.Min(sill + Mathf.Max(0.6f, style.windowSize.y), storey - SlabT - 0.2f);
        doorW = Mathf.Max(1.3f, style.doorSize.x);
        doorH = Mathf.Clamp(style.doorSize.y, 2.2f, storey - SlabT - 0.15f);
        head = Mathf.Max(winTop, doorH);

        int wanted = rng.NextInt(style.floors.x, style.floors.y + 1);
        int cap = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(x1 - x0, z1 - z0) * 1.05f / storey));
        floors = Mathf.Min(wanted, cap);

        risers = 2 * Mathf.CeilToInt(storey / (2f * MaxRise));
        half = risers / 2;
        rise = storey / risers;
        coreLen = LandingLen + (half - 1) * Tread;
        coreW = 2f * Lane + Spine;
        bool coreFits = id >= coreLen + 1.6f && iw >= coreW + PartT + 1.7f;
        if (!coreFits)
        {
            floors = 1;
        }

        gable = rng.NextChance(style.gableChance);
        bool accessRoll = rng.NextChance(style.roofAccessChance);
        bool coreSideRoll = rng.NextChance(0.5f);
        bool balconyRoll = rng.NextChance(style.balconyChance);
        shutters = rng.NextChance(style.shutterChance);

        roofAccess = !gable && coreFits && accessRoll && (floors > 1 || iw * id >= 45f);
        hasCore = floors > 1 || roofAccess;
        flights = floors - 1 + (roofAccess ? 1 : 0);
        coreSide = hasWing ? -wingSide : (coreSideRoll ? 1 : -1);
        roofY = Y(floors);
        balcony = floors > 1 && balconyRoll && porch >= 1f;

        float backDepth = hasCore ? coreLen : Mathf.Clamp(id * 0.36f, 2.7f, 3.6f);
        zc = iz0 + backDepth;
        hallPlan = id >= backDepth + 2f * PartT + Corridor + 2.7f && iw >= 5.5f;

        if (hasCore)
        {
            if (coreSide > 0)
            {
                coreX1 = ix1;
                coreX0 = ix1 - coreW;
                p3x1 = coreX0;
                p3x0 = coreX0 - PartT;
            }
            else
            {
                coreX0 = ix0;
                coreX1 = ix0 + coreW;
                p3x0 = coreX1;
                p3x1 = coreX1 + PartT;
            }
        }

        if (hasWing)
        {
            float wingDepth = Mathf.Clamp((z1 - z0) * Mathf.Lerp(0.5f, 0.78f, wingDepthRoll), 3.6f, z1 - z0);
            wz1 = z1;
            wz0 = z1 - wingDepth;
            wingHigh = (floors > 1 ? Y(1) : roofY) - 0.3f;
            wingLow = wingHigh - (gable || !style.masonryTrim ? 0.28f : 0f);
        }

        blocked = new List<Rect>[floors];
        windowZones = new List<Rect>[floors];
        placed = new List<Rect>[floors];
        for (int f = 0; f < floors; f++)
        {
            blocked[f] = new List<Rect>();
            windowZones[f] = new List<Rect>();
            placed[f] = new List<Rect>();
        }
    }

    void PickPalette()
    {
        float brightness = rng.NextFloat(0.88f, 1.04f) * (1f - 0.28f * ruin);
        float warm = rng.NextFloat(-0.03f, 0.03f);
        Color wall = new Color(brightness + warm, brightness, brightness - warm);
        Color trim = style.trimTints != null && style.trimTints.Length > 0 ? style.trimTints[rng.NextInt(0, style.trimTints.Length)] : Color.white;
        Color interior = style.interiorTints != null && style.interiorTints.Length > 0 ? style.interiorTints[rng.NextInt(0, style.interiorTints.Length)] : Color.white;
        float age = 1f - 0.35f * ruin;

        wallCol = wall;
        wallShade = wall * 0.82f;
        plinthCol = wall * 0.62f;
        if (style.masonryTrim)
        {
            trimCol = new Color(0.84f, 0.82f, 0.77f) * (brightness * age);
            trimDark = new Color(0.5f, 0.48f, 0.45f) * (brightness * age);
        }
        else
        {
            trimCol = trim * age;
            trimDark = trim * age * 0.72f;
        }
        plasterCol = interior * (0.8f * age);
        ceilingCol = Color.white * (0.84f * age);
        floorCol = Color.white * (0.8f * age);
        roofCol = Color.white * Mathf.Lerp(1f, 0.8f, ruin);
        timberCol = new Color(0.62f, 0.5f, 0.4f) * age;
        skirtCol = new Color(0.5f, 0.4f, 0.32f) * age;
        metalCol = new Color(0.4f, 0.42f, 0.44f) * age;
        glassCol = Color.white;
    }

    static Color32 Shade(Color32 colour, float k)
    {
        return new Color32((byte)Mathf.Clamp(colour.r * k, 0f, 255f), (byte)Mathf.Clamp(colour.g * k, 0f, 255f), (byte)Mathf.Clamp(colour.b * k, 0f, 255f), 255);
    }

    static Color32 Rgb(float r, float g, float b)
    {
        return new Color(r, g, b, 1f);
    }

    void PlanCollapse()
    {
        bool roll = rng.NextChance(Mathf.Min(1f, ruin * 1.4f));
        int cornerRoll = rng.NextInt(0, 4);
        float exRoll = rng.NextFloat(0.6f, 1f);
        float ezRoll = rng.NextFloat(0.6f, 1f);
        int floorRoll = rng.NextInt(0, 1000);
        float baseRoll = rng.NextFloat(0.5f, 1.5f);
        if (ruin <= 0f || !roll)
        {
            return;
        }

        for (int attempt = 0; attempt < 4 && !collapse; attempt++)
        {
            int corner = (cornerRoll + attempt) % 4;
            int sx = (corner & 1) == 0 ? -1 : 1;
            int sz = (corner & 2) == 0 ? -1 : 1;
            if (hasWing && sx == wingSide)
            {
                continue;
            }

            float maxX = (x1 - x0) * 0.45f;
            float maxZ = (z1 - z0) * 0.45f;
            if (hasCore)
            {
                if (sx == coreSide && sz < 0)
                {
                    continue;
                }
                if (sz < 0)
                {
                    maxX = Mathf.Min(maxX, (x1 - x0) - coreW - PartT - 2f * t - 0.4f);
                }
                else if (sx == coreSide)
                {
                    maxZ = Mathf.Min(maxZ, iz1 - (zc + Lane + 0.5f));
                }
            }

            float ex = maxX * exRoll;
            float ez = maxZ * ezRoll;
            if (ex < 1.6f || ez < 1.6f)
            {
                continue;
            }

            collapse = true;
            collapseX = sx;
            collapseZ = sz;
            collapseFloor = floors == 1 ? 0 : floors / 2 + floorRoll % (floors - floors / 2);
            collapseBase = Y(collapseFloor) + baseRoll;
            float cx = sx > 0 ? x1 : x0;
            float cz = sz > 0 ? z1 : z0;
            collapseRegion = Span(cx, cx - sx * ex, cz, cz - sz * ez);
            collapseA = Span(cx, cx - sx * ex, cz, cz - sz * ez * 0.55f);
            collapseB = Span(cx, cx - sx * ex * 0.55f, cz, cz - sz * ez);
        }
    }

    static Rect Span(float xa, float xb, float za, float zb)
    {
        return Rect.MinMaxRect(Mathf.Min(xa, xb), Mathf.Min(za, zb), Mathf.Max(xa, xb), Mathf.Max(za, zb));
    }

    bool Collapsed(int level)
    {
        return collapse && level > collapseFloor;
    }

    void SetupWalls()
    {
        front = new WallRun { Start = new Vector3(x0, 0f, z1), Axis = Vector3.right, Normal = Vector3.forward, Length = x1 - x0 };
        back = new WallRun { Start = new Vector3(x0, 0f, z0), Axis = Vector3.right, Normal = Vector3.back, Length = x1 - x0 };
        left = new WallRun { Start = new Vector3(x0, 0f, z0 + t), Axis = Vector3.forward, Normal = Vector3.left, Length = z1 - z0 - 2f * t };
        right = new WallRun { Start = new Vector3(x1, 0f, z0 + t), Axis = Vector3.forward, Normal = Vector3.right, Length = z1 - z0 - 2f * t };

        WallRun[] all = { front, back, left, right };
        for (int i = 0; i < all.Length; i++)
        {
            all[i].Openings = new List<Opening>[floors];
            for (int f = 0; f < floors; f++)
            {
                all[i].Openings[f] = new List<Opening>();
            }
        }

        if (collapse)
        {
            float top = roofY + Parapet + 0.5f;
            SetProfile(collapseZ > 0 ? front : back, collapseRegion.width, collapseX < 0, 0f, top);
            SetProfile(collapseX > 0 ? right : left, collapseRegion.height, collapseZ < 0, t, top);
        }
    }

    void AddColumns(WallRun wall)
    {
        wall.Columns.Clear();
        float spacing = Mathf.Max(winW + 1f, style.windowSpacing);
        List<Vector2> spans = new List<Vector2>();
        for (int i = 0; i < wall.Blocked.Count; i++)
        {
            if (wall.Blocked[i].z < 0f)
            {
                spans.Add(new Vector2(wall.Blocked[i].x, wall.Blocked[i].y));
            }
        }
        spans.Sort((a, b) => a.x.CompareTo(b.x));

        float cursor = 0.35f;
        for (int i = 0; i <= spans.Count; i++)
        {
            float end = i < spans.Count ? spans[i].x - 0.1f : wall.Length - 0.35f;
            float length = end - cursor;
            int count = Mathf.RoundToInt(length / spacing);
            if (count < 1 && length >= winW + 1f)
            {
                count = 1;
            }
            while (count > 0 && length / count < winW + 0.9f)
            {
                count--;
            }
            for (int k = 0; k < count; k++)
            {
                wall.Columns.Add(cursor + (k + 0.5f) * length / count);
            }
            if (i < spans.Count)
            {
                cursor = Mathf.Max(cursor, spans[i].y + 0.1f);
            }
        }
    }

    void SetProfile(WallRun wall, float extent, bool fromStart, float offset, float top)
    {
        int steps = Mathf.Clamp(Mathf.RoundToInt(extent / 1.1f), 2, 5);
        wall.CutEnds = new float[steps];
        wall.CutHeights = new float[steps];
        wall.CutFromStart = fromStart;
        wall.CutOffset = offset;
        for (int i = 0; i < steps; i++)
        {
            float jitter = i == steps - 1 ? 0f : rng.NextFloat(-0.18f, 0.18f);
            wall.CutEnds[i] = extent * (i + 1) / steps + jitter;
            float lift = i == 0 ? 0f : rng.NextFloat(-0.15f, 0.3f);
            wall.CutHeights[i] = Mathf.Min(top - 0.3f, Mathf.Lerp(collapseBase, top, (float)i / steps) + lift);
        }
    }

    float CutAt(WallRun wall, float u)
    {
        if (wall.CutEnds == null)
        {
            return float.MaxValue;
        }

        float s = (wall.CutFromStart ? u : wall.Length - u) + wall.CutOffset;
        for (int i = 0; i < wall.CutEnds.Length; i++)
        {
            if (s < wall.CutEnds[i])
            {
                return wall.CutHeights[i];
            }
        }
        return float.MaxValue;
    }

    void Block(WallRun wall, float u0, float u1, int level)
    {
        wall.Blocked.Add(new Vector3(u0, u1, level));
    }

    bool IsBlocked(WallRun wall, float centre, float halfWidth, int level)
    {
        if (centre - halfWidth < 0.3f || centre + halfWidth > wall.Length - 0.3f)
        {
            return true;
        }

        for (int i = 0; i < wall.Blocked.Count; i++)
        {
            Vector3 span = wall.Blocked[i];
            if ((span.z < 0f || Mathf.RoundToInt(span.z) == level) && centre + halfWidth > span.x && centre - halfWidth < span.y)
            {
                return true;
            }
        }
        return false;
    }

    void PlanRooms()
    {
        if (hasCore)
        {
            Block(back, coreX0 - x0 - PartT - 0.1f, coreX1 - x0 + PartT + 0.1f, -1);
            WallRun side = coreSide > 0 ? right : left;
            Block(side, 0f, zc - iz0 + PartT + 0.2f, -1);
        }

        if (hasWing)
        {
            WallRun side = wingSide > 0 ? right : left;
            Block(side, wz0 - iz0 - 0.2f, side.Length + 1f, 0);
        }

        float nearX = hasCore && coreSide < 0 ? p3x1 : ix0;
        float farX = hasCore && coreSide > 0 ? p3x0 : ix1;

        if (hallPlan)
        {
            Part p1 = new Part { AlongX = true, C = zc + PartT * 0.5f, A0 = nearX, A1 = farX };
            Part p2 = new Part { AlongX = true, C = zc + PartT * 1.5f + Corridor, A0 = ix0, A1 = ix1 };
            float frontZ0 = zc + 2f * PartT + Corridor;
            parts.Add(p1);
            parts.Add(p2);
            BlockSides(p1.C, hasCore ? -coreSide : 0);
            BlockSides(p2.C, 0);

            float backWidth = farX - nearX;
            float splitRoll = rng.NextFloat(0.42f, 0.58f);
            if (backWidth >= 6.4f)
            {
                float x = nearX + backWidth * splitRoll;
                parts.Add(new Part { AlongX = false, C = x, A0 = iz0, A1 = zc });
                Block(back, x - x0 - 0.2f, x - x0 + 0.2f, -1);
                AddRoom(nearX, x - PartT * 0.5f, iz0, zc, RoleBack, p1);
                AddRoom(x + PartT * 0.5f, farX, iz0, zc, RoleBack, p1);
            }
            else
            {
                AddRoom(nearX, farX, iz0, zc, RoleBack, p1);
            }

            float frontRoll = rng.NextFloat(0.4f, 0.6f);
            float split = float.NaN;
            if (iw >= 8.5f)
            {
                split = Mathf.Clamp(ix0 + iw * frontRoll, ix0 + 3f, ix1 - 3f);
            }

            if (!float.IsNaN(split))
            {
                parts.Add(new Part { AlongX = false, C = split, A0 = frontZ0, A1 = iz1 });
                Block(front, split - x0 - 0.2f, split - x0 + 0.2f, -1);
                AddRoom(ix0, split - PartT * 0.5f, frontZ0, iz1, RoleFront, p2);
                AddRoom(split + PartT * 0.5f, ix1, frontZ0, iz1, RoleFrontSecond, p2);
            }
            else
            {
                AddRoom(ix0, ix1, frontZ0, iz1, RoleFront, p2);
            }
            return;
        }

        float sideRoll = rng.NextFloat();
        float doorRoll = rng.NextFloat();
        bool sideChance = rng.NextChance(0.8f);
        float open0 = nearX;
        float open1 = farX;
        if (farX - nearX >= 6.2f && id >= 3.4f && sideChance)
        {
            float roomWidth = Mathf.Clamp((farX - nearX) * 0.42f, 2.7f, 3.6f);
            bool onNear = hasCore ? coreSide > 0 : sideRoll < 0.5f;
            float x = onNear ? ix0 + roomWidth + PartT * 0.5f : ix1 - roomWidth - PartT * 0.5f;
            Part p6 = new Part { AlongX = false, C = x, A0 = iz0, A1 = iz1 };
            p6.Doors.Add(Mathf.Lerp(iz0 + doorW * 0.5f + 0.4f, iz1 - doorW * 0.5f - 0.4f, doorRoll));
            parts.Add(p6);
            Block(front, x - x0 - 0.2f, x - x0 + 0.2f, -1);
            Block(back, x - x0 - 0.2f, x - x0 + 0.2f, -1);
            if (onNear)
            {
                rooms.Add(new Room { Area = Rect.MinMaxRect(ix0, iz0, x - PartT * 0.5f, iz1), Role = RoleSide });
                open0 = x + PartT * 0.5f;
            }
            else
            {
                rooms.Add(new Room { Area = Rect.MinMaxRect(x + PartT * 0.5f, iz0, ix1, iz1), Role = RoleSide });
                open1 = x - PartT * 0.5f;
            }
        }

        if (hasCore)
        {
            open0 = coreSide < 0 ? ix0 : open0;
            open1 = coreSide > 0 ? ix1 : open1;
        }
        rooms.Add(new Room { Area = Rect.MinMaxRect(open0, iz0, open1, iz1), Role = RoleOpen });
    }

    void BlockSides(float z, int onlySide)
    {
        float u = z - iz0;
        if (onlySide <= 0)
        {
            Block(left, u - 0.2f, u + 0.2f, -1);
        }
        if (onlySide >= 0)
        {
            Block(right, u - 0.2f, u + 0.2f, -1);
        }
    }

    void AddRoom(float xa, float xb, float za, float zb, int role, Part doorWall)
    {
        if (xb - xa < doorW + 0.5f)
        {
            return;
        }

        rooms.Add(new Room { Area = Rect.MinMaxRect(xa, za, xb, zb), Role = role });
        float slack = (xb - xa - doorW - 0.5f) * 0.5f;
        doorWall.Doors.Add((xa + xb) * 0.5f + slack * rng.NextFloat(-0.6f, 0.6f));
    }

    void PlaceOpenings()
    {
        AddColumns(front);
        AddColumns(back);
        AddColumns(left);
        AddColumns(right);

        float missingGlass = ruin <= 0f ? 0f : 0.3f + 0.7f * ruin;
        float boarded = 0.45f * ruin;
        float missingLeaf = ruin <= 0f ? 0.1f : 0.4f + 0.6f * ruin;

        int best = -1;
        float wanted = front.Length * rng.NextFloat(0.35f, 0.65f);
        float bestDistance = float.MaxValue;
        for (int i = 0; i < front.Columns.Count; i++)
        {
            float distance = Mathf.Abs(front.Columns[i] - wanted);
            if (!IsBlocked(front, front.Columns[i], doorW * 0.5f + 0.25f, 0) && distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        frontDoorColumn = best;
        frontDoorU = best >= 0 ? front.Columns[best] : front.Length * 0.5f;
        for (int i = 0; best < 0 && i < 60; i++)
        {
            float u = front.Length * 0.5f + (i % 2 == 0 ? 1f : -1f) * 0.2f * ((i + 1) / 2);
            if (u - doorW * 0.5f >= t + 0.3f && u + doorW * 0.5f <= front.Length - t - 0.3f && !IsBlocked(front, u, doorW * 0.5f + 0.25f, 0))
            {
                frontDoorU = u;
                break;
            }
        }
        bool frontLeaf = !rng.NextChance(missingLeaf);
        front.Openings[0].Add(new Opening { Centre = frontDoorU, Width = doorW, Bottom = 0f, Top = doorH, Kind = Kind.Door, Leaf = frontLeaf });
        if (balcony)
        {
            front.Openings[1].Add(new Opening { Centre = frontDoorU, Width = doorW, Bottom = 0f, Top = doorH, Kind = Kind.Door, Leaf = false });
        }

        bool backDoor = rng.NextChance(style.backDoorChance);
        int backColumn = rng.NextInt(0, Mathf.Max(1, back.Columns.Count));
        bool backLeaf = !rng.NextChance(missingLeaf);
        if (backDoor)
        {
            for (int i = 0; i < back.Columns.Count; i++)
            {
                float u = back.Columns[(backColumn + i) % back.Columns.Count];
                if (!IsBlocked(back, u, doorW * 0.5f + 0.25f, 0))
                {
                    back.Openings[0].Add(new Opening { Centre = u, Width = doorW, Bottom = 0f, Top = doorH, Kind = Kind.Door, Leaf = backLeaf });
                    break;
                }
            }
        }

        if (hasWing)
        {
            WallRun side = wingSide > 0 ? right : left;
            float mid = (Mathf.Max(wz0 + t, iz0) + iz1) * 0.5f - iz0;
            for (int i = 0; i < 7; i++)
            {
                float u = mid + (i % 2 == 0 ? 1f : -1f) * 0.45f * ((i + 1) / 2);
                bool inWing = u - doorW * 0.5f > wz0 + t - iz0 + 0.1f && u + doorW * 0.5f < side.Length - 0.3f;
                if (inWing && !PassageBlocked(side, u))
                {
                    side.Openings[0].Add(new Opening { Centre = u, Width = doorW, Bottom = 0f, Top = doorH, Kind = Kind.Passage });
                    break;
                }
            }
        }

        WallRun[] all = { front, back, left, right };
        for (int w = 0; w < all.Length; w++)
        {
            WallRun wall = all[w];
            for (int f = 0; f < floors; f++)
            {
                bool previousBlank = false;
                for (int c = 0; c < wall.Columns.Count; c++)
                {
                    float u = wall.Columns[c];
                    bool blank = rng.NextChance(style.blankWindowChance) && !previousBlank && wall.Columns.Count > 2;
                    previousBlank = blank;
                    float glassRoll = rng.NextFloat();
                    float boardRoll = rng.NextFloat();
                    if (blank || IsBlocked(wall, u, winW * 0.5f + 0.25f, f) || NearDoor(wall.Openings[f], u))
                    {
                        continue;
                    }

                    Glazing glazing = boardRoll < boarded * (f == 0 ? 1.4f : 0.7f) ? Glazing.Boarded : glassRoll < missingGlass ? Glazing.Open : Glazing.Glass;
                    wall.Openings[f].Add(new Opening { Centre = u, Width = winW, Bottom = sill, Top = winTop, Kind = Kind.Window, Glazing = glazing });
                }

                wall.Openings[f].Sort((a, b) => a.Centre.CompareTo(b.Centre));
                RegisterZones(wall, f);
            }
        }

        FrontDoor = front.Start + front.Axis * frontDoorU + Vector3.up * G;
        float reach = Mathf.Min(2.5f, (hallPlan ? iz1 - (zc + 2f * PartT + Corridor) : id) + t - 0.7f);
        if (hasCore && !hallPlan)
        {
            reach = Mathf.Min(reach, z1 - (zc + 0.6f));
        }
        Entry = FrontDoor - front.Normal * reach;
        blocked[0].Add(Rect.MinMaxRect(FrontDoor.x - doorW * 0.5f - 0.2f, Entry.z - 0.6f, FrontDoor.x + doorW * 0.5f + 0.2f, iz1));
    }

    bool PassageBlocked(WallRun wall, float u)
    {
        for (int i = 0; i < wall.Blocked.Count; i++)
        {
            Vector3 span = wall.Blocked[i];
            if (span.z < 0f && u + doorW * 0.5f + 0.3f > span.x && u - doorW * 0.5f - 0.3f < span.y)
            {
                return true;
            }
        }
        return false;
    }

    bool NearDoor(List<Opening> openings, float u)
    {
        for (int i = 0; i < openings.Count; i++)
        {
            if (openings[i].Kind != Kind.Window && Mathf.Abs(openings[i].Centre - u) < (openings[i].Width + winW) * 0.5f + 0.45f)
            {
                return true;
            }
        }
        return false;
    }

    Rect Inside(WallRun wall, float centre, float halfWidth, float reach)
    {
        Vector3 a = wall.Start + wall.Axis * (centre - halfWidth) - wall.Normal * t;
        Vector3 b = wall.Start + wall.Axis * (centre + halfWidth) - wall.Normal * (t + reach);
        return Span(a.x, b.x, a.z, b.z);
    }

    void RegisterZones(WallRun wall, int level)
    {
        List<Opening> openings = wall.Openings[level];
        for (int i = 0; i < openings.Count; i++)
        {
            Opening opening = openings[i];
            if (opening.Kind == Kind.Window)
            {
                windowZones[level].Add(Inside(wall, opening.Centre, opening.Width * 0.5f, 0.8f));
            }
            else
            {
                blocked[level].Add(Inside(wall, opening.Centre, opening.Width * 0.5f + 0.2f, 1.6f));
            }
        }
    }
}
