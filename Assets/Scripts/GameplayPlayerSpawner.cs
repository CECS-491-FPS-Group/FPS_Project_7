using System.Collections;
using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkManager))]
public sealed class GameplayPlayerSpawner : MonoBehaviour
{
    private const string GameplaySceneName = "RoundImplementation";
    private const string LobbySceneName = "LobbyScene_v1";
    private const float MapReadyTimeout = 90f;
    private const float TerrainReadyRetrySeconds = 0.75f;
    private static readonly Vector2[] SpawnOffsets =
    {
        new Vector2(-4f, 0f), new Vector2(4f, 0f),
        new Vector2(0f, -4f), new Vector2(0f, 4f),
        new Vector2(-8f, -8f), new Vector2(8f, -8f),
        new Vector2(-8f, 8f), new Vector2(8f, 8f),
        new Vector2(-12f, 0f), new Vector2(12f, 0f),
        new Vector2(0f, -12f), new Vector2(0f, 12f)
    };

    public struct TerrainReadyMessage : IBroadcast
    {
        public int Seed;
    }

    public struct TerrainReadyAcknowledgement : IBroadcast
    {
        public int Seed;
    }

    [SerializeField] private NetworkObject playerPrefab;

    [Header("Rejoin State")]
    [Tooltip("How long the host remembers a disconnected player's position.")]
    [SerializeField, Min(5f)] private float rejoinStateGraceSeconds = 60f;

    private struct CachedPlayerState
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public bool HasHealthState;
        public Health.RejoinState HealthState;
        public bool HasWeaponState;
        public HitscanShooter.RejoinState WeaponState;
        public double DisconnectedAt;
        public bool WaitingForRejoin;
    }

    private readonly Dictionary<NetworkConnection, NetworkObject> _players =
        new Dictionary<NetworkConnection, NetworkObject>(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<NetworkConnection, string> _playerTokens = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<string, CachedPlayerState> _cachedPlayerStates = new();
    private readonly List<string> _expiredPlayerTokens = new();
    private NetworkManager _networkManager;
    private RejoinIdentityManager _identityManager;
    private readonly Dictionary<NetworkConnection, int> _terrainReady = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<NetworkConnection, float> _mapDeadlines = new(ConnectionReferenceComparer.Instance);
    private readonly HashSet<NetworkConnection> _spawnAttempted = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<NetworkConnection, float> _spawnRetryAt = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<NetworkConnection, ServerGameplayValidation.RequestBudget> _combatRequests = new(ConnectionReferenceComparer.Instance);
    private TerrainGenerator _terrain;
    private MapNetworkSync _map;
    private int _reportedMap;
    private float _nextTerrainReadyReportAt;
    private int _mapNumber;
    internal int NextMapNumber() => ++_mapNumber;
    private bool _returningToLobby;
    private double _nextStateSnapshotTime;


    // The server's last committed lobby choice outlives both scene objects.
    internal int MatchMinutes { get; set; } = RoundTimer.DefaultMinutes;

    private void Awake()
    {
        _networkManager = GetComponent<NetworkManager>();
        if (GetComponent<MultiplayerDisplayNames>() == null) gameObject.AddComponent<MultiplayerDisplayNames>();
        if (GetComponent<AimIncidentRecorder>() == null) gameObject.AddComponent<AimIncidentRecorder>();
        ClientDisconnectRecovery.Install(_networkManager);
        if (GetComponent<FileAntiCheat>() == null) gameObject.AddComponent<FileAntiCheat>();
        _identityManager = GetComponent<RejoinIdentityManager>();
        _networkManager.SceneManager.OnLoadEnd += OnSceneLoadEnd;
        _networkManager.SceneManager.OnClientPresenceChangeEnd += OnClientPresenceChangeEnd;
        _networkManager.SceneManager.OnClientLoadedStartScenes += OnClientLoadedStartScenes;
        _networkManager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        _networkManager.ServerManager.OnServerConnectionState += OnServerConnectionState;
        _networkManager.ServerManager.RegisterBroadcast<TerrainReadyMessage>(OnTerrainReady);
        _networkManager.ClientManager.RegisterBroadcast<TerrainReadyAcknowledgement>(
            OnTerrainReadyAcknowledged);
        _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;

        if (_identityManager != null)
        {
            _identityManager.ServerIdentityRegistered += OnServerIdentityRegistered;
            _identityManager.ServerIdentityDisconnected += OnServerIdentityDisconnected;
        }
        else
        {
            Debug.LogError(
                "[GameplayPlayerSpawner] RejoinIdentityManager is missing from the NetworkManager.",
                this);
        }
    }

    private void OnDestroy()
    {
        if (_networkManager == null) return;

        _networkManager.SceneManager.OnLoadEnd -= OnSceneLoadEnd;
        _networkManager.SceneManager.OnClientPresenceChangeEnd -= OnClientPresenceChangeEnd;
        _networkManager.SceneManager.OnClientLoadedStartScenes -= OnClientLoadedStartScenes;
        _networkManager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
        _networkManager.ServerManager.OnServerConnectionState -= OnServerConnectionState;
        _networkManager.ServerManager.UnregisterBroadcast<TerrainReadyMessage>(OnTerrainReady);
        _networkManager.ClientManager.UnregisterBroadcast<TerrainReadyAcknowledgement>(
            OnTerrainReadyAcknowledged);
        _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;

        if (_identityManager != null)
        {
            _identityManager.ServerIdentityRegistered -= OnServerIdentityRegistered;
            _identityManager.ServerIdentityDisconnected -= OnServerIdentityDisconnected;
        }
    }

    private void Update()
    {
        if (_returningToLobby) return;

        if (_networkManager.IsServerStarted)
        {
            SnapshotActivePlayerStates();
            RemoveExpiredPlayerStates();
        }

        Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(GameplaySceneName);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            _terrain = null;
            _map = null;
            _reportedMap = 0;
            _nextTerrainReadyReportAt = 0f;
            return;
        }

        if (_terrain == null || _terrain.gameObject.scene != scene)
        {
            _terrain = null;
            _reportedMap = 0;
            _nextTerrainReadyReportAt = 0f;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                // Include inactive children. FishNet may initialize scene objects
                // before Unity reaches Start() on every ordinary scene component.
                _terrain = root.GetComponentInChildren<TerrainGenerator>(true);
                if (_terrain != null) break;
            }
            _map = _terrain != null ? _terrain.GetComponent<MapNetworkSync>() : null;
        }

        if (_map != null && _map.Match > 0 && _reportedMap != _map.Match && _terrain.IsGenerated &&
            _terrain.Seed == _map.CurrentRecipe.seed && _networkManager.IsClientStarted &&
            _networkManager.ClientManager.Connection.IsAuthenticated &&
            Time.unscaledTime >= _nextTerrainReadyReportAt)
        {
            _networkManager.ClientManager.Broadcast(
                new TerrainReadyMessage { Seed = _terrain.Seed },
                Channel.Reliable);
            _nextTerrainReadyReportAt = Time.unscaledTime + TerrainReadyRetrySeconds;
        }

        // The scene, colliders and full-map comparison can finish in any order.
        if (_networkManager.IsServerStarted)
        {
            foreach (NetworkConnection connection in _networkManager.ServerManager.Clients.Values)
                TrySpawnPlayer(connection, scene);
        }
    }

    private void OnTerrainReady(
        NetworkConnection connection,
        TerrainReadyMessage message,
        Channel channel)
    {
        if (_returningToLobby ||
            connection == null ||
            !connection.IsActive ||
            !connection.IsAuthenticated)
        {
            return;
        }

        if (_map != null && _map.Match > 0 &&
            message.Seed != _map.CurrentRecipe.seed)
        {
            return;
        }

        // Keep this report even when the host has not finished loading the
        // gameplay scene. Update() will retry spawning after the scene,
        // terrain, identity, and scene-presence requirements are all ready.
        bool firstReport = !_terrainReady.ContainsKey(connection);
        _terrainReady[connection] = message.Seed;

        // Confirm receipt so this client can stop retrying. Sending this for
        // duplicate reports is intentional in case an earlier acknowledgement
        // was lost while scenes were changing.
        _networkManager.ServerManager.Broadcast(
            connection,
            new TerrainReadyAcknowledgement { Seed = message.Seed },
            true,
            Channel.Reliable);

        if (firstReport)
        {
            Debug.Log(
                $"[GameplayPlayerSpawner] Terrain ready for client " +
                $"{connection.ClientId} (seed {message.Seed}).",
                this);
        }

        // If the server scene is already loaded, try immediately. Otherwise
        // the normal Update() loop will perform this attempt later.
        Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(
            GameplaySceneName);

        if (_networkManager.IsServerStarted &&
            scene.IsValid() &&
            scene.isLoaded)
        {
            TrySpawnPlayer(connection, scene);
        }
    }

    private void OnTerrainReadyAcknowledged(
        TerrainReadyAcknowledgement acknowledgement,
        Channel channel)
    {
        if (_terrain == null ||
            !_terrain.IsGenerated ||
            acknowledgement.Seed != _terrain.Seed)
        {
            return;
        }

        if (_reportedMap == 0)
        {
            Debug.Log(
                $"[GameplayPlayerSpawner] Host acknowledged terrain seed " +
                $"{acknowledgement.Seed} for the local client.",
                this);
        }

        if (_map != null && _map.Match > 0)
            _reportedMap = _map.Match;
    }

    private void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            _reportedMap = 0;
            _nextTerrainReadyReportAt = 0f;
        }
    }

    private void OnClientPresenceChangeEnd(ClientPresenceChangeEventArgs args)
    {
        if (!_networkManager.IsServerStarted || args.Scene.name != GameplaySceneName) return;

        if (args.Added)
        {
            TrySpawnPlayer(args.Connection, args.Scene);
        }
        else
        {
            _players.TryGetValue(args.Connection, out NetworkObject player);
            // Ignore removal from an older scene if this connection already has a new player.
            if (player != null && player.gameObject.scene != args.Scene) return;

            _players.Remove(args.Connection);
            _terrainReady.Remove(args.Connection);
            _mapDeadlines.Remove(args.Connection);
            _spawnAttempted.Remove(args.Connection);
            _spawnRetryAt.Remove(args.Connection);
            if (player != null && player.IsSpawned)
                _networkManager.ServerManager.Despawn(player);
        }
    }

    private void OnClientLoadedStartScenes(NetworkConnection connection, bool asServer)
    {
        if (!asServer) return;

        // For a late join, scene presence is reported before initial loading is marked complete.
        foreach (Scene scene in connection.Scenes)
        {
            if (scene.name == GameplaySceneName)
            {
                TrySpawnPlayer(connection, scene);
                break;
            }
        }
    }

    private void TrySpawnPlayer(NetworkConnection connection, Scene scene)
    {
        if (_returningToLobby || LanHostMigrationManager.MatchRestorePending || !_networkManager.IsServerStarted || !connection.IsActive || !connection.IsAuthenticated ||
            !connection.LoadedStartScenes(true) || !scene.IsValid() || !scene.isLoaded ||
            scene.name != GameplaySceneName || !connection.Scenes.Contains(scene)) return;

        if (_players.TryGetValue(connection, out NetworkObject existing) && existing != null && existing.IsSpawned)
            return;

        // Do not spawn until the server knows the stable identity for this connection.
        if (_identityManager == null ||
            !_identityManager.TryGetPlayerToken(connection, out string playerToken))
        {
            return;
        }

        _playerTokens[connection] = playerToken;

        if (_spawnAttempted.Contains(connection)) return;
        if (!MapReady(connection, scene))
        {
            // Start the clock only after FishNet confirms presence in this game scene.
            if (!_mapDeadlines.TryGetValue(connection, out float deadline))
                _mapDeadlines[connection] = deadline = Time.unscaledTime + MapReadyTimeout;
            bool mismatch = _map != null && _map.gameObject.scene == scene && _map.HasMapMismatch(connection);
            if (mismatch || Time.unscaledTime >= deadline) FailMapLoad(connection, mismatch);
            return;
        }
        _mapDeadlines.Remove(connection);
        if (_spawnRetryAt.TryGetValue(connection, out float retryAt) && Time.unscaledTime < retryAt) return;

        if (playerPrefab == null)
        {
            _spawnAttempted.Add(connection);
            Debug.LogError("[GameplayPlayerSpawner] No player prefab is assigned.", this);
            return;
        }

        bool hasRejoinState = TryGetCachedRejoinState(
            playerToken,
            out CachedPlayerState rejoinState);
        Vector3 spawnPosition = default;
        Quaternion spawnRotation = playerPrefab.transform.rotation;
        bool restoredPosition = hasRejoinState && TryGetRejoinPosition(
            rejoinState,
            out spawnPosition,
            out spawnRotation);

        if (!restoredPosition && !TryGetSpawnPosition(out spawnPosition))
        {
            if (!_spawnRetryAt.ContainsKey(connection))
                Debug.LogWarning($"[GameplayPlayerSpawner] Waiting for a free terrain-safe spawn for client {connection.ClientId}.", this);
            _spawnRetryAt[connection] = Time.unscaledTime + 1f;
            return;
        }

        if (!restoredPosition)
            spawnRotation = playerPrefab.transform.rotation;

        _spawnRetryAt.Remove(connection);
        _spawnAttempted.Add(connection);
        NetworkObject player = Instantiate(playerPrefab, spawnPosition, spawnRotation);
        _players[connection] = player;
        _networkManager.ServerManager.Spawn(player, connection, scene);

        if (!player.IsSpawned)
        {
            _players.Remove(connection);
            Destroy(player.gameObject);
            Debug.LogError($"[GameplayPlayerSpawner] Failed to spawn player for client {connection.ClientId}.", this);
            return;
        }

        if (hasRejoinState)
            RestorePlayerGameplayState(player, rejoinState);

        CachedPlayerState activeState = new CachedPlayerState
        {
            Position = spawnPosition,
            Rotation = spawnRotation,
            WaitingForRejoin = false,
            DisconnectedAt = 0d
        };
        CapturePlayerGameplayState(player, ref activeState);
        _cachedPlayerStates[playerToken] = activeState;

        string action = hasRejoinState ? "Restored" : "Spawned";
        Debug.Log(
            $"[GameplayPlayerSpawner] {action} player for client {connection.ClientId} " +
            $"in {scene.name} at {spawnPosition}.",
            this);
    }

    private void OnServerIdentityRegistered(
        NetworkConnection connection,
        string playerToken,
        bool isReturningPlayer)
    {
        _playerTokens[connection] = playerToken;

        Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(GameplaySceneName);
        if (_networkManager.IsServerStarted && scene.IsValid() && scene.isLoaded)
            TrySpawnPlayer(connection, scene);
    }

    private void OnServerIdentityDisconnected(NetworkConnection connection, string playerToken)
    {
        CacheDisconnectedPlayerState(connection, playerToken);
        _playerTokens.Remove(connection);
    }

    public MatchMigrationState.Player[] CaptureMigrationPlayers()
    {
        if (!_networkManager.IsServerStarted) return System.Array.Empty<MatchMigrationState.Player>();
        // Capture immediately for a graceful handoff, not just the previous tick.
        _nextStateSnapshotTime = 0d;
        SnapshotActivePlayerStates();
        var result = new List<MatchMigrationState.Player>();
        foreach (var pair in _cachedPlayerStates)
        {
            CachedPlayerState state = pair.Value;
            result.Add(new MatchMigrationState.Player
            {
                Token = pair.Key, Position = state.Position, Rotation = state.Rotation,
                HasHealth = state.HasHealthState, Health = state.HealthState,
                HasWeapon = state.HasWeaponState, Weapon = state.WeaponState
            });
        }
        return result.ToArray();
    }

    public void RestoreMigrationPlayers(MatchMigrationState.Checkpoint checkpoint)
    {
        if (!_networkManager.IsServerStarted || checkpoint.Players == null) return;
        _cachedPlayerStates.Clear();
        double now = _networkManager.TimeManager.TicksToTime(_networkManager.TimeManager.Tick);
        double offset = now - checkpoint.CapturedAt;
        foreach (var item in checkpoint.Players)
        {
            if (string.IsNullOrWhiteSpace(item.Token)) continue;
            HitscanShooter.RejoinState weapon = item.Weapon;
            // The replacement server has a different tick epoch.
            if (weapon.IsReloading) weapon.ReloadDeadline += offset;
            weapon.NextServerShotTime += offset;
            weapon.NextSwitchTime += offset;
            weapon.LastBloomTime += offset;
            _cachedPlayerStates[item.Token] = new CachedPlayerState
            {
                Position = item.Position, Rotation = item.Rotation,
                HasHealthState = item.HasHealth, HealthState = item.Health,
                HasWeaponState = item.HasWeapon, WeaponState = weapon,
                WaitingForRejoin = true, DisconnectedAt = Time.unscaledTimeAsDouble
            };
        }
    }

    private void SnapshotActivePlayerStates()
    {
        double now = Time.unscaledTimeAsDouble;
        if (now < _nextStateSnapshotTime)
            return;

        _nextStateSnapshotTime = now + 0.1d;

        foreach (var pair in _players)
        {
            NetworkConnection connection = pair.Key;
            NetworkObject player = pair.Value;
            if (player == null || !player.IsSpawned)
                continue;

            if (!_playerTokens.TryGetValue(connection, out string playerToken))
            {
                if (_identityManager == null ||
                    !_identityManager.TryGetPlayerToken(connection, out playerToken))
                {
                    continue;
                }

                _playerTokens[connection] = playerToken;
            }

            CachedPlayerState state = new CachedPlayerState
            {
                Position = player.transform.position,
                Rotation = player.transform.rotation,
                WaitingForRejoin = false,
                DisconnectedAt = 0d
            };
            CapturePlayerGameplayState(player, ref state);
            _cachedPlayerStates[playerToken] = state;
        }
    }

    private void CacheDisconnectedPlayerState(
        NetworkConnection connection,
        string playerToken)
    {
        if (string.IsNullOrWhiteSpace(playerToken))
            return;

        bool hasState = _cachedPlayerStates.TryGetValue(
            playerToken,
            out CachedPlayerState state);

        if (_players.TryGetValue(connection, out NetworkObject player) && player != null)
        {
            state.Position = player.transform.position;
            state.Rotation = player.transform.rotation;
            CapturePlayerGameplayState(player, ref state);
            hasState = true;
        }

        if (!hasState)
            return;

        state.WaitingForRejoin = true;
        state.DisconnectedAt = Time.unscaledTimeAsDouble;
        _cachedPlayerStates[playerToken] = state;

        Debug.Log(
            $"[GameplayPlayerSpawner] Saved disconnected player position {state.Position} " +
            $"for {rejoinStateGraceSeconds:0} seconds.",
            this);
    }

    private void CapturePlayerGameplayState(
        NetworkObject player,
        ref CachedPlayerState state)
    {
        if (player == null || !player.IsSpawned)
            return;

        Health health = player.GetComponent<Health>();
        if (health != null && health.TryCaptureRejoinState(out Health.RejoinState healthState))
        {
            state.HealthState = healthState;
            state.HasHealthState = true;
        }

        HitscanShooter shooter = player.GetComponentInChildren<HitscanShooter>(true);
        if (shooter != null &&
            shooter.TryCaptureRejoinState(out HitscanShooter.RejoinState weaponState))
        {
            state.WeaponState = weaponState;
            state.HasWeaponState = true;
        }
    }

    private void RestorePlayerGameplayState(
        NetworkObject player,
        CachedPlayerState state)
    {
        if (player == null || !player.IsSpawned)
            return;

        Health health = player.GetComponent<Health>();
        if (state.HasHealthState && health != null)
            health.RestoreRejoinState(state.HealthState);

        // Restore weapons after health so dead players remain in the normal
        // death/respawn weapon flow.
        HitscanShooter shooter = player.GetComponentInChildren<HitscanShooter>(true);
        if (state.HasWeaponState && shooter != null)
            shooter.RestoreRejoinState(state.WeaponState);
    }

    private bool TryGetCachedRejoinState(
        string playerToken,
        out CachedPlayerState state)
    {
        state = default;
        if (!_cachedPlayerStates.TryGetValue(playerToken, out state) ||
            !state.WaitingForRejoin)
        {
            return false;
        }

        if (Time.unscaledTimeAsDouble - state.DisconnectedAt <= rejoinStateGraceSeconds)
            return true;

        _cachedPlayerStates.Remove(playerToken);
        state = default;
        return false;
    }

    private bool TryGetRejoinPosition(
        CachedPlayerState state,
        out Vector3 position,
        out Quaternion rotation)
    {
        position = default;
        rotation = playerPrefab != null
            ? playerPrefab.transform.rotation
            : Quaternion.identity;

        CharacterController controller = playerPrefab != null
            ? playerPrefab.GetComponent<CharacterController>()
            : null;
        if (!IsFinite(state.Position) || _terrain == null || !_terrain.IsGenerated ||
            controller == null ||
            !_terrain.TryGetDrySurface(state.Position, out RaycastHit hit) ||
            hit.normal.y < Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad) ||
            hit.collider.GetComponentInParent<BuildingInfo>() != null)
        {
            Debug.LogWarning(
                "[GameplayPlayerSpawner] Saved rejoin position was not terrain-safe; " +
                "using a normal spawn while preserving health and weapons.",
                this);
            return false;
        }

        foreach (NetworkObject otherPlayer in _players.Values)
        {
            if (otherPlayer == null || !otherPlayer.IsSpawned)
                continue;

            Vector3 delta = otherPlayer.transform.position - state.Position;
            if (delta.x * delta.x + delta.z * delta.z < 4f)
            {
                Debug.LogWarning(
                    "[GameplayPlayerSpawner] Saved rejoin position is occupied; " +
                    "using a normal spawn while preserving health and weapons.",
                    this);
                return false;
            }
        }

        Vector3 scale = playerPrefab.transform.lossyScale;
        float halfHeight = Mathf.Max(controller.height * Mathf.Abs(scale.y) * 0.5f,
            controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
        float feetOffset = halfHeight - controller.center.y * scale.y;
        float minimumY = hit.point.y + feetOffset + 0.05f;
        position = new Vector3(
            state.Position.x,
            Mathf.Max(state.Position.y, minimumY),
            state.Position.z);

        float radius = Mathf.Max(0.01f,
            controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) - 0.01f);
        Vector3 centre = position + Vector3.Scale(controller.center, scale);
        Collider[] overlaps = Physics.OverlapCapsule(
            centre + Vector3.up * (halfHeight - radius),
            centre - Vector3.up * (halfHeight - radius),
            radius,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        if (overlaps.Length > 0)
        {
            Debug.LogWarning(
                "[GameplayPlayerSpawner] Saved rejoin position is blocked; " +
                "using a normal spawn while preserving health and weapons.",
                this);
            position = default;
            return false;
        }

        rotation = Quaternion.Euler(0f, state.Rotation.eulerAngles.y, 0f);
        return true;
    }

    private void RemoveExpiredPlayerStates()
    {
        double now = Time.unscaledTimeAsDouble;
        _expiredPlayerTokens.Clear();

        foreach (var pair in _cachedPlayerStates)
        {
            if (pair.Value.WaitingForRejoin &&
                now - pair.Value.DisconnectedAt > rejoinStateGraceSeconds)
            {
                _expiredPlayerTokens.Add(pair.Key);
            }
        }

        foreach (string playerToken in _expiredPlayerTokens)
            _cachedPlayerStates.Remove(playerToken);
    }

    private bool TryGetFeetOffset(out float feetOffset)
    {
        feetOffset = 0f;
        if (playerPrefab == null)
            return false;

        CharacterController controller = playerPrefab.GetComponent<CharacterController>();
        if (controller == null)
            return false;

        Vector3 scale = playerPrefab.transform.lossyScale;
        float halfHeight = Mathf.Max(
            controller.height * Mathf.Abs(scale.y) * 0.5f,
            controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
        feetOffset = halfHeight - controller.center.y * scale.y;
        return true;
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    private bool MapReady(NetworkConnection connection, Scene scene) =>
        _terrain != null && _terrain.gameObject.scene == scene && _terrain.IsGenerated &&
        _map != null && _map.generator == _terrain && _map.CurrentRecipe.seed == _terrain.Seed &&
        _terrainReady.TryGetValue(connection, out int seed) && seed == _terrain.Seed &&
        _map.IsClientOnSameMap(connection);

    private void FailMapLoad(NetworkConnection connection, bool mismatch)
    {
        _spawnAttempted.Add(connection);
        Debug.LogWarning($"[GameplayPlayerSpawner] Client {connection.ClientId} map {(mismatch ? "mismatch" : "timeout")}.", this);
        if (connection.IsLocalClient)
        {
            ReturnToLobby();
            return;
        }
        try
        {
            _networkManager.ServerManager.Broadcast(connection, new ClientDisconnectRecovery.Notice
                { Reason = DisconnectNoticeState.MapSync }, true, Channel.Reliable);
        }
        finally { connection.Disconnect(false); }
    }

    public bool TryGetRespawnPosition(NetworkObject player, out Vector3 position)
    {
        position = default;
        if (_returningToLobby || !_networkManager.IsServerStarted || player == null || !player.IsSpawned ||
            !player.Owner.IsActive || !player.Owner.IsAuthenticated ||
            !_players.TryGetValue(player.Owner, out NetworkObject registered) || registered != player ||
            !MapReady(player.Owner, player.gameObject.scene)) return false;
        return TryGetSpawnPosition(out position, player);
    }

    private bool TryGetSpawnPosition(out Vector3 position, NetworkObject excludedPlayer = null)
    {
        position = default;
        CharacterController controller = playerPrefab.GetComponent<CharacterController>();
        if (controller == null) return false;

        Vector3 scale = playerPrefab.transform.lossyScale;
        float halfHeight = Mathf.Max(controller.height * Mathf.Abs(scale.y) * 0.5f,
            controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
        float feetOffset = halfHeight - controller.center.y * scale.y;
        Vector2 centre = _terrain.ActiveWorldSettings.WorldCentre(_terrain.MeshWorldSize);

        foreach (Vector2 offset in SpawnCandidates())
        {
            Vector3 candidate = new Vector3(centre.x + offset.x, 0f, centre.y + offset.y);
            bool separated = true;
            foreach (NetworkObject player in _players.Values)
            {
                if (player == null || !player.IsSpawned || player == excludedPlayer) continue;
                Vector3 delta = player.transform.position - candidate;
                if (delta.x * delta.x + delta.z * delta.z < 16f)
                {
                    separated = false;
                    break;
                }
            }

            if (!separated || !_terrain.TryGetDrySurface(candidate, out RaycastHit hit) ||
                hit.normal.y < Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad)) continue;

            // The highest dry surface can be a furnished building's enclosed roof.
            // Skip the footprint here, retaining bridge decks and the normal terrain search.
            if (hit.collider.GetComponentInParent<BuildingInfo>() != null) continue;

            position = new Vector3(candidate.x, hit.point.y + feetOffset + 0.05f, candidate.z);
            float radius = Mathf.Max(0.01f, controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) - 0.01f);
            Vector3 centre3D = position + Vector3.Scale(controller.center, scale);
            Collider[] overlaps = Physics.OverlapCapsule(centre3D + Vector3.up * (halfHeight - radius),
                centre3D - Vector3.up * (halfHeight - radius), radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            foreach (Collider overlap in overlaps)
                if (excludedPlayer == null || !overlap.transform.IsChildOf(excludedPlayer.transform)) { blocked = true; break; }
            if (blocked) continue;
            return true;
        }

        return false;
    }

    // Generated maps can put cliffs, water or buildings at the centre, so the fixed spots are followed by rings out to the edge.
    private IEnumerable<Vector2> SpawnCandidates()
    {
        foreach (Vector2 offset in SpawnOffsets) yield return offset;
        float reach = _terrain.WorldSize * 0.5f - 12f;
        for (float radius = 18f; radius <= reach; radius += 8f)
        {
            int count = Mathf.Max(12, Mathf.RoundToInt(2f * Mathf.PI * radius / 10f));
            for (int i = 0; i < count; i++)
            {
                float angle = (i + radius * 0.13f) * 2f * Mathf.PI / count;
                yield return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
        }
    }

    public void ReturnToLobby()
    {
        if (!_networkManager.IsServerStarted || _returningToLobby) return;
        _returningToLobby = true;
        foreach (NetworkObject player in _players.Values)
            if (player != null && player.IsSpawned) player.GetComponent<Health>().EndMatch();
        Debug.Log("[Match] Match ended; returning to lobby.", this);
        StartCoroutine(ReturnToLobbyRoutine());
    }

    private IEnumerator ReturnToLobbyRoutine()
    {
        // Keep cameras/HUD alive briefly while the synchronized control lock arrives.
        yield return new WaitForSecondsRealtime(1f);
        if (!_networkManager.IsServerStarted) yield break;

        // Unregister network objects before unloading their scene, as in the lobby->game path.
        foreach (NetworkObject player in new List<NetworkObject>(_players.Values))
            if (player != null && player.IsSpawned) _networkManager.ServerManager.Despawn(player);
        ClearGameplayState();
        var data = new SceneLoadData(LobbySceneName) { ReplaceScenes = ReplaceOption.All };
        Debug.Log("[Match] Gameplay players despawned; loading LobbyScene_v1.", this);
        _networkManager.SceneManager.LoadGlobalScenes(data);
    }

    private void OnSceneLoadEnd(SceneLoadEndEventArgs args)
    {
        foreach (Scene scene in args.LoadedScenes)
        {
            if (scene.name != LobbySceneName) continue;
            // Runs locally on clients too, ensuring the next terrain must report readiness again.
            ClearGameplayState();
            _returningToLobby = false;
            break;
        }
    }

    private void ClearGameplayState()
    {
        _players.Clear();
        _playerTokens.Clear();
        _cachedPlayerStates.Clear();
        _expiredPlayerTokens.Clear();
        _terrainReady.Clear();
        _mapDeadlines.Clear();
        _spawnAttempted.Clear();
        _spawnRetryAt.Clear();
        _combatRequests.Clear();
        _terrain = null;
        _map = null;
        _reportedMap = 0;
        _nextTerrainReadyReportAt = 0f;
        _nextStateSnapshotTime = 0d;
    }

    private void OnRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        // FishNet despawns this connection's owned objects when it disconnects.
        if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            if (_playerTokens.TryGetValue(connection, out string playerToken))
                CacheDisconnectedPlayerState(connection, playerToken);

            _players.Remove(connection);
            _playerTokens.Remove(connection);
            _terrainReady.Remove(connection);
            _mapDeadlines.Remove(connection);
            _spawnAttempted.Remove(connection);
            _spawnRetryAt.Remove(connection);
            _combatRequests.Remove(connection);
        }
    }

    private void OnServerConnectionState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            StopAllCoroutines();
            ClearGameplayState();
            _returningToLobby = false;
            _mapNumber = 0;
            MatchMinutes = RoundTimer.DefaultMinutes;
        }
    }

    internal bool TryConsumeCombatRequest(NetworkConnection connection, double serverRequestRate)
    {
        if (!_networkManager.IsServerStarted || connection == null || !connection.IsActive || !connection.IsAuthenticated) return false;
        if (!_combatRequests.TryGetValue(connection, out var budget))
        {
            budget = new ServerGameplayValidation.RequestBudget(serverRequestRate, serverRequestRate);
            _combatRequests.Add(connection, budget);
        }
        return budget.TryConsume(Time.realtimeSinceStartupAsDouble);
    }
}
