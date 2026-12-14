using System.Collections.Generic;
using UnityEngine;

/// <summary>Soldiers that bring a map tour to life: squads that run the roads and guards posted outside buildings.
/// Presentation only. They follow the layout rather than physics, are not networked and take no part in a match.</summary>
public class MapPatrols : MonoBehaviour
{
    public GameObject soldierModel;
    public RuntimeAnimatorController controller;
    public int squads = 3;
    public int squadSize = 3;
    public int guards = 8;
    public float runSpeed = 4.6f;

    static readonly int SpeedId = Animator.StringToHash("Speed");
    static readonly int PlaybackId = Animator.StringToHash("PlaybackSpeed");

    readonly List<Squad> active = new List<Squad>();
    TerrainGenerator generator;
    Transform container;

    public sealed class Squad
    {
        public Vector3[] Path;
        public float Distance;
        public float Speed;
        public bool Returns;
        internal Transform[] Members;
        internal float Length;
        internal int Direction = 1;

        public Vector3 Position { get { return MapPatrols.Along(Path, Distance); } }
        public Vector3 Heading
        {
            get
            {
                Vector3 forward = MapPatrols.Along(Path, Distance + 2f * Direction) - MapPatrols.Along(Path, Distance - 2f * Direction);
                forward.y = 0f;
                return forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
            }
        }
    }

    public int Count { get; private set; }

    /// <summary>Fills a freshly generated map. The same seed gives the same patrols.</summary>
    public void Populate(TerrainGenerator source, int seed)
    {
        Clear();
        generator = source;
        WorldLayout layout = source != null ? source.Layout : null;
        if (layout == null || soldierModel == null)
        {
            return;
        }

        DeterministicRandom rng = new DeterministicRandom((uint)seed * 2654435761u + 97u);
        RoadNetwork roads = layout.Roads;

        for (int i = 0; i < squads && roads != null && roads.RoadCount > 0; i++)
        {
            int first;
            int count;
            roads.GetRoad(Wrap(i * 2 + rng.NextInt(0, roads.RoadCount), roads.RoadCount), out first, out count);
            if (count < 3)
            {
                continue;
            }

            Vector3[] path = new Vector3[count];
            System.Array.Copy(roads.Points, first, path, 0, count);
            if (rng.NextChance(0.5f))
            {
                System.Array.Reverse(path);
            }

            Squad squad = AddSquad(path, squadSize, runSpeed * rng.NextFloat(0.9f, 1.1f));
            squad.Returns = true;
            squad.Distance = rng.NextFloat(0.1f, 0.7f) * squad.Length;
        }

        BuildingInfo[] buildings = source.GetComponentsInChildren<BuildingInfo>();
        int posted = 0;
        for (int i = 0; i < buildings.Length && posted < guards; i++)
        {
            BuildingInfo building = buildings[Wrap(i * 3 + seed, buildings.Length)];
            Transform frame = building.transform;
            float side = rng.NextChance(0.5f) ? 1f : -1f;
            Vector3 post = frame.TransformPoint(building.frontDoor + new Vector3(side * (building.doorWidth * 0.5f + 1.1f), 0f, 1.7f));
            Vector3 feet = Ground(post, float.NegativeInfinity);
            if (feet.y < source.WaterLevel + 0.2f)
            {
                continue;
            }

            Spawn(feet, frame.rotation * Quaternion.Euler(0f, rng.NextFloat(-45f, 45f), 0f), 0f).name = "Guard";
            posted++;

            if (!building.ruined && building.standPoints.Length > 0 && posted % 2 == 0)
            {
                Vector3 local = building.standPoints[rng.NextInt(0, building.standPoints.Length)];
                Vector3 toEntry = frame.TransformPoint(building.entry) - frame.TransformPoint(local);
                toEntry.y = 0f;
                Quaternion facing = toEntry.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toEntry) : frame.rotation;
                Spawn(frame.TransformPoint(local), facing, 0f).name = "Indoor Guard";
            }
        }

        BuildingPlot[] plots = layout.Plots;
        for (int i = 0; buildings.Length == 0 && i < plots.Length && posted < guards; i++)
        {
            BuildingPlot plot = plots[Wrap(i * 3 + seed, plots.Length)];
            Vector2 toRoad = NearestRoadPoint(roads, plot.Centre) - plot.Centre;
            if (toRoad.sqrMagnitude < 1f)
            {
                continue;
            }

            Vector2 outward = toRoad.normalized;
            Vector2 side = new Vector2(-outward.y, outward.x) * rng.NextFloat(-2.5f, 2.5f);
            Vector2 spot = plot.Centre + outward * (Mathf.Max(plot.HalfExtents.x, plot.HalfExtents.y) + 2.2f) + side;
            Vector3 position = Ground(new Vector3(spot.x, 0f, spot.y), float.NegativeInfinity);
            if (position.y < source.WaterLevel + 0.2f)
            {
                continue;
            }

            float yaw = Mathf.Atan2(outward.x, outward.y) * Mathf.Rad2Deg + rng.NextFloat(-50f, 50f);
            Transform guard = Spawn(position, Quaternion.Euler(0f, yaw, 0f), 0f);
            guard.name = "Guard";
            posted++;
        }
    }

    /// <summary>A squad that runs the path from its start in a loose wedge.</summary>
    public Squad AddSquad(Vector3[] path, int size, float speed)
    {
        Squad squad = new Squad { Path = path, Speed = speed, Members = new Transform[size], Length = PathLength(path) };
        for (int i = 0; i < size; i++)
        {
            squad.Members[i] = Spawn(path[0], Quaternion.identity, speed);
            squad.Members[i].name = "Patrol";
        }
        active.Add(squad);
        Place(squad);
        return squad;
    }

    /// <summary>Hides soldiers standing within <paramref name="radius"/> of a line, so a camera can travel along it.</summary>
    public void HideAlong(Vector3 from, Vector3 to, float radius)
    {
        if (container == null)
        {
            return;
        }
        Vector3 line = to - from;
        float length = Mathf.Max(line.sqrMagnitude, 0.0001f);
        foreach (Animator soldier in container.GetComponentsInChildren<Animator>())
        {
            Vector3 position = soldier.transform.position;
            float t = Mathf.Clamp01(Vector3.Dot(position - from, line) / length);
            Vector3 offset = position - (from + line * t);
            offset.y = 0f;
            if (offset.magnitude < radius)
            {
                soldier.gameObject.SetActive(false);
            }
        }
    }

    public void Clear()
    {
        active.Clear();
        Count = 0;
        if (container != null)
        {
            Destroy(container.gameObject);
            container = null;
        }
    }

    void Update()
    {
        for (int i = 0; i < active.Count; i++)
        {
            Squad squad = active[i];
            squad.Distance += squad.Speed * squad.Direction * Time.deltaTime;
            if (squad.Returns && (squad.Distance > squad.Length - 4f || squad.Distance < 4f))
            {
                squad.Direction = squad.Distance < 4f ? 1 : -1;
            }
            Place(squad);
        }
    }

    void Place(Squad squad)
    {
        for (int i = 0; i < squad.Members.Length; i++)
        {
            int row = (i + 1) / 2;
            float sideways = i == 0 ? 0f : (i % 2 == 1 ? 1.5f : -1.5f) * row;
            float distance = squad.Distance - row * 2.4f * squad.Direction;

            Vector3 centre = Along(squad.Path, distance);
            Vector3 forward = Along(squad.Path, distance + 1.5f * squad.Direction) - centre;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);

            Transform member = squad.Members[i];
            member.position = Ground(centre + right * sideways, centre.y);
            member.rotation = Quaternion.Slerp(member.rotation, Quaternion.LookRotation(forward), 1f - Mathf.Exp(-Time.deltaTime * 8f));
        }
    }

    Transform Spawn(Vector3 position, Quaternion rotation, float speed)
    {
        if (container == null)
        {
            container = new GameObject("Patrols").transform;
            container.SetParent(transform, false);
        }

        GameObject soldier = Instantiate(soldierModel, position, rotation, container);
        Animator animator = soldier.GetComponentInChildren<Animator>();
        if (animator != null)
        {
            if (controller != null)
            {
                animator.runtimeAnimatorController = controller;
            }
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.SetFloat(SpeedId, speed);
            animator.SetFloat(PlaybackId, speed > 0.1f ? Mathf.Clamp(speed / 4f, 0.6f, 1.8f) : 1f);
            animator.Update(Mathf.Repeat(position.x * 0.37f + position.z * 0.61f, 1f));
        }
        Count++;
        return soldier.transform;
    }

    /// <summary>Feet on the terrain, or on the road itself where it is carried over water.</summary>
    Vector3 Ground(Vector3 position, float roadHeight)
    {
        float height;
        if (generator != null && generator.TrySampleHeight(position, out height))
        {
            position.y = height < roadHeight - 0.6f ? roadHeight + 0.1f : height;
        }
        else if (!float.IsNegativeInfinity(roadHeight))
        {
            position.y = roadHeight;
        }
        return position;
    }

    static Vector2 NearestRoadPoint(RoadNetwork roads, Vector2 from)
    {
        Vector2 best = from;
        float bestSqr = float.MaxValue;
        for (int i = 0; roads != null && i < roads.Points.Length; i++)
        {
            Vector2 point = new Vector2(roads.Points[i].x, roads.Points[i].z);
            float sqr = (point - from).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = point;
            }
        }
        return best;
    }

    static int Wrap(int value, int count)
    {
        return (value % count + count) % count;
    }

    public static float PathLength(Vector3[] path)
    {
        float total = 0f;
        for (int i = 1; i < path.Length; i++)
        {
            total += Vector3.Distance(path[i - 1], path[i]);
        }
        return total;
    }

    /// <summary>Point at a distance along the path, continuing straight past either end.</summary>
    public static Vector3 Along(Vector3[] path, float distance)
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
}
