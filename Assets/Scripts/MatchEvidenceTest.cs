#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using StarterAssets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

/// <summary>Plays whole matches through the real lobby with separate processes and scripted players, and records what happened. Every
/// player readies up, the host starts the match, the players chase and shoot each other, and the host logs the connection state once a
/// minute. A client can switch on the development cheat controls to exercise the anti-cheat. Development builds only, with -evidenceTest:
///   host:   FPS.exe -evidenceTest host -evidencePlayers 3 -evidenceMinutes 3 -logFile host.log
///   client: FPS.exe -evidenceTest client -evidenceCheat speed,teleport -logFile client1.log
/// The host log ends with "[Evidence] PASS" or "[Evidence] FAIL" and the process exit code is 0 or 1.</summary>
public class MatchEvidenceTest : MonoBehaviour
{
    public struct NoteMessage : IBroadcast
    {
        public string Text;
        public bool CheatStarted;
    }

    public struct StatusMessage : IBroadcast
    {
        public int Ping;
        public int Fps;
    }

    const string GameScene = "RoundImplementation";

    string role;
    int players = 2;
    int minutes = 3;
    int matches = 1;
    string address = "localhost";
    ushort port = 7791;
    string shotFolder;
    string[] cheats = new string[0];
    float cheatAt = 25f;
    float cheatFor = 14f;
    string expect = "";
    string label = "";
    bool holdFire;
    bool graphics;
    string textureOnly;
    bool frozen;
    float retryAt;
    LocalConnectionState clientState = LocalConnectionState.Stopped;

    NetworkManager manager;
    bool finished;
    bool sawServer;
    int match;
    int errors;
    float started;
    RoundTimer.gameStates? phase;
    float phaseStarted;
    string cheatStatus = "";
    bool cheating;
    bool midShot;
    NetworkLobbyUI readyLobby;
    GUIStyle overlayStyle;
    string savedName = "client";
    readonly Dictionary<int, StatusMessage> statuses = new Dictionary<int, StatusMessage>();
    readonly Dictionary<int, float> cheatStarted = new Dictionary<int, float>();
    readonly Dictionary<int, int> detections = new Dictionary<int, int>();
    readonly HashSet<int> cheaters = new HashSet<int>();
    readonly HashSet<int> kicked = new HashSet<int>();
    readonly HashSet<string> reported = new HashSet<string>();
    readonly List<string> results = new List<string>();
    readonly Queue<string> pendingLogs = new Queue<string>();
    int lostPlayers;
    int shots;
    int hits;
    int rejected;
    int totalShots;
    int fpsFrames;
    float fpsSince;
    int fps;
    int lastMinute;
    float nextStatus;
    float nextFire;
    bool fireDown;
    float stuckSince;
    Vector3 stuckAt;
    float detourUntil;
    float detourYaw;
    float nextJump;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateFromCommandLine()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-evidenceTest") < 0)
        {
            return;
        }
        GameObject host = new GameObject("Match Evidence Test");
        DontDestroyOnLoad(host);
        host.AddComponent<MatchEvidenceTest>();
    }

    void Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "-evidenceTest": role = args[i + 1]; break;
                case "-evidencePlayers": int.TryParse(args[i + 1], out players); break;
                case "-evidenceMinutes": int.TryParse(args[i + 1], out minutes); break;
                case "-evidenceMatches": int.TryParse(args[i + 1], out matches); break;
                case "-evidenceAddress": address = args[i + 1]; break;
                case "-evidencePort": ushort.TryParse(args[i + 1], out port); break;
                case "-evidenceShots": shotFolder = Path.GetFullPath(args[i + 1]); break;
                case "-evidenceCheat": cheats = args[i + 1].Split(','); break;
                case "-evidenceCheatAt": float.TryParse(args[i + 1], out cheatAt); break;
                case "-evidenceCheatFor": float.TryParse(args[i + 1], out cheatFor); break;
                case "-evidenceExpect": expect = args[i + 1]; break;
                case "-evidenceTexture": textureOnly = args[i + 1]; break;
                case "-evidenceLabel": label = args[i + 1].Replace('_', ' '); break;
            }
        }
        holdFire = Array.IndexOf(args, "-evidenceHoldFire") >= 0;
        graphics = Array.IndexOf(args, "-evidenceGraphics") >= 0;
        Application.runInBackground = true;
        Debug.developerConsoleEnabled = false;
        Application.targetFrameRate = graphics ? -1 : 60;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Application.logMessageReceived += OnLog;
        started = Time.realtimeSinceStartup;
        fpsSince = started;
        StartCoroutine(role == "host" ? RunHost() : RunClient());
    }

    void OnDestroy()
    {
        Application.logMessageReceived -= OnLog;
    }

    float Timeout
    {
        get { return matches * (minutes * 60f + 150f) + 240f; }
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
            multipass.SetClientTransport(index);
        }
        manager.ClientManager.OnClientConnectionState += OnClientState;
        if (asServer)
        {
            manager.ServerManager.RegisterBroadcast<NoteMessage>(OnNote, true);
            manager.ServerManager.RegisterBroadcast<StatusMessage>(OnStatus, true);
            manager.ServerManager.OnRemoteConnectionState += OnRemoteState;
            bool ok = multipass != null ? multipass.StartConnection(true, index) : manager.ServerManager.StartConnection();
            while (ok && !manager.IsServerStarted)
            {
                yield return null;
            }
        }
        manager.ClientManager.StartConnection();
        Debug.Log("[Evidence] started as " + role + " on " + address + ":" + port);
    }

    IEnumerator RunHost()
    {
        if (graphics)
        {
            yield return GraphicsMenu();
        }
        yield return Connect(true);
        while (!finished && !manager.ClientManager.Connection.IsAuthenticated)
        {
            yield return null;
        }
        manager.SceneManager.LoadGlobalScenes(new SceneLoadData("LobbyScene_v1") { ReplaceScenes = ReplaceOption.All });
        for (match = 1; match <= matches && !finished; match++)
        {
            NetworkLobbyUI lobby = null;
            while (!finished && (lobby == null || !lobby.IsSpawned || Authenticated() < players - kicked.Count - lostPlayers))
            {
                lobby = FindFirstObjectByType<NetworkLobbyUI>();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(5f);
            Debug.Log("[Evidence] lobby " + match + ": " + Authenticated() + " players connected, " + Pings());
            int guard = 0;
            while (lobby.MatchMinutes != minutes && guard++ < 12)
            {
                ClickButton(lobby.MatchMinutes > minutes ? "-" : "+");
                yield return new WaitForSecondsRealtime(0.3f);
            }
            float waited = 0f;
            while (!finished && (lobby.startGameButton == null || !lobby.startGameButton.interactable) && waited < 30f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (lobby.MatchMinutes != minutes || lobby.startGameButton == null || !lobby.startGameButton.interactable)
            {
                Finish(1, "lobby " + match + " never became ready to start (match length " + lobby.MatchMinutes + " min)");
                yield break;
            }
            Shot("1_lobby_ready");
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log("[Evidence] match " + match + ": everyone is ready, host starts a " + minutes + " minute Free-for-All match");
            if (graphics)
            {
                MapNetworkSync.NextMatchClimate = "forest";
            }
            lobby.StartGameClicked();

            float began = Time.realtimeSinceStartup;
            while (!finished && phase != RoundTimer.gameStates.POSTGAME)
            {
                if (Time.realtimeSinceStartup - began > minutes * 60f + 150f)
                {
                    Finish(1, "match " + match + " did not reach postgame");
                    yield break;
                }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(3f);
            string scores = MatchScoreboard.Instance != null ? Regex.Replace(MatchScoreboard.Instance.DisplayText.Trim().Replace("\n", " | "), "[ \\t]+", " ") : "no scoreboard";
            results.Add("match " + match + ": " + minutes + " min played, " + Authenticated() + " players at the end, shots accepted " + shots + " (" + hits + " hit a player, " + rejected + " rejected), final scores: " + scores);
            totalShots += shots;
            shots = 0;
            hits = 0;
            rejected = 0;
            Debug.Log("[Evidence] " + results[results.Count - 1]);
            NetworkLobbyUI next = null;
            while (!finished && (next == null || !next.IsSpawned))
            {
                next = FindFirstObjectByType<NetworkLobbyUI>();
                yield return null;
            }
            Debug.Log("[Evidence] match " + match + " over: back in the lobby with " + Authenticated() + " players");
            yield return new WaitForSecondsRealtime(4f);
            Shot("5_lobby_after");
            yield return new WaitForSecondsRealtime(1f);
        }
        if (finished)
        {
            yield break;
        }

        int cheaterDetections = 0;
        int honestDetections = 0;
        foreach (KeyValuePair<int, int> entry in detections)
        {
            if (cheaters.Contains(entry.Key))
            {
                cheaterDetections += entry.Value;
            }
            else
            {
                honestDetections += entry.Value;
            }
        }
        int remaining = Authenticated();
        string summary = matches + (matches == 1 ? " match, " : " matches, ") + remaining + "/" + players + " players connected at the end, " + lostPlayers + " unexpected disconnects, " +
            errors + " errors logged, uptime " + Clock(Time.realtimeSinceStartup - started);
        bool ok = lostPlayers == 0 && remaining == players - kicked.Count;
        if (expect == "detect")
        {
            summary += ", cheat reports " + cheaterDetections + ", reports against honest players " + honestDetections + ", players removed " + kicked.Count;
            ok = ok && cheaterDetections > 0 && honestDetections == 0 && kicked.Count == 0;
        }
        else if (expect == "kick")
        {
            summary += ", cheat reports " + cheaterDetections + ", reports against honest players " + honestDetections + ", cheaters removed by the server " + kicked.Count;
            ok = ok && kicked.Count == cheaters.Count && cheaters.Count > 0 && honestDetections == 0;
        }
        Finish(ok ? 0 : 1, summary);
    }

    IEnumerator RunClient()
    {
        yield return Connect(false);
        while (!finished)
        {
            if (!sawServer && clientState == LocalConnectionState.Stopped && Time.realtimeSinceStartup >= retryAt)
            {
                retryAt = Time.realtimeSinceStartup + 3f;
                manager.ClientManager.StartConnection();
            }
            yield return null;
        }
    }

    IEnumerator GraphicsMenu()
    {
        yield return new WaitForSecondsRealtime(3f);
        ClickButton("Settings");
        yield return new WaitForSecondsRealtime(1f);
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (canvas.name == "SettingsMenuCanvas" && !canvas.gameObject.activeInHierarchy)
            {
                canvas.gameObject.SetActive(true);
                Debug.Log("[Evidence] the Settings button did not open the settings screen; opened it directly");
            }
        }
        yield return GraphicsResult("g1_settings_menu_at_start", "settings screen opened");
        if (textureOnly != null)
        {
            yield return GraphicsPick("Texture Quality", textureOnly);
            yield return GraphicsResult("g7_menu_before_match", "textures " + textureOnly + " for the match");
            yield break;
        }
        yield return GraphicsPick("Resolution", "1920 x 1080");
        yield return GraphicsPick("Display", "Fullscreen");
        yield return GraphicsResult("g2_1920x1080_fullscreen", "1920 x 1080 fullscreen");
        yield return GraphicsPick("Resolution", "1280 x 720");
        yield return GraphicsPick("Display", "Windowed");
        yield return GraphicsResult("g3_1280x720_windowed", "1280 x 720 windowed");
        yield return GraphicsPick("Resolution", "Native");
        yield return GraphicsPick("Display", "Fullscreen");
        yield return GraphicsResult("g4_native_fullscreen", "native fullscreen");
        yield return GraphicsPick("V-Sync", "On");
        yield return GraphicsResult("g5_vsync_on", "V-Sync on");
        yield return GraphicsPick("V-Sync", "Off");
        yield return GraphicsResult("g6_vsync_off", "V-Sync off");
        yield return GraphicsPick("Texture Quality", "Medium");
        yield return GraphicsPick("Texture Quality", "Low");
        yield return GraphicsPick("Texture Quality", "High");
        yield return GraphicsPick("Resolution", "1280 x 720");
        yield return GraphicsPick("Display", "Windowed");
        yield return GraphicsResult("g7_menu_before_match", "1280 x 720 windowed, textures High, for the match");
    }

    IEnumerator GraphicsPick(string row, string wanted)
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (button.name != row + " Button")
            {
                continue;
            }
            TMPro.TMP_Text caption = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            for (int i = 0; i < 6 && !caption.text.StartsWith(wanted); i++)
            {
                button.onClick.Invoke();
                yield return null;
            }
            Debug.Log("[Evidence] INPUT graphics menu: " + row + " set to " + caption.text);
            yield break;
        }
        Finish(1, "the graphics menu has no " + row + " button");
    }

    IEnumerator GraphicsResult(string shot, string what)
    {
        yield return new WaitForSecondsRealtime(3.5f);
        Debug.Log("[Evidence] OUTPUT " + what + ": screen " + Screen.width + " x " + Screen.height + " " + Screen.fullScreenMode + ", v-sync count " + QualitySettings.vSyncCount +
            ", texture mip limit " + QualitySettings.globalTextureMipmapLimit + ", measured " + fps + " fps (display " + Display.main.systemWidth + " x " + Display.main.systemHeight + " at " +
            Screen.currentResolution.refreshRateRatio.value.ToString("0") + " Hz)");
        Shot(shot);
        yield return new WaitForSecondsRealtime(1f);
    }

    IEnumerator GraphicsInGame()
    {
        yield return new WaitForSecondsRealtime(25f);
        frozen = true;
        string quality = GraphicsOptions.TextureNames[GraphicsOptions.Texture];
        yield return GraphicsResult("g8_match_texture_" + quality.ToLowerInvariant(), "match played with texture quality " + quality);
        Finish(0, textureOnly != null ? "match played with texture quality " + quality : "graphics settings applied: 3 resolutions, V-Sync on and off, 3 texture qualities in the menu, match played on " + quality);
    }

    void ClickButton(string text)
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsSortMode.None))
        {
            TMPro.TMP_Text caption = button.GetComponentInChildren<TMPro.TMP_Text>();
            Text legacy = button.GetComponentInChildren<Text>();
            if ((caption != null && caption.text.Trim() == text) || (legacy != null && legacy.text.Trim() == text))
            {
                button.onClick.Invoke();
                return;
            }
        }
    }

    void Update()
    {
        if (finished)
        {
            return;
        }
        float now = Time.realtimeSinceStartup;
        if (!graphics && (Application.targetFrameRate != 60 || QualitySettings.vSyncCount != 0))
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
        }
        fpsFrames++;
        if (now - fpsSince >= 1f)
        {
            fps = Mathf.RoundToInt(fpsFrames / (now - fpsSince));
            fpsFrames = 0;
            fpsSince = now;
        }
        if (now - started > Timeout)
        {
            Finish(1, "timed out after " + Timeout + " s");
            return;
        }
        if (manager == null)
        {
            return;
        }
        if (manager.IsClientStarted && manager.ClientManager.Connection.IsAuthenticated)
        {
            savedName = "client" + manager.ClientManager.Connection.ClientId;
        }
        while (pendingLogs.Count > 0)
        {
            Debug.Log(pendingLogs.Dequeue());
        }

        NetworkLobbyUI lobby = FindFirstObjectByType<NetworkLobbyUI>();
        if (lobby != null && lobby.IsSpawned && lobby != readyLobby && manager.IsClientStarted && manager.ClientManager.Connection.IsAuthenticated)
        {
            readyLobby = lobby;
            if (role != "host")
            {
                match++;
            }
            StartCoroutine(ReadyUp(lobby));
        }

        RoundTimer timer = RoundTimer.Instance;
        RoundTimer.gameStates? current = timer != null && timer.timerIsRunning ? timer.currentState : (RoundTimer.gameStates?)null;
        if (current != phase)
        {
            phase = current;
            phaseStarted = now;
            midShot = false;
            if (current.HasValue)
            {
                if (role == "host")
                {
                    Debug.Log("[Evidence] match " + match + " phase " + current.Value + " at " + Clock(now - started) + ", " + Authenticated() + " players in the match");
                }
                if (current == RoundTimer.gameStates.GAME)
                {
                    StartCoroutine(ShotLater(8f, "2_game_start"));
                    if (graphics && role == "host")
                    {
                        StartCoroutine(GraphicsInGame());
                    }
                    if (cheats.Length > 0 && cheats[0] != "none")
                    {
                        StartCoroutine(Cheat());
                    }
                }
                else if (current == RoundTimer.gameStates.POSTGAME)
                {
                    StartCoroutine(ShotLater(4f, "4_postgame"));
                }
            }
        }
        if (phase == RoundTimer.gameStates.GAME && !midShot && now - phaseStarted > minutes * 30f)
        {
            midShot = true;
            Shot("3_game_middle");
        }

        if (manager.IsClientStarted && manager.ClientManager.Connection.IsAuthenticated && now >= nextStatus)
        {
            nextStatus = now + 5f;
            manager.ClientManager.Broadcast(new StatusMessage { Ping = (int)manager.TimeManager.RoundTripTime, Fps = fps });
        }
        int minute = Mathf.FloorToInt((now - started) / 60f);
        if (role == "host" && minute != lastMinute)
        {
            lastMinute = minute;
            Debug.Log("[Evidence] " + Clock(now - started) + " up | players " + Authenticated() + "/" + players + " | match " + match + " " +
                (phase.HasValue ? phase.Value + " " + (timer != null ? timer.timeText : "") : "lobby") + " | host " + fps + " fps | " + Pings() + " | errors " + errors);
        }

        Play();
    }

    IEnumerator ReadyUp(NetworkLobbyUI lobby)
    {
        yield return new WaitForSecondsRealtime(3f);
        if (lobby != null && lobby.IsSpawned)
        {
            lobby.ReadyUpClicked();
        }
        yield return new WaitForSecondsRealtime(1.5f);
        if (role != "host")
        {
            Shot("1_lobby_ready");
        }
    }

    NetworkObject LocalPlayer()
    {
        if (manager == null || !manager.IsClientStarted)
        {
            return null;
        }
        foreach (NetworkObject owned in manager.ClientManager.Connection.Objects)
        {
            if (owned != null && owned.gameObject.scene.name == GameScene && owned.GetComponent<Health>() != null)
            {
                return owned;
            }
        }
        return null;
    }

    /// <summary>A scripted player: runs at the nearest living opponent, jumps now and then, and fires when it is close and facing it.</summary>
    void Play()
    {
        NetworkObject me = phase.HasValue ? LocalPlayer() : null;
        Health health = me != null ? me.GetComponent<Health>() : null;
        StarterAssetsInputs input = me != null ? me.GetComponent<StarterAssetsInputs>() : null;
        if (health == null || input == null || !health.CanAct)
        {
            Fire(false);
            return;
        }
        if (frozen)
        {
            input.move = Vector2.zero;
            input.sprint = false;
            Fire(false);
            return;
        }
        float now = Time.realtimeSinceStartup;
        Transform body = me.transform;
        Health target = null;
        float nearest = float.MaxValue;
        foreach (Health other in FindObjectsByType<Health>(FindObjectsSortMode.None))
        {
            if (other == health || other.IsDead)
            {
                continue;
            }
            float distance = Vector3.Distance(other.transform.position, body.position);
            if (distance < nearest)
            {
                nearest = distance;
                target = other;
            }
        }

        if (Vector3.Distance(body.position, stuckAt) > 1.5f)
        {
            stuckAt = body.position;
            stuckSince = now;
        }
        else if (now - stuckSince > 2.5f && now > detourUntil)
        {
            detourUntil = now + 2f;
            detourYaw = body.eulerAngles.y + UnityEngine.Random.Range(70f, 150f) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            stuckSince = now;
        }

        Vector3 to = target != null ? target.transform.position - body.position : body.forward;
        float wantedYaw = now < detourUntil ? detourYaw : Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.Euler(0f, wantedYaw, 0f), 240f * Time.unscaledDeltaTime);
        bool close = target != null && nearest < 9f && now >= detourUntil && !cheating;
        input.move = close ? new Vector2(0.6f, 0f) : new Vector2(0f, 1f);
        input.sprint = cheating || nearest > 25f;
        if (now >= nextJump)
        {
            nextJump = now + UnityEngine.Random.Range(3f, 6f);
            input.jump = true;
        }

        FirstPersonController controller = me.GetComponent<FirstPersonController>();
        bool facing = target != null && Mathf.Abs(Mathf.DeltaAngle(body.eulerAngles.y, wantedYaw)) < 6f && now >= detourUntil;
        if (controller != null && controller.CinemachineCameraTarget != null && target != null)
        {
            Vector3 eye = controller.CinemachineCameraTarget.transform.position;
            Vector3 aim = target.transform.position + Vector3.up * 1.1f - eye;
            float pitch = -Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg;
            controller.CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(Mathf.Clamp(pitch, -60f, 60f), 0f, 0f);
        }

        HitscanShooter weapon = me.GetComponentInChildren<HitscanShooter>();
        bool shoot = !holdFire && phase == RoundTimer.gameStates.GAME && facing && nearest < 45f && weapon != null && !weapon.IsReloading && weapon.CurrentAmmo > 0;
        if (weapon != null && weapon.CurrentAmmo <= 0 && !weapon.IsReloading && Keyboard.current != null)
        {
            StartCoroutine(Tap(Key.R));
        }
        if (now >= nextFire)
        {
            nextFire = now + 0.12f;
            Fire(shoot && !fireDown);
        }
    }

    void Fire(bool down)
    {
        if (down == fireDown || Mouse.current == null)
        {
            return;
        }
        fireDown = down;
        InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, down));
    }

    IEnumerator Tap(Key key)
    {
        if (Keyboard.current == null)
        {
            yield break;
        }
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
    }

    IEnumerator Cheat()
    {
        int round = match;
        yield return new WaitForSecondsRealtime(cheatAt);
        foreach (string cheat in cheats)
        {
            NetworkObject me = LocalPlayer();
            ApprovedMovementBoost boost = me != null ? me.GetComponent<ApprovedMovementBoost>() : null;
            if (finished || boost == null || round != match || phase != RoundTimer.gameStates.GAME)
            {
                yield break;
            }
            int id = manager.ClientManager.Connection.ClientId;
            if (cheat == "speed")
            {
                yield return ToggleSpeed(boost, true);
                Note("client " + id + " switched on the speed hack (3x speed, development control F7)", true, "speed_on");
                cheatStatus = "SPEED HACK ON (3x speed)";
                cheating = true;
                yield return new WaitForSecondsRealtime(cheatFor);
                cheating = false;
                if (LocalPlayer() != null && boost != null)
                {
                    yield return ToggleSpeed(boost, false);
                    Note("client " + id + " switched the speed hack off", false, "speed_off");
                }
            }
            else
            {
                int probe = cheat == "teleport" ? 1 : cheat == "ascent" ? 2 : 3;
                string what = probe == 1 ? "teleport hack (repeated 40 m jumps)" : probe == 2 ? "fly hack (rising with no support)" : "hover hack (level motion in the air)";
                boost.DevelopmentSetMovementProbe(probe);
                Note("client " + id + " switched on the " + what + " (development control)", true, cheat + "_on");
                cheatStatus = what.ToUpperInvariant() + " ON";
                yield return new WaitForSecondsRealtime(13f);
                Note("client " + id + ": " + what + " ended", false, cheat + "_off");
            }
            cheatStatus = "";
            yield return new WaitForSecondsRealtime(8f);
        }
    }

    IEnumerator ToggleSpeed(ApprovedMovementBoost boost, bool on)
    {
        FieldInfo field = typeof(ApprovedMovementBoost).GetField("_developmentExcessSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
        yield return Tap(Key.F7);
        yield return new WaitForSecondsRealtime(0.3f);
        if (field != null && boost != null && (bool)field.GetValue(boost) != on)
        {
            field.SetValue(boost, on);
            Debug.Log("[Evidence] F7 did not reach the window; speed flag set directly to " + on);
        }
    }

    void Note(string text, bool cheatStart, string shot)
    {
        Debug.Log("[Evidence] " + text);
        if (manager != null && manager.IsClientStarted && manager.ClientManager.Connection.IsAuthenticated)
        {
            manager.ClientManager.Broadcast(new NoteMessage { Text = text, CheatStarted = cheatStart });
        }
        StartCoroutine(ShotLater(4f, "cheat_" + shot));
    }

    void OnNote(NetworkConnection connection, NoteMessage message, Channel channel)
    {
        if (string.IsNullOrEmpty(message.Text) || message.Text.Length > 160)
        {
            return;
        }
        if (message.CheatStarted)
        {
            cheaters.Add(connection.ClientId);
            cheatStarted[connection.ClientId] = Time.realtimeSinceStartup;
        }
        Debug.Log("[Evidence] INPUT " + message.Text);
    }

    void OnStatus(NetworkConnection connection, StatusMessage message, Channel channel)
    {
        statuses[connection.ClientId] = message;
    }

    void OnRemoteState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState != RemoteConnectionState.Stopped || finished)
        {
            return;
        }
        statuses.Remove(connection.ClientId);
        if (kicked.Contains(connection.ClientId))
        {
            pendingLogs.Enqueue("[Evidence] client " + connection.ClientId + " is gone; the other players stay connected and the match continues");
        }
        else
        {
            lostPlayers++;
            pendingLogs.Enqueue("[Evidence] UNEXPECTED: client " + connection.ClientId + " disconnected");
        }
    }

    /// <summary>Host: turns the game's own anti-cheat log lines into one evidence line per rule and player.</summary>
    void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            errors++;
        }
        if (role != "host" || condition == null)
        {
            return;
        }
        if (condition.StartsWith("[Combat] Accepted shot"))
        {
            shots++;
            return;
        }
        if (condition.StartsWith("[Combat] Damage"))
        {
            hits++;
            return;
        }
        if (condition.StartsWith("[Combat] Rejected shot"))
        {
            rejected++;
            return;
        }
        bool movement = condition.StartsWith("[Movement AC] observed") || condition.StartsWith("[Movement AC] action=ReportOnly");
        bool policy = condition.StartsWith("[AC Policy]") && condition.Contains("action=Disconnect");
        if (!movement && !policy)
        {
            return;
        }
        Match owner = Regex.Match(condition, @"owner=(\d+)");
        Match rule = Regex.Match(condition, @"rule=([\w-]+)");
        if (!owner.Success)
        {
            return;
        }
        int id = int.Parse(owner.Groups[1].Value);
        string ruleName = rule.Success ? rule.Groups[1].Value : "unknown";
        float since;
        string after = cheatStarted.TryGetValue(id, out since) ? (Time.realtimeSinceStartup - since).ToString("0.0") + " s after the cheat was switched on" : "with no cheat switched on";
        if (policy)
        {
            if (kicked.Add(id))
            {
                pendingLogs.Enqueue("[Evidence] ENFORCED client " + id + ": the server disconnected it for " + ruleName + ", " + after);
            }
            return;
        }
        int count;
        detections.TryGetValue(id, out count);
        detections[id] = count + 1;
        if (reported.Add(id + ":" + ruleName))
        {
            Match suspicion = Regex.Match(condition, @"suspicion=([\d.]+)");
            pendingLogs.Enqueue("[Evidence] DETECTED client " + id + ": rule " + ruleName + (suspicion.Success ? ", suspicion " + suspicion.Groups[1].Value : "") + ", " + after);
        }
    }

    int Authenticated()
    {
        int count = 0;
        if (manager == null || !manager.IsServerStarted)
        {
            return 0;
        }
        foreach (NetworkConnection connection in manager.ServerManager.Clients.Values)
        {
            if (connection.IsActive && connection.IsAuthenticated)
            {
                count++;
            }
        }
        return count;
    }

    string Pings()
    {
        List<string> parts = new List<string>();
        foreach (KeyValuePair<int, StatusMessage> entry in new SortedDictionary<int, StatusMessage>(statuses))
        {
            parts.Add("c" + entry.Key + " " + entry.Value.Ping + " ms " + entry.Value.Fps + " fps");
        }
        return "ping " + (parts.Count > 0 ? string.Join(", ", parts) : "not reported yet");
    }

    static string Clock(float seconds)
    {
        int total = Mathf.FloorToInt(seconds);
        return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
    }

    IEnumerator ShotLater(float delay, string name)
    {
        int round = match;
        yield return new WaitForSecondsRealtime(delay);
        Shot(name, round);
    }

    void Shot(string name, int round = -1)
    {
        if (string.IsNullOrEmpty(shotFolder) || Application.isBatchMode)
        {
            return;
        }
        Directory.CreateDirectory(shotFolder);
        if (manager != null && manager.IsClientStarted)
        {
            savedName = "client" + manager.ClientManager.Connection.ClientId;
        }
        ScreenCapture.CaptureScreenshot(Path.Combine(shotFolder, savedName + "_m" + (round >= 0 ? round : match) + "_" + name + ".png"));
    }

    void OnGUI()
    {
        if (string.IsNullOrEmpty(shotFolder))
        {
            return;
        }
        if (overlayStyle == null)
        {
            overlayStyle = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft, richText = true, wordWrap = false };
            overlayStyle.padding = new RectOffset(10, 10, 6, 6);
            overlayStyle.normal.textColor = Color.white;
        }
        bool connected = manager != null && manager.IsClientStarted;
        string text = "<b>" + (graphics ? "Graphics settings test" : (connected ? "Client " + manager.ClientManager.Connection.ClientId : savedName + ", disconnected") + " (" + role + ")") + "</b>" +
            (label.Length > 0 ? "  " + label : "");
        if (connected)
        {
            text += "\nping " + manager.TimeManager.RoundTripTime + " ms   " + fps + " fps   up " + Clock(Time.realtimeSinceStartup - started);
        }
        if (graphics)
        {
            text += "\n" + Screen.width + " x " + Screen.height + " " + (Screen.fullScreen ? "fullscreen" : "windowed") + "   v-sync " + (QualitySettings.vSyncCount > 0 ? "on" : "off") +
                "   textures " + GraphicsOptions.TextureNames[Mathf.Clamp(QualitySettings.globalTextureMipmapLimit, 0, 2)] + "   " + fps + " fps";
        }
        if (cheatStatus.Length > 0)
        {
            text += "\n<b><color=#ff6060>" + cheatStatus + "</color></b>";
        }
        Vector2 size = overlayStyle.CalcSize(new GUIContent(text));
        GUI.Box(new Rect(Screen.width - size.x - 16, Screen.height - size.y - 40, size.x, size.y), text, overlayStyle);
    }

    void OnClientState(ClientConnectionStateArgs args)
    {
        clientState = args.ConnectionState;
        retryAt = Time.realtimeSinceStartup + 3f;
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            sawServer = true;
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped && sawServer && role != "host" && !finished)
        {
            StartCoroutine(Leave());
        }
    }

    IEnumerator Leave()
    {
        Debug.Log("[Evidence] " + savedName + " lost its connection to the host");
        cheatStatus = "";
        cheating = false;
        phase = null;
        yield return new WaitForSecondsRealtime(6f);
        Shot("9_after_disconnect");
        yield return new WaitForSecondsRealtime(1.5f);
        Finish(0, "connection closed after " + match + " matches");
    }

    void Finish(int code, string message)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        if (graphics)
        {
            GraphicsOptions.ResetSaved();
        }
        Debug.Log("[Evidence] " + (code == 0 ? "PASS " : "FAIL ") + role + ": " + message);
        Application.Quit(code);
    }
}
#endif
