using System.Collections.Generic;
using UnityEngine;

/// <summary>The nine shipped climates. Each block sets the parameter ranges the server samples from, the ground layers, vegetation, buildings, water and sky.</summary>
public static partial class ClimateContentBuilder
{
    static List<ClimateProfile> BuildClimates()
    {
        BuildFoliageMaterials();

        // Shared materials --------------------------------------------------------------
        Material pineBark = SurfaceMat("pine_bark", new MatOptions { Colour = new Color(1.35f, 1.3f, 1.25f) });
        Material oakBark = SurfaceMat("bark_brown_02", new MatOptions { Colour = new Color(1.2f, 1.18f, 1.15f) });
        Material birchBark = SurfaceMat("Bark005", new MatOptions { Colour = new Color(1.1f, 1.1f, 1.08f) });
        Material deadBark = SurfaceMat("bark_brown_02", new MatOptions { Colour = new Color(0.62f, 0.6f, 0.58f), Variant = "Dead" });
        Material palmBark = SurfaceMat("palm_bark");
        Material palmFrond = Mat("Foliage_PalmFrond", null, null, null, null, new MatOptions
        {
            Colour = Hex("#4d7428"), DoubleSided = true, Wind = true, Translucency = 0.3f, Roughness = 0.55f
        });
        Material cactusSkin = Mat("Cactus", null, null, null, null, new MatOptions { Colour = Hex("#47663a"), Roughness = 0.5f });
        Material birchLeaves = LeafVariant("BirchLeaves", new Color(0.86f, 1f, 0.58f));
        Material jungleLeaves = LeafVariant("JungleLeaves", new Color(0.5f, 0.82f, 0.4f));
        Material willowLeaves = LeafVariant("WillowLeaves", new Color(0.74f, 0.84f, 0.48f));
        Material grass = GrassMat();

        // Trees -------------------------------------------------------------------------
        TreeRecipe pine = Tree("Pine", TreeForm.Conifer, r =>
        {
            r.variants = 4; r.height = new Vector2(13f, 21f); r.trunkRadius = 0.32f; r.taper = 0.08f; r.lean = 0.03f;
            r.crownStart = 0.32f; r.crownRadius = 3f; r.branchCount = 14; r.cardsPerBranch = 4; r.cardSize = 1.9f; r.droop = 0.35f;
            r.barkMaterial = pineBark; r.leafMaterial = frondMaterial; r.barkTile = 2f;
        });
        TreeRecipe fir = Tree("Fir", TreeForm.Conifer, r =>
        {
            r.variants = 4; r.height = new Vector2(10f, 16f); r.trunkRadius = 0.26f; r.taper = 0.1f; r.lean = 0.02f;
            r.crownStart = 0.12f; r.crownRadius = 2.7f; r.branchCount = 16; r.cardsPerBranch = 4; r.cardSize = 1.7f; r.droop = 0.45f;
            r.barkMaterial = pineBark; r.leafMaterial = frondMaterial; r.barkTile = 2f;
        });
        TreeRecipe snowFir = Tree("SnowFir", TreeForm.Conifer, r =>
        {
            r.variants = 4; r.height = new Vector2(8f, 14f); r.trunkRadius = 0.24f; r.taper = 0.1f; r.lean = 0.02f;
            r.crownStart = 0.1f; r.crownRadius = 2.4f; r.branchCount = 15; r.cardsPerBranch = 4; r.cardSize = 1.6f; r.droop = 0.55f;
            r.barkMaterial = pineBark; r.leafMaterial = frondSnowMaterial; r.barkTile = 2f;
        });
        TreeRecipe oak = Tree("Oak", TreeForm.Broadleaf, r =>
        {
            r.variants = 4; r.height = new Vector2(9f, 14f); r.trunkRadius = 0.52f; r.taper = 0.32f; r.lean = 0.06f;
            r.crownStart = 0.3f; r.crownRadius = 5f; r.branchCount = 12; r.cardsPerBranch = 16; r.cardSize = 2.6f; r.droop = 0.15f;
            r.barkMaterial = oakBark; r.leafMaterial = clusterMaterial; r.barkTile = 2f;
        });
        TreeRecipe birch = Tree("Birch", TreeForm.Broadleaf, r =>
        {
            r.variants = 4; r.height = new Vector2(12f, 18f); r.trunkRadius = 0.22f; r.taper = 0.25f; r.lean = 0.04f;
            r.crownStart = 0.36f; r.crownRadius = 3f; r.branchCount = 10; r.cardsPerBranch = 14; r.cardSize = 1.9f; r.droop = 0.3f;
            r.barkMaterial = birchBark; r.leafMaterial = birchLeaves; r.barkTile = 1.2f;
        });
        TreeRecipe jungle = Tree("JungleTree", TreeForm.Broadleaf, r =>
        {
            r.variants = 4; r.height = new Vector2(14f, 22f); r.trunkRadius = 0.45f; r.taper = 0.3f; r.lean = 0.05f;
            r.crownStart = 0.5f; r.crownRadius = 5.8f; r.branchCount = 12; r.cardsPerBranch = 18; r.cardSize = 2.9f; r.droop = 0.1f;
            r.barkMaterial = oakBark; r.leafMaterial = jungleLeaves; r.barkTile = 2f;
        });
        TreeRecipe willow = Tree("Willow", TreeForm.Broadleaf, r =>
        {
            r.variants = 4; r.height = new Vector2(9f, 13f); r.trunkRadius = 0.45f; r.taper = 0.35f; r.lean = 0.1f;
            r.crownStart = 0.35f; r.crownRadius = 4.6f; r.branchCount = 9; r.cardsPerBranch = 14; r.cardSize = 2.4f; r.droop = 0.9f;
            r.barkMaterial = oakBark; r.leafMaterial = willowLeaves; r.barkTile = 2f;
        });
        TreeRecipe dead = Tree("DeadTree", TreeForm.Dead, r =>
        {
            r.variants = 4; r.height = new Vector2(7f, 13f); r.trunkRadius = 0.3f; r.taper = 0.25f; r.lean = 0.08f;
            r.crownStart = 0.4f; r.crownRadius = 3.4f; r.branchCount = 8; r.cardsPerBranch = 0; r.cardSize = 1f; r.droop = 0.2f;
            r.barkMaterial = deadBark; r.leafMaterial = null; r.barkTile = 2f;
        });
        TreeRecipe palm = Tree("Palm", TreeForm.Palm, r =>
        {
            r.variants = 4; r.height = new Vector2(9f, 15f); r.trunkRadius = 0.2f; r.taper = 0.7f; r.lean = 0.28f;
            r.crownStart = 0.95f; r.crownRadius = 4.2f; r.branchCount = 11; r.cardsPerBranch = 7; r.cardSize = 1f; r.droop = 0.35f;
            r.barkMaterial = palmBark; r.leafMaterial = palmFrond; r.barkTile = 1.2f;
        });
        TreeRecipe cactus = Tree("Cactus", TreeForm.Cactus, r =>
        {
            r.variants = 4; r.height = new Vector2(3f, 6f); r.trunkRadius = 0.3f; r.taper = 1f; r.lean = 0.02f;
            r.crownStart = 0.4f; r.crownRadius = 1f; r.branchCount = 3; r.cardsPerBranch = 0; r.cardSize = 1f; r.droop = 0f;
            r.barkMaterial = cactusSkin; r.leafMaterial = null; r.barkTile = 1f;
        });

        // Model prefabs -----------------------------------------------------------------
        GameObject[] shrub02 = ModelPrefabs("shrub_02", true, true);
        GameObject[] shrub04 = ModelPrefabs("shrub_04", true, true);
        GameObject[] fern = ModelPrefabs("fern_02", true, true);
        GameObject[] pachira = ModelPrefabs("pachira_aquatica_01", true, true);
        GameObject[] rooibos = ModelPrefabs("wild_rooibos_bush", true, true);
        GameObject[] dryBranches = ModelPrefabs("dry_branches_medium_01", true, false);
        GameObject[] rocksMoss1 = ModelPrefabs("rock_moss_set_01", true, false);
        GameObject[] rocksMoss2 = ModelPrefabs("rock_moss_set_02", true, false);
        GameObject[] boulder = ModelPrefabs("boulder_01", false, false);
        GameObject[] rockFace1 = ModelPrefabs("rock_face_01", false, false);
        GameObject[] rockFace2 = ModelPrefabs("rock_face_02", false, false);
        GameObject[] nqBoulder = ModelPrefabs("namaqualand_boulder_04", false, false);
        GameObject[] nqCliff = ModelPrefabs("namaqualand_cliff_01", false, false);
        GameObject[] quiver = ModelPrefabs("quiver_tree_02", false, true);
        GameObject[] deadQuiver = ModelPrefabs("dead_quiver_trunk", false, false);
        GameObject[] stump = ModelPrefabs("tree_stump_01", false, false);
        GameObject[] barrier = ModelPrefabs("concrete_road_barrier_02", false, false);
        GameObject[] car = ModelPrefabs("covered_car", false, false, 0.6f);
        GameObject[] tyre = ModelPrefabs("old_tyre", false, false);
        GameObject[] barrel = ModelPrefabs("barrel_03", false, false, 0.5f);
        GameObject[] trashbag = ModelPrefabs("trashbag", false, false, 0.4f);
        GameObject[] rim = ModelPrefabs("rusted_wheel_rim_01", false, false, 0.5f);

        // Surface materials for buildings (weathered in world space so large walls do not show the texture repeat) -----
        Material plaster = SurfaceMat("plastered_wall_02", new MatOptions { Grime = 0.6f });
        Material planks = SurfaceMat("raw_plank_wall", new MatOptions { Grime = 0.35f });
        Material paintedPlanks = SurfaceMat("distressed_painted_planks", new MatOptions { Grime = 0.45f });
        Material adobe = SurfaceMat("clay_plaster", new MatOptions { Grime = 0.5f });
        Material brick = SurfaceMat("broken_brick_wall", new MatOptions { Grime = 0.55f });
        Material concrete = SurfaceMat("concrete_wall_008", new MatOptions { Grime = 0.8f });
        Material concreteFloor = SurfaceMat("concrete_wall_008", new MatOptions { Grime = 0.5f, Colour = new Color(0.72f, 0.72f, 0.72f), Variant = "Floor" });
        Material rebar = SurfaceMat("rebar_reinforced_concrete", new MatOptions { Grime = 0.65f });
        Material clayRoof = SurfaceMat("clay_roof_tiles", new MatOptions { Grime = 0.3f });
        Material greyRoof = SurfaceMat("grey_roof_tiles_02", new MatOptions { Grime = 0.3f });
        Material ironRoof = SurfaceMat("rusty_corrugated_iron", new MatOptions { Grime = 0.25f });
        Material floorPlanks = SurfaceMat("plank_flooring", new MatOptions { Grime = 0.2f });

        List<ClimateProfile> climates = new List<ClimateProfile>
        {
            BuildHillside(oak, birch, pine, shrub02, shrub04, rocksMoss2, boulder, grass, plaster, planks, clayRoof, floorPlanks),
            BuildMountains(pine, fir, shrub04, boulder, rockFace1, grass, planks, greyRoof, floorPlanks),
            BuildArctic(snowFir, dead, boulder, rockFace2, planks, greyRoof, floorPlanks),
            BuildDesert(cactus, quiver, deadQuiver, rooibos, dryBranches, nqBoulder, nqCliff, grass, adobe, floorPlanks),
            BuildForest(oak, pine, birch, dead, fern, stump, rocksMoss1, shrub02, grass, planks, plaster, greyRoof, floorPlanks),
            BuildCanyon(dead, cactus, rooibos, dryBranches, nqCliff, rockFace2, nqBoulder, grass, adobe, floorPlanks),
            BuildTropical(palm, jungle, pachira, fern, boulder, grass, paintedPlanks, ironRoof, floorPlanks),
            BuildSwamp(willow, dead, stump, fern, shrub04, rocksMoss1, grass, paintedPlanks, planks, ironRoof, floorPlanks),
            BuildCity(dead, oak, shrub02, barrier, car, barrel, tyre, trashbag, rim, grass, brick, concrete, rebar, concreteFloor)
        };
        return climates;
    }

    // ===================================================================================== Hillside

    static ClimateProfile BuildHillside(TreeRecipe oak, TreeRecipe birch, TreeRecipe pine, GameObject[] shrub02, GameObject[] shrub04,
        GameObject[] rocks, GameObject[] boulder, Material grassMat, Material plaster, Material planks, Material roof, Material floor)
    {
        const string name = "Hillside";
        return Profile(name, "hillside", "Hillside", c =>
        {
            c.description = "Rolling green hills, meadows and lakes with scattered groves and farmhouses.";
            c.uiColour = Hex("#6f9a45");
            Range(c, MapParam.NoiseScale, 100f, 150f);
            Range(c, MapParam.Octaves, 4f, 5f);
            Range(c, MapParam.Persistence, 0.3f, 0.42f);
            Range(c, MapParam.Lacunarity, 2.6f, 3.2f);
            Range(c, MapParam.HeightMultiplier, 45f, 60f);
            Range(c, MapParam.Ridgedness, 0f, 0.15f);
            Range(c, MapParam.WarpStrength, 0f, 30f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 4f, 8f);
            Range(c, MapParam.FalloffStart, 0.5f, 0.62f);
            Range(c, MapParam.PoiCount, 7f, 9f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 3f);
            Range(c, MapParam.RoadCurveJitter, 0.12f, 0.22f);
            Range(c, MapParam.PlotsPerPoi, 4f, 8f);
            Range(c, MapParam.TreeDensity, 0.7f, 1.3f);
            Range(c, MapParam.BushDensity, 0.7f, 1.3f);
            Range(c, MapParam.RockDensity, 0.7f, 1.3f);
            Range(c, MapParam.GrassDensity, 0.8f, 1.2f);
            c.heightCurve = Curve(0f, 0f, 0.12f, 0.42f, 0.62f, 0.68f, 1f, 1f);

            c.layout = Layout(name, l => { });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 2); s.floorHeight = 3f; s.gableChance = 0.85f; s.gablePitch = 0.38f;
                s.windowSpacing = 3.2f; s.ruin = 0f; s.textureScale = 2.5f;
                BuildingFinish(s, false, 0.6f, 0.4f, 0.6f, 0.6f, 0.5f, 1f, 0.1f);
                s.wallMaterials = new[] { plaster, plaster, planks }; s.floorMaterial = floor; s.roofMaterial = roof; s.rubbleMaterial = plaster;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("Grass004", 2.4f, l => { l.smoothness = 0.12f; l.slopeEnd = 26f; l.slopeBlend = 6f; l.tint = new Color(0.93f, 1f, 0.88f); l.noiseBreakup = 0.4f; }),
                    Ground("sparse_grass", 2.8f, l => { l.slopeEnd = 26f; l.patchCoverage = 0.35f; l.patchScale = 32f; l.strength = 1.2f; }),
                    Ground("forrest_ground_01", 2.8f, l => { l.slopeEnd = 22f; l.patchCoverage = 0.2f; l.patchScale = 18f; l.strength = 1.3f; }),
                    Ground("mud_forest", 2.4f, l => { l.shoreBand = 1.8f; l.strength = 2f; l.smoothness = 1.2f; }),
                    Ground("aerial_grass_rock", 16f, l => { l.slopeStart = 22f; l.slopeEnd = 36f; l.slopeBlend = 4f; l.strength = 1.3f; l.tint = new Color(0.82f, 0.84f, 0.8f); }),
                    Ground("rock_face_03", 4f, l => { l.slopeStart = 33f; l.slopeBlend = 4f; l.strength = 2f; l.noiseBreakup = 0.5f; })
                };
                s.roadLayer = 2;
                s.roadWidth = 0.8f; s.roadEdgeNoise = 0.25f; s.roadMarkings = 0.75f; s.roadRuts = 0f; s.roadVerge = 2f; s.roadVergeStrength = 0.45f;
                s.roadTint = Hex("#7a6a55"); s.roadTintStrength = 0.15f;
                s.macroScale = 160f; s.macroStrength = 0.14f; s.wetBand = 1.2f; s.wetness = 0.5f;
            });
            c.roadMaterial = RoadMat("road_damaged", 2.6f, 10f, 8f, Color.white);

            c.waterStyle = WaterStyle.Water;
            c.waterMaterial = WaterMat(name, Hex("#3d6b5e"), Hex("#0f2a33"), 4f, 0.55f, 9f, 0.35f);

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Oak", VegetationKind.Tree, 14f, 7f, p => { p.proceduralTree = oak; p.clusterScale = 110f; p.clusterCoverage = 0.45f; p.clusterSoftness = 0.18f; p.heightRange = new Vector2(0.08f, 0.78f); p.slopeRange = new Vector2(0f, 28f); p.minAboveWater = 1f; p.scaleRange = new Vector2(0.85f, 1.25f); p.sink = 0.25f; }),
                    Proto("Birch", VegetationKind.Tree, 7f, 5f, p => { p.proceduralTree = birch; p.clusterScale = 70f; p.clusterCoverage = 0.35f; p.heightRange = new Vector2(0.08f, 0.8f); p.slopeRange = new Vector2(0f, 26f); p.sink = 0.2f; }),
                    Proto("Pine", VegetationKind.Tree, 5f, 6f, p => { p.proceduralTree = pine; p.clusterScale = 90f; p.clusterCoverage = 0.25f; p.heightRange = new Vector2(0.3f, 0.95f); p.slopeRange = new Vector2(0f, 32f); p.sink = 0.2f; }),
                    Proto("Shrub", VegetationKind.Bush, 14f, 3f, p => { UsePrefabs(p, shrub02); p.clusterScale = 50f; p.clusterCoverage = 0.5f; p.slopeRange = new Vector2(0f, 30f); p.scaleRange = new Vector2(0.8f, 1.3f); p.alignToGround = 0.4f; p.sink = 0.05f; }),
                    Proto("Small Shrub", VegetationKind.Bush, 30f, 1.5f, p => { UsePrefabs(p, shrub04); p.clusterScale = 35f; p.clusterCoverage = 0.6f; p.scaleRange = new Vector2(2f, 3.2f); p.alignToGround = 0.6f; p.sink = 0.02f; p.drawDistance = 120f; }),
                    Proto("Mossy Rocks", VegetationKind.Rock, 3f, 4f, p => { UsePrefabs(p, rocks); p.clusterScale = 60f; p.clusterCoverage = 0.3f; p.slopeRange = new Vector2(0f, 40f); p.scaleRange = new Vector2(0.8f, 1.6f); p.alignToGround = 0.6f; p.sink = 0.2f; p.minAboveWater = 0f; }),
                    Proto("Boulder", VegetationKind.Rock, 1f, 8f, p => { UsePrefabs(p, boulder); p.clusterScale = 80f; p.clusterCoverage = 0.25f; p.slopeRange = new Vector2(0f, 45f); p.scaleRange = new Vector2(1.2f, 2.4f); p.alignToGround = 0.3f; p.sink = 0.3f; p.randomTilt = 12f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 4.5f, baseColour = Hex("#2b3d12"), tipColour = Hex("#8aa64a"), dryColour = Hex("#b6a865"), dryAmount = 0.25f,
                    bladeHeight = new Vector2(0.3f, 0.65f), heightRange = new Vector2(0f, 0.8f), maxSlope = 30f, patchScale = 22f, patchCoverage = 0.8f, drawDistance = 75f
                };
            });

            c.atmosphere.sunColour = Hex("#fff1dc"); c.atmosphere.sunIntensity = 1.7f; c.atmosphere.fogColour = Hex("#a9bccb");
            c.atmosphere.fogDensity = 0.0012f; c.atmosphere.contrast = 10f; c.atmosphere.saturation = 5f;
            c.atmosphere.windStrength = 0.6f;
            c.atmosphere.cloudShadows = 0.4f; c.atmosphere.cloudCover = 0.45f;
            SkyFromHdri(c.atmosphere, "kloofendal_48d_partly_cloudy_puresky", 25f, 65f);
        });
    }

    // ===================================================================================== Mountains

    static ClimateProfile BuildMountains(TreeRecipe pine, TreeRecipe fir, GameObject[] shrub04, GameObject[] boulder, GameObject[] rockFace,
        Material grassMat, Material planks, Material roof, Material floor)
    {
        const string name = "Mountains";
        return Profile(name, "mountains", "Mountains", c =>
        {
            c.description = "Steep alpine relief: pine forests in the valleys, scree and cliffs above, snow on the peaks.";
            c.uiColour = Hex("#7c8c99");
            Range(c, MapParam.NoiseScale, 164f, 220f);
            Range(c, MapParam.Octaves, 5f, 6f);
            Range(c, MapParam.Persistence, 0.42f, 0.5f);
            Range(c, MapParam.Lacunarity, 2.2f, 2.6f);
            Range(c, MapParam.HeightMultiplier, 80f, 115f);
            Range(c, MapParam.Ridgedness, 0.3f, 0.5f);
            Range(c, MapParam.WarpStrength, 35f, 80f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 2f, 7f);
            Range(c, MapParam.FalloffStart, 0.5f, 0.65f);
            Range(c, MapParam.PoiCount, 5f, 7f);
            Range(c, MapParam.ExtraRoadLinks, 0f, 2f);
            Range(c, MapParam.RoadCurveJitter, 0.1f, 0.2f);
            Range(c, MapParam.PlotsPerPoi, 3f, 6f);
            Range(c, MapParam.TreeDensity, 0.8f, 1.25f);
            Range(c, MapParam.BushDensity, 0.7f, 1.2f);
            Range(c, MapParam.RockDensity, 0.8f, 1.4f);
            Range(c, MapParam.GrassDensity, 0.7f, 1.1f);
            c.heightCurve = Curve(0f, 0f, 0.2f, 0.12f, 0.55f, 0.45f, 1f, 1f);

            c.layout = Layout(name, l => { l.maxRoadGradeDegrees = 14f; l.maxPoiSlopeDegrees = 20f; l.minPoiSpacing = 150f; l.maxPlotSlopeDegrees = 15f; });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 2); s.floorHeight = 3f; s.gableChance = 1f; s.gablePitch = 0.5f; s.windowSpacing = 3f; s.ruin = 0f; s.textureScale = 2.5f;
                BuildingFinish(s, false, 0.5f, 0.35f, 0.9f, 0f, 0.5f, 1f, 0f);
                s.wallMaterials = new[] { planks }; s.floorMaterial = floor; s.roofMaterial = roof; s.rubbleMaterial = planks;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("forrest_ground_01", 2.8f, l => { l.heightEnd = 0.42f; l.heightBlend = 0.06f; l.slopeEnd = 32f; l.tint = new Color(0.85f, 0.88f, 0.8f); }),
                    Ground("sparse_grass", 2.8f, l => { l.heightStart = 0.3f; l.heightEnd = 0.7f; l.heightBlend = 0.06f; l.slopeEnd = 28f; l.strength = 1.1f; }),
                    Ground("aerial_grass_rock", 16f, l => { l.slopeStart = 22f; l.slopeEnd = 31f; l.slopeBlend = 5f; l.strength = 1.4f; l.tint = new Color(0.82f, 0.84f, 0.8f); }),
                    Ground("quarry_wall", 9f, l => { l.slopeStart = 31f; l.slopeBlend = 5f; l.strength = 2f; l.noiseBreakup = 0.45f; l.tint = new Color(1.05f, 1.05f, 1.08f); }),
                    Ground("snow_02", 3.5f, l => { l.heightStart = 0.68f; l.heightBlend = 0.05f; l.slopeEnd = 44f; l.slopeBlend = 6f; l.strength = 2.4f; l.noiseBreakup = 0.6f; l.smoothness = 1.1f; }),
                    Ground("mud_forest", 2.4f, l => { l.shoreBand = 1.2f; l.strength = 2f; }),
                    Ground("gray_rocks", 5f, l => { l.strength = 0f; })
                };
                s.roadLayer = 6;
                s.roadWidth = 0.8f; s.roadEdgeNoise = 0.3f; s.roadMarkings = 0.7f; s.roadRuts = 0f; s.roadVerge = 2f; s.roadVergeStrength = 0.45f;
                s.macroScale = 200f; s.macroStrength = 0.16f;
            });
            c.roadMaterial = RoadMat("road_damaged", 2.6f, 10f, 8f, new Color(0.92f, 0.92f, 0.95f));

            c.waterStyle = WaterStyle.Water;
            c.waterMaterial = WaterMat(name, Hex("#3f6f78"), Hex("#0b2531"), 5f, 0.7f, 10f, 0.3f);

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Pine", VegetationKind.Tree, 60f, 4.5f, p => { p.proceduralTree = pine; p.clusterScale = 80f; p.clusterCoverage = 0.65f; p.heightRange = new Vector2(0.02f, 0.64f); p.slopeRange = new Vector2(0f, 36f); p.scaleRange = new Vector2(0.8f, 1.3f); p.sink = 0.3f; }),
                    Proto("Fir", VegetationKind.Tree, 25f, 4f, p => { p.proceduralTree = fir; p.clusterScale = 60f; p.clusterCoverage = 0.5f; p.heightRange = new Vector2(0.1f, 0.66f); p.slopeRange = new Vector2(0f, 36f); p.sink = 0.3f; }),
                    Proto("Alpine Shrub", VegetationKind.Bush, 15f, 1.5f, p => { UsePrefabs(p, shrub04); p.heightRange = new Vector2(0.3f, 0.72f); p.scaleRange = new Vector2(2f, 3.4f); p.clusterCoverage = 0.5f; p.alignToGround = 0.6f; p.drawDistance = 120f; }),
                    Proto("Boulder", VegetationKind.Rock, 3f, 6f, p => { UsePrefabs(p, boulder); p.clusterCoverage = 0.45f; p.slopeRange = new Vector2(0f, 45f); p.scaleRange = new Vector2(1.2f, 3f); p.sink = 0.35f; p.randomTilt = 15f; }),
                    Proto("Rock Face", VegetationKind.Rock, 1.2f, 12f, p => { UsePrefabs(p, rockFace); p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(18f, 55f); p.scaleRange = new Vector2(0.6f, 1.2f); p.alignToGround = 0.8f; p.sink = 1f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 3f, baseColour = Hex("#39461c"), tipColour = Hex("#9aa35a"), dryColour = Hex("#b7a774"), dryAmount = 0.35f,
                    bladeHeight = new Vector2(0.2f, 0.45f), heightRange = new Vector2(0.25f, 0.72f), maxSlope = 30f, patchScale = 18f, patchCoverage = 0.7f, drawDistance = 70f
                };
            });

            c.atmosphere.sunColour = Hex("#fff6ea"); c.atmosphere.sunIntensity = 1.7f; c.atmosphere.fogColour = Hex("#b8c8d8");
            c.atmosphere.fogDensity = 0.0009f; c.atmosphere.contrast = 12f; c.atmosphere.windStrength = 0.8f;
            c.atmosphere.cloudShadows = 0.4f; c.atmosphere.cloudCover = 0.4f;
            SkyFromHdri(c.atmosphere, "pizzo_pernice_puresky", 22f, 60f);
        });
    }

    // ===================================================================================== Arctic

    static ClimateProfile BuildArctic(TreeRecipe snowFir, TreeRecipe dead, GameObject[] boulder, GameObject[] rockFace, Material planks, Material roof, Material floor)
    {
        const string name = "Arctic";
        return Profile(name, "arctic", "Arctic", c =>
        {
            c.description = "Snowfields and frozen lakes with exposed dark rock and sparse frosted firs.";
            c.uiColour = Hex("#b9d3e6");
            Range(c, MapParam.NoiseScale, 110f, 170f);
            Range(c, MapParam.Octaves, 4f, 5f);
            Range(c, MapParam.Persistence, 0.35f, 0.45f);
            Range(c, MapParam.Lacunarity, 2.4f, 3f);
            Range(c, MapParam.HeightMultiplier, 40f, 75f);
            Range(c, MapParam.Ridgedness, 0.15f, 0.4f);
            Range(c, MapParam.WarpStrength, 15f, 45f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 4f, 9f);
            Range(c, MapParam.FalloffStart, 0.5f, 0.62f);
            Range(c, MapParam.PoiCount, 6f, 8f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 2f);
            Range(c, MapParam.RoadCurveJitter, 0.1f, 0.2f);
            Range(c, MapParam.PlotsPerPoi, 3f, 6f);
            Range(c, MapParam.TreeDensity, 0.8f, 1.3f);
            Range(c, MapParam.BushDensity, 0.5f, 1f);
            Range(c, MapParam.RockDensity, 0.8f, 1.3f);
            Range(c, MapParam.GrassDensity, 0f, 0f);
            c.heightCurve = Curve(0f, 0f, 0.15f, 0.35f, 0.6f, 0.62f, 1f, 1f);

            c.layout = Layout(name, l => { });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 1); s.gableChance = 1f; s.gablePitch = 0.55f; s.windowSpacing = 3.4f; s.ruin = 0f; s.textureScale = 2.5f;
                BuildingFinish(s, false, 0.4f, 0f, 1f, 0f, 0.3f, 1f, 0f);
                s.wallMaterials = new[] { planks }; s.floorMaterial = floor; s.roofMaterial = roof; s.rubbleMaterial = planks;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("snow_02", 3.5f, l => { l.slopeEnd = 38f; l.slopeBlend = 6f; l.smoothness = 1.15f; l.noiseBreakup = 0.5f; }),
                    Ground("snow_03", 3f, l => { l.slopeEnd = 34f; l.patchCoverage = 0.25f; l.patchScale = 35f; l.strength = 1.3f; }),
                    Ground("quarry_wall", 7f, l => { l.tint = new Color(0.86f, 0.9f, 0.98f); l.slopeStart = 32f; l.slopeBlend = 5f; l.strength = 2f; l.noiseBreakup = 0.5f; }),
                    Ground("Ice002", 3.5f, l => { l.shoreBand = 1f; l.strength = 2f; l.smoothness = 1.3f; })
                };
                s.roadLayer = 1;
                s.roadWidth = 0.6f; s.roadEdgeNoise = 0.45f; s.roadMarkings = 0f; s.roadRuts = 0.55f; s.roadVerge = 2.5f; s.roadVergeStrength = 0.25f;
                s.macroScale = 180f; s.macroStrength = 0.08f; s.wetBand = 0.6f; s.wetness = 0.2f;
            });
            c.roadMaterial = RoadMat("snow_03", 3f, 10f, 8f, Color.white);

            c.waterStyle = WaterStyle.Ice;
            c.waterMaterial = GroundMat("Ice002", new MatOptions { Tiling = new Vector2(20f / 3.5f, 20f / 3.5f), Colour = new Color(0.85f, 0.93f, 1f), Roughness = 0.15f });

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Frosted Fir", VegetationKind.Tree, 24f, 4.5f, p => { p.proceduralTree = snowFir; p.clusterScale = 90f; p.clusterCoverage = 0.5f; p.heightRange = new Vector2(0.05f, 0.72f); p.slopeRange = new Vector2(0f, 32f); p.sink = 0.3f; }),
                    Proto("Dead Tree", VegetationKind.Tree, 3f, 8f, p => { p.proceduralTree = dead; p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(0f, 30f); p.sink = 0.2f; }),
                    Proto("Boulder", VegetationKind.Rock, 2f, 7f, p => { UsePrefabs(p, boulder); p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(0f, 45f); p.scaleRange = new Vector2(1.2f, 2.6f); p.sink = 0.4f; p.randomTilt = 15f; p.minAboveWater = 0f; }),
                    Proto("Rock Outcrop", VegetationKind.Rock, 1f, 12f, p => { UsePrefabs(p, rockFace); p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(15f, 50f); p.scaleRange = new Vector2(0.7f, 1.3f); p.alignToGround = 0.7f; p.sink = 0.8f; })
                };
                v.grass = new GrassSettings { enabled = false };
            });

            c.atmosphere.sunColour = Hex("#f2f6ff"); c.atmosphere.sunIntensity = 1.1f; c.atmosphere.postExposure = -0.2f; c.atmosphere.ambientIntensity = 1.2f;
            c.atmosphere.fogColour = Hex("#d7e0e8"); c.atmosphere.fogDensity = 0.0016f; c.atmosphere.saturation = -10f; c.atmosphere.temperature = -8f;
            c.atmosphere.windStrength = 0.9f;
            c.atmosphere.cloudShadows = 0f; c.atmosphere.cloudCover = 0.45f;
            SkyFromHdri(c.atmosphere, "snow_field_puresky", 18f, 55f);
        });
    }

    // ===================================================================================== Desert

    static ClimateProfile BuildDesert(TreeRecipe cactus, GameObject[] quiver, GameObject[] deadQuiver, GameObject[] rooibos, GameObject[] branches,
        GameObject[] boulder, GameObject[] cliff, Material grassMat, Material adobe, Material floor)
    {
        const string name = "Desert";
        return Profile(name, "desert", "Desert", c =>
        {
            c.description = "Sand dunes and cracked flats with rocky outcrops, cacti, quiver trees and adobe ruins.";
            c.uiColour = Hex("#d2b37a");
            Range(c, MapParam.NoiseScale, 80f, 140f);
            Range(c, MapParam.Octaves, 3f, 4f);
            Range(c, MapParam.Persistence, 0.35f, 0.45f);
            Range(c, MapParam.Lacunarity, 2f, 2.6f);
            Range(c, MapParam.HeightMultiplier, 25f, 45f);
            Range(c, MapParam.Ridgedness, 0.55f, 0.85f);
            Range(c, MapParam.WarpStrength, 30f, 90f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 0f, 0f);
            Range(c, MapParam.FalloffStart, 0.55f, 0.7f);
            Range(c, MapParam.PoiCount, 6f, 8f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 3f);
            Range(c, MapParam.RoadCurveJitter, 0.12f, 0.25f);
            Range(c, MapParam.PlotsPerPoi, 4f, 8f);
            Range(c, MapParam.TreeDensity, 0.7f, 1.3f);
            Range(c, MapParam.BushDensity, 0.7f, 1.3f);
            Range(c, MapParam.RockDensity, 0.8f, 1.4f);
            Range(c, MapParam.GrassDensity, 0.5f, 1f);
            c.heightCurve = Curve(0f, 0f, 0.3f, 0.25f, 0.7f, 0.7f, 1f, 1f);

            c.layout = Layout(name, l => { l.minPoiHeight = 0f; });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 2); s.gableChance = 0f; s.windowSpacing = 3.4f; s.windowSize = new Vector2(1f, 1.1f); s.windowSill = 1.1f;
                s.ruin = 0.1f; s.rubblePerFloor = 4; s.textureScale = 2.5f;
                BuildingFinish(s, true, 0.5f, 0.3f, 0f, 0.8f, 0.15f, 0.9f, 0.15f);
                s.wallMaterials = new[] { adobe }; s.floorMaterial = floor; s.roofMaterial = adobe; s.rubbleMaterial = adobe;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("Ground093C", 4f, l => { l.smoothness = 0.3f; l.slopeEnd = 34f; l.slopeBlend = 6f; l.noiseBreakup = 0.45f; }),
                    Ground("dry_ground_01", 5f, l => { l.heightEnd = 0.22f; l.heightBlend = 0.05f; l.slopeEnd = 18f; l.strength = 1.3f; }),
                    Ground("rock_boulder_cracked", 3.5f, l => { l.slopeStart = 30f; l.slopeBlend = 5f; l.strength = 2f; l.tint = new Color(1.05f, 0.95f, 0.85f); })
                };
                s.roadLayer = 1;
                s.roadWidth = 0.6f; s.roadEdgeNoise = 0.45f; s.roadMarkings = 0f; s.roadRuts = 0.8f; s.roadVerge = 2.5f; s.roadVergeStrength = 0.45f;
                s.macroScale = 220f; s.macroStrength = 0.12f;
            });
            c.roadMaterial = RoadMat("dry_ground_01", 5f, 10f, 8f, new Color(0.95f, 0.9f, 0.85f));
            c.waterStyle = WaterStyle.None;

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Quiver Tree", VegetationKind.Tree, 1.5f, 8f, p => { UsePrefabs(p, quiver); p.clusterCoverage = 0.5f; p.slopeRange = new Vector2(0f, 28f); p.scaleRange = new Vector2(1.6f, 2.6f); p.colliderRadius = 0.25f; p.drawDistance = 500f; }),
                    Proto("Dead Quiver", VegetationKind.Tree, 1f, 8f, p => { UsePrefabs(p, deadQuiver); p.clusterCoverage = 0.5f; p.scaleRange = new Vector2(1.4f, 2.2f); p.colliderRadius = 0.18f; p.drawDistance = 450f; }),
                    Proto("Cactus", VegetationKind.Tree, 2.5f, 6f, p => { p.proceduralTree = cactus; p.clusterCoverage = 0.55f; p.slopeRange = new Vector2(0f, 25f); p.scaleRange = new Vector2(0.8f, 1.2f); p.sink = 0.1f; }),
                    Proto("Rooibos", VegetationKind.Bush, 8f, 2f, p => { UsePrefabs(p, rooibos); p.clusterCoverage = 0.5f; p.slopeRange = new Vector2(0f, 30f); p.scaleRange = new Vector2(1.6f, 2.6f); p.alignToGround = 0.5f; p.drawDistance = 160f; }),
                    Proto("Dry Branches", VegetationKind.Bush, 3f, 3f, p => { UsePrefabs(p, branches); p.clusterCoverage = 0.4f; p.scaleRange = new Vector2(0.9f, 1.5f); p.alignToGround = 0.8f; p.drawDistance = 120f; }),
                    Proto("Boulder", VegetationKind.Rock, 2.5f, 6f, p => { UsePrefabs(p, boulder); p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(0f, 40f); p.scaleRange = new Vector2(0.8f, 1.8f); p.sink = 0.3f; p.randomTilt = 10f; }),
                    Proto("Outcrop", VegetationKind.Rock, 0.4f, 18f, p => { UsePrefabs(p, cliff); p.clusterCoverage = 0.35f; p.slopeRange = new Vector2(8f, 45f); p.scaleRange = new Vector2(0.7f, 1.2f); p.alignToGround = 0.5f; p.sink = 0.8f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 0.8f, baseColour = Hex("#6d5c35"), tipColour = Hex("#c9b278"), dryColour = Hex("#d8c48d"), dryAmount = 0.6f,
                    bladeHeight = new Vector2(0.15f, 0.35f), heightRange = new Vector2(0f, 0.45f), maxSlope = 26f, patchScale = 12f, patchCoverage = 0.35f, drawDistance = 60f
                };
            });

            c.atmosphere.sunColour = Hex("#fff0d6"); c.atmosphere.sunIntensity = 1.45f; c.atmosphere.postExposure = -0.25f; c.atmosphere.fogColour = Hex("#e3d3b8");
            c.atmosphere.fogDensity = 0.0011f; c.atmosphere.temperature = 8f; c.atmosphere.contrast = 10f; c.atmosphere.saturation = 5f; c.atmosphere.windStrength = 0.4f;
            c.atmosphere.cloudShadows = 0.2f; c.atmosphere.cloudCover = 0.3f;
            SkyFromHdri(c.atmosphere, "qwantani_noon_puresky", 35f, 70f);
        });
    }

    // ===================================================================================== Forest

    static ClimateProfile BuildForest(TreeRecipe oak, TreeRecipe pine, TreeRecipe birch, TreeRecipe dead, GameObject[] fern, GameObject[] stump,
        GameObject[] rocks, GameObject[] shrub02, Material grassMat, Material planks, Material plaster, Material roof, Material floor)
    {
        const string name = "Forest";
        return Profile(name, "forest", "Forest", c =>
        {
            c.description = "Dense temperate woodland on low hills, ferns and mossy rocks, misty light.";
            c.uiColour = Hex("#3f6a3a");
            Range(c, MapParam.NoiseScale, 100f, 150f);
            Range(c, MapParam.Octaves, 4f, 5f);
            Range(c, MapParam.Persistence, 0.35f, 0.45f);
            Range(c, MapParam.Lacunarity, 2.4f, 3f);
            Range(c, MapParam.HeightMultiplier, 40f, 62f);
            Range(c, MapParam.Ridgedness, 0f, 0.2f);
            Range(c, MapParam.WarpStrength, 10f, 40f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 3f, 7f);
            Range(c, MapParam.FalloffStart, 0.5f, 0.62f);
            Range(c, MapParam.PoiCount, 6f, 8f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 3f);
            Range(c, MapParam.RoadCurveJitter, 0.15f, 0.25f);
            Range(c, MapParam.PlotsPerPoi, 3f, 6f);
            Range(c, MapParam.TreeDensity, 0.85f, 1.3f);
            Range(c, MapParam.BushDensity, 0.8f, 1.3f);
            Range(c, MapParam.RockDensity, 0.8f, 1.2f);
            Range(c, MapParam.GrassDensity, 0.6f, 1f);
            c.heightCurve = Curve(0f, 0f, 0.12f, 0.4f, 0.62f, 0.66f, 1f, 1f);

            c.layout = Layout(name, l => { });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 2); s.gableChance = 0.9f; s.gablePitch = 0.45f; s.windowSpacing = 3.2f; s.ruin = 0f; s.textureScale = 2.5f;
                BuildingFinish(s, false, 0.6f, 0.3f, 0.8f, 0f, 0.4f, 1f, 0f);
                s.wallMaterials = new[] { planks, planks, plaster }; s.floorMaterial = floor; s.roofMaterial = roof; s.rubbleMaterial = planks;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("forrest_ground_01", 2.8f, l => { l.slopeEnd = 32f; l.slopeBlend = 6f; l.noiseBreakup = 0.4f; }),
                    Ground("forest_leaves_02", 3.6f, l => { l.slopeEnd = 30f; l.patchCoverage = 0.25f; l.patchScale = 28f; l.strength = 1.2f; }),
                    Ground("brown_mud_leaves_01", 2.6f, l => { l.slopeEnd = 30f; l.patchCoverage = 0.4f; l.patchScale = 34f; l.strength = 1.2f; l.noiseBreakup = 0.35f; }),
                    Ground("mud_forest", 2.4f, l => { l.shoreBand = 1.8f; l.strength = 2f; l.smoothness = 1.2f; }),
                    Ground("mossy_rock", 4f, l => { l.slopeStart = 30f; l.slopeBlend = 5f; l.strength = 2f; l.noiseBreakup = 0.5f; })
                };
                s.roadLayer = 3;
                s.roadWidth = 0.6f; s.roadEdgeNoise = 0.45f; s.roadMarkings = 0f; s.roadRuts = 0.85f; s.roadVerge = 2.5f; s.roadVergeStrength = 0.5f;
                s.macroScale = 150f; s.macroStrength = 0.12f;
            });
            c.roadMaterial = RoadMat("mud_forest", 2.4f, 10f, 8f, new Color(0.95f, 0.95f, 0.9f));

            c.waterStyle = WaterStyle.Water;
            c.waterMaterial = WaterMat(name, Hex("#3a4f37"), Hex("#10201a"), 3f, 0.4f, 8f, 0.3f);

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Oak", VegetationKind.Tree, 30f, 6f, p => { p.proceduralTree = oak; p.clusterScale = 120f; p.clusterCoverage = 0.75f; p.heightRange = new Vector2(0.05f, 0.85f); p.slopeRange = new Vector2(0f, 32f); p.sink = 0.25f; }),
                    Proto("Pine", VegetationKind.Tree, 18f, 5f, p => { p.proceduralTree = pine; p.clusterScale = 90f; p.clusterCoverage = 0.6f; p.heightRange = new Vector2(0.15f, 1f); p.slopeRange = new Vector2(0f, 35f); p.sink = 0.25f; }),
                    Proto("Birch", VegetationKind.Tree, 10f, 4.5f, p => { p.proceduralTree = birch; p.clusterScale = 60f; p.clusterCoverage = 0.45f; p.slopeRange = new Vector2(0f, 30f); p.sink = 0.2f; }),
                    Proto("Dead Tree", VegetationKind.Tree, 2.5f, 8f, p => { p.proceduralTree = dead; p.clusterCoverage = 0.8f; p.sink = 0.2f; }),
                    Proto("Fern", VegetationKind.Bush, 60f, 1.2f, p => { UsePrefabs(p, fern); p.clusterScale = 30f; p.clusterCoverage = 0.6f; p.slopeRange = new Vector2(0f, 35f); p.scaleRange = new Vector2(0.8f, 1.4f); p.alignToGround = 0.5f; p.drawDistance = 110f; p.castShadows = false; }),
                    Proto("Shrub", VegetationKind.Bush, 10f, 3f, p => { UsePrefabs(p, shrub02); p.clusterCoverage = 0.5f; p.scaleRange = new Vector2(0.9f, 1.4f); p.alignToGround = 0.4f; }),
                    Proto("Stump", VegetationKind.Rock, 3f, 4f, p => { UsePrefabs(p, stump); p.clusterCoverage = 0.6f; p.scaleRange = new Vector2(0.8f, 1.3f); p.alignToGround = 0.7f; p.sink = 0.1f; }),
                    Proto("Mossy Rocks", VegetationKind.Rock, 5f, 4f, p => { UsePrefabs(p, rocks); p.clusterCoverage = 0.45f; p.slopeRange = new Vector2(0f, 45f); p.scaleRange = new Vector2(0.8f, 1.8f); p.alignToGround = 0.6f; p.sink = 0.25f; p.minAboveWater = 0f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 2.5f, baseColour = Hex("#23331a"), tipColour = Hex("#6e8b3d"), dryColour = Hex("#8f8550"), dryAmount = 0.2f,
                    bladeHeight = new Vector2(0.25f, 0.5f), heightRange = new Vector2(0f, 0.85f), maxSlope = 30f, patchScale = 16f, patchCoverage = 0.55f, drawDistance = 65f
                };
            });

            c.atmosphere.sunColour = Hex("#ffefd6"); c.atmosphere.sunIntensity = 1.4f; c.atmosphere.ambientIntensity = 1.1f; c.atmosphere.fogColour = Hex("#9fae9e");
            c.atmosphere.fogDensity = 0.0024f; c.atmosphere.contrast = 8f; c.atmosphere.saturation = -5f; c.atmosphere.windStrength = 0.5f;
            c.atmosphere.cloudShadows = 0.3f; c.atmosphere.cloudCover = 0.5f;
            SkyFromHdri(c.atmosphere, "kloofendal_28d_misty_puresky", 22f, 60f);
        });
    }

    // ===================================================================================== Canyon

    static ClimateProfile BuildCanyon(TreeRecipe dead, TreeRecipe cactus, GameObject[] rooibos, GameObject[] branches, GameObject[] cliff,
        GameObject[] rockFace, GameObject[] boulder, Material grassMat, Material adobe, Material floor)
    {
        const string name = "Canyon";
        return Profile(name, "canyon", "Canyon", c =>
        {
            c.description = "Layered red sandstone mesas, terraced cliffs and dry washes under a low warm sun.";
            c.uiColour = Hex("#b5603a");
            Range(c, MapParam.NoiseScale, 120f, 180f);
            Range(c, MapParam.Octaves, 4f, 5f);
            Range(c, MapParam.Persistence, 0.38f, 0.48f);
            Range(c, MapParam.Lacunarity, 2.2f, 2.8f);
            Range(c, MapParam.HeightMultiplier, 60f, 100f);
            Range(c, MapParam.Ridgedness, 0.1f, 0.3f);
            Range(c, MapParam.WarpStrength, 20f, 60f);
            Range(c, MapParam.TerraceSteps, 3f, 6f);
            Range(c, MapParam.TerraceStrength, 0.6f, 0.88f);
            Range(c, MapParam.SeaLevel, 0f, 0f);
            Range(c, MapParam.FalloffStart, 0.55f, 0.68f);
            Range(c, MapParam.PoiCount, 5f, 7f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 2f);
            Range(c, MapParam.RoadCurveJitter, 0.1f, 0.2f);
            Range(c, MapParam.PlotsPerPoi, 3f, 6f);
            Range(c, MapParam.TreeDensity, 0.6f, 1.2f);
            Range(c, MapParam.BushDensity, 0.7f, 1.3f);
            Range(c, MapParam.RockDensity, 0.8f, 1.4f);
            Range(c, MapParam.GrassDensity, 0.4f, 0.9f);
            c.heightCurve = Curve(0f, 0f, 0.5f, 0.45f, 1f, 1f);

            c.layout = Layout(name, l => { l.maxPoiSlopeDegrees = 16f; l.maxRoadGradeDegrees = 14f; l.minPoiHeight = 0f; });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 2); s.gableChance = 0f; s.windowSize = new Vector2(1f, 1.1f); s.windowSill = 1.1f; s.ruin = 0.15f; s.rubblePerFloor = 5; s.textureScale = 2.5f;
                BuildingFinish(s, true, 0.5f, 0.3f, 0f, 0.8f, 0.15f, 0.9f, 0.1f);
                s.wallMaterials = new[] { adobe }; s.floorMaterial = floor; s.roofMaterial = adobe; s.rubbleMaterial = adobe;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("red_sand", 4f, l => { l.slopeEnd = 20f; l.slopeBlend = 5f; l.noiseBreakup = 0.4f; l.smoothness = 0.5f; }),
                    Ground("red_mud_stones", 2.8f, l => { l.slopeStart = 10f; l.slopeEnd = 32f; l.slopeBlend = 5f; l.strength = 1.1f; }),
                    Ground("dry_ground_01", 5f, l => { l.slopeEnd = 18f; l.patchCoverage = 0.2f; l.patchScale = 40f; l.strength = 1.2f; l.tint = new Color(1f, 0.85f, 0.75f); }),
                    Ground("rock_boulder_cracked", 3.5f, l => { l.slopeStart = 24f; l.slopeEnd = 40f; l.slopeBlend = 4f; l.strength = 1.5f; l.tint = new Color(1.05f, 0.82f, 0.7f); }),
                    Ground("cliff_side", 7f, l => { l.slopeStart = 32f; l.slopeBlend = 4f; l.strength = 2.2f; l.noiseBreakup = 0.3f; })
                };
                s.roadLayer = 1;
                s.roadWidth = 0.6f; s.roadEdgeNoise = 0.45f; s.roadMarkings = 0f; s.roadRuts = 0.8f; s.roadVerge = 2.5f; s.roadVergeStrength = 0.45f;
                s.macroScale = 200f; s.macroStrength = 0.14f;
            });
            c.roadMaterial = RoadMat("dry_ground_01", 5f, 10f, 8f, new Color(1f, 0.88f, 0.8f));
            c.waterStyle = WaterStyle.None;

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Dead Tree", VegetationKind.Tree, 1.2f, 10f, p => { p.proceduralTree = dead; p.clusterCoverage = 0.5f; p.slopeRange = new Vector2(0f, 25f); p.sink = 0.2f; }),
                    Proto("Cactus", VegetationKind.Tree, 1.5f, 6f, p => { p.proceduralTree = cactus; p.clusterCoverage = 0.45f; p.slopeRange = new Vector2(0f, 22f); p.sink = 0.1f; }),
                    Proto("Rooibos", VegetationKind.Bush, 6f, 2f, p => { UsePrefabs(p, rooibos); p.clusterCoverage = 0.5f; p.slopeRange = new Vector2(0f, 28f); p.scaleRange = new Vector2(1f, 1.8f); p.alignToGround = 0.5f; p.drawDistance = 160f; }),
                    Proto("Dry Branches", VegetationKind.Bush, 3f, 3f, p => { UsePrefabs(p, branches); p.clusterCoverage = 0.4f; p.scaleRange = new Vector2(0.9f, 1.5f); p.alignToGround = 0.8f; p.drawDistance = 120f; }),
                    Proto("Cliff Boulders", VegetationKind.Rock, 1f, 16f, p => { UsePrefabs(p, cliff); p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(10f, 50f); p.scaleRange = new Vector2(0.7f, 1.3f); p.alignToGround = 0.5f; p.sink = 0.8f; }),
                    Proto("Sandstone Face", VegetationKind.Rock, 1.5f, 10f, p => { UsePrefabs(p, rockFace); p.clusterCoverage = 0.4f; p.slopeRange = new Vector2(20f, 60f); p.scaleRange = new Vector2(0.8f, 1.5f); p.alignToGround = 0.8f; p.sink = 0.8f; }),
                    Proto("Boulder", VegetationKind.Rock, 2f, 6f, p => { UsePrefabs(p, boulder); p.clusterCoverage = 0.4f; p.scaleRange = new Vector2(0.8f, 1.6f); p.sink = 0.3f; p.randomTilt = 10f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 0.6f, baseColour = Hex("#6a5232"), tipColour = Hex("#c2a26b"), dryColour = Hex("#d0b484"), dryAmount = 0.6f,
                    bladeHeight = new Vector2(0.15f, 0.35f), heightRange = new Vector2(0f, 1f), maxSlope = 20f, patchScale = 12f, patchCoverage = 0.3f, drawDistance = 55f
                };
            });

            c.atmosphere.sunColour = Hex("#ffd9a8"); c.atmosphere.sunIntensity = 1.6f; c.atmosphere.fogColour = Hex("#d9b394");
            c.atmosphere.fogDensity = 0.0013f; c.atmosphere.temperature = 12f; c.atmosphere.contrast = 12f; c.atmosphere.saturation = 8f; c.atmosphere.windStrength = 0.45f;
            c.atmosphere.cloudShadows = 0.25f; c.atmosphere.cloudCover = 0.35f;
            SkyFromHdri(c.atmosphere, "lonely_road_afternoon_puresky", 18f, 45f);
        });
    }

    // ===================================================================================== Tropical

    static ClimateProfile BuildTropical(TreeRecipe palm, TreeRecipe jungle, GameObject[] pachira, GameObject[] fern, GameObject[] boulder,
        Material grassMat, Material walls, Material roof, Material floor)
    {
        const string name = "Tropical";
        return Profile(name, "tropical", "Tropical Island", c =>
        {
            c.description = "A jungle island ringed by beaches and turquoise water, with palms along the shore.";
            c.uiColour = Hex("#2fb2a0");
            Range(c, MapParam.NoiseScale, 90f, 140f);
            Range(c, MapParam.Octaves, 4f, 5f);
            Range(c, MapParam.Persistence, 0.35f, 0.45f);
            Range(c, MapParam.Lacunarity, 2.4f, 3f);
            Range(c, MapParam.HeightMultiplier, 45f, 70f);
            Range(c, MapParam.Ridgedness, 0f, 0.25f);
            Range(c, MapParam.WarpStrength, 10f, 40f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 6f, 10f);
            Range(c, MapParam.FalloffStart, 0.45f, 0.6f);
            Range(c, MapParam.PoiCount, 5f, 7f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 2f);
            Range(c, MapParam.RoadCurveJitter, 0.15f, 0.25f);
            Range(c, MapParam.PlotsPerPoi, 3f, 6f);
            Range(c, MapParam.TreeDensity, 0.9f, 1.3f);
            Range(c, MapParam.BushDensity, 0.8f, 1.3f);
            Range(c, MapParam.RockDensity, 0.6f, 1.1f);
            Range(c, MapParam.GrassDensity, 0.8f, 1.2f);
            c.heightCurve = Curve(0f, 0f, 0.25f, 0.3f, 0.6f, 0.6f, 1f, 1f);

            c.layout = Layout(name, l => { l.shoreClearance = 2f; l.edgeInset = 160f; });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 1); s.gableChance = 0.7f; s.gablePitch = 0.3f; s.windowSpacing = 3f; s.ruin = 0f; s.textureScale = 2.5f;
                BuildingFinish(s, false, 0.6f, 0f, 0f, 0.3f, 0.6f, 1f, 0.1f);
                s.wallMaterials = new[] { walls }; s.floorMaterial = floor; s.roofMaterial = roof; s.rubbleMaterial = walls;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("brown_mud_leaves_01", 2.4f, l => { l.slopeEnd = 32f; l.slopeBlend = 6f; l.noiseBreakup = 0.4f; }),
                    Ground("Grass004", 2.4f, l => { l.smoothness = 0.12f; l.slopeEnd = 28f; l.patchCoverage = 0.45f; l.patchScale = 30f; l.strength = 1.2f; l.tint = new Color(0.82f, 1.05f, 0.75f); }),
                    Ground("Ground080", 3f, l => { l.smoothness = 0.3f; l.shoreBand = 3.5f; l.strength = 2.2f; l.noiseBreakup = 0.5f; }),
                    Ground("damp_beach_sand", 2.5f, l => { l.shoreBand = 1.1f; l.strength = 3f; l.smoothness = 1.3f; }),
                    Ground("seaside_rock", 4f, l => { l.slopeStart = 30f; l.slopeBlend = 5f; l.strength = 2f; })
                };
                s.roadLayer = 2;
                s.roadWidth = 0.6f; s.roadEdgeNoise = 0.45f; s.roadMarkings = 0f; s.roadRuts = 0.75f; s.roadVerge = 2.5f; s.roadVergeStrength = 0.4f;
                s.macroScale = 150f; s.macroStrength = 0.12f; s.wetBand = 0.8f; s.wetness = 0.4f;
            });
            c.roadMaterial = RoadMat("damp_beach_sand", 2.5f, 10f, 8f, new Color(1f, 0.97f, 0.9f));

            c.waterStyle = WaterStyle.Water;
            c.waterMaterial = WaterMat(name, Hex("#2fb2b0"), Hex("#075a78"), 6f, 0.85f, 11f, 0.3f);

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Palm", VegetationKind.Tree, 12f, 5f, p => { p.proceduralTree = palm; p.clusterScale = 60f; p.clusterCoverage = 0.7f; p.heightRange = new Vector2(0f, 0.45f); p.slopeRange = new Vector2(0f, 28f); p.minAboveWater = 0.6f; p.sink = 0.2f; }),
                    Proto("Jungle Tree", VegetationKind.Tree, 16f, 6f, p => { p.proceduralTree = jungle; p.clusterScale = 100f; p.clusterCoverage = 0.7f; p.heightRange = new Vector2(0.15f, 0.9f); p.slopeRange = new Vector2(0f, 32f); p.minAboveWater = 2f; p.sink = 0.3f; }),
                    Proto("Pachira", VegetationKind.Bush, 10f, 3f, p => { UsePrefabs(p, pachira); p.clusterCoverage = 0.55f; p.heightRange = new Vector2(0.1f, 0.85f); p.slopeRange = new Vector2(0f, 30f); p.scaleRange = new Vector2(0.9f, 1.4f); p.minAboveWater = 1.5f; }),
                    Proto("Fern", VegetationKind.Bush, 35f, 1.2f, p => { UsePrefabs(p, fern); p.clusterScale = 30f; p.clusterCoverage = 0.6f; p.heightRange = new Vector2(0.12f, 0.9f); p.scaleRange = new Vector2(1f, 1.6f); p.alignToGround = 0.5f; p.drawDistance = 110f; p.castShadows = false; p.minAboveWater = 2f; }),
                    Proto("Boulder", VegetationKind.Rock, 1.5f, 7f, p => { UsePrefabs(p, boulder); p.clusterCoverage = 0.35f; p.scaleRange = new Vector2(1f, 2.2f); p.sink = 0.35f; p.randomTilt = 12f; p.minAboveWater = 0f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 3.5f, baseColour = Hex("#2a4413"), tipColour = Hex("#8fb34a"), dryColour = Hex("#a8a35a"), dryAmount = 0.15f,
                    bladeHeight = new Vector2(0.3f, 0.6f), heightRange = new Vector2(0.12f, 0.85f), maxSlope = 30f, minAboveWater = 2f, patchScale = 20f, patchCoverage = 0.7f, drawDistance = 70f
                };
            });

            c.atmosphere.sunColour = Hex("#fff3dd"); c.atmosphere.sunIntensity = 1.7f; c.atmosphere.fogColour = Hex("#bcd8e6");
            c.atmosphere.fogDensity = 0.0011f; c.atmosphere.saturation = 12f; c.atmosphere.contrast = 8f; c.atmosphere.windStrength = 0.7f;
            c.atmosphere.cloudShadows = 0.35f; c.atmosphere.cloudCover = 0.45f;
            SkyFromHdri(c.atmosphere, "kloofendal_38d_partly_cloudy_puresky", 30f, 70f);
        });
    }

    // ===================================================================================== Swamp

    static ClimateProfile BuildSwamp(TreeRecipe willow, TreeRecipe dead, GameObject[] stump, GameObject[] fern, GameObject[] shrub04, GameObject[] rocks,
        Material grassMat, Material walls, Material planks, Material roof, Material floor)
    {
        const string name = "Swamp";
        return Profile(name, "swamp", "Swamp", c =>
        {
            c.description = "Low wetland of murky channels, mud banks, drowned trees and stilted shacks under heavy overcast.";
            c.uiColour = Hex("#556b3a");
            Range(c, MapParam.NoiseScale, 60f, 110f);
            Range(c, MapParam.Octaves, 5f, 5f);
            Range(c, MapParam.Persistence, 0.45f, 0.55f);
            Range(c, MapParam.Lacunarity, 2.2f, 2.8f);
            Range(c, MapParam.HeightMultiplier, 22f, 34f);
            Range(c, MapParam.Ridgedness, 0f, 0f);
            Range(c, MapParam.WarpStrength, 20f, 50f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 1.5f, 3.2f);
            Range(c, MapParam.FalloffStart, 0.6f, 0.72f);
            Range(c, MapParam.PoiCount, 6f, 8f);
            Range(c, MapParam.ExtraRoadLinks, 1f, 3f);
            Range(c, MapParam.RoadCurveJitter, 0.15f, 0.25f);
            Range(c, MapParam.PlotsPerPoi, 3f, 5f);
            Range(c, MapParam.TreeDensity, 1f, 1.4f);
            Range(c, MapParam.BushDensity, 1f, 1.4f);
            Range(c, MapParam.RockDensity, 0.5f, 1f);
            Range(c, MapParam.GrassDensity, 1f, 1.3f);
            c.heightCurve = Curve(0f, 0f, 0.5f, 0.42f, 1f, 1f);

            c.layout = Layout(name, l => { l.shoreClearance = 0.8f; l.bridgeDeckClearance = 1.5f; l.minPoiHeight = 0f; l.minPoiSpacing = 140f; });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(1, 1); s.gableChance = 0.5f; s.gablePitch = 0.3f; s.windowSpacing = 3f; s.ruin = 0.3f; s.rubblePerFloor = 4; s.textureScale = 2.5f;
                BuildingFinish(s, false, 0.4f, 0f, 0.3f, 0.3f, 0.4f, 0.8f, 0f);
                s.wallMaterials = new[] { walls, planks }; s.floorMaterial = floor; s.roofMaterial = roof; s.rubbleMaterial = planks;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    Ground("sparse_grass", 2.8f, l => { l.slopeEnd = 30f; l.tint = new Color(0.82f, 0.86f, 0.72f); l.noiseBreakup = 0.4f; }),
                    Ground("forest_leaves_02", 3.6f, l => { l.slopeEnd = 30f; l.patchCoverage = 0.4f; l.patchScale = 24f; l.strength = 1.2f; }),
                    Ground("mud_forest", 2.4f, l => { l.heightEnd = 0.35f; l.heightBlend = 0.05f; l.patchCoverage = 0.5f; l.patchScale = 30f; l.strength = 1.3f; l.smoothness = 1.2f; }),
                    Ground("brown_mud_03", 2.2f, l => { l.shoreBand = 2.2f; l.strength = 2.5f; l.smoothness = 1.4f; }),
                    Ground("mossy_rock", 4f, l => { l.slopeStart = 28f; l.slopeBlend = 5f; l.strength = 2f; })
                };
                s.roadLayer = 2;
                s.roadWidth = 0.6f; s.roadEdgeNoise = 0.45f; s.roadMarkings = 0f; s.roadRuts = 0.85f; s.roadVerge = 2.5f; s.roadVergeStrength = 0.5f;
                s.macroScale = 120f; s.macroStrength = 0.14f; s.wetBand = 1.5f; s.wetness = 0.65f;
            });
            c.roadMaterial = RoadMat("mud_forest", 2.4f, 10f, 8f, new Color(0.9f, 0.9f, 0.85f));

            c.waterStyle = WaterStyle.Water;
            c.waterMaterial = WaterMat(name, Hex("#3b4a2a"), Hex("#141b10"), 1.5f, 0.25f, 7f, 0.2f);

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Willow", VegetationKind.Tree, 12f, 6f, p => { p.proceduralTree = willow; p.clusterScale = 70f; p.clusterCoverage = 0.55f; p.slopeRange = new Vector2(0f, 26f); p.minAboveWater = 0.3f; p.sink = 0.3f; }),
                    Proto("Dead Tree", VegetationKind.Tree, 10f, 5f, p => { p.proceduralTree = dead; p.clusterScale = 60f; p.clusterCoverage = 0.5f; p.minAboveWater = -0.5f; p.sink = 0.4f; }),
                    Proto("Stump", VegetationKind.Rock, 5f, 4f, p => { UsePrefabs(p, stump); p.clusterCoverage = 0.5f; p.alignToGround = 0.7f; p.minAboveWater = -0.3f; p.sink = 0.15f; }),
                    Proto("Fern", VegetationKind.Bush, 25f, 1.2f, p => { UsePrefabs(p, fern); p.clusterCoverage = 0.55f; p.scaleRange = new Vector2(0.9f, 1.5f); p.alignToGround = 0.5f; p.drawDistance = 110f; p.castShadows = false; }),
                    Proto("Small Shrub", VegetationKind.Bush, 25f, 1.5f, p => { UsePrefabs(p, shrub04); p.clusterCoverage = 0.6f; p.scaleRange = new Vector2(2f, 3.5f); p.alignToGround = 0.6f; p.drawDistance = 120f; }),
                    Proto("Mossy Rocks", VegetationKind.Rock, 2f, 4f, p => { UsePrefabs(p, rocks); p.clusterCoverage = 0.35f; p.scaleRange = new Vector2(0.7f, 1.4f); p.alignToGround = 0.6f; p.sink = 0.25f; p.minAboveWater = -0.5f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 5f, baseColour = Hex("#2c3816"), tipColour = Hex("#8c9449"), dryColour = Hex("#a59b62"), dryAmount = 0.35f,
                    bladeHeight = new Vector2(0.45f, 0.95f), heightRange = new Vector2(0f, 1f), maxSlope = 28f, minAboveWater = 0.15f, patchScale = 18f, patchCoverage = 0.85f, drawDistance = 70f
                };
            });

            c.atmosphere.sunColour = Hex("#e9e6da"); c.atmosphere.sunIntensity = 1.1f; c.atmosphere.ambientIntensity = 1.2f; c.atmosphere.fogColour = Hex("#7f8a74");
            c.atmosphere.fogDensity = 0.0028f; c.atmosphere.saturation = -15f; c.atmosphere.contrast = 6f; c.atmosphere.temperature = -3f; c.atmosphere.windStrength = 0.4f;
            c.atmosphere.cloudShadows = 0f; c.atmosphere.cloudCover = 0.45f;
            SkyFromHdri(c.atmosphere, "overcast_soil_puresky", 25f, 60f);
        });
    }

    // ===================================================================================== Abandoned City

    static ClimateProfile BuildCity(TreeRecipe dead, TreeRecipe oak, GameObject[] shrub02, GameObject[] barrier, GameObject[] car, GameObject[] barrel,
        GameObject[] tyre, GameObject[] trashbag, GameObject[] rim, Material grassMat, Material brick, Material concrete, Material rebar, Material concreteFloor)
    {
        const string name = "City";
        return Profile(name, "abandoned_city", "Abandoned City", c =>
        {
            c.description = "Grid of cracked streets lined with ruined multi-storey blocks, wrecks, barricades and overgrowth.";
            c.uiColour = Hex("#8c7f73");
            Range(c, MapParam.NoiseScale, 160f, 260f);
            Range(c, MapParam.Octaves, 3f, 3f);
            Range(c, MapParam.Persistence, 0.3f, 0.4f);
            Range(c, MapParam.Lacunarity, 2f, 2.5f);
            Range(c, MapParam.HeightMultiplier, 10f, 22f);
            Range(c, MapParam.Ridgedness, 0f, 0f);
            Range(c, MapParam.WarpStrength, 0f, 20f);
            Range(c, MapParam.TerraceSteps, 0f, 0f);
            Range(c, MapParam.TerraceStrength, 0f, 0f);
            Range(c, MapParam.SeaLevel, 0.3f, 1.2f);
            Range(c, MapParam.FalloffStart, 0.7f, 0.8f);
            Range(c, MapParam.PoiCount, 14f, 22f);
            Range(c, MapParam.ExtraRoadLinks, 0f, 0f);
            Range(c, MapParam.RoadCurveJitter, 0.02f, 0.06f);
            Range(c, MapParam.PlotsPerPoi, 10f, 16f);
            Range(c, MapParam.TreeDensity, 0.6f, 1.2f);
            Range(c, MapParam.BushDensity, 0.8f, 1.3f);
            Range(c, MapParam.RockDensity, 0.8f, 1.3f);
            Range(c, MapParam.GrassDensity, 0.6f, 1.1f);
            c.heightCurve = Curve(0f, 0f, 1f, 1f);

            c.layout = Layout(name, l =>
            {
                l.roadLayout = RoadLayoutMode.Grid; l.gridMissingLinks = 0.15f; l.gridJitter = 0.06f; l.edgeInset = 70f; l.minPoiHeight = 0f;
                l.roadHalfWidth = 6f; l.roadShoulder = 6f; l.plotSizeRange = new Vector2(10f, 22f); l.plotRoadClearance = 2f; l.plotShoulder = 3f;
                l.plotSpacing = 2f; l.plotPlacementAttempts = 160; l.maxPlotSlopeDegrees = 10f; l.maxRoadGradeDegrees = 8f;
                l.samplesPerRoadSpan = 6; l.gradeSmoothingPasses = 4;
            });
            c.structures = Structures(name, Style(name, s =>
            {
                s.floors = new Vector2Int(2, 5); s.floorHeight = 3.2f; s.gableChance = 0f; s.windowSpacing = 3f; s.windowSize = new Vector2(1.4f, 1.6f);
                s.windowSill = 0.8f; s.blankWindowChance = 0.1f; s.ruin = 0.55f; s.rubblePerFloor = 8; s.textureScale = 3f;
                BuildingFinish(s, true, 0.3f, 0.5f, 0f, 0.8f, 0f, 0.9f, 0.6f);
                s.wallMaterials = new[] { brick, concrete, rebar }; s.floorMaterial = concreteFloor; s.roofMaterial = concreteFloor; s.rubbleMaterial = concrete;
            }));

            c.surface = Surface(name, s =>
            {
                s.layers = new[]
                {
                    // Overgrown lots with old pavement, rubble and bare dirt patches; cracked concrete under building pads.
                    Ground("forrest_ground_01", 2.8f, l => { l.tint = new Color(0.92f, 0.92f, 0.85f); l.noiseBreakup = 0.4f; l.smoothness = 0.6f; }),
                    Ground("cracked_concrete", 3f, l => { l.patchCoverage = 0.5f; l.patchScale = 38f; l.strength = 1.4f; l.noiseBreakup = 0.3f; l.smoothness = 0.7f; }),
                    Ground("concrete_debris", 3f, l => { l.patchCoverage = 0.25f; l.patchScale = 16f; l.strength = 1.8f; }),
                    Ground("dry_ground_01", 4f, l => { l.patchCoverage = 0.3f; l.patchScale = 26f; l.strength = 1.2f; l.tint = new Color(0.9f, 0.88f, 0.84f); }),
                    Ground("mud_forest", 2.4f, l => { l.shoreBand = 1.2f; l.strength = 2f; })
                };
                s.roadLayer = 1;
                s.roadWidth = 0.88f; s.roadEdgeNoise = 0.2f; s.roadMarkings = 0.6f; s.roadRuts = 0f; s.roadVerge = 1.5f; s.roadVergeStrength = 0.5f;
                s.macroScale = 120f; s.macroStrength = 0.12f;
            });
            c.roadMaterial = RoadMat("road_damaged", 2.6f, 12f, 8f, Color.white);

            c.waterStyle = WaterStyle.Water;
            c.waterMaterial = WaterMat(name, Hex("#3e4a3f"), Hex("#12191a"), 2f, 0.35f, 8f, 0.25f);

            c.vegetation = Vegetation(name, v =>
            {
                v.prototypes = new[]
                {
                    Proto("Dead Tree", VegetationKind.Tree, 4f, 6f, p => { p.proceduralTree = dead; p.clusterCoverage = 0.5f; p.roadClearance = 1.5f; p.plotClearance = 1f; p.sink = 0.2f; }),
                    Proto("Oak", VegetationKind.Tree, 2f, 7f, p => { p.proceduralTree = oak; p.clusterCoverage = 0.3f; p.roadClearance = 1.5f; p.plotClearance = 1f; p.scaleRange = new Vector2(0.7f, 1f); p.sink = 0.2f; }),
                    Proto("Shrub", VegetationKind.Bush, 6f, 3f, p => { UsePrefabs(p, shrub02); p.clusterCoverage = 0.4f; p.roadClearance = 0.5f; p.plotClearance = 0.5f; }),
                    Proto("Barrier", VegetationKind.Rock, 3f, 5f, p => { UsePrefabs(p, barrier); p.collider = VegetationCollider.Box; p.walkable = false; p.roadClearance = 0.3f; p.plotClearance = 0.5f; p.alignToGround = 1f; p.randomTilt = 0f; p.sink = 0.02f; }),
                    Proto("Covered Car", VegetationKind.Rock, 2f, 7f, p => { UsePrefabs(p, car); p.collider = VegetationCollider.Box; p.walkable = false; p.roadClearance = 0.3f; p.plotClearance = 0.5f; p.alignToGround = 1f; p.randomTilt = 0f; p.sink = 0f; p.scaleRange = new Vector2(1f, 1f); }),
                    Proto("Barrel", VegetationKind.Rock, 3f, 2f, p => { UsePrefabs(p, barrel); p.collider = VegetationCollider.Box; p.walkable = false; p.roadClearance = 0f; p.plotClearance = 0.3f; p.randomTilt = 0f; p.sink = 0f; p.scaleRange = new Vector2(1f, 1f); }),
                    Proto("Tyre", VegetationKind.Bush, 3f, 2f, p => { UsePrefabs(p, tyre); p.roadClearance = 0f; p.plotClearance = 0.3f; p.randomTilt = 20f; p.scaleRange = new Vector2(1f, 1f); p.drawDistance = 120f; }),
                    Proto("Trash Bag", VegetationKind.Bush, 4f, 1.5f, p => { UsePrefabs(p, trashbag); p.roadClearance = 0f; p.plotClearance = 0.2f; p.scaleRange = new Vector2(0.9f, 1.2f); p.drawDistance = 100f; }),
                    Proto("Wheel Rim", VegetationKind.Bush, 2f, 2f, p => { UsePrefabs(p, rim); p.roadClearance = 0f; p.plotClearance = 0.3f; p.randomTilt = 25f; p.scaleRange = new Vector2(1f, 1f); p.drawDistance = 100f; })
                };
                v.grass = new GrassSettings
                {
                    densityPerSquareMetre = 1.5f, baseColour = Hex("#3a4220"), tipColour = Hex("#8a8a4a"), dryColour = Hex("#9c8f5c"), dryAmount = 0.4f,
                    bladeHeight = new Vector2(0.2f, 0.5f), heightRange = new Vector2(0f, 1f), maxSlope = 25f, roadClearance = 0.5f, patchScale = 14f, patchCoverage = 0.4f, drawDistance = 60f
                };
            });

            c.atmosphere.sunColour = Hex("#ffd1a3"); c.atmosphere.sunIntensity = 1.5f; c.atmosphere.fogColour = Hex("#a99886");
            c.atmosphere.fogDensity = 0.0016f; c.atmosphere.saturation = -25f; c.atmosphere.contrast = 15f; c.atmosphere.temperature = 6f;
            c.atmosphere.vignette = 0.25f; c.atmosphere.windStrength = 0.5f;
            c.atmosphere.cloudShadows = 0.25f; c.atmosphere.cloudCover = 0.55f;
            SkyFromHdri(c.atmosphere, "wasteland_clouds_puresky", 15f, 45f);
        });
    }
}
