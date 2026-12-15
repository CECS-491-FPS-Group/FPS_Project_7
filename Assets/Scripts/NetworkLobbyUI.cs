using FishNet;
using FishNet.Connection;
using FishNet.Managing.Timing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

public class NetworkLobbyUI : NetworkBehaviour
{
    [Header("Player Slots UI")]
    public TextMeshProUGUI[] playerSlots = new TextMeshProUGUI[0];

    public TextMeshProUGUI[] statusSlots = new TextMeshProUGUI[0];
    public ConnectionBarsUI[] connectionBars = new ConnectionBarsUI[4];

    [Header("Local Button UI")]
    public Image readyButtonImage;
    public TextMeshProUGUI readyButtonText;
    
    [Header("Host Controls")]
    public Button startGameButton;

    [Header("Scene Transition Safety")]
    [Tooltip("Maximum time the host waits for every authenticated client to finish loading the lobby before starting the match.")]
    [SerializeField, Min(2f)] private float clientSceneReadyTimeoutSeconds = 15f;

    [Header("Ping & Lobby Settings")]
    [SerializeField, Range(1000, 60000)] private int maximumReportedPing = 60000;
    [SerializeField, Range(1, 16)] private int maximumPlayers = 4;

    private readonly SyncList<string> _playerNames = new SyncList<string>();
    private readonly SyncList<int> _playerIds = new SyncList<int>();
    private readonly SyncList<bool> _playerReady = new SyncList<bool>();
    private readonly SyncDictionary<int, int> _playerPings = new SyncDictionary<int, int>();
    private readonly SyncVar<int> _matchMinutes = new(RoundTimer.DefaultMinutes);
    public int MatchMinutes => _matchMinutes.Value;
    private TMP_Text _durationLabel;
    private Button _shorter, _longer;

    private TimeManager _timeManager;
    private MultiplayerDisplayNames _names;
    private RejoinIdentityManager _identityManager;
    private bool _transitionInProgress;
    private sealed class Requests
    {
        internal readonly ServerGameplayValidation.RequestBudget Ready = new(2, 4);
        internal readonly ServerGameplayValidation.RequestBudget Ping = new(2, 4);
    }
    private readonly Dictionary<NetworkConnection, Requests> _requests = new(ConnectionReferenceComparer.Instance);
    private readonly Vector3[] _referenceStatusCorners = new Vector3[4];
    private readonly Vector3[] _statusCorners = new Vector3[4];

    private void Awake()
    {
        foreach (var slot in playerSlots)
        {
            if (!slot) continue;
            slot.richText = false;
            slot.parseCtrlCharacters = false;
            slot.textWrappingMode = TextWrappingModes.NoWrap;
            slot.fontSizeMax = slot.fontSize;
            slot.fontSizeMin = 10f;
            slot.enableAutoSizing = true;
            slot.overflowMode = TextOverflowModes.Ellipsis;
        }
        _playerNames.OnChange += PlayerNames_OnChange;
        _playerIds.OnChange += PlayerIds_OnChange;
        _playerReady.OnChange += PlayerReady_OnChange;
        _playerPings.OnChange += PlayerPings_OnChange;
        _matchMinutes.OnChange += DurationChanged;
    }

    private void OnDestroy()
    {
        UnsubscribeFromIdentityManager();
        Canvas.willRenderCanvases -= AlignStatusColumn;
        _playerNames.OnChange -= PlayerNames_OnChange;
        _playerIds.OnChange -= PlayerIds_OnChange;
        _playerReady.OnChange -= PlayerReady_OnChange;
        _playerPings.OnChange -= PlayerPings_OnChange;
        _matchMinutes.OnChange -= DurationChanged;
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        _transitionInProgress = false;
        _matchMinutes.Value = NetworkManager.GetComponent<GameplayPlayerSpawner>().MatchMinutes;
        _playerNames.Clear();
        _playerIds.Clear();
        _playerReady.Clear();
        _playerPings.Clear();
        _requests.Clear();

        _names = NetworkManager.GetComponent<MultiplayerDisplayNames>();
        _names.Changed += RefreshName;
        ServerManager.OnAuthenticationResult += OnAuthenticationResult;
        ServerManager.OnRemoteConnectionState += OnClientConnectionState;
        SubscribeToIdentityManager();

        foreach (NetworkConnection connection in ServerManager.Clients.Values)
        {
            if (connection.IsAuthenticated && connection.IsLocalClient) TryAddPlayer(connection);
        }
        foreach (NetworkConnection connection in ServerManager.Clients.Values)
        {
            if (connection.IsAuthenticated && !connection.IsLocalClient) TryAddPlayer(connection);
        }
    }

    public override void OnStopServer()
    {
        if (_names != null) _names.Changed -= RefreshName;
        UnsubscribeFromIdentityManager();
        ServerManager.OnAuthenticationResult -= OnAuthenticationResult;
        ServerManager.OnRemoteConnectionState -= OnClientConnectionState;
        _requests.Clear();
        base.OnStopServer();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        // FishNet may identify the local host after the server admitted its connection.
        if (IsServerInitialized) RefreshName(LocalConnection);
        CreateDurationControls();
        UpdateDuration();
        UpdateUI();

        // Subscribe after the UI has initialized so this runs after normal
        // Canvas layout work and can correct labels with different parents.
        Canvas.willRenderCanvases -= AlignStatusColumn;
        Canvas.willRenderCanvases += AlignStatusColumn;

        _timeManager = InstanceFinder.TimeManager;
        if (_timeManager != null) _timeManager.OnRoundTripTimeUpdated += OnLocalRoundTripTimeUpdated;
    }

    public override void OnStopClient()
    {
        Canvas.willRenderCanvases -= AlignStatusColumn;
        if (_timeManager != null) _timeManager.OnRoundTripTimeUpdated -= OnLocalRoundTripTimeUpdated;
        _timeManager = null;
        base.OnStopClient();
    }

    private void TryAddPlayer(NetworkConnection connection)
    {
        if (connection == null || !connection.IsActive || !connection.IsAuthenticated) return;
        if (_playerIds.IndexOf(connection.ClientId) >= 0) return;
        if (_playerIds.Count >= maximumPlayers) { connection.Disconnect(true); return; }

        _playerIds.Add(connection.ClientId);
        _playerReady.Add(GetRestoredReadyState(connection));
        _playerNames.Add(_names.LabelFor(connection));

        _playerPings[connection.ClientId] = 0;
        _requests[connection] = new Requests();
        Debug.Log($"[Lobby] Admitted FishNet client {connection.ClientId}, roster {_playerIds.Count}/{maximumPlayers} at {System.DateTime.UtcNow:HH:mm:ss.fff}Z.");
    }
    
    private void OnAuthenticationResult(NetworkConnection connection, bool authenticated)
    {
        if (authenticated) TryAddPlayer(connection);
    }

    private void SubscribeToIdentityManager()
    {
        UnsubscribeFromIdentityManager();
        _identityManager = RejoinIdentityManager.Instance;

        if (_identityManager != null)
        {
            _identityManager.ServerIdentityRegistered +=
                OnServerIdentityRegistered;
        }
    }

    private void UnsubscribeFromIdentityManager()
    {
        if (_identityManager != null)
        {
            _identityManager.ServerIdentityRegistered -=
                OnServerIdentityRegistered;
        }

        _identityManager = null;
    }

    private bool GetRestoredReadyState(NetworkConnection connection)
    {
        if (connection == null ||
            _identityManager == null ||
            !_identityManager.TryGetPlayerToken(
                connection,
                out string playerToken) ||
            LanHostMigrationManager.Instance == null ||
            !LanHostMigrationManager.Instance.TryGetServerPlayerReady(
                playerToken,
                out bool isReady))
        {
            return false;
        }

        return isReady;
    }

    private void OnServerIdentityRegistered(
        NetworkConnection connection,
        string playerToken,
        bool isReturningPlayer)
    {
        if (connection == null || !connection.IsAuthenticated)
            return;

        TryAddPlayer(connection);

        int playerIndex = _playerIds.IndexOf(connection.ClientId);
        if (playerIndex < 0 || playerIndex >= _playerReady.Count)
            return;

        bool restoredReady = false;
        if (LanHostMigrationManager.Instance != null)
        {
            LanHostMigrationManager.Instance.TryGetServerPlayerReady(
                playerToken,
                out restoredReady);
        }

        if (_playerReady[playerIndex] != restoredReady)
            _playerReady[playerIndex] = restoredReady;
    }

    private void OnClientConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState != RemoteConnectionState.Stopped) return;
        _requests.Remove(connection);

        int playerIndex = _playerIds.IndexOf(connection.ClientId);
        if (playerIndex >= 0)
        {
            _playerNames.RemoveAt(playerIndex);
            _playerIds.RemoveAt(playerIndex);
            _playerReady.RemoveAt(playerIndex);
        }
        _playerPings.Remove(connection.ClientId);
        UpdateUI(); // Recompute ready/start eligibility from the final remaining roster.
    }

    private void RefreshName(NetworkConnection connection)
    {
        if (connection == null || !_requests.ContainsKey(connection)) return;
        int index = _playerIds.IndexOf(connection.ClientId);
        if (index < 0) return;
        string label = _names.LabelFor(connection);
        if (_playerNames[index] != label) _playerNames[index] = label;
    }

    private void OnLocalRoundTripTimeUpdated(long roundTripTimeMs)
    {
        long clampedPing = System.Math.Min(System.Math.Max(roundTripTimeMs, 0L), maximumReportedPing);
        ReportPingServerRpc((int)clampedPing);
    }

    [ServerRpc(RequireOwnership = false)]
    private void ReportPingServerRpc(int pingMs, NetworkConnection sender = null)
    {
        if (!AdmitLobbyRequest(sender, false)) return;
        int playerIndex = _playerIds.IndexOf(sender.ClientId);
        if (playerIndex < 0) return;

        int safePing = Mathf.Clamp(pingMs, 0, maximumReportedPing);
        if (_playerPings.TryGetValue(sender.ClientId, out int oldPing) && oldPing == safePing) return;
        _playerPings[sender.ClientId] = safePing;
    }

    private void PlayerNames_OnChange(SyncListOperation op, int index, string old, string newItem, bool asServer) { UpdateUI(); }
    private void PlayerIds_OnChange(SyncListOperation op, int index, int old, int newItem, bool asServer) { UpdateUI(); }
    private void PlayerReady_OnChange(SyncListOperation op, int index, bool old, bool newItem, bool asServer) { UpdateUI(); }
    private void PlayerPings_OnChange(SyncDictionaryOperation op, int clientId, int ping, bool asServer) { UpdateUI(); }

    private void CreateDurationControls()
    {
        if (!startGameButton || _durationLabel) return;
        var panel = startGameButton.transform.parent;
        // The open row between the roster and the existing action buttons.
        _durationLabel = IntegrationUi.Text(panel, "", new Vector2(0, -128), new Vector2(235, 46), 24);
        _durationLabel.name = "MatchDuration";
        if (!IsHostInitialized) return;
        _shorter = IntegrationUi.Button(panel, "-", new Vector2(-145, -128),
            () => TrySetMatchMinutes(MatchMinutes - 1), new Vector2(46, 42));
        _longer = IntegrationUi.Button(panel, "+", new Vector2(145, -128),
            () => TrySetMatchMinutes(MatchMinutes + 1), new Vector2(46, 42));
        _shorter.GetComponentInChildren<TMP_Text>().fontSize = 30;
        _longer.GetComponentInChildren<TMP_Text>().fontSize = 30;
    }

    private void DurationChanged(int previous, int next, bool asServer) => UpdateDuration();

    private void UpdateDuration()
    {
        if (_durationLabel) _durationLabel.text = $"Match length: {MatchMinutes} min";
        if (_shorter) _shorter.interactable = !_transitionInProgress && MatchMinutes > RoundTimer.MinMinutes;
        if (_longer) _longer.interactable = !_transitionInProgress && MatchMinutes < RoundTimer.MaxMinutes;
    }

    // Local host UI only. There is no client-to-server settings RPC.
    private bool TrySetMatchMinutes(int minutes)
    {
        if (!IsHostInitialized || !IsSpawned || _transitionInProgress || !LocalConnection.IsActive ||
            !LocalConnection.IsAuthenticated || _playerIds.IndexOf(LocalConnection.ClientId) < 0 ||
            minutes < RoundTimer.MinMinutes || minutes > RoundTimer.MaxMinutes) return false;
        _matchMinutes.Value = minutes;
        return true;
    }

    private void UpdateUI()
    {
        AlignStatusColumn();

        for (int i = 0; i < playerSlots.Length; i++)
        {
            if (playerSlots[i]) playerSlots[i].text = "Waiting . . .";
            if (i < statusSlots.Length && statusSlots[i]) statusSlots[i].text = "";
        }

        for (int i = 0; i < connectionBars.Length; i++)
        {
            if (connectionBars[i]) connectionBars[i].gameObject.SetActive(false);
        }

        // Each SyncList can notify independently while an entry is arriving or leaving.
        int visiblePlayerCount = Mathf.Min(Mathf.Min(_playerNames.Count, playerSlots.Length),
            Mathf.Min(_playerIds.Count, _playerReady.Count));

        for (int i = 0; i < visiblePlayerCount; i++)
        {
            if (playerSlots[i]) playerSlots[i].text = _playerNames[i];

            if (i < statusSlots.Length && statusSlots[i])
            {
                statusSlots[i].text = _playerReady[i] ? "<color=green>Ready</color>" : "<color=red>Not Ready</color>";
            }

            if (i >= connectionBars.Length || !connectionBars[i]) continue;

            ConnectionBarsUI bars = connectionBars[i];
            bars.gameObject.SetActive(true);

            if (i < _playerIds.Count && _playerPings.TryGetValue(_playerIds[i], out int pingMs))
            {
                bars.SetLatencyMs(pingMs);
            }
            else
            {
                bars.SetUnavailable();
            }
        }

        if (IsClientInitialized && LocalConnection.IsValid && readyButtonText && readyButtonImage)
        {
            int myIndex = _playerIds.IndexOf(LocalConnection.ClientId);
            if (myIndex >= 0 && myIndex < _playerReady.Count)
            {
                if (_playerReady[myIndex])
                {
                    readyButtonText.text = "CANCEL";
                    readyButtonImage.color = new Color32(200, 50, 50, 255);
                }
                else
                {
                    readyButtonText.text = "READY";
                    readyButtonImage.color = new Color32(50, 150, 50, 255);
                }
            }
        }
        // Start Game Button Logic
        if (startGameButton)
        {
            // Assume everyone is ready, as long as there is at least 1 person in the lobby
            bool allReady = _playerReady.Count > 0;
            
            // Loop through and check if anyone is slacking
            for (int i = 0; i < _playerReady.Count; i++)
            {
                if (!_playerReady[i])
                {
                    allReady = false;
                    break;
                }
            }
            
            // The button is only clickable if EVERYONE is ready AND this computer is the Host
            startGameButton.interactable = allReady && IsServerStarted && !_transitionInProgress;
        }
    }

    // Keep every Ready label in one fixed on-screen column while preserving
    // the Y position of each player's row.
    private void AlignStatusColumn()
    {
        if (statusSlots == null || statusSlots.Length < 2) return;

        TextMeshProUGUI referenceText = null;
        for (int i = 0; i < statusSlots.Length; i++)
        {
            if (!statusSlots[i]) continue;
            referenceText = statusSlots[i];
            break;
        }

        if (!referenceText) return;

        RectTransform referenceRect = referenceText.rectTransform;
        referenceRect.GetWorldCorners(_referenceStatusCorners);
        float referenceRightEdge = Mathf.Max(
            _referenceStatusCorners[2].x,
            _referenceStatusCorners[3].x);

        for (int i = 0; i < statusSlots.Length; i++)
        {
            TextMeshProUGUI statusText = statusSlots[i];
            if (!statusText || statusText == referenceText) continue;

            RectTransform statusRect = statusText.rectTransform;

            Vector4 margin = statusText.margin;
            if (!Mathf.Approximately(margin.x, referenceText.margin.x) ||
                !Mathf.Approximately(margin.z, referenceText.margin.z))
            {
                margin.x = referenceText.margin.x;
                margin.z = referenceText.margin.z;
                statusText.margin = margin;
            }

            if (statusText.alignment != referenceText.alignment)
                statusText.alignment = referenceText.alignment;

            // Compare rendered world-space edges rather than local Pos X.
            // This works even when rows use different RectTransform parents.
            statusRect.GetWorldCorners(_statusCorners);
            float statusRightEdge = Mathf.Max(_statusCorners[2].x, _statusCorners[3].x);
            float horizontalCorrection = referenceRightEdge - statusRightEdge;

            if (Mathf.Abs(horizontalCorrection) > 0.01f)
            {
                Vector3 worldPosition = statusRect.position;
                worldPosition.x += horizontalCorrection;
                statusRect.position = worldPosition;
            }
        }
    }

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (UnityEngine.InputSystem.Keyboard.current?.f10Key.wasPressedThisFrame == true) DevelopmentLobbyProbe();
#endif
        // Overrides the FPS controller's attempt to lock the mouse while the Lobby is open
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    public void ReadyUpClicked()
    {
        CmdToggleReady();
    }

    [ServerRpc(RequireOwnership = false)]
    public void CmdToggleReady(NetworkConnection caller = null)
    {
        // FishNet injects the authenticated sender; clients cannot name another roster entry.
        if (!AdmitLobbyRequest(caller, true)) return;
        int index = _playerIds.IndexOf(caller.ClientId);
        if (index != -1)
        {
            bool isReady = !_playerReady[index];
            _playerReady[index] = isReady;

            RejoinIdentityManager identityManager =
                RejoinIdentityManager.Instance;
            if (identityManager != null &&
                identityManager.TryGetPlayerToken(
                    caller,
                    out string playerToken) &&
                LanHostMigrationManager.Instance != null)
            {
                LanHostMigrationManager.Instance.TrySetServerPlayerReady(
                    playerToken,
                    isReady);
            }
        }
    }

    private bool AdmitLobbyRequest(NetworkConnection sender, bool ready)
    {
        if (!IsServerInitialized || !IsSpawned || _transitionInProgress || sender == null ||
            !sender.IsActive || !sender.IsAuthenticated || !_requests.TryGetValue(sender, out Requests requests)) return false;
        var budget = ready ? requests.Ready : requests.Ping;
        double now = Time.realtimeSinceStartupAsDouble;
        if (budget.TryConsume(now)) return true;
        if (budget.PermitRejectionLog(now)) Debug.Log($"[Request Limit] owner={sender.ClientId} kind={(ready ? "ready" : "ping")} rejected; no lobby mutation.");
        return false;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private double _nextDevelopmentProbe;
    private void DevelopmentLobbyProbe()
    {
        if (!IsClientInitialized || !LocalConnection.IsAuthenticated || Time.unscaledTimeAsDouble < _nextDevelopmentProbe) return;
        _nextDevelopmentProbe = Time.unscaledTimeAsDouble + 5;
        Debug.Log("[Request TEST] F10 lobby: 32 ready toggles and 32 ping reports. Inspect final readiness before starting.");
        for (int i = 0; i < 32; i++) { CmdToggleReady(); ReportPingServerRpc(i * 100); }
    }
#endif

    public void StartGameClicked()
    {
        if (!IsHostInitialized || _transitionInProgress ||
            MatchMinutes < RoundTimer.MinMinutes || MatchMinutes > RoundTimer.MaxMinutes) return;

        // Recheck the server's connected roster rather than trusting button state.
        bool hasPlayers = false;
        foreach (NetworkConnection connection in ServerManager.Clients.Values)
        {
            if (!connection.IsActive || !connection.IsAuthenticated) continue;
            int index = _playerIds.IndexOf(connection.ClientId);
            if (index < 0 || index >= _playerReady.Count || !_playerReady[index]) return;
            hasPlayers = true;
        }
        if (!hasPlayers) return;

        _transitionInProgress = true;
        NetworkManager.GetComponent<GameplayPlayerSpawner>().MatchMinutes = MatchMinutes;
        UpdateDuration();
        if (startGameButton) startGameButton.interactable = false;
        StartCoroutine(TransitionToGame());
    }
    
    private IEnumerator TransitionToGame()
    {
        // A player can press Ready before FishNet has finished that client's
        // starting-scene handshake. Starting a global replacement during that
        // window can leave the newest client without the gameplay scene's
        // ordinary objects (for example, TerrainGenerator).
        float timeoutAt = Time.realtimeSinceStartup +
                          Mathf.Max(2f, clientSceneReadyTimeoutSeconds);
        int lastReportedWaitingClient = int.MinValue;

        while (true)
        {
            if (!IsServerStarted)
            {
                CancelGameTransition();
                yield break;
            }

            bool everyoneLoaded = AllAuthenticatedClientsLoadedStartScenes(
                out int waitingClientId,
                out int authenticatedClientCount);

            if (everyoneLoaded && authenticatedClientCount > 0)
            {
                Debug.Log(
                    $"[LobbyTransition] All {authenticatedClientCount} authenticated " +
                    "clients finished the lobby-scene handshake.",
                    this);
                break;
            }

            if (waitingClientId != lastReportedWaitingClient)
            {
                lastReportedWaitingClient = waitingClientId;
                Debug.Log(
                    $"[LobbyTransition] Waiting for client {waitingClientId} " +
                    "to finish loading its starting scenes.",
                    this);
            }

            if (Time.realtimeSinceStartup >= timeoutAt)
            {
                Debug.LogWarning(
                    $"[LobbyTransition] Match start cancelled because client " +
                    $"{waitingClientId} did not finish loading the lobby within " +
                    $"{clientSceneReadyTimeoutSeconds:0.#} seconds. Try Start Game again.",
                    this);
                CancelGameTransition();
                yield break;
            }

            yield return null;
        }

        // Only hide the lobby after every client is safe to transition.
        RpcHideLobby();
        yield return new WaitForSecondsRealtime(0.25f);

        if (!IsServerStarted)
        {
            CancelGameTransition();
            yield break;
        }

        // Let FishNet own the scene object's deinitialization. Manually
        // despawning this NetworkBehaviour immediately before the scene load
        // creates another ordering race between despawn and load messages.
        SceneLoadData sld = new SceneLoadData("RoundImplementation");
        sld.ReplaceScenes = ReplaceOption.All;
        var networkManager = InstanceFinder.NetworkManager;

        Debug.Log(
            "[LobbyTransition] Loading RoundImplementation as a global FishNet scene.",
            this);
        networkManager.SceneManager.LoadGlobalScenes(sld);
    }

    private bool AllAuthenticatedClientsLoadedStartScenes(
        out int waitingClientId,
        out int authenticatedClientCount)
    {
        waitingClientId = -1;
        authenticatedClientCount = 0;

        foreach (NetworkConnection connection in ServerManager.Clients.Values)
        {
            if (connection == null ||
                !connection.IsActive ||
                !connection.IsAuthenticated)
            {
                continue;
            }

            authenticatedClientCount++;

            if (!connection.LoadedStartScenes(true))
            {
                waitingClientId = connection.ClientId;
                return false;
            }
        }

        return true;
    }

    private void CancelGameTransition()
    {
        _transitionInProgress = false;
        UpdateUI();
    }

    [ObserversRpc]
    public void RpcHideLobby()
    {
        foreach (TextMeshProUGUI slot in playerSlots)
        {
            if (!slot) continue;
            Canvas canvas = slot.GetComponentInParent<Canvas>();
            if (!canvas) continue;

            Canvas lobbyCanvas = canvas.rootCanvas;
            foreach (GraphicRaycaster raycaster in lobbyCanvas.GetComponentsInChildren<GraphicRaycaster>(true))
                raycaster.enabled = false;
            foreach (Canvas childCanvas in lobbyCanvas.GetComponentsInChildren<Canvas>(true))
                childCanvas.enabled = false;
            break;
        }
    }
}
