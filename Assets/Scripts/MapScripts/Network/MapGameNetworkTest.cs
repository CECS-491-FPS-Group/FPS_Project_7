#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using UnityEngine;

/// <summary>Plays real matches of the multiplayer game with separate processes, through the same scenes and spawner as players use, and
/// checks that every match gets a new map that every player built identically and that every player spawns on dry ground. Development
/// builds only, and only with -mapGameTest:
///   host:   FPS.exe -batchmode -nographics -mapGameTest host -mapNetClients 2 -mapNetMatches 3 -logFile host.log
///   client: FPS.exe -batchmode -nographics -mapGameTest client -logFile client1.log
/// With -mapVotes every match after the first is chosen by a vote: when a match ends the host opens a vote for -mapVoteSeconds, each
/// player sends the climate named in its own -mapVotes list (one entry per vote, "none" to stay silent), and the winner is the next map.
/// With -mapShots <folder> and a window, each player saves pictures of its screen at each step.
/// The host log ends with "[MapGameTest] PASS" or "[MapGameTest] FAIL" and the process exit code is 0 or 1.</summary>
public class MapGameNetworkTest : MonoBehaviour
{
    const string GameScene = "RoundImplementation";
    const string LobbyScene = "LobbyScene_v1";
    const float TimeoutSeconds = 600f;

    public struct VoteOpenMessage : IBroadcast
    {
        public int Round;
        public float Seconds;
    }

    public struct VoteMessage : IBroadcast
    {
        public int Round;
        public string Climate;
    }

    public struct VoteResultMessage : IBroadcast
    {
        public int Round;
        public string Tally;
        public string Winner;
    }

    string role;
    int expectedClients = 1;
    int matches = 2;
    string address = "localhost";
    ushort port = 7790;
    NetworkManager manager;
    readonly List<string> results = new List<string>();
    bool finished;
    bool sawServer;
    string[] myVotes = new string[0];
    float voteSeconds = 30f;
    string shotFolder;
    int voteRound;
    float voteEnds;
    string myVote = "";
    string voteResult = "";
    string expectedClimate;
    readonly Dictionary<int, string> votes = new Dictionary<int, string>();
    GUIStyle overlayStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-mapGameTest") < 0)
        {
            return;
        }
        GameObject host = new GameObject("Map Game Network Test");
        DontDestroyOnLoad(host);
        host.AddComponent<MapGameNetworkTest>();
    }

    void Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "-mapGameTest": role = args[i + 1]; break;
                case "-mapNetClients": int.TryParse(args[i + 1], out expectedClients); break;
                case "-mapNetMatches": int.TryParse(args[i + 1], out matches); break;
                case "-mapNetAddress": address = args[i + 1]; break;
                case "-mapNetPort": ushort.TryParse(args[i + 1], out port); break;
                case "-mapVotes": myVotes = args[i + 1].Split(','); break;
                case "-mapVoteSeconds": float.TryParse(args[i + 1], out voteSeconds); break;
                case "-mapShots": shotFolder = Path.GetFullPath(args[i + 1]); break;
            }
        }
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        StartCoroutine(role == "host" ? RunHost() : RunClient());
    }

    void Update()
    {
        if (!finished && Time.realtimeSinceStartup > TimeoutSeconds)
        {
            Finish(1, "timed out after " + TimeoutSeconds + " s");
        }
    }

    IEnumerator Connect(bool asServer)
    {
        while (InstanceFinder.NetworkManager == null)
        {
            yield return null;
        }
        manager = InstanceFinder.NetworkManager;
        Multipass multipass = manager.TransportManager.Transport as Multipass;
        Tugboat tugboat = manager.TransportManager.GetTransport<Tugboat>();
        if (tugboat == null)
        {
            Finish(1, "the NetworkManager has no Tugboat transport");
            yield break;
        }
        tugboat.SetPort(port);
        tugboat.SetClientAddress(address);
        int index = 0;
        if (multipass != null)
        {
            while (index < multipass.Transports.Count && multipass.Transports[index] != tugboat)
            {
                index++;
            }
        }
        if (multipass != null)
        {
            multipass.SetClientTransport(index);
        }
        manager.ClientManager.OnClientConnectionState += OnClientState;
        manager.ClientManager.RegisterBroadcast<VoteOpenMessage>(OnVoteOpen);
        manager.ClientManager.RegisterBroadcast<VoteResultMessage>(OnVoteResult);
        if (asServer)
        {
            manager.ServerManager.RegisterBroadcast<VoteMessage>(OnVote, true);
            bool started = multipass != null ? multipass.StartConnection(true, index) : manager.ServerManager.StartConnection();
            while (started && !manager.IsServerStarted)
            {
                yield return null;
            }
        }
        manager.ClientManager.StartConnection();
        Debug.Log("[MapGameTest] started as " + role + " on " + address + ":" + port);
    }

    IEnumerator RunHost()
    {
        yield return Connect(true);
        while (!finished && AuthenticatedClients() < expectedClients + 1)
        {
            yield return null;
        }
        HashSet<int> seeds = new HashSet<int>();

        for (int match = 1; match <= matches && !finished; match++)
        {
            yield return new WaitForSecondsRealtime(2f);
            voteResult = "";
            NetworkLobbyUI lobby = FindFirstObjectByType<NetworkLobbyUI>();
            if (lobby != null && lobby.IsSpawned)
            {
                manager.ServerManager.Despawn(lobby.NetworkObject);
            }
            manager.SceneManager.LoadGlobalScenes(new SceneLoadData(GameScene) { ReplaceScenes = ReplaceOption.All });

            MapNetworkSync sync = null;
            float started = Time.realtimeSinceStartup;
            string problem = "";
            while (!finished)
            {
                sync = FindFirstObjectByType<MapNetworkSync>();
                if (sync != null && sync.Match > 0 && EveryoneReady(sync, out problem))
                {
                    break;
                }
                if (Time.realtimeSinceStartup - started > 120f)
                {
                    Finish(1, "match " + match + ": " + problem);
                    yield break;
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }
            if (finished)
            {
                yield break;
            }
            if (expectedClimate != null && sync.CurrentRecipe.climateId != expectedClimate)
            {
                Finish(1, "match " + match + " was built in " + sync.CurrentRecipe.climateId + " but the vote chose " + expectedClimate);
                yield break;
            }
            seeds.Add(sync.CurrentRecipe.seed);
            results.Add("match " + match + ": " + sync.CurrentRecipe + ", fingerprint " + sync.LocalFingerprint + ", " +
                AuthenticatedClients() + " players on the same map and spawned on dry ground, ready after " +
                (Time.realtimeSinceStartup - started).ToString("0.0") + " s");
            Debug.Log("[MapGameTest] " + results[results.Count - 1]);
            yield return new WaitForSecondsRealtime(3f);
            Shot("match" + match + "_map");
            yield return new WaitForSecondsRealtime(6f);

            if (match < matches)
            {
                if (myVotes.Length > 0)
                {
                    yield return Vote(match);
                }
                FindFirstObjectByType<GameplayPlayerSpawner>().ReturnToLobby();
                while (UnityEngine.SceneManagement.SceneManager.GetSceneByName(GameScene).isLoaded ||
                    !UnityEngine.SceneManagement.SceneManager.GetSceneByName(LobbyScene).isLoaded)
                {
                    yield return null;
                }
            }
        }
        Finish(seeds.Count == matches ? 0 : 1, matches + " matches, " + seeds.Count + " different maps, " + expectedClients + " remote players");
    }

    IEnumerator Vote(int round)
    {
        votes.Clear();
        voteRound = round;
        voteEnds = Time.realtimeSinceStartup + voteSeconds;
        Debug.Log("[MapGameTest] match " + round + " ended: vote for the next map is open for " + voteSeconds + " s, " + AuthenticatedClients() + " players connected");
        manager.ServerManager.Broadcast(new VoteOpenMessage { Round = round, Seconds = voteSeconds });
        while (Time.realtimeSinceStartup < voteEnds)
        {
            yield return null;
        }
        voteRound = 0;

        SortedDictionary<string, int> tally = new SortedDictionary<string, int>();
        foreach (string vote in votes.Values)
        {
            int count;
            tally.TryGetValue(vote, out count);
            tally[vote] = count + 1;
        }
        List<string> parts = new List<string>();
        int best = 0;
        int leaders = 0;
        foreach (KeyValuePair<string, int> entry in tally)
        {
            parts.Add(entry.Key + " " + entry.Value);
            if (entry.Value > best)
            {
                best = entry.Value;
                leaders = 1;
            }
            else if (entry.Value == best)
            {
                leaders++;
            }
        }
        ClimateProfile winner = ClimateVote.Resolve(votes.Values, ClimateCatalog.Load(), new System.Random(MapDirector.NewSeed()));
        string how = votes.Count == 0 ? "nobody voted, picked automatically" : leaders > 1 ? "tie, broken at random" : "most votes";
        string tallyText = parts.Count > 0 ? string.Join(", ", parts) : "no votes";
        Debug.Log("[MapGameTest] vote " + round + " closed: " + tallyText + " -> next map climate " + winner.id + " (" + how + ")");
        MapNetworkSync.NextMatchClimate = winner.id;
        expectedClimate = winner.id;
        manager.ServerManager.Broadcast(new VoteResultMessage { Round = round, Tally = tallyText, Winner = winner.id });
        yield return new WaitForSecondsRealtime(4f);
    }

    void OnVote(NetworkConnection connection, VoteMessage message, Channel channel)
    {
        if (message.Round != voteRound || string.IsNullOrEmpty(message.Climate) || message.Climate.Length > 32)
        {
            return;
        }
        votes[connection.ClientId] = message.Climate.ToLowerInvariant();
        Debug.Log("[MapGameTest] vote " + message.Round + " received from client " + connection.ClientId + ": " + votes[connection.ClientId]);
    }

    void OnVoteOpen(VoteOpenMessage message, Channel channel)
    {
        voteRound = message.Round;
        voteEnds = Time.realtimeSinceStartup + message.Seconds;
        voteResult = "";
        myVote = message.Round - 1 < myVotes.Length ? myVotes[message.Round - 1] : "none";
        int id = manager.ClientManager.Connection.ClientId;
        if (myVote == "none")
        {
            Debug.Log("[MapGameTest] client " + id + " does not vote in vote " + message.Round);
        }
        else
        {
            Debug.Log("[MapGameTest] client " + id + " votes " + myVote + " in vote " + message.Round);
            manager.ClientManager.Broadcast(new VoteMessage { Round = message.Round, Climate = myVote });
        }
        StartCoroutine(ShotLater(6f, "match" + message.Round + "_vote"));
    }

    void OnVoteResult(VoteResultMessage message, Channel channel)
    {
        voteResult = message.Tally + " -> " + message.Winner;
        Debug.Log("[MapGameTest] client " + manager.ClientManager.Connection.ClientId + " was told vote " + message.Round + ": " + voteResult);
        StartCoroutine(ShotLater(1.5f, "match" + message.Round + "_result"));
    }

    IEnumerator ShotLater(float delay, string name)
    {
        yield return new WaitForSecondsRealtime(delay);
        Shot(name);
    }

    void Shot(string name)
    {
        if (string.IsNullOrEmpty(shotFolder) || Application.isBatchMode || manager == null)
        {
            return;
        }
        Directory.CreateDirectory(shotFolder);
        ScreenCapture.CaptureScreenshot(Path.Combine(shotFolder, "client" + manager.ClientManager.Connection.ClientId + "_" + name + ".png"));
    }

    void OnGUI()
    {
        if (manager == null || string.IsNullOrEmpty(shotFolder))
        {
            return;
        }
        if (overlayStyle == null)
        {
            overlayStyle = new GUIStyle(GUI.skin.box) { fontSize = 17, alignment = TextAnchor.UpperLeft, richText = true, wordWrap = false };
            overlayStyle.padding = new RectOffset(12, 12, 8, 8);
            overlayStyle.normal.textColor = Color.white;
        }
        MapNetworkSync sync = FindFirstObjectByType<MapNetworkSync>();
        string text = "<b>Client " + manager.ClientManager.Connection.ClientId + " (" + role + ")</b>";
        if (sync != null && sync.Match > 0)
        {
            text += "\nMap: " + sync.CurrentRecipe + (sync.LocalFingerprint.Length > 0 ? "   fingerprint " + sync.LocalFingerprint : "   building...");
        }
        if (voteRound > 0 && voteResult.Length == 0)
        {
            float left = Mathf.Max(0f, voteEnds - Time.realtimeSinceStartup);
            text += "\n<b>Host ended the match. Vote for the next map: " + Mathf.CeilToInt(left) + " s</b>\nThis player voted: " + (myVote == "none" ? "(no vote)" : myVote);
        }
        else if (voteResult.Length > 0)
        {
            text += "\n<b>Vote result: " + voteResult + "</b>";
        }
        Vector2 size = overlayStyle.CalcSize(new GUIContent(text));
        GUI.Box(new Rect(16, 16, size.x, size.y), text, overlayStyle);
    }

    bool EveryoneReady(MapNetworkSync sync, out string problem)
    {
        TerrainGenerator generator = sync.generator;
        foreach (NetworkConnection connection in manager.ServerManager.Clients.Values)
        {
            if (!connection.IsAuthenticated)
            {
                continue;
            }
            if (!sync.IsClientOnSameMap(connection))
            {
                problem = "client " + connection.ClientId + " has not reported the server's map";
                return false;
            }
            NetworkObject player = null;
            foreach (NetworkObject owned in connection.Objects)
            {
                if (owned != null && owned.gameObject.scene.name == GameScene && owned.GetComponent<Health>() != null)
                {
                    player = owned;
                }
            }
            if (player == null)
            {
                problem = "client " + connection.ClientId + " has no player yet";
                return false;
            }
            Vector3 position = player.transform.position;
            RaycastHit hit;
            if (!Physics.Raycast(position + Vector3.up * 1f, Vector3.down, out hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.point.y <= generator.SeaLevel)
            {
                problem = "client " + connection.ClientId + "'s player at " + position + " is not standing on dry ground";
                return false;
            }
        }
        problem = "";
        return true;
    }

    int AuthenticatedClients()
    {
        int count = 0;
        if (manager == null || !manager.IsServerStarted)
        {
            return 0;
        }
        foreach (NetworkConnection connection in manager.ServerManager.Clients.Values)
        {
            if (connection.IsAuthenticated)
            {
                count++;
            }
        }
        return count;
    }

    IEnumerator RunClient()
    {
        yield return Connect(false);
        int lastMatchSeen = 0;
        MapNetworkSync current = null;
        while (!finished)
        {
            MapNetworkSync sync = FindFirstObjectByType<MapNetworkSync>();
            if (sync != null && sync != current && sync.LocalFingerprint.Length > 0)
            {
                current = sync;
                lastMatchSeen++;
                results.Add("map " + lastMatchSeen + ": " + sync.CurrentRecipe + ", fingerprint " + sync.LocalFingerprint);
                Debug.Log("[MapGameTest] client built " + results[results.Count - 1]);
                voteRound = 0;
                voteResult = "";
                StartCoroutine(ShotLater(3f, "match" + lastMatchSeen + "_map"));
            }
            yield return new WaitForSecondsRealtime(0.25f);
        }
    }

    void OnClientState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            sawServer = true;
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped && sawServer && role != "host")
        {
            Finish(results.Count > 0 ? 0 : 1, "host closed the connection after " + results.Count + " maps");
        }
    }

    void Finish(int code, string message)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        Debug.Log("[MapGameTest] " + (code == 0 ? "PASS " : "FAIL ") + role + ": " + message);
        foreach (string result in results)
        {
            Debug.Log("[MapGameTest]   " + result);
        }
        Application.Quit(code);
    }
}
#endif
