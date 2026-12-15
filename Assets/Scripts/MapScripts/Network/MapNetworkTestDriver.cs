#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>Runs the network map test in MapNetworkTestScene from command-line arguments, so real separate processes can play host and
/// clients. The host plays several matches; for each it waits until every expected client has built the new map and reported the same
/// fingerprint as the host, then starts the next match. Clients log each map they build and quit when the host goes away.
///   host:   MapNetworkTest.exe -batchmode -nographics -mapNetRole host -mapNetClients 2 -mapNetMatches 3 -logFile host.log
///   client: MapNetworkTest.exe -batchmode -nographics -mapNetRole client -logFile client1.log
/// The host log ends with "[MapNetworkTest] PASS" or "[MapNetworkTest] FAIL" and the process exit code is 0 or 1.</summary>
public class MapNetworkTestDriver : MonoBehaviour
{
    public MapNetworkSync sync;
    public float timeoutSeconds = 240f;

    NetworkManager manager;
    string role = "";
    int expectedClients = 1;
    int matches = 2;
    readonly Dictionary<int, HashSet<int>> sameMap = new Dictionary<int, HashSet<int>>();
    readonly HashSet<int> seeds = new HashSet<int>();
    readonly HashSet<int> hostPlayerMatches = new HashSet<int>();
    readonly List<string> builds = new List<string>();
    float startedAt;
    bool finished;
    bool sawServer;

    void Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        string address = "localhost";
        ushort port = 7770;
        for (int i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "-mapNetRole": role = args[i + 1]; break;
                case "-mapNetClients": int.TryParse(args[i + 1], out expectedClients); break;
                case "-mapNetMatches": int.TryParse(args[i + 1], out matches); break;
                case "-mapNetAddress": address = args[i + 1]; break;
                case "-mapNetPort": ushort.TryParse(args[i + 1], out port); break;
            }
        }
        if (string.IsNullOrEmpty(role))
        {
            return;
        }

        Application.targetFrameRate = 60;
        Application.runInBackground = true;
        startedAt = Time.realtimeSinceStartup;
        manager = GetComponent<NetworkManager>();
        manager.TransportManager.Transport.SetPort(port);
        manager.TransportManager.Transport.SetClientAddress(address);
        sync.OnLocalMapBuilt += recipe =>
        {
            seeds.Add(recipe.seed);
            builds.Add("match " + sync.Match + " " + recipe + " fingerprint " + sync.LocalFingerprint);
            Debug.Log("[MapNetworkTest] " + role + " built " + builds[builds.Count - 1]);
        };

        if (role == "host")
        {
            sync.OnClientMapBuilt += OnClientMapBuilt;
            manager.ServerManager.StartConnection();
            manager.ClientManager.StartConnection();
        }
        else
        {
            manager.ClientManager.OnClientConnectionState += OnClientState;
            manager.ClientManager.StartConnection();
        }
        Debug.Log("[MapNetworkTest] started as " + role + " on " + address + ":" + port);
    }

    void OnClientMapBuilt(NetworkConnection connection, bool same)
    {
        if (connection.IsLocalClient)
        {
            hostPlayerMatches.Add(sync.Match);
            return;
        }
        if (!same)
        {
            Finish(1, "client " + connection.ClientId + " built a different map in match " + sync.Match);
            return;
        }
        HashSet<int> clients;
        if (!sameMap.TryGetValue(sync.Match, out clients))
        {
            clients = new HashSet<int>();
            sameMap[sync.Match] = clients;
        }
        clients.Add(connection.ClientId);
        Debug.Log("[MapNetworkTest] match " + sync.Match + ": " + clients.Count + "/" + expectedClients + " clients on the host's map");
    }

    void OnClientState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            sawServer = true;
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped && sawServer)
        {
            Finish(builds.Count > 0 ? 0 : 1, "host closed the connection after " + builds.Count + " maps (" + seeds.Count + " different seeds)");
        }
    }

    void Update()
    {
        if (string.IsNullOrEmpty(role) || finished)
        {
            return;
        }
        if (Time.realtimeSinceStartup - startedAt > timeoutSeconds)
        {
            Finish(1, "timed out after " + timeoutSeconds + " s; maps built here: " + builds.Count);
            return;
        }
        if (role != "host" || sync.Match == 0)
        {
            return;
        }

        HashSet<int> clients;
        // Everyone includes the host's own player, which reports through the same path as remote players.
        bool everyoneOnMap = sameMap.TryGetValue(sync.Match, out clients) && clients.Count >= expectedClients &&
            sync.LocalFingerprint.Length > 0 && hostPlayerMatches.Contains(sync.Match);
        if (!everyoneOnMap)
        {
            return;
        }
        if (sync.Match < matches)
        {
            sync.StartNewMatch();
            return;
        }
        Finish(seeds.Count == matches ? 0 : 1, matches + " matches, " + seeds.Count + " different maps, " + expectedClients +
            " clients matched the host's fingerprint every match");
    }

    void Finish(int code, string message)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        Debug.Log("[MapNetworkTest] " + (code == 0 ? "PASS " : "FAIL ") + role + ": " + message);
        foreach (string build in builds)
        {
            Debug.Log("[MapNetworkTest]   " + build);
        }
        Application.Quit(code);
    }
}
#endif
