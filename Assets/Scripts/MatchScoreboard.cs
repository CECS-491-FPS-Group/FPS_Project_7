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
        public int ClientId;
        public string Name;
        public int Kills;
        public int Deaths;
        public int Streak;
    }
    public struct Snapshot : IBroadcast { public Row[] Rows; }
    public struct SnapshotRequest : IBroadcast { }

    private readonly Dictionary<NetworkConnection, Row> _scores = new(ConnectionReferenceComparer.Instance);
    private readonly Dictionary<NetworkConnection, ServerGameplayValidation.RequestBudget> _requests = new(ConnectionReferenceComparer.Instance);
    private NetworkManager _manager;
    private RoundTimer _timer;
    private MultiplayerDisplayNames Names => _manager.GetComponent<MultiplayerDisplayNames>();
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
        _manager.ServerManager.RegisterBroadcast<SnapshotRequest>(OnRequest);
        _manager.ServerManager.OnAuthenticationResult += OnAuthentication;
        _manager.ServerManager.OnRemoteConnectionState += OnConnectionState;
        _manager.ServerManager.OnServerConnectionState += OnServerState;
        Names.Changed += OnNameChanged;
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
        if (!connection.IsActive || !connection.IsAuthenticated || _scores.ContainsKey(connection) ||
            _timer == null || _timer.ResultsLocked) return;
        _scores.Add(connection, new Row { ClientId = connection.ClientId });
    }

    private void OnNameChanged(NetworkConnection connection)
    {
        if (_scores.ContainsKey(connection)) Publish();
    }

    private void OnAuthentication(NetworkConnection connection, bool authenticated)
    {
        if (!authenticated) return;
        Register(connection);
        Publish();
    }

    private void OnConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState != RemoteConnectionState.Stopped) return;
        _requests.Remove(connection);
        if (_scores.Remove(connection)) Publish();
    }

    private void OnServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped) { _requests.Clear(); _scores.Clear(); }
    }

    // Called only from Health's first positive-to-zero server transition, never an RPC.
    public void RecordDeath(NetworkConnection victim, NetworkConnection killer)
    {
        if (!_listening || !RoundTimer.AllowsGameplay(this) || victim == null ||
            !victim.IsActive || !victim.IsAuthenticated || !_scores.TryGetValue(victim, out Row victimRow)) return;
        victimRow.Deaths++;
        victimRow.Streak = 0;
        _scores[victim] = victimRow;
        if (killer != null && killer != victim && killer.IsActive && killer.IsAuthenticated &&
            _scores.TryGetValue(killer, out Row killerRow))
        {
            killerRow.Kills++;
            killerRow.Streak = CombatEffectRules.NextStreak(killerRow.Streak);
            MatchBoosts.Instance?.RewardServerStreak(killer, killerRow.Streak);
            _scores[killer] = killerRow;
        }
        Publish();
    }

    private Snapshot CreateSnapshot()
    {
        var rows = new List<Row>(_scores.Count);
        var names = Names;
        foreach (var pair in _scores)
        {
            Row row = pair.Value;
            row.Name = names.LabelFor(pair.Key);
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
            if (row.ClientId == _manager.ClientManager.Connection.ClientId) LocalStreak = row.Streak;
        }
        PlayerNamesText = names.ToString();
        PlayerStatsText = stats.ToString();
        DisplayText = text.ToString();
        _receivedSnapshot = true;
    }

    private void OnDestroy()
    {
        if (_listening && _manager != null)
        {
            _manager.ClientManager.UnregisterBroadcast<Snapshot>(OnSnapshot);
            _manager.ServerManager.UnregisterBroadcast<SnapshotRequest>(OnRequest);
            _manager.ServerManager.OnAuthenticationResult -= OnAuthentication;
            _manager.ServerManager.OnRemoteConnectionState -= OnConnectionState;
            _manager.ServerManager.OnServerConnectionState -= OnServerState;
            if (Names != null) Names.Changed -= OnNameChanged;
        }
        _scores.Clear();
        _requests.Clear();
        if (Instance == this) Instance = null;
    }
    public string toJson()
    {
        return JsonUtility.ToJson(_snapshot);
    }
}
