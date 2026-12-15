using System.Collections.Generic;
using System.Text;
using FishNet;
using FishNet.Object;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;
using GameKit.Dependencies.Utilities;
using System.Linq;
using Unity.VisualScripting;
using System.Runtime.Serialization.Json;
using System;

// Lives on the gameplay Timer object; scene teardown resets the entire match roster.
public sealed class MatchScoreboard : MonoBehaviour
{
    public static MatchScoreboard Instance { get; private set; }
    [Serializable]
    public struct Row
    {
        // Legacy field name: stable scoreboard player number, not a live connection ID.
        public int ClientId;
        public string Name;
        public int Kills;
        public int Deaths;
        public int Streak;
        // Current FishNet connection ID. ClientId above remains the stable
        // scoreboard number across reconnects and host migration.
        public int ActiveClientId;
    }
    public struct Snapshot : IBroadcast { public Row[] Rows; }
    public struct SnapshotRequest : IBroadcast { }

    private readonly Dictionary<string, Row> _scores = new();
    private readonly Dictionary<NetworkConnection, string> _tokensByConnection = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<NetworkConnection, ServerGameplayValidation.RequestBudget> _requests = new(ConnectionReferenceComparer.Instance);
    private NetworkManager _manager;
    private RoundTimer _timer;
    private MultiplayerDisplayNames Names => _manager.GetComponent<MultiplayerDisplayNames>();
    private RejoinIdentityManager _identityManager;
    private bool _listening;
    private bool _receivedSnapshot;
    // Rows are values, including the public labels at publication time. Keep
    // this snapshot for results even when FishNet later retires a connection.
    private Snapshot _snapshot;
    private float _nextRequest;
    public string DisplayText { get; private set; } = "Waiting for scoreboard...";
    public int LocalStreak { get; private set; }
    public string PlayerNamesText { get; private set; } = "PLAYERS\n\nWaiting...";
    public string PlayerStatsText { get; private set; } = "KILLS / DEATHS";

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        _timer = GetComponent<RoundTimer>();
    }

    private void Start()
    {
        if (Instance != this) return;
        _manager = InstanceFinder.NetworkManager;
        if (_manager == null) return;
        _manager.ClientManager.RegisterBroadcast<Snapshot>(OnSnapshot);
        _manager.ClientManager.OnClientConnectionState += OnClientConnectionState;
        _manager.ServerManager.RegisterBroadcast<SnapshotRequest>(OnRequest);
        _manager.ServerManager.OnAuthenticationResult += OnAuthentication;
        _manager.ServerManager.OnRemoteConnectionState += OnConnectionState;
        _manager.ServerManager.OnServerConnectionState += OnServerState;
        if (Names != null)
            Names.Changed += OnNameChanged;
        _identityManager = _manager.GetComponent<RejoinIdentityManager>();
        if (_identityManager != null)
            _identityManager.ServerIdentityRegistered += OnServerIdentityRegistered;
        else
            Debug.LogError("[Scoreboard] RejoinIdentityManager is missing.", this);
        _listening = true;
        if (_manager.IsServerStarted)
        {
            foreach (NetworkConnection connection in _manager.ServerManager.Clients.Values) Register(connection);
            Publish();
        }
    }

    private void Update()
    {
        // Retry only initial acquisition, covering different client/server scene-load timing.
        if (!_listening || _receivedSnapshot || !_manager.IsClientStarted ||
            !_manager.ClientManager.Connection.IsAuthenticated || Time.unscaledTime < _nextRequest) return;
        _nextRequest = Time.unscaledTime + 1f;
        _manager.ClientManager.Broadcast(new SnapshotRequest(), Channel.Reliable);
    }

    private void Register(NetworkConnection connection)
    {
        if (connection == null || !connection.IsActive || !connection.IsAuthenticated ||
            _timer == null || _timer.ResultsLocked || _identityManager == null ||
            !_identityManager.TryGetPlayerToken(connection, out string playerToken)) return;

        Register(connection, playerToken);
    }

    private void Register(NetworkConnection connection, string playerToken)
    {
        if (connection == null || !connection.IsActive || !connection.IsAuthenticated ||
            string.IsNullOrWhiteSpace(playerToken)) return;

        _tokensByConnection[connection] = playerToken;
        if (!_scores.TryGetValue(playerToken, out Row row))
        {
            // Keep this number for the entire match, even across host migration.
            row = new Row
            {
                ClientId = AllocatePlayerNumber(connection.ClientId),
                ActiveClientId = connection.ClientId
            };
        }

        row.ActiveClientId = connection.ClientId;
        row.Name = LabelFor(connection, row.ClientId);
        _scores[playerToken] = row;
    }

    private string LabelFor(NetworkConnection connection, int playerNumber)
    {
        MultiplayerDisplayNames names = Names;
        if (names != null)
            return names.LabelFor(connection);
        return connection.IsLocalClient
            ? $"<Host> Player {playerNumber}"
            : $"Player {playerNumber}";
    }

    private void OnNameChanged(NetworkConnection connection)
    {
        if (TryGetPlayerToken(connection, out string playerToken) &&
            _scores.TryGetValue(playerToken, out Row row))
        {
            row.Name = LabelFor(connection, row.ClientId);
            _scores[playerToken] = row;
            Publish();
        }
    }

    private void OnAuthentication(NetworkConnection connection, bool authenticated)
    {
        if (!authenticated) return;
        Register(connection);
        Publish();
    }

    private int AllocatePlayerNumber(int preferred)
    {
        if (preferred >= 0 && !PlayerNumberInUse(preferred))
            return preferred;

        int number = 0;
        while (PlayerNumberInUse(number)) number++;
        return number;
    }

    private bool PlayerNumberInUse(int number)
    {
        foreach (Row row in _scores.Values)
            if (row.ClientId == number) return true;
        return false;
    }

    private static string DisconnectedName(int number)
    {
        return $"Player {number} (Disconnected)";
    }

    private void OnServerIdentityRegistered(
        NetworkConnection connection,
        string playerToken,
        bool isReturningPlayer)
    {
        Register(connection, playerToken);
        Publish();
    }

    private void OnConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState != RemoteConnectionState.Stopped || connection == null)
            return;

        _requests.Remove(connection);
        if (!_tokensByConnection.TryGetValue(connection, out string token)) return;
        _tokensByConnection.Remove(connection);
        // A replacement connection may already own the same persistent identity.
        foreach (var pair in _tokensByConnection)
            if (pair.Value == token && pair.Key.IsActive) return;

        if (_scores.TryGetValue(token, out Row row))
        {
            row.Name = DisconnectedName(row.ClientId);
            row.ActiveClientId = -1;
            _scores[token] = row;
            Publish();
        }
    }

    private void OnServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState != LocalConnectionState.Stopped) return;
        _requests.Clear();
        _tokensByConnection.Clear();
        _scores.Clear();
    }

    // Called only from Health's first positive-to-zero server transition, never an RPC.
    public void RecordDeath(NetworkConnection victim, NetworkConnection killer)
    {
        if (!_listening || !RoundTimer.AllowsGameplay(this) || victim == null ||
            !victim.IsActive || !victim.IsAuthenticated ||
            !TryGetPlayerToken(victim, out string victimToken) ||
            !_scores.TryGetValue(victimToken, out Row victimRow)) return;
        victimRow.Deaths++;
        victimRow.Streak = 0;
        _scores[victimToken] = victimRow;
        if (killer != null && killer != victim && killer.IsActive && killer.IsAuthenticated &&
            TryGetPlayerToken(killer, out string killerToken) &&
            _scores.TryGetValue(killerToken, out Row killerRow))
        {
            killerRow.Kills++;
            killerRow.Streak = CombatEffectRules.NextStreak(killerRow.Streak);
            MatchBoosts.Instance?.RewardServerStreak(killer, killerRow.Streak);
            _scores[killerToken] = killerRow;
        }
        Publish();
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

    public bool MigrationReady => _listening;

    public MatchMigrationState.Score[] CaptureMigrationScores()
    {
        var rows = new List<MatchMigrationState.Score>();
        foreach (var pair in _scores)
            rows.Add(new MatchMigrationState.Score { Token = pair.Key, Row = pair.Value });
        return rows.ToArray();
    }

    public void RestoreMigrationScores(MatchMigrationState.Score[] rows)
    {
        if (!_listening || !_manager.IsServerStarted || rows == null) return;
        _scores.Clear();
        _tokensByConnection.Clear();

        // Preserve all valid, unique player numbers first. Older checkpoints may
        // contain -1 or duplicated connection IDs; allocate those a free number.
        var deferred = new List<MatchMigrationState.Score>();
        foreach (var item in rows)
        {
            if (string.IsNullOrWhiteSpace(item.Token) || _scores.ContainsKey(item.Token)) continue;
            Row row = item.Row;
            if (row.ClientId < 0 || PlayerNumberInUse(row.ClientId))
            {
                deferred.Add(item);
                continue;
            }
            row.Name = DisconnectedName(row.ClientId);
            row.ActiveClientId = -1;
            _scores[item.Token] = row;
        }
        foreach (var item in deferred)
        {
            if (_scores.ContainsKey(item.Token)) continue;
            Row row = item.Row;
            row.ClientId = AllocatePlayerNumber(-1);
            row.Name = DisconnectedName(row.ClientId);
            row.ActiveClientId = -1;
            _scores[item.Token] = row;
        }

        // Only currently authenticated identities may receive an active name or
        // the host label. Reconnecting identities update the same existing row.
        foreach (NetworkConnection connection in _manager.ServerManager.Clients.Values) Register(connection);
        Publish();
    }

    private Snapshot CreateSnapshot()
    {
        var rows = new List<Row>(_scores.Count);
        foreach (var pair in _scores)
        {
            Row row = pair.Value;
            NetworkConnection activeConnection = null;
            foreach (var connectionAndToken in _tokensByConnection)
            {
                if (connectionAndToken.Value == pair.Key && connectionAndToken.Key.IsActive)
                {
                    activeConnection = connectionAndToken.Key;
                    break;
                }
            }

            if (activeConnection != null)
            {
                row.ActiveClientId = activeConnection.ClientId;
                row.Name = LabelFor(activeConnection, row.ClientId);
            }
            else
            {
                row.ActiveClientId = -1;
                row.Name = DisconnectedName(row.ClientId);
            }
            rows.Add(row);
        }
        rows.Sort((a, b) => a.ClientId.CompareTo(b.ClientId));
        return new Snapshot { Rows = rows.ToArray() };
    }

    private void Publish()
    {
        if (!_manager.IsServerStarted || _timer == null || _timer.ResultsLocked) return;
        _snapshot = CreateSnapshot();
        _manager.ServerManager.Broadcast(_snapshot, true, Channel.Reliable);
    }

    private void OnRequest(NetworkConnection sender, SnapshotRequest request, Channel channel)
    {
        if (!_manager.IsServerStarted || !sender.IsActive || !sender.IsAuthenticated) return;
        if (!_requests.TryGetValue(sender, out var budget))
        {
            budget = new ServerGameplayValidation.RequestBudget(2d, 4d);
            _requests.Add(sender, budget);
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (!budget.TryConsume(now))
        {
            if (budget.PermitRejectionLog(now)) Debug.Log($"[Request Limit] owner={sender.ClientId} kind=scoreboard rejected; no snapshot built.");
            return;
        }
        _manager.ServerManager.Broadcast(sender, _snapshot, true, Channel.Reliable);
    }

    private void OnSnapshot(Snapshot snapshot, Channel channel)
    {
        if (!_manager.IsServerStarted) _snapshot = snapshot;
        var text = new StringBuilder("PLAYER                         KILLS   DEATHS\n");
        var names = new StringBuilder("PLAYERS\n\n");
        var stats = new StringBuilder("KILLS / DEATHS / STREAK\n\n");
        LocalStreak = 0;
        foreach (Row row in snapshot.Rows ?? System.Array.Empty<Row>())
        {
            text.Append(row.Name).Append("     ").Append(row.Kills).Append("     ").Append(row.Deaths).Append('\n');
            names.Append(row.Name).Append('\n');
            stats.Append(row.Kills).Append(" / ").Append(row.Deaths).Append(" / ").Append(row.Streak).Append('\n');
            if (row.ActiveClientId == _manager.ClientManager.Connection.ClientId) LocalStreak = row.Streak;
        }
        PlayerNamesText = names.ToString();
        PlayerStatsText = stats.ToString();
        DisplayText = text.ToString();
        _receivedSnapshot = true;
    }

    private void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState != LocalConnectionState.Stopped) return;
        _receivedSnapshot = false;
        _nextRequest = 0f;
    }

    private void OnDestroy()
    {
        if (_listening && _manager != null)
        {
            _manager.ClientManager.UnregisterBroadcast<Snapshot>(OnSnapshot);
            _manager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            _manager.ServerManager.UnregisterBroadcast<SnapshotRequest>(OnRequest);
            _manager.ServerManager.OnAuthenticationResult -= OnAuthentication;
            _manager.ServerManager.OnRemoteConnectionState -= OnConnectionState;
            _manager.ServerManager.OnServerConnectionState -= OnServerState;
            if (Names != null) Names.Changed -= OnNameChanged;
            if (_identityManager != null)
                _identityManager.ServerIdentityRegistered -= OnServerIdentityRegistered;
        }
        _scores.Clear();
        _requests.Clear();
        _tokensByConnection.Clear();
        if (Instance == this) Instance = null;
    }
    public string toJson()
    {
        return JsonUtility.ToJson(_snapshot);
    }
}
