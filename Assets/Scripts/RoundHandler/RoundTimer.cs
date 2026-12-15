using System;
using FishNet;
using FishNet.Broadcast;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

public class RoundTimer : MonoBehaviour
{
    internal const int MinMinutes = 3, DefaultMinutes = 5, MaxMinutes = 12;
    internal static RoundTimer Instance { get; private set; }

    [Min(0)] public int preGameLength = 15;
    [Min(0)] public int gameLength = DefaultMinutes * 60;
    [Min(0)] public int postGameLength = 15;

    [Header("Passive Income")]
    [Min(0)] public int passiveIncomeAmount = 50;
    [Min(0.1f)] public float passiveIncomeInterval = 30f;

    public enum gameStates { PREGAME = 0, GAME = 1, POSTGAME = 2 }

    [HideInInspector] public bool timerIsRunning;
    [HideInInspector] public string timeText;
    [HideInInspector] public gameStates currentState;
    [HideInInspector] public string currentStateName;

    public struct RoundSnapshot : IBroadcast
    {
        public gameStates Phase;
        public uint DeadlineTick;
        public bool Running;
        public int GameLength;
    }

    private NetworkManager _networkManager;
    private uint _deadlineTick;
    private uint _nextSnapshotTick;
    private uint _nextIncomeTick;
    private bool _serverStartedRound;
    private bool _matchEndRequested;

    // Keep deadlines on FishNet's tick grid. A signed difference also handles
    // a wrapping tick counter for these short intervals.
    private int TicksUntil(uint tick) => unchecked((int)(tick - _networkManager.TimeManager.Tick));
    private uint IncomeIntervalTicks => (uint)Mathf.CeilToInt(Mathf.Max(.1f, passiveIncomeInterval) * _networkManager.TimeManager.TickRate);

    // FishNet may dispatch requests before this frame's Update. The end tick
    // already belongs to POSTGAME, even if the last published phase was GAME.
    internal static bool AllowsGameplay(Component source)
    {
        var round = Instance;
        return round != null && round.gameObject.scene == source.gameObject.scene &&
            round._networkManager != null && round._networkManager.IsServerStarted &&
            round.timerIsRunning && round.currentState == gameStates.GAME && round.TicksUntil(round._deadlineTick) > 0;
    }

    internal bool ResultsLocked => currentState == gameStates.POSTGAME ||
        (currentState == gameStates.GAME && !AllowsGameplay(this));

    private void Awake() => Instance = this;

    private void Start()
    {
        timerIsRunning = false;
        currentStateName = "Waiting";
        timeText = "00:00";
        _networkManager = InstanceFinder.NetworkManager;
        if (_networkManager == null)
        {
            Debug.LogError("[RoundTimer] No NetworkManager found.", this);
            enabled = false;
            return;
        }

        if (_networkManager.IsServerStarted)
        {
            var spawner = _networkManager.GetComponent<GameplayPlayerSpawner>();
            if (spawner != null) gameLength = spawner.MatchMinutes * 60;
            _networkManager.TimeManager.OnPreTick += AdvancePhases;
        }
        _networkManager.ClientManager.RegisterBroadcast<RoundSnapshot>(OnSnapshot);
        if (GetComponent<MatchScoreboard>() == null) gameObject.AddComponent<MatchScoreboard>();
        if (GetComponent<MatchBoosts>() == null) gameObject.AddComponent<MatchBoosts>();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_networkManager != null && _networkManager.IsServerStarted) _networkManager.GetComponent<AimIncidentRecorder>()?.FinishScene(gameObject.scene);
        if (_networkManager != null)
        {
            if (_networkManager.TimeManager != null) _networkManager.TimeManager.OnPreTick -= AdvancePhases;
            _networkManager.ClientManager.UnregisterBroadcast<RoundSnapshot>(OnSnapshot);
        }
    }

    public bool MigrationReady => _networkManager != null;

    public bool CaptureMigrationState(ref MatchMigrationState.Checkpoint state)
    {
        if (!MigrationReady || !_networkManager.IsServerStarted || !_serverStartedRound)
            return false;

        var clock = _networkManager.TimeManager;
        double now = clock.TicksToTime(clock.Tick);
        int remainingTicks = timerIsRunning ? Math.Max(0, TicksUntil(_deadlineTick)) : 0;
        int incomeTicks = timerIsRunning && currentState == gameStates.GAME
            ? Math.Max(0, TicksUntil(_nextIncomeTick))
            : -1;

        state.CapturedAt = now;
        state.Phase = currentState;
        state.Running = timerIsRunning;
        state.Remaining = remainingTicks / (double)clock.TickRate;
        state.IncomeRemaining = incomeTicks < 0
            ? -1d
            : incomeTicks / (double)clock.TickRate;
        return true;
    }

    public void RestoreMigrationState(MatchMigrationState.Checkpoint state)
    {
        if (!MigrationReady || !_networkManager.IsServerStarted || !state.Valid) return;

        var clock = _networkManager.TimeManager;
        uint nowTick = clock.Tick;
        uint remainingTicks = (uint)Math.Ceiling(Math.Max(0d, state.Remaining) * clock.TickRate);

        _serverStartedRound = true;
        _matchEndRequested = false;
        SetPhase(state.Phase);
        timerIsRunning = state.Running;
        _deadlineTick = nowTick + remainingTicks;
        _nextIncomeTick = state.IncomeRemaining < 0d
            ? 0u
            : nowTick + (uint)Math.Ceiling(Math.Max(0d, state.IncomeRemaining) * clock.TickRate);
        SendSnapshot();
        Debug.Log($"[HostMigration] Restored round {currentStateName}, {state.Remaining:0.0}s remaining.", this);
    }

    private void Update()
    {
        if (_networkManager == null) return;
        if (_networkManager.IsServerStarted && LanHostMigrationManager.MatchRestorePending) return;

        var clock = _networkManager.TimeManager;
        if (_networkManager.IsServerStarted)
        {
            if (!_serverStartedRound)
            {
                _serverStartedRound = true;
                BeginPhase(gameStates.PREGAME, clock.Tick, preGameLength);
            }

            AdvancePhases();

            if (!timerIsRunning && currentState == gameStates.POSTGAME && !_matchEndRequested)
            {
                _matchEndRequested = true;
                _networkManager.GetComponent<GameplayPlayerSpawner>().ReturnToLobby();
            }

            // Phase transitions take precedence, including at the GAME end boundary.
            if (AllowsGameplay(this) && TicksUntil(_nextIncomeTick) <= 0)
            {
                if (TrackPlayerCurrency.instance != null)
                    TrackPlayerCurrency.instance.AddCurrencyToRegisteredPlayers(passiveIncomeAmount);

                // One payout at most per frame; never burst-catch-up missed intervals.
                _nextIncomeTick = clock.Tick + IncomeIntervalTicks;
            }

            // Continue after stopping so late listeners also receive Postgame 00:00.
            if (TicksUntil(_nextSnapshotTick) <= 0) SendSnapshot();
        }

        int remaining = timerIsRunning ? Math.Max(0, TicksUntil(_deadlineTick)) : 0;
        int seconds = (remaining + clock.TickRate - 1) / clock.TickRate;
        timeText = string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
    }

    // Run before incoming tick data and after the clock advances in Update.
    // Carry the old deadline forward so a slow frame cannot extend a phase.
    private void AdvancePhases()
    {
        if (!_networkManager.IsServerStarted) return;
        while (timerIsRunning && TicksUntil(_deadlineTick) <= 0)
        {
            switch (currentState)
            {
                case gameStates.PREGAME:
                    BeginPhase(gameStates.GAME, _deadlineTick, gameLength);
                    GameObject.Find("PlayfabLoginManager(Clone)").GetComponent<PlayfabLoginManager>().UploadMatchResult(20);
                    break;
                case gameStates.GAME:
                    BeginPhase(gameStates.POSTGAME, _deadlineTick, postGameLength);
                    break;
                case gameStates.POSTGAME:
                    timerIsRunning = false;
                    SendSnapshot();
                    if (!_matchEndRequested)
                    {
                        _matchEndRequested = true;
                        _networkManager.GetComponent<GameplayPlayerSpawner>().ReturnToLobby();
                    }
                    break;
            }
        }
    }

    private void BeginPhase(gameStates phase, uint startTick, int duration)
    {
        var incidents = _networkManager.GetComponent<AimIncidentRecorder>();
        if (phase == gameStates.GAME) incidents?.BeginMatch(gameObject.scene);
        else incidents?.FinishMatch("round ended");
        SetPhase(phase);
        _deadlineTick = startTick + (uint)Math.Max(0, duration) * _networkManager.TimeManager.TickRate;
        if (phase == gameStates.GAME) _nextIncomeTick = startTick + IncomeIntervalTicks;
        timerIsRunning = true;
        SendSnapshot();
    }

    private void SetPhase(gameStates phase)
    {
        currentState = phase;
        currentStateName = phase == gameStates.PREGAME ? "Pregame" :
            phase == gameStates.GAME ? "Game" : "Postgame";
    }

    private void SendSnapshot()
    {
        _networkManager.ServerManager.Broadcast(new RoundSnapshot
        {
            Phase = currentState,
            DeadlineTick = _deadlineTick,
            GameLength = gameLength,
            Running = timerIsRunning
        }, true, Channel.Reliable);
        _nextSnapshotTick = _networkManager.TimeManager.Tick + _networkManager.TimeManager.TickRate;
    }

    private void OnSnapshot(RoundSnapshot snapshot, Channel channel)
    {
        // The Host uses its authoritative state, not delayed copies of its own messages.
        if (_networkManager.IsServerStarted) return;
        SetPhase(snapshot.Phase);
        gameLength = snapshot.GameLength;
        _deadlineTick = snapshot.DeadlineTick;
        timerIsRunning = snapshot.Running;
    }

}

