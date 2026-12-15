using System;
using System.Collections.Generic;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

// Scene-scoped prototype: server chooses, expires and consumes every pickup.
// Clients receive cosmetic pickup data and approved effect deadlines only.
public sealed class MatchBoosts : MonoBehaviour
{
    public static MatchBoosts Instance { get; private set; }
    public enum Kind { None, Shield, Speed, Jump, Damage, Armor, Invisibility }
    public struct Pickup { public int Id; public Vector3 Position; public Kind Type; public double Expires; }
    public struct Effect { public int ClientId; public Kind Type; public double Expires; }
    public struct State : IBroadcast { public Pickup[] Pickups; public Effect[] Effects; }
    public float duration = 20f;
    private readonly List<Pickup> _pickups = new();
    private readonly Dictionary<string, Effect> _effects = new();
    private readonly Dictionary<NetworkConnection, string> _tokensByConnection = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<int, GameObject> _visuals = new();
    private readonly Dictionary<int, Effect> _clientEffects = new();
    private NetworkManager _manager;
    private RejoinIdentityManager _identityManager;
    private TerrainGenerator _terrain;
    private double _nextSpawn, _nextSnapshot;
    private int _nextId;
    private GameObject _visualPrefab;
    private bool _loggedSnapshot;
    private readonly CombatRayGeometry _collectionGeometry = new();
    private double Now => _manager.TimeManager.TicksToTime(_manager.TimeManager.Tick);

    private void Awake() { Instance = this; }
    private void Start()
    {
        _manager = InstanceFinder.NetworkManager;
        _visualPrefab = Resources.Load<GameObject>("BoostVisual");
        if (_visualPrefab == null) Debug.LogError("[Boost] Missing Resources/BoostVisual cosmetic prefab.", this);
        _manager.ClientManager.RegisterBroadcast<State>(OnState);
        _manager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        _manager.ServerManager.OnServerConnectionState += OnServerState;
        _identityManager = _manager.GetComponent<RejoinIdentityManager>();
        if (_identityManager != null)
        {
            _identityManager.ServerIdentityRegistered += OnServerIdentityRegistered;
            if (_manager.IsServerStarted)
                foreach (NetworkConnection connection in _manager.ServerManager.Clients.Values)
                    RegisterIdentity(connection);
        }
        else
        {
            Debug.LogError("[Boost] RejoinIdentityManager is missing.", this);
        }
    }
    public void Clear(NetworkConnection connection)
    {
        if (_manager != null && _manager.IsServerStarted &&
            TryGetPlayerToken(connection, out string playerToken) &&
            _effects.Remove(playerToken))
        {
            _nextSnapshot = 0d;
        }
    }
    private bool Has(NetworkConnection connection, Kind kind) => _manager != null && _manager.IsServerStarted &&
        TryGetPlayerToken(connection, out string playerToken) &&
        _effects.TryGetValue(playerToken, out Effect effect) && effect.Type == kind && effect.Expires > Now;
    public bool Invulnerable(NetworkConnection connection) => Has(connection, Kind.Shield);
    public float DamageMultiplier(NetworkConnection connection) => Has(connection, Kind.Damage) ? 2f : 1f;
    // Uses this server's effect dictionary and deadline; never the client snapshot/LocalKind.
    public bool ServerHasSpeedBoost(NetworkConnection connection) => Has(connection, Kind.Speed);
    public Kind ServerKind(NetworkConnection connection) => _manager != null && _manager.IsServerStarted &&
        TryGetPlayerToken(connection, out string playerToken) &&
        _effects.TryGetValue(playerToken, out Effect effect) && effect.Expires > Now ? effect.Type : Kind.None;
    public bool ServerMatchActive => _manager != null && RoundTimer.AllowsGameplay(this);
    public bool ClientInvisible(int clientId) => _clientEffects.TryGetValue(clientId, out Effect effect) &&
        effect.Type == Kind.Invisibility && _manager != null && effect.Expires > Now;

    // One authority for pickups, approved development fixtures and killstreak rewards.
    private bool ApplyServerBoost(NetworkConnection connection, Kind kind, double seconds, Health expectedPlayer = null)
    {
        if (!ServerMatchActive || connection == null || !connection.IsActive || !connection.IsAuthenticated ||
            !TryGetPlayerToken(connection, out string playerToken) ||
            kind < Kind.Shield || kind > Kind.Invisibility || !ServerGameplayValidation.Finite(seconds) || seconds <= 0) return false;
        Health player = null;
        foreach (NetworkObject obj in connection.Objects)
            if (obj != null && obj.IsSpawned && obj.gameObject.scene == gameObject.scene &&
                obj.TryGetComponent(out Health candidate) && candidate.CanAct) { player = candidate; break; }
        if (player == null || (expectedPlayer != null && player != expectedPlayer)) return false;
        if (kind == Kind.Armor)
        {
            if (!player.AddServerArmor(100)) return false;
        }
        // Armor is separate Health state; timed effects replace one another, not stack indefinitely.
        // Server entitlement reads also check Expires, so a delayed Update cannot prolong a boost.
        else _effects[playerToken] = new Effect { ClientId = connection.ClientId, Type = kind, Expires = Now + seconds };
        _nextSnapshot = 0;
        Debug.Log($"[Boost] Server granted {kind} to connection {connection.ClientId}.");
        return true;
    }
    public void RewardServerStreak(NetworkConnection connection, int streak)
    {
        if (!CombatEffectRules.EarnsReward(streak) || !ServerMatchActive) return;
        Kind kind = (Kind)CombatEffectRules.OriginalReward(UnityEngine.Random.Range(1, 5));
        if (ApplyServerBoost(connection, kind, duration)) Debug.Log($"[Streak] owner={connection.ClientId} streak={streak} reward={kind}.");
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Repeatable power-up compatibility tests from the host Inspector. No grant RPC is exposed.
    public void DevelopmentGrantBoost(NetworkConnection connection, Kind kind)
    {
        ApplyServerBoost(connection, kind, 8d);
    }
#endif
    public Kind LocalKind
    {
        get
        {
            if (_manager == null || !_manager.IsClientStarted) return Kind.None;
            return _clientEffects.TryGetValue(_manager.ClientManager.Connection.ClientId, out Effect effect) && effect.Expires > Now
                ? effect.Type : Kind.None;
        }
    }
    public string LocalText => LocalKind == Kind.None ? "" : $"Boost: {LocalKind}";

    public bool MigrationReady => _manager != null;

    public void CaptureMigrationBoosts(ref MatchMigrationState.Checkpoint state)
    {
        double now = Now;
        var pickups = new List<Pickup>();
        foreach (Pickup p in _pickups)
        {
            if (p.Expires <= now) continue;
            Pickup copy = p;
            copy.Expires -= now;
            pickups.Add(copy);
        }
        var effects = new List<MatchMigrationState.BoostEffect>();
        foreach (var pair in _effects)
            if (pair.Value.Expires > now)
                effects.Add(new MatchMigrationState.BoostEffect
                { Token = pair.Key, Kind = pair.Value.Type, Remaining = pair.Value.Expires - now });
        state.Pickups = pickups.ToArray();
        state.Effects = effects.ToArray();
        state.NextPickupId = _nextId;
        state.NextPickupRemaining = Math.Max(0d, _nextSpawn - now);
    }

    public void RestoreMigrationBoosts(MatchMigrationState.Checkpoint state)
    {
        if (_manager == null || !_manager.IsServerStarted) return;
        double now = Now;
        _pickups.Clear();
        _effects.Clear();
        foreach (Pickup p in state.Pickups ?? Array.Empty<Pickup>())
        {
            if (p.Expires <= 0d) continue;
            Pickup copy = p;
            copy.Expires += now;
            _pickups.Add(copy);
        }
        foreach (var e in state.Effects ?? Array.Empty<MatchMigrationState.BoostEffect>())
            if (!string.IsNullOrWhiteSpace(e.Token) && e.Remaining > 0d)
                _effects[e.Token] = new Effect { ClientId = -1, Type = e.Kind, Expires = now + e.Remaining };
        _nextId = state.NextPickupId;
        _nextSpawn = now + Math.Max(0d, state.NextPickupRemaining);
        _nextSnapshot = 0d;
        foreach (NetworkConnection connection in _manager.ServerManager.Clients.Values)
        {
            if (TryGetPlayerToken(connection, out string token))
                OnServerIdentityRegistered(connection, token, true);
        }
    }

    private void Update()
    {
        if (_manager == null || !_manager.IsServerStarted || LanHostMigrationManager.MatchRestorePending) return;
        if (!ServerMatchActive)
        {
            if (_effects.Count > 0 || _pickups.Count > 0) _nextSnapshot = 0;
            _effects.Clear(); _pickups.Clear(); _nextSpawn = Now;
        }
        else
        {
            if (_pickups.RemoveAll(p => p.Expires <= Now) > 0) _nextSnapshot = 0;
            foreach (string playerToken in new List<string>(_effects.Keys))
                if (_effects[playerToken].Expires <= Now) _effects.Remove(playerToken);
            if (_terrain == null) _terrain = FindFirstObjectByType<TerrainGenerator>();
            if (_terrain != null && _terrain.IsGenerated && Now >= _nextSpawn && _pickups.Count < 4)
            {
                _nextSpawn = Now + 10d;
                SpawnPickup();
            }
            foreach (NetworkConnection c in _manager.ServerManager.Clients.Values)
            {
                if (!c.IsActive || !c.IsAuthenticated ||
                    !TryGetPlayerToken(c, out string playerToken)) continue;
                foreach (NetworkObject obj in c.Objects)
                {
                    Health health = obj.GetComponent<Health>();
                    if (health == null) continue;
                    for (int i = _pickups.Count - 1; i >= 0; i--)
                    {
                        if (TryCollectServer(c, health, _pickups[i].Id)) break;
                    }
                }
            }
        }
        if (Now >= _nextSnapshot)
        {
            _nextSnapshot = Now + 0.5d;
            _manager.ServerManager.Broadcast(new State { Pickups = _pickups.ToArray(), Effects = new List<Effect>(_effects.Values).ToArray() }, true, Channel.Reliable);
        }
    }

    // Same atomic decision for the server polling loop and server-only regression fixtures.
    // Not an RPC: clients never name pickups, expected effects, actors or round IDs.
    internal bool TryCollectServer(NetworkConnection connection, Health player, int pickupId)
    {
        if (!ServerMatchActive || connection == null || !connection.IsActive || !connection.IsAuthenticated ||
            player == null || !player.IsServerInitialized || !player.IsSpawned || !player.CanAct ||
            !ReferenceEquals(player.Owner, connection) || player.gameObject.scene != gameObject.scene ||
            !CombatRayGeometry.SupportedPlayerRoot(player.transform)) return false;
        int index = -1;
        for (int i = 0; i < _pickups.Count; i++) if (_pickups[i].Id == pickupId) { index = i; break; }
        if (index < 0) return false;
        Pickup pickup = _pickups[index];
        Vector3 delta = player.transform.position - pickup.Position;
        if (!ServerGameplayValidation.Finite(pickup.Expires) || pickup.Expires <= Now || !ServerGameplayValidation.WithinPickupRange(delta.x, delta.y, delta.z, 2.5d)) return false;
        var capsule = player.GetComponent<CharacterController>();
        if (capsule == null) return false;
        Vector3 body = player.transform.TransformPoint(capsule.center);
        if (!_collectionGeometry.OriginClear(body, player.transform) ||
            !_collectionGeometry.WorldSegmentClear(body, pickup.Position, player.transform)) return false;
        // One main-thread decision, with no await/RPC between grant and removal: two contenders
        // cannot both consume this ID. Keep grant failure non-consuming and all values server-owned.
        if (!ApplyServerBoost(connection, pickup.Type, duration, player)) return false;
        _pickups.RemoveAt(index); _nextSnapshot = 0;
        return true;
    }

    private void OnServerIdentityRegistered(
        NetworkConnection connection,
        string playerToken,
        bool isReturningPlayer)
    {
        if (connection == null || string.IsNullOrWhiteSpace(playerToken)) return;
        _tokensByConnection[connection] = playerToken;
        if (_effects.TryGetValue(playerToken, out Effect effect))
        {
            effect.ClientId = connection.ClientId;
            _effects[playerToken] = effect;
            _nextSnapshot = 0d;
        }
    }

    private void RegisterIdentity(NetworkConnection connection)
    {
        if (connection == null || !connection.IsActive || !connection.IsAuthenticated ||
            _identityManager == null ||
            !_identityManager.TryGetPlayerToken(connection, out string playerToken)) return;
        _tokensByConnection[connection] = playerToken;
    }

    private bool TryGetPlayerToken(NetworkConnection connection, out string playerToken)
    {
        if (connection != null &&
            _tokensByConnection.TryGetValue(connection, out playerToken))
        {
            return true;
        }

        if (_identityManager != null &&
            _identityManager.TryGetPlayerToken(connection, out playerToken))
        {
            _tokensByConnection[connection] = playerToken;
            return true;
        }

        playerToken = string.Empty;
        return false;
    }

    private void OnRemoteConnectionState(
        NetworkConnection connection,
        RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            if (_tokensByConnection.TryGetValue(connection, out string playerToken) &&
                _effects.TryGetValue(playerToken, out Effect effect))
            {
                // Do not leave the effect associated with an old reusable client ID.
                effect.ClientId = -1;
                _effects[playerToken] = effect;
                _nextSnapshot = 0d;
            }
            _tokensByConnection.Remove(connection);
        }
    }

    private void OnServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState != LocalConnectionState.Stopped) return;
        _effects.Clear();
        _tokensByConnection.Clear();
        _pickups.Clear();
        _nextSnapshot = 0d;
    }

    private void SpawnPickup()
    {
        Vector2 centre = _terrain.worldSettings.WorldCentre(_terrain.MeshWorldSize);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float angle = ((_nextId + attempt) % 8) * Mathf.PI / 4;
            Vector3 point = new Vector3(centre.x + Mathf.Cos(angle) * 10f, 0f, centre.y + Mathf.Sin(angle) * 10f);
            if (_pickups.Exists(p => new Vector2(p.Position.x - point.x, p.Position.z - point.z).sqrMagnitude < 16f) ||
                !_terrain.TryGetDrySurface(point, out RaycastHit hit)) continue;
            _pickups.Add(new Pickup { Id = ++_nextId, Position = hit.point + Vector3.up * 0.8f,
                Type = (Kind)(1 + (_nextId - 1) % 6), Expires = Now + 30d });
            _nextSnapshot = 0;
            break;
        }
    }

    private void OnState(State state, Channel channel)
    {
        if (!_loggedSnapshot)
        {
            Debug.Log($"[Boost] Client {_manager.ClientManager.Connection.ClientId} receiving authoritative pickup snapshots.", this);
            _loggedSnapshot = true;
        }
        _clientEffects.Clear();
        foreach (Effect effect in state.Effects ?? Array.Empty<Effect>()) _clientEffects[effect.ClientId] = effect;
        var present = new HashSet<int>();
        foreach (Pickup pickup in state.Pickups ?? Array.Empty<Pickup>())
        {
            present.Add(pickup.Id);
            if (_visuals.ContainsKey(pickup.Id)) continue;
            if (_visualPrefab == null) continue;
            // An explicit resource retains mesh/material in standalone builds.
            // This prefab has no collider, scripts or NetworkObject.
            GameObject visual = Instantiate(_visualPrefab, transform);
            visual.name = $"Boost {pickup.Type}";
            visual.transform.position = pickup.Position;
            visual.transform.localScale = Vector3.one * 0.65f;
            visual.GetComponent<Renderer>().material.color = pickup.Type switch
            { Kind.Shield => Color.cyan, Kind.Speed => Color.green, Kind.Jump => Color.yellow,
                Kind.Armor => Color.gray, Kind.Invisibility => new Color(.65f, .3f, .95f), _ => Color.red };
            _visuals.Add(pickup.Id, visual);
            Debug.Log($"[Boost] Client {_manager.ClientManager.Connection.ClientId} showing pickup {pickup.Id} ({pickup.Type}) at {pickup.Position}.", this);
        }
        foreach (int id in new List<int>(_visuals.Keys))
            if (!present.Contains(id)) { Destroy(_visuals[id].GetComponent<Renderer>().material); Destroy(_visuals[id]); _visuals.Remove(id); }
    }
    private void OnDestroy()
    {
        if (_manager != null)
        {
            _manager.ClientManager.UnregisterBroadcast<State>(OnState);
            _manager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            _manager.ServerManager.OnServerConnectionState -= OnServerState;
        }
        if (_identityManager != null)
            _identityManager.ServerIdentityRegistered -= OnServerIdentityRegistered;
        _effects.Clear();
        _tokensByConnection.Clear();
        foreach (GameObject visual in _visuals.Values) if (visual != null) Destroy(visual.GetComponent<Renderer>().material);
        if (Instance == this) Instance = null;
    }
}
