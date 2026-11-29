# Procedural map system: how to use it

Every match gets a map that has never been played before. Players only pick a climate. The server picks the parameters and seed, checks the map is playable, and sends a small recipe that every client turns into the same map.

## Climates

There are nine climates: hillside, mountains, arctic, desert, forest, canyon, tropical, swamp and abandoned_city. Each one is a `ClimateProfile` asset under `Assets/Terrain Assets/Content/Generated/Climates/<Name>/`. A profile holds:

- a min/max range for each of the 19 map parameters (noise, height, terracing, sea level, roads, plots, vegetation density);
- the ground surface layers (colour, normal and AO/roughness textures plus height, slope and shore rules);
- road, bridge and water materials, and whether water is liquid, ice or absent;
- vegetation prototypes (procedural trees, imported bushes and rocks, grass);
- atmosphere (HDRI sky, sun, ambient, fog, colour grading, wind).

All profiles are listed in `Assets/Terrain Assets/Resources/ClimateCatalog.asset`.

**Do not hand-edit the generated climate assets.** They are rebuilt by `Tools > Map > Content > Build All Climate Content`. Change the definitions in `Assets/Scripts/MapScripts/Editor/ClimateContentBuilder.Climates.cs` and rebuild. `Bake Foliage And Build All` also regenerates the foliage card textures first.

## Content

All textures, models and skies are CC0 (Poly Haven, ambientCG). They live in `Assets/Terrain Assets/Content/`, and `LICENSES.md` there lists every download. `MapContentImporter` sets import settings automatically by folder: ground colour maps as sRGB BC7, normal and ARM maps as linear BC5, HDRIs as cubemaps.

## Recipes and networking

A `MapRecipe` is a climate id, a seed, the 19 parameter values and a generator version. It fully determines the map.

`MapNetworkSync` (FishNet) does the networking. Put it on the `TerrainGenerator` object in a scene that has a `NetworkManager`:

1. When the server starts, it asks the `MapDirector` for a fresh map in `climateId` ("random" or a climate id; `ClimateVote.Resolve` turns lobby votes into one). Every match gets a new seed and a map that passed the playability filter.
2. The server builds the map and sends the recipe to every client. Players who join late, or whose scene loads after the recipe was sent, get it too: a client with no map keeps asking until it has one.
3. Every machine builds the map and reports a fingerprint of what it built (heights, roads, points of interest, buildings, vegetation). The server compares each client's fingerprint with its own, logs an error on any difference, and raises `OnClientMapBuilt(connection, same)`. Spawn players once `IsClientOnSameMap(connection)` is true.
4. Between rounds, call `StartNewMatch()` on the server for the next map. A map that arrives while the previous one is still building waits for that build to finish.

The scene's own `generateOnStart` seed is turned off by `MapNetworkSync`, so a seed baked into the scene can never give each player a different map. `MapMatchBootstrap` in `MapTestScene` is the offline stand-in: it picks a map on start, F5 builds a new map in the same climate and F6 moves to the next climate.

### In the game scene

`RoundImplementation` has `MapNetworkSync`, `VegetationSpawner` and `ClimateAtmosphere` on its `TerrainGenerator`, added by `Tools > Map > Network > Set Up Game Scene For Match Maps` (safe to run again). The scene is loaded once per match, so every match starts with a fresh map. `GameplayPlayerSpawner` already waits for each client's terrain-ready message and checks its seed against the server's before spawning, so players only spawn once they have built the match map. Its fixed spawn spots near the centre come first; on maps where the centre is a cliff, water or a building it searches outward in rings to the edge. `TerrainGenerator.TryGetDrySurface`, used for spawns and pickups, ignores trees, so nothing is placed on a tree top.

## Making sure every map is playable

- **Reliable ranges.** `Tools > Map > Quality > Audit Parameter Ranges` samples 240 maps per climate, finds range ends where maps fail far more often than average, trims them, and keeps a trim only if 240 fresh maps confirm it helps. Paste the lines it reports into `ClimateContentBuilder.Climates.cs` (the source of truth); `...And Apply` also updates the climate assets. After the last audit every climate passes the filter on 90 to 100% of random maps.
- **No failed map is ever played.** The director evaluates several candidates per match. If none passes, it keeps drawing from the audited ranges until one does (`rescueAttempts`, 64 by default).
- **The learned model has to earn its say.** Rating sessions follow the policy from the first rating, but matches only follow what raters liked for a parameter once it has 8 ratings in that climate. The score model only ranks match maps once it beats the hand-written rules (see above).
- **Proof on fully built maps.** `Tools > Map > Quality > Run Match Map Soak Test` chooses maps exactly as a match does, builds them completely, and checks: no errors, every chunk built, dry ground under every point of interest, at least 24 clear, dry, walkable spawn spots spread across the map, walls on every edge, and an identical second build of the same recipe. Report: `Logs/MapQualitySelfTest/MatchSoakTest.md`.

## Testing the map over a real network

`Tools > Map > Network > Build Network Test Player` creates `MapNetworkTestScene` and builds `Builds/MapNetworkTest/MapNetworkTest.exe`. Start one host and one or more clients on the same PC:

```
MapNetworkTest.exe -batchmode -nographics -mapNetRole host -mapNetClients 2 -mapNetMatches 3 -logFile host.log
MapNetworkTest.exe -batchmode -nographics -mapNetRole client -logFile client1.log
```

The host plays the given number of matches. For each one it waits until every client has built the new map with the host's fingerprint, then starts the next. Its log ends with `[MapNetworkTest] PASS` or `FAIL`. Add `-mapNetAddress <ip>` on clients to test across two PCs.

To test the real game, `Tools > Map > Network > Build Game Test Player` makes a Development build of all scenes in Build Settings at `Builds/MapGameTest/FPS.exe`. With `-mapGameTest`, `MapGameNetworkTest` (Development builds only) connects over LAN from the main menu, loads `RoundImplementation` the way the lobby does, and returns to the lobby between matches the way the round timer does. For every match it checks that every player built the server's map and spawned on dry ground:

```
FPS.exe -batchmode -nographics -mapGameTest host -mapNetClients 2 -mapNetMatches 3 -logFile host.log
FPS.exe -batchmode -nographics -mapGameTest client -logFile client1.log
```

## Rating maps and training the model

1. Open `Assets/Scenes/MapRatingScene.unity` (or create it with `Tools > Map > Quality > Create Map Rating Scene`).
2. Select the `MapRatingStation` object and type your name in the inspector. Each rater gets their own file so training can correct for harsh or generous raters.
3. Pick a climate (or leave it on "Balance all climates") and press **Generate next map**. The station chooses the map that teaches the model the most.
4. Look around. In edit mode use the Scene view. In play mode use the Game view: right mouse to look, WASD to move, Q/E for height, Shift for speed, G to stand on the ground. **Overview** and **Random ground spot** move the camera for you.
5. Give an overall score from 1 to 10, mark it Good or Bad, and optionally mark individual parameters as too low, fine or too high.
6. Press **Save rating and next**. **Undo last save** removes your last rating.

Ratings go to `Assets/Terrain Assets/Rating/ratings_<name>.jsonl`. Commit these files so everyone trains on the same data.

To train, press **Train model now** in the station, or use `Tools > Map > Quality > Train Model From Ratings`. This writes the model to `Assets/Terrain Assets/Resources/MapQualityModel.json` and a report to `Assets/Terrain Assets/Rating/TrainingReport.md`. The report shows cross-validated accuracy, the model against the hand-written rules, which metrics matter most, and the learned parameter ranges.

Until a climate has enough ratings, map selection uses the hand-written rules inside the learned ranges. The model takes over per climate once there are at least 150 ratings overall and 30 in that climate, and it beats the rules in cross-validation. `Docs/MapQualityResearch.md` explains why.

`Tools > Map > Quality > Run Pipeline Self-Test` checks the whole pipeline with synthetic ratings. It never touches the shipped model and writes to `Logs/MapQualitySelfTest/`.

## Rating session (the learning loop)

The rating session is the runtime version of the rating form. It works in play mode and in builds, so anyone on the team can rate maps without opening the inspector. Open `Assets/Scenes/MapRatingSessionScene.unity` and press Play. `Tools > Map > Quality > Create Rating Session Scene` rebuilds the scene if it is ever lost.

The panel asks for your name, then shows one map at a time, starting from the overview camera:

- **Overall** score from 1 to 10, plus Good or Bad.
- **Each parameter** from `--` (much too low) through `OK` (just right) to `++` (much too high). Skip any you have no opinion on. Parameters the climate keeps fixed are hidden.
- **Submit** (Enter) saves the rating, updates the learning policy at once, and builds the next map from the updated policy. **Skip** (N), **Undo last**, **Overview** (1) and **Ground spot** (2) are on the panel; Tab hides it.

The session spreads ratings across all climates. Tick "Stay on this climate" to keep rating one and see the model learn it within a few maps.

The model's guesses are hidden while you rate so they cannot sway you; tick "Show model guesses" to see them. Before each rating is saved, the session stores what the model expected for every parameter, so the training report can show how well it guesses.

Ratings made in a build are saved in the player's data folder instead of the project. Bring them in with `Tools > Map > Quality > Import Build Ratings`.

`Tools > Map > Quality > Run Learning Loop Self-Test` simulates raters with hidden preferences and compares the learning policy with uniform sampling; it writes `Logs/MapQualitySelfTest/PolicySelfTest.md`.

## Vegetation settings

Vegetation is placed deterministically from the recipe, so trees, bushes and rocks (which have colliders and block movement and bullets) are identical for every player. Only grass, which is visual only, depends on graphics settings.

`VegetationQuality` holds the player's settings and saves them in PlayerPrefs:

| Setting | Range | Effect |
|---|---|---|
| `DetailDensity` | 0 to 1.5 | Grass amount as a fraction of the baseline. |
| `DetailDistanceScale` | 0.5 to 1.5 | How far grass is drawn. |
| `TreeDistanceScale` | 0.5 to 1.5 | Tree and rock draw and LOD distance. |

A settings menu can call `VegetationQuality.ApplyPreset(QualitySettings.GetQualityLevel(), QualitySettings.names.Length)` for defaults, then let players adjust from there.

## Tools

| Menu or command | Purpose |
|---|---|
| `Tools > Map > Set Up Player In Scene` | Wires the player, camera, spawn placer, boundary, roads, water, vegetation, atmosphere and match bootstrap into the open scene. |
| `Tools > Map > Validate Layout` | Checks the layout of the current map. |
| `Tools > Map > Capture Climate Screenshots` | Renders aerial and ground shots of every climate to `Logs/MapCaptures/`. |
| `Tools > Map > Content > Print Content Report` | Lists the content each climate uses and flags missing textures. |
| `-executeMethod MapPlayModeCheck.Run` | Headless play-mode test of `MapTestScene`. Run without `-quit`. Exits 0 when the map builds and the player stands on the ground. |
| `-executeMethod MapQualitySelfTest.RunFromCommandLine` | Command-line version of the pipeline self-test. |
| `-executeMethod MapQualityTrainer.TrainFromCommandLine` | Command-line training. |
| `-executeMethod MapPolicySelfTest.RunFromCommandLine` | Command-line version of the learning loop self-test. |
| `-executeMethod MapRangeAudit.RunFromCommandLine [-applyRanges]` | Parameter range audit. |
| `-executeMethod MapMatchSoakTest.RunFromCommandLine -soakMaps 25` | Builds that many match maps per climate and checks each is playable. Exits 1 if any is not. |
| `-executeMethod MapNetworkTestBuild.BuildFromCommandLine` | Builds the network test player. |
| `-executeMethod MapNetworkTestBuild.BuildGameFromCommandLine` | Builds the game test player (all scenes, Development). |
| `-executeMethod MapGameSceneSetup.RunFromCommandLine` | Adds the match map components to `RoundImplementation`. |
| `-executeMethod MapRatingSessionSmokeTest.Run` | Play-mode test of the rating scene: rates two maps, checks the dataset and policy, undoes. Run without `-quit`. |

## Adding a climate

1. Download CC0 textures and models into the matching folders under `Content/`, and add them to `LICENSES.md`.
2. Add a definition in `ClimateContentBuilder.Climates.cs`, copying the closest existing climate.
3. Run `Build All Climate Content`.
4. Run `Capture Climate Screenshots` and the pipeline self-test. The self-test's climate health table shows how often random parameters give a playable map; aim for at least 75%.
