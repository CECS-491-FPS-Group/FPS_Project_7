using System;
using System.Collections.Generic;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>Gives every match a new map over the network. The server asks the <see cref="MapDirector"/> for a fresh recipe (a new seed every
/// time, and always one that passed the playability filter), builds it, and sends it to every client, including players who join or
/// load the scene late. Each machine builds the map from the recipe and reports a fingerprint of what it built, so a client whose map
/// differs from the server's is caught as soon as it finishes building rather than mid-game.
/// Call <see cref="StartNewMatch"/> on the server between rounds for the next map.</summary>
public class MapNetworkSync : MonoBehaviour
{
    public struct MapRecipeMessage : IBroadcast
    {
        public int Match;
        public MapRecipe Recipe;
    }

    /// <summary>Client to server: "I have no map yet", sent until a recipe arrives, in case the first one came before this scene loaded.</summary>
    public struct MapRequestMessage : IBroadcast
    {
    }

    public struct MapBuiltMessage : IBroadcast
    {
        public int Match;
        public string Fingerprint;
    }

    const float RequestInterval = 2f;

    public TerrainGenerator generator;
    [Tooltip("Climate for the next match: a climate id, or \"random\". A lobby vote can set this before calling StartNewMatch.")]
    public string climateId = ClimateVote.RandomChoice;
    [Tooltip("Pick and send the first map as soon as the server is running.")]
    public bool startMatchOnServerStart = true;
    public MapDirectorOptions options = new MapDirectorOptions();

    /// <summary>Server: climate for the next match only, such as the winner of a vote. It survives the scene load between matches and is used once.</summary>
    public static string NextMatchClimate;

    /// <summary>Server: a client finished building the current map. True when its fingerprint matches the server's.</summary>
    public event Action<NetworkConnection, bool> OnClientMapBuilt;
    /// <summary>Any machine: this machine finished building the map for <see cref="Match"/>.</summary>
    public event Action<MapRecipe> OnLocalMapBuilt;

    NetworkManager manager;
    bool registered;
    MapRecipe recipe;
    int match;
    // The match this machine is building or has built, and one waiting to start if a new map arrives mid-build.
    int buildingMatch;
    int queuedMatch;
    MapRecipe queuedRecipe;
    string localFingerprint = "";
    bool reported;
    int sentMatch;
    float nextRequest;
    readonly Dictionary<NetworkConnection, string> clientFingerprints = new(ConnectionReferenceComparer.Instance);
    readonly Dictionary<NetworkConnection, bool> clientResults = new(ConnectionReferenceComparer.Instance);

    /// <summary>Number of the current match, counting from 1; 0 before the first map is known.</summary>
    public int Match
    {
        get { return match; }
    }

    public MapRecipe CurrentRecipe
    {
        get { return recipe; }
    }

    /// <summary>Fingerprint of this machine's build of the current match, or empty while it is still building.</summary>
    public string LocalFingerprint
    {
        get { return localFingerprint; }
    }

    /// <summary>Server: whether this client's map is known to match the server's. False while it is still building.</summary>
    public bool IsClientOnSameMap(NetworkConnection connection)
    {
        bool same;
        return clientResults.TryGetValue(connection, out same) && same;
    }

    // An unfinished client or server build is not a mismatch.
    internal bool HasMapMismatch(NetworkConnection connection) =>
        clientResults.TryGetValue(connection, out bool same) && !same;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        NextMatchClimate = null;
    }

    void Awake()
    {
        if (generator == null)
        {
            generator = GetComponent<TerrainGenerator>();
        }
        if (generator != null)
        {
            // The network decides the map; a seed baked into the scene would give each machine its own.
            generator.generateOnStart = false;
        }
    }

    void Start()
    {
        manager = InstanceFinder.NetworkManager;
        if (manager == null)
        {
            Debug.LogError("[MapNetworkSync] No NetworkManager in the scene.", this);
            return;
        }
        manager.ClientManager.RegisterBroadcast<MapRecipeMessage>(OnRecipe);
        manager.ClientManager.OnAuthenticated += OnLocalClientAuthenticated;
        manager.ClientManager.OnClientConnectionState += OnLocalClientState;
        manager.ServerManager.RegisterBroadcast<MapRequestMessage>(OnRequest);
        manager.ServerManager.RegisterBroadcast<MapBuiltMessage>(OnBuilt);
        manager.ServerManager.OnServerConnectionState += OnServerState;
        manager.ServerManager.OnAuthenticationResult += OnAuthenticated;
        manager.ServerManager.OnRemoteConnectionState += OnRemoteState;
        registered = true;

        if (manager.IsServerStarted && startMatchOnServerStart && match == 0)
        {
            StartNewMatch();
        }
    }

    void OnDestroy()
    {
        if (!registered || manager == null)
        {
            return;
        }
        manager.ClientManager.UnregisterBroadcast<MapRecipeMessage>(OnRecipe);
        manager.ClientManager.OnAuthenticated -= OnLocalClientAuthenticated;
        manager.ClientManager.OnClientConnectionState -= OnLocalClientState;
        manager.ServerManager.UnregisterBroadcast<MapRequestMessage>(OnRequest);
        manager.ServerManager.UnregisterBroadcast<MapBuiltMessage>(OnBuilt);
        manager.ServerManager.OnServerConnectionState -= OnServerState;
        manager.ServerManager.OnAuthenticationResult -= OnAuthenticated;
        manager.ServerManager.OnRemoteConnectionState -= OnRemoteState;
    }

    /// <summary>Server: chooses a fresh map for the next match, starts building it here and sends it to every client.</summary>
    public MapRecipe StartNewMatch()
    {
        if (manager == null || !manager.IsServerStarted)
        {
            Debug.LogError("[MapNetworkSync] StartNewMatch must be called on the server.", this);
            return recipe;
        }

        ClimateCatalog catalog = ClimateCatalog.Load();
        System.Random random = new System.Random(MapDirector.NewSeed());
        string wanted = string.IsNullOrEmpty(NextMatchClimate) ? climateId : NextMatchClimate;
        NextMatchClimate = null;
        ClimateProfile climate = ClimateVote.Resolve(new[] { wanted }, catalog, random);
        System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
        MapSelection selection = MapDirector.ChooseForMatch(climate, MapDirector.Templates.From(generator), options, random);

        // RoundImplementation is recreated each round. Keep the number unique for the
        // whole session so a delayed report from the previous scene cannot count here.
        var spawner = manager.GetComponent<GameplayPlayerSpawner>();
        match = spawner != null ? spawner.NextMapNumber() : match + 1;
        recipe = selection.Recipe;
        clientFingerprints.Clear();
        clientResults.Clear();
        Debug.Log("[MapNetworkSync] Match " + match + ": " + selection + " (" + timer.ElapsedMilliseconds + " ms)", this);

        Build(match, recipe);
        manager.ServerManager.Broadcast(new MapRecipeMessage { Match = match, Recipe = recipe });
        return recipe;
    }

    void OnServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started && startMatchOnServerStart && match == 0)
        {
            StartNewMatch();
        }
    }

    void OnAuthenticated(NetworkConnection connection, bool authenticated)
    {
        // A player who joins mid-match gets the map that is being played.
        if (authenticated && match > 0)
        {
            manager.ServerManager.Broadcast(connection, new MapRecipeMessage { Match = match, Recipe = recipe });
        }
    }

    void OnRemoteState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            clientFingerprints.Remove(connection);
            clientResults.Remove(connection);
        }
    }

    void OnLocalClientState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState != LocalConnectionState.Starting &&
            args.ConnectionState != LocalConnectionState.Stopped)
        {
            return;
        }

        // sentMatch belongs to a network connection, not to the loaded map.
        // A reconnect receives a new FishNet connection while this scene and
        // its already-built map remain loaded. Reset only the delivery state
        // so the existing fingerprint is reported to the server again.
        sentMatch = 0;
        nextRequest = 0f;
    }

    void OnLocalClientAuthenticated()
    {
        // This is a second safeguard for transports which complete their state
        // transition before this scene component observes Starting.
        sentMatch = 0;
        nextRequest = 0f;
    }

    void OnRequest(NetworkConnection connection, MapRequestMessage message, Channel channel)
    {
        if (match > 0)
        {
            manager.ServerManager.Broadcast(connection, new MapRecipeMessage { Match = match, Recipe = recipe });
        }
    }

    void OnRecipe(MapRecipeMessage message, Channel channel)
    {
        if (message.Match <= 0 || message.Match < match)
        {
            return;
        }
        // On a host the server half already chose and started this map; its client half shares the same generator.
        bool alreadyBuilding = message.Match == buildingMatch || message.Match == queuedMatch;
        match = message.Match;
        recipe = message.Recipe;
        if (!alreadyBuilding)
        {
            Build(message.Match, message.Recipe);
        }
    }

    void OnBuilt(NetworkConnection connection, MapBuiltMessage message, Channel channel)
    {
        if (match == 0 || message.Match != match || !connection.IsActive || !connection.IsAuthenticated ||
            !manager.ServerManager.Clients.TryGetValue(connection.ClientId, out var current) ||
            !ReferenceEquals(current, connection) || clientFingerprints.ContainsKey(connection))
        {
            return;
        }
        clientFingerprints[connection] = message.Fingerprint?.Length == 8 ? message.Fingerprint : "";
        Compare(connection);
    }

    /// <summary>Server: once both this machine's and the client's fingerprints are known, records whether they match.</summary>
    void Compare(NetworkConnection connection)
    {
        string theirs;
        if (string.IsNullOrEmpty(localFingerprint) || clientResults.ContainsKey(connection) || !clientFingerprints.TryGetValue(connection, out theirs))
        {
            return;
        }
        bool same = theirs == localFingerprint;
        clientResults[connection] = same;
        if (same)
        {
            Debug.Log("[MapNetworkSync] Client " + connection.ClientId + " is on match " + match + "'s map (" + theirs + ").", this);
        }
        else
        {
            Debug.LogWarning("[MapNetworkSync] Client " + connection.ClientId + " built a different map for match " + match +
                ". Check that every player runs the same build.", this);
        }
        if (OnClientMapBuilt != null)
        {
            OnClientMapBuilt(connection, same);
        }
    }

    void Build(int number, MapRecipe map)
    {
        if (generator == null)
        {
            return;
        }
        // Starting a new world while one is still being built is avoided; the newer map waits for the current build to finish.
        if (buildingMatch > 0 && !MapFingerprint.IsComplete(generator))
        {
            queuedMatch = number;
            queuedRecipe = map;
            return;
        }
        buildingMatch = number;
        queuedMatch = 0;
        localFingerprint = "";
        reported = false;
        generator.Generate(map);
    }

    void Update()
    {
        if (manager == null || generator == null)
        {
            return;
        }

        // A client that has no map yet keeps asking, in case the first recipe arrived before this scene was loaded.
        if (match == 0 && manager.IsClientStarted && !manager.IsServerStarted && manager.ClientManager.Connection.IsAuthenticated &&
            Time.unscaledTime >= nextRequest)
        {
            nextRequest = Time.unscaledTime + RequestInterval;
            manager.ClientManager.Broadcast(new MapRequestMessage());
        }

        if (buildingMatch == 0 || !MapFingerprint.IsComplete(generator))
        {
            return;
        }
        if (queuedMatch > 0)
        {
            Build(queuedMatch, queuedRecipe);
            return;
        }

        if (!reported)
        {
            reported = true;
            localFingerprint = MapFingerprint.Of(generator);
            Debug.Log("[MapNetworkSync] Built match " + buildingMatch + " " + recipe + ", fingerprint " + localFingerprint + ".", this);
            if (OnLocalMapBuilt != null)
            {
                OnLocalMapBuilt(recipe);
            }
            if (manager.IsServerStarted)
            {
                foreach (NetworkConnection connection in new List<NetworkConnection>(clientFingerprints.Keys))
                {
                    Compare(connection);
                }
            }
        }

        // Tell the server once this player is logged in. A host's own player can finish building before it has logged in, and the
        // server ignores messages from players who have not.
        if (sentMatch != buildingMatch && buildingMatch == match && manager.IsClientStarted && manager.ClientManager.Connection.IsAuthenticated)
        {
            sentMatch = buildingMatch;
            manager.ClientManager.Broadcast(new MapBuiltMessage { Match = buildingMatch, Fingerprint = localFingerprint });
        }
    }
}

