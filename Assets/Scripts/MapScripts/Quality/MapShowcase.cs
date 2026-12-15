using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Plays a tour of match maps for demos: for every climate it picks a map the way a match does, builds it, circles it from the air,
/// follows a squad along a road into a settlement and then cranes around it. N skips to the next map. The editor's recorder renders the same tour to a video.</summary>
[RequireComponent(typeof(TerrainGenerator))]
public class MapShowcase : MonoBehaviour
{
    public Camera view;
    [Tooltip("Climate ids to visit in order. Empty visits every climate in the catalog.")]
    public string[] climates = new string[0];
    [Tooltip("Same seed, same tour. 0 picks new maps every time.")]
    public int tourSeed = 1;
    public float aerialSeconds = 4f;
    public float groundSeconds = 4.5f;
    public float townSeconds = 3.5f;
    public float interiorSeconds = 4f;
    public float fadeSeconds = 0.35f;
    public bool loop = true;

    /// <summary>Raised once per frame of footage after the camera is placed. While a map is loading nothing is raised.</summary>
    public event Action FrameReady;
    /// <summary>Raised before a shot starts so a manual renderer can let grass and LODs settle at the first camera position.</summary>
    public event Action ShotReady;

    public bool Finished { get; private set; }

    const float FollowSpeed = 5.2f;
    const float AerialFog = 0.35f;

    TerrainGenerator generator;
    VegetationSpawner vegetation;
    ClimateAtmosphere atmosphere;
    MapPatrols patrols;
    Text title;
    Text detail;
    Image fade;
    bool skip;

    void Awake()
    {
        generator = GetComponent<TerrainGenerator>();
        vegetation = GetComponent<VegetationSpawner>();
        atmosphere = GetComponent<ClimateAtmosphere>();
        patrols = GetComponent<MapPatrols>();
        generator.generateOnStart = false;
        CreateOverlay();
    }

    IEnumerator Start()
    {
        // The recorder changes the tour's settings once play mode is running.
        yield return null;
        yield return null;
        generator.SetViewer(view.transform);
        ClimateCatalog catalog = ClimateCatalog.Load();
        string[] ids = climates.Length > 0 ? climates : Array.ConvertAll(catalog.climates, c => c.id);
        System.Random random = new System.Random(tourSeed != 0 ? tourSeed : MapDirector.NewSeed());
        do
        {
            for (int i = 0; i < ids.Length; i++)
            {
                ClimateProfile climate = catalog.Find(ids[i]);
                if (climate == null)
                {
                    continue;
                }
                SetFade(1f);
                MapSelection selection = MapDirector.ChooseForMatch(climate, MapDirector.Templates.From(generator), null, random);
                generator.Generate(selection.Recipe);
                yield return new WaitUntil(() => generator.IsGenerated && (vegetation == null || vegetation.IsComplete));
                title.text = climate.displayName;
                detail.text = "Map " + (i + 1) + " of " + ids.Length + "   |   seed " + selection.Recipe.seed;
                skip = false;
                if (patrols != null)
                {
                    patrols.Populate(generator, selection.Recipe.seed);
                }
                Vector3[] path = RoadPath(FollowSpeed * groundSeconds + 40f);

                // The climates' fog and shadow reach are set for player height and would flatten the map from the air.
                float fog = RenderSettings.fogDensity;
                RenderSettings.fogDensity = fog * AerialFog;
                SetShadowReach(generator.WorldRect.width * 1.5f);
                yield return Aerial();
                RenderSettings.fogDensity = fog;
                SetShadowReach(0f);
                if (path != null)
                {
                    yield return Follow(path);
                    yield return Town(path[path.Length - 1]);
                    yield return Interior(path[path.Length - 1]);
                }
            }
        }
        while (loop);
        SetFade(1f);
        Finished = true;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame)
        {
            skip = true;
        }
    }

    IEnumerator Aerial()
    {
        Rect world = generator.WorldRect;
        float size = world.width;
        Vector3 centre = new Vector3(world.center.x, 0f, world.center.y);
        generator.TrySampleHeight(centre, out centre.y);
        float startAngle = generator.Seed % 360;
        return Shot(aerialSeconds, t =>
        {
            float angle = (startAngle + Mathf.Lerp(0f, 50f, t)) * Mathf.Deg2Rad;
            float radius = size * Mathf.Lerp(0.5f, 0.42f, t);
            Vector3 position = centre + new Vector3(Mathf.Cos(angle) * radius, size * Mathf.Lerp(0.3f, 0.24f, t), Mathf.Sin(angle) * radius);
            position.y = Mathf.Max(position.y, GroundHeight(position) + 15f);
            view.transform.SetPositionAndRotation(position, Quaternion.LookRotation(centre - position));
        });
    }

    void SetShadowReach(float distance)
    {
        if (atmosphere != null)
        {
            atmosphere.ApplyShadows(distance > 0f ? distance : atmosphere.shadowDistance);
        }
    }

    /// <summary>Over the shoulder of a squad running the road toward the settlement.</summary>
    IEnumerator Follow(Vector3[] path)
    {
        MapPatrols.Squad squad = patrols != null ? patrols.AddSquad(path, 4, FollowSpeed) : null;
        if (squad != null)
        {
            squad.Distance = 14f;
        }
        return Shot(groundSeconds, t =>
        {
            float lead = squad != null ? squad.Distance : 14f + FollowSpeed * groundSeconds * t;
            Vector3 forward = Average(path, lead + 4f, 6f) - Average(path, lead - 4f, 6f);
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            Vector3 eye = Average(path, lead - 9.5f, 5f) + right * 0.5f;
            eye.y = Mathf.Max(eye.y, GroundHeight(eye)) + 2.9f;
            Vector3 target = Average(path, lead + 7f, 6f) + Vector3.up * 1.3f;
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        });
    }

    /// <summary>A rising arc around the settlement the road arrives at, on the side with nothing in the way.</summary>
    IEnumerator Town(Vector3 centre)
    {
        centre.y = GroundHeight(centre);
        const float Radius = 27f;
        const float Sweep = 50f;
        float start = generator.Seed % 360;
        float rise = 0f;
        for (int attempt = 0; attempt < 24; attempt++)
        {
            float candidate = start + attempt * 30f;
            rise = attempt < 12 ? 0f : 9f;
            bool clear = true;
            for (int i = 0; i <= 10 && clear; i++)
            {
                Vector3 eye = TownEye(centre, candidate + Sweep * i / 10f, Radius, i / 10f, rise);
                clear = !Physics.CheckSphere(eye, 1.5f) && !Physics.Linecast(eye, centre + Vector3.up * 2.2f);
            }
            if (clear)
            {
                start = candidate;
                break;
            }
        }
        return Shot(townSeconds, t =>
        {
            Vector3 eye = TownEye(centre, start + Sweep * t, Radius, t, rise);
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * 2.2f - eye));
        });
    }

    /// <summary>Walks in through the front door of the nearest intact building and looks around the room.</summary>
    IEnumerator Interior(Vector3 near)
    {
        BuildingInfo building = null;
        float bestScore = float.MaxValue;
        foreach (BuildingInfo candidate in generator.GetComponentsInChildren<BuildingInfo>())
        {
            float score = Vector3.Distance(candidate.transform.position, near) + (candidate.ruined ? 400f : 0f) + (candidate.standPoints.Length == 0 ? 200f : 0f);
            if (score < bestScore)
            {
                bestScore = score;
                building = candidate;
            }
        }
        if (building == null)
        {
            return Shot(0f, t => { });
        }

        Transform frame = building.transform;
        Vector3 eyeLevel = Vector3.up * 1.6f;
        Vector3 door = frame.TransformPoint(building.frontDoor) + eyeLevel;
        Vector3 inside = frame.TransformPoint(building.entry) + eyeLevel;
        Vector3 outside = frame.TransformPoint(building.frontDoor + new Vector3(0f, 0f, 7.5f));
        outside.y = Mathf.Max(GroundHeight(outside) + 1.6f, door.y - 0.4f);

        Vector3 room = inside + (inside - door).normalized * 3f;
        float farthest = 0f;
        for (int i = 0; i < building.standPoints.Length; i++)
        {
            Vector3 point = frame.TransformPoint(building.standPoints[i]) + eyeLevel * 0.8f;
            float distance = Vector3.Distance(point, inside);
            if (distance > farthest && !Physics.Linecast(inside, point))
            {
                farthest = distance;
                room = point;
            }
        }

        // Look level across the room, never down at a spot near the camera's feet.
        Vector3 across = room - inside;
        across.y = 0f;
        if (across.magnitude < 1.5f)
        {
            across = inside - door;
            across.y = 0f;
        }
        room = inside + across.normalized * Mathf.Max(across.magnitude, 3f) + Vector3.down * 0.25f;

        if (patrols != null)
        {
            patrols.HideAlong(outside, door, 2.5f);
            patrols.HideAlong(door, inside + (inside - door).normalized * 1.5f, 2.5f);
        }

        return Shot(interiorSeconds, t =>
        {
            float walk = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.7f));
            Vector3 eye = walk < 0.6f ? Vector3.Lerp(outside, door, walk / 0.6f) : Vector3.Lerp(door, inside, (walk - 0.6f) / 0.4f);
            Vector3 target = Vector3.Lerp(inside + (inside - door).normalized * 2f, room, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, t)));
            if (patrols != null)
            {
                patrols.HideAlong(eye, eye, 3.2f);
            }
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        });
    }

    Vector3 TownEye(Vector3 centre, float degrees, float radius, float t, float rise)
    {
        float angle = degrees * Mathf.Deg2Rad;
        Vector3 eye = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
        eye.y = Mathf.Max(GroundHeight(eye), centre.y) + Mathf.Lerp(2.6f, 6.5f, t) + rise;
        return eye;
    }

    IEnumerator Shot(float seconds, Action<float> place)
    {
        if (seconds <= 0f || skip)
        {
            yield break;
        }
        place(0f);
        if (ShotReady != null)
        {
            ShotReady();
        }
        // Grass cells fill in around the camera over a few frames.
        for (int i = 0; i < 10; i++)
        {
            yield return null;
        }
        for (float time = 0f; time < seconds && !skip; time += Time.deltaTime)
        {
            place(time / seconds);
            SetFade(Mathf.Max(1f - time / fadeSeconds, 1f - (seconds - time) / fadeSeconds));
            if (FrameReady != null)
            {
                FrameReady();
            }
            yield return null;
        }
        SetFade(1f);
    }

    /// <summary>The last stretch of the road that arrives at the point of interest with the most buildings around it.</summary>
    Vector3[] RoadPath(float length)
    {
        WorldLayout layout = generator.Layout;
        Vector3[] best = null;
        float bestScore = float.NegativeInfinity;
        for (int r = 0; layout != null && r < layout.Roads.RoadCount; r++)
        {
            int first, count;
            layout.Roads.GetRoad(r, out first, out count);
            Vector3[] road = new Vector3[count];
            Array.Copy(layout.Roads.Points, first, road, 0, count);
            for (int direction = 0; direction < 2; direction++)
            {
                Array.Reverse(road);
                Vector3 end = road[count - 1];
                float score = Mathf.Min(0f, Length(road) - length);
                foreach (BuildingPlot plot in layout.Plots)
                {
                    score += Vector2.Distance(plot.Centre, new Vector2(end.x, end.z)) < 70f ? 5f : 0f;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = (Vector3[])road.Clone();
                }
            }
        }
        if (best == null)
        {
            return null;
        }
        float skipLength = Mathf.Max(0f, Length(best) - length);
        int start = 0;
        while (start < best.Length - 2 && skipLength > 0f)
        {
            skipLength -= Vector3.Distance(best[start], best[start + 1]);
            start++;
        }
        Vector3[] path = new Vector3[best.Length - start];
        Array.Copy(best, start, path, 0, path.Length);
        return path;
    }

    static float Length(Vector3[] path)
    {
        float total = 0f;
        for (int i = 1; i < path.Length; i++)
        {
            total += Vector3.Distance(path[i - 1], path[i]);
        }
        return total;
    }

    static Vector3 Average(Vector3[] path, float distance, float window)
    {
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < 9; i++)
        {
            sum += Along(path, distance + window * (i / 4f - 1f));
        }
        return sum / 9f;
    }

    /// <summary>Point at a distance along the path, continuing straight past either end.</summary>
    static Vector3 Along(Vector3[] path, float distance)
    {
        if (distance < 0f)
        {
            return path[0] + (path[0] - path[1]).normalized * -distance;
        }
        for (int i = 1; i < path.Length; i++)
        {
            float step = Vector3.Distance(path[i - 1], path[i]);
            if (distance <= step)
            {
                return Vector3.Lerp(path[i - 1], path[i], step > 0f ? distance / step : 0f);
            }
            distance -= step;
        }
        int last = path.Length - 1;
        Vector3 forward = path[last] - path[last - 1];
        forward.y = 0f;
        return path[last] + forward.normalized * distance;
    }

    float GroundHeight(Vector3 position)
    {
        float height;
        return generator.TrySampleHeight(position, out height) ? Mathf.Max(height, generator.SeaLevel) : 0f;
    }

    void SetFade(float alpha)
    {
        fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
    }

    void CreateOverlay()
    {
        GameObject host = new GameObject("Showcase Overlay", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = host.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = view;
        canvas.planeDistance = view.nearClipPlane + 0.05f;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = host.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        Image plate = new GameObject("Plate", typeof(Image)).GetComponent<Image>();
        plate.transform.SetParent(host.transform, false);
        plate.raycastTarget = false;
        plate.color = new Color(0f, 0f, 0f, 0.6f);
        plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = plate.rectTransform.pivot = Vector2.zero;
        plate.rectTransform.anchoredPosition = new Vector2(50f, 50f);
        plate.rectTransform.sizeDelta = new Vector2(640f, 170f);

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        title = CreateText(host.transform, font, 64, FontStyle.Bold, 118f);
        detail = CreateText(host.transform, font, 30, FontStyle.Normal, 70f);

        fade = new GameObject("Fade", typeof(Image)).GetComponent<Image>();
        fade.transform.SetParent(host.transform, false);
        fade.raycastTarget = false;
        RectTransform rect = fade.rectTransform;
        rect.anchorMin = new Vector2(-0.1f, -0.1f);
        rect.anchorMax = new Vector2(1.1f, 1.1f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        SetFade(1f);
    }

    static Text CreateText(Transform parent, Font font, int size, FontStyle style, float bottom)
    {
        Text text = new GameObject("Label", typeof(Text), typeof(Shadow)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = font;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = Color.white;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.alignment = TextAnchor.LowerLeft;
        text.GetComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(80f, bottom);
        rect.sizeDelta = new Vector2(1200f, size * 1.3f);
        return text;
    }
}
