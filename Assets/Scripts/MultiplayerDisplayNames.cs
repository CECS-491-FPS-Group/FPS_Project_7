using System;
using System.Collections.Generic;
using System.Globalization;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

// Lives on the persistent NetworkManager. FishNet authenticates the sending
// connection, but the player host has no proof of PlayFab account ownership.
[DisallowMultipleComponent]
public sealed class MultiplayerDisplayNames : MonoBehaviour
{
    public struct Submission : IBroadcast { public string Name; }

    private sealed class Entry
    {
        internal readonly ServerGameplayValidation.RequestBudget Budget = new(1, 3);
        internal string Name;
    }

    private readonly Dictionary<NetworkConnection, Entry> _entries = new(ConnectionReferenceComparer.Instance);
    private NetworkManager _manager;
    private PlayfabLoginManager _account;
    internal event Action<NetworkConnection> Changed;

    private void Awake()
    {
        _manager = GetComponent<NetworkManager>();
        _manager.ServerManager.RegisterBroadcast<Submission>(Receive, true);
        _manager.ServerManager.OnRemoteConnectionState += RemoteState;
        _manager.ServerManager.OnServerConnectionState += ServerState;
        _manager.ClientManager.OnAuthenticated += SubmitLocalName;
    }

    private void Start()
    {
        _account = PlayfabLoginManager.Instance;
        if (_account != null) _account.DisplayNameAvailable += SubmitLocalName;
        SubmitLocalName(); // Covers a connection already authenticated during startup.
    }

    private void OnDestroy()
    {
        if (_account != null) _account.DisplayNameAvailable -= SubmitLocalName;
        if (_manager == null) return;
        _manager.ClientManager.OnAuthenticated -= SubmitLocalName;
        _manager.ServerManager.UnregisterBroadcast<Submission>(Receive);
        _manager.ServerManager.OnRemoteConnectionState -= RemoteState;
        _manager.ServerManager.OnServerConnectionState -= ServerState;
    }

    private void SubmitLocalName()
    {
        if (!_manager.IsClientStarted || !_manager.ClientManager.Connection.IsActive ||
            _account == null || !_account.loggedIn) return;
        string name = Validate(_account.username);
        if (name != null) _manager.ClientManager.Broadcast(new Submission { Name = name }, Channel.Reliable);
    }

    private void Receive(NetworkConnection sender, Submission message, Channel channel)
    {
        if (!_manager.IsServerStarted || sender == null || !sender.IsActive || !sender.IsAuthenticated ||
            !_manager.ServerManager.Clients.TryGetValue(sender.ClientId, out var current) ||
            !ReferenceEquals(current, sender)) return;

        if (!_entries.TryGetValue(sender, out Entry entry)) _entries.Add(sender, entry = new Entry());
        // Only the first valid name sticks. Missing/invalid profiles never lock in a fallback.
        if (entry.Name != null || !entry.Budget.TryConsume(Time.realtimeSinceStartupAsDouble)) return;
        entry.Name = Validate(message.Name);
        if (entry.Name != null) Changed?.Invoke(sender);
    }

    internal string LabelFor(NetworkConnection connection)
    {
        _entries.TryGetValue(connection, out Entry entry);
        string name = entry?.Name ?? $"Player {connection.ClientId}";
        return connection.IsLocalClient ? "<Host> " + name : name;
    }

    private void RemoteState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped) _entries.Remove(connection);
    }

    private void ServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped) _entries.Clear();
    }

    // PlayFab titles use 3–25 characters. Bound work before trimming. Keep names
    // on one line and reserve markup, escapes and the host marker for the game.
    private static string Validate(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 25) return null;
        string name = value.Trim(' ');
        if (name.Length < 3) return null;
        bool hasLetterOrDigit = false;
        int remainingMarks = 0;
        foreach (char c in name)
        {
            if (char.IsLetterOrDigit(c))
            {
                hasLetterOrDigit = true;
                remainingMarks = 2; // Allow accents, without stacks spilling into another row.
            }
            else if (" ._-'’!#".IndexOf(c) >= 0) remainingMarks = 0;
            else
            {
                var category = char.GetUnicodeCategory(c);
                if (remainingMarks == 0 || (category != UnicodeCategory.NonSpacingMark &&
                    category != UnicodeCategory.SpacingCombiningMark)) return null;
                remainingMarks--;
            }
        }
        return hasLetterOrDigit ? name : null;
    }
}
