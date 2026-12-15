using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

/// <summary>Starts a match map without the lobby: picks the climate (fixed, or random like a lobby "Random" vote), asks the
/// <see cref="MapDirector"/> for a fresh map that passes the playability filter and scores best, and generates it.
/// On a networked server, call <see cref="ChooseRecipe"/> on the host, send the returned <see cref="MapRecipe"/> to clients
/// (it is a plain struct of a string, an int and a float array), and every client calls TerrainGenerator.Generate(recipe).</summary>
public class MapMatchBootstrap : MonoBehaviour
{
    public TerrainGenerator generator;
    [Tooltip("Climate id to play, or empty for a weighted random climate.")]
    public string climateId = "";
    public bool generateOnStart = true;
    public MapDirectorOptions options = new MapDirectorOptions();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [Tooltip("F5 builds a new map in the same climate, F6 cycles to the next climate.")]
    public bool debugHotkeys = true;
    public bool showRecipe = true;
#endif

    MapSelection last;
    string status = "";

    void Awake()
    {
        if (generator == null)
        {
            generator = GetComponent<TerrainGenerator>();
        }
        if (generator != null && generateOnStart)
        {
            generator.generateOnStart = false;
        }
    }

    void Start()
    {
        if (generateOnStart)
        {
            NewMatchMap();
        }
    }

    /// <summary>Host side: the map for the next match. Never repeats, because every call draws fresh seeds.</summary>
    public MapRecipe ChooseRecipe(string requestedClimate)
    {
        ClimateCatalog catalog = ClimateCatalog.Load();
        System.Random random = new System.Random(MapDirector.NewSeed());
        ClimateProfile climate = catalog.Find(requestedClimate);
        if (climate == null)
        {
            DeterministicRandom rng = new DeterministicRandom((uint)random.Next());
            climate = catalog.PickRandom(ref rng);
        }

        System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
        last = MapDirector.ChooseForMatch(climate, MapDirector.Templates.From(generator), options, random);
        status = last + " (" + timer.ElapsedMilliseconds + " ms)";
        Debug.Log("[MapMatchBootstrap] " + status);
        return last.Recipe;
    }

    public void NewMatchMap()
    {
        if (generator == null)
        {
            Debug.LogError("[MapMatchBootstrap] No TerrainGenerator.", this);
            return;
        }
        generator.Generate(ChooseRecipe(climateId));
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    void Update()
    {
        if (!debugHotkeys || Keyboard.current == null)
        {
            return;
        }

        if (Keyboard.current.f5Key.wasPressedThisFrame)
        {
            NewMatchMap();
        }
        else if (Keyboard.current.f6Key.wasPressedThisFrame)
        {
            ClimateCatalog catalog = ClimateCatalog.Load();
            int index = 0;
            for (int i = 0; i < catalog.climates.Length; i++)
            {
                if (catalog.climates[i].id == (generator.ActiveClimate != null ? generator.ActiveClimate.id : climateId))
                {
                    index = (i + 1) % catalog.climates.Length;
                }
            }
            climateId = catalog.climates[index].id;
            NewMatchMap();
        }
    }

    void OnGUI()
    {
        if (!showRecipe || string.IsNullOrEmpty(status))
        {
            return;
        }
        GUI.Label(new Rect(10, Screen.height - 46, Screen.width - 20, 40), status + (debugHotkeys ? "\nF5 new map, F6 next climate" : ""));
    }
#endif
}
