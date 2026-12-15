using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FishNet;
using FishNet.Connection;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.UTP;
using PlayFab;
using PlayFab.ClientModels;
using PlayFab.Internal;
using PlayFab.SharedModels;
using TMPro;
using Unity.Services.Core;
using Unity.Services.Relay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Drives the shipped scene and listeners with local PlayFab results and Relay
// fixtures. No credentials, external PlayFab calls or Relay allocations are needed.
[InitializeOnLoad]
public static class MultiplayerMenuChecks
{
    private const string Running = "FPS.MultiplayerMenuChecks";
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string FixtureCode = "BCDFGHJKLMNP";

    static MultiplayerMenuChecks() => EditorApplication.playModeStateChanged += ModeChanged;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run this check in batch mode.");
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        // Let Unity initialize the project search index before the Play Mode
        // domain reload. A fresh batch import can otherwise drop Exercise.
        EditorApplication.delayCall += () => EditorApplication.EnterPlaymode();
    }

    private static void ModeChanged(PlayModeStateChange mode)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (mode == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += Exercise;
        if (mode == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.EraseBool(Running);
            EditorApplication.Exit(SessionState.GetBool(Running + ".passed", false) ? 0 : 1);
        }
    }

    private static T Find<T>() where T : Object => Object.FindFirstObjectByType<T>();
    private static void Click(string name)
    {
        var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .Single(b => b.name == name && b.isActiveAndEnabled && b.interactable);
        button.onClick.Invoke();
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, Hidden).GetValue(target);

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, Hidden).Invoke(target, args);

    // Use the SDK's transport boundary so the real UI, request construction,
    // callback and delayed profile lookup all run without contacting PlayFab.
    private sealed class LocalPlayFab : ITransportPlugin
    {
        public CallRequestContainer Pending { get; private set; }
        public bool IsInitialized => true;
        public void Initialize() { }
        public void Update() { }
        public void OnDestroy() { }
        public int GetPendingMessages() => Pending == null ? 0 : 1;
        public void SimpleGetCall(string url, Action<byte[]> ok, Action<string> fail) => throw new NotSupportedException();
        public void SimplePutCall(string url, byte[] data, Action<byte[]> ok, Action<string> fail) => throw new NotSupportedException();
        public void SimplePostCall(string url, byte[] data, Action<byte[]> ok, Action<string> fail) => throw new NotSupportedException();
        public void MakeApiCall(object request)
        {
            if (Pending != null) throw new InvalidOperationException("unexpected simultaneous request");
            Pending = (CallRequestContainer)request;
        }
        public CallRequestContainer Take<T>() where T : PlayFabRequestCommon
        {
            var call = Pending;
            Pending = null;
            if (!(call?.ApiRequest is T)) throw new Exception("expected " + typeof(T).Name);
            return call;
        }
        public void Login(string name)
        {
            Click("LoginButton");
            var call = Take<LoginWithEmailAddressRequest>();
            if ((call.ApiRequest as LoginWithEmailAddressRequest).InfoRequestParameters?.GetPlayerProfile != true)
                throw new Exception("profile not requested");
            var result = new LoginResult { AuthenticationContext = new PlayFabAuthenticationContext { ClientSessionTicket = "offline-fixture" } };
            if (name != null)
                result.InfoResultPayload = new GetPlayerCombinedInfoResultPayload
                    { PlayerProfile = new PlayerProfileModel { DisplayName = name } };
            Reply(call, result);
            var account = PlayfabLoginManager.Instance;
            if (!account.loggedIn || account.username != name || account.login.Request != null)
                throw new Exception("local public profile or retained request");
        }
    }

    private static void Reply(CallRequestContainer call, PlayFabResultCommon result)
    {
        result.Request = call.ApiRequest;
        call.ApiResult = result;
        call.InvokeSuccessCallback();
    }

    // Exercise the real server handler synchronously between ticks. The extra
    // connection is synthetic and never participates in transport processing.
    private static void CheckSenders()
    {
        var manager = InstanceFinder.NetworkManager;
        var directory = manager.GetComponent<MultiplayerDisplayNames>();
        var clients = manager.ServerManager.Clients;
        var host = manager.ClientManager.Connection;
        const int id = 9301;
        var first = new NetworkConnection(manager, id, 0, true);
        var next = new NetworkConnection(manager, id, 0, true);
        var stopped = new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, id, 0);
        string Label(NetworkConnection c) => (string)Call(directory, "LabelFor", c);
        void Send(NetworkConnection c, string name) =>
            Call(directory, "Receive", c, new MultiplayerDisplayNames.Submission { Name = name }, Channel.Reliable);
        if (typeof(MultiplayerDisplayNames.Submission).GetFields().Single().FieldType != typeof(string))
            throw new Exception("only the public name may be submitted");
        var validate = typeof(MultiplayerDisplayNames).GetMethod("Validate", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (string invalid in new[] { null, "", "  ", "ab", new string('x', 26), "<Host> Fake",
                     "<b>Fake</b>", "Ab\nCd", "Ab\tCd", "Ab\\nCd", "Ab\u202eCd", "Ab\u2028Cd", "a@b.co",
                     "\u0301ABC", "ABC\u0301\u0301\u0301" })
            if (validate.Invoke(null, new object[] { invalid }) != null) throw new Exception("unsafe name accepted");
        if ((string)validate.Invoke(null, new object[] { "Rene\u0301e" }) != "Rene\u0301e")
            throw new Exception("valid composed accent rejected");
        clients.Add(id, first);
        try
        {
            Send(first, "BeforeAuth");
            Call(first, "ConnectionAuthenticated");
            Send(first, "<Host> Impostor");
            if (Label(first) != $"Player {id}") throw new Exception("invalid or unauthenticated name");
            Send(first, "  Renée  ");
            Send(first, "Renée");
            Send(first, "Replacement");
            if (Label(first) != "Renée" || Label(host) != "<Host> North")
                throw new Exception("sender isolation or duplicate submission");
            Call(directory, "RemoteState", first, stopped);
            Call(next, "ConnectionAuthenticated");
            clients[id] = next;
            Send(first, "Retired");
            if (Label(first) != $"Player {id}" || Label(next) != $"Player {id}")
                throw new Exception("retired connection or reused ID");
            Send(next, "South");
            if (Label(next) != "South" || Label(host) != "<Host> North") throw new Exception("fresh connection");
        }
        finally
        {
            clients.Remove(id);
            Call(directory, "RemoteState", first, stopped);
            Call(directory, "RemoteState", next, stopped);
        }
        Debug.Log("[Multiplayer check] Passed: name validation, simulated senders, duplicates, cleanup and ID reuse");
    }

    private static void CheckMainMenuLayout()
    {
        var canvas = GameObject.Find("MainMenuCanvas").GetComponent<Canvas>();
        var scaler = canvas.GetComponent<CanvasScaler>();
        var root = (RectTransform)canvas.transform;
        var group = (RectTransform)root.Find("MenuButtons");
        var title = root.Find("TitleText").GetComponent<TMP_Text>();
        if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize ||
            scaler.screenMatchMode != CanvasScaler.ScreenMatchMode.MatchWidthOrHeight || scaler.matchWidthOrHeight != 0f)
            throw new Exception("Update the menu layout test for the new canvas scaling mode.");

        // Rebuild the real layout at each logical canvas size without resizing
        // the user's Game view. The shipped CanvasScaler matches screen width.
        Bounds BoundsOf(string path) => RectTransformUtility.CalculateRelativeRectTransformBounds(root, root.Find(path));
        var mode = canvas.renderMode;
        try
        {
            canvas.renderMode = RenderMode.WorldSpace;
            foreach (var (width, height) in new[] { (1280, 720), (1920, 1080), (1440, 900), (2048, 1280),
                         (1024, 768), (800, 600), (640, 360), (480, 320), (1280, 720) })
            {
                float units = scaler.referenceResolution.x;
                root.sizeDelta = new Vector2(units, units * height / width);
                LayoutRebuilder.ForceRebuildLayoutImmediate(group);
                var play = BoundsOf("PlayButton");
                var first = BoundsOf("MenuButtons/CustomizeButton");
                var next = BoundsOf("MenuButtons/AccountButton");
                float spacing = first.min.y - next.max.y;
                float gap = play.min.y - first.max.y;
                // The descended j is lower than the other letters. Measure the
                // visible glyph geometry, excluding TMP's padded SDF quads.
                title.ForceMeshUpdate();
                float bottom = float.PositiveInfinity;
                for (int i = 0; i < title.textInfo.characterCount; i++)
                {
                    var ch = title.textInfo.characterInfo[i];
                    if (!ch.isVisible) continue;
                    var metrics = ch.textElement.glyph.metrics;
                    bottom = Mathf.Min(bottom, ch.baseLine + (metrics.horizontalBearingY - metrics.height) * ch.scale);
                }
                float titleGap = root.InverseTransformPoint(title.transform.TransformPoint(0, bottom, 0)).y - play.max.y;
                // Permit one canvas unit from the geometric midpoint for the
                // rounded button sprite's transparent edge and bold font face.
                float midpointError = Mathf.Abs(titleGap - gap) * .5f;
                Debug.Log($"[Menu layout] {width}x{height} playGap={gap:F3} groupGap={spacing:F3} titleGap={titleGap:F3} midpointError={midpointError:F3} size={play.size}");
                if (!title.isActiveAndEnabled || !float.IsFinite(bottom) || titleGap <= 0f || midpointError > 1f ||
                    spacing <= 0f || Mathf.Abs(play.size.y - 55.3704f) > .05f || Mathf.Abs(play.size.x - 155.9954f) > .05f)
                    throw new Exception($"Play size or visible title spacing at {width}x{height}");
                var previous = first;
                foreach (RectTransform button in group)
                {
                    var current = RectTransformUtility.CalculateRelativeRectTransformBounds(root, button);
                    if (Mathf.Abs(current.center.x - play.center.x) > 0.05f ||
                        (button != group.GetChild(0) && Mathf.Abs(previous.min.y - current.max.y - spacing) > 0.05f) ||
                        current.min.y < root.rect.yMin)
                        throw new Exception($"Misaligned {button.name} at {width}x{height}");
                    previous = current;
                }
            }
        }
        finally { canvas.renderMode = mode; Canvas.ForceUpdateCanvases(); }
        Debug.Log("[Multiplayer check] Passed: main menu spacing and title clearance across window sizes");
    }

    private static void CheckDuration(NetworkLobbyUI lobby)
    {
        var label = Field<TMP_Text>(lobby, "_durationLabel");
        var shorter = Field<Button>(lobby, "_shorter");
        var longer = Field<Button>(lobby, "_longer");
        void Expect(int minutes)
        {
            if (lobby.MatchMinutes != minutes || label.text != $"Match length: {minutes} min" ||
                shorter.interactable != (minutes > 3) || longer.interactable != (minutes < 12))
                throw new Exception($"Duration controls at {minutes}");
        }
        Expect(5);
        foreach (int invalid in new[] { int.MinValue, 2, 13, int.MaxValue })
            if ((bool)Call(lobby, "TrySetMatchMinutes", invalid)) throw new Exception("Invalid duration accepted");
        Expect(5);
        for (int i = 4; i >= 3; i--) { shorter.onClick.Invoke(); Expect(i); }
        for (int i = 4; i <= 12; i++) { longer.onClick.Invoke(); Expect(i); }
        label.ForceMeshUpdate();
        if (label.isTextOverflowing || label.textInfo.lineCount != 1) throw new Exception("Match length label clipped");
        Debug.Log("[Multiplayer check] Passed: host duration controls, limits, every one-minute step and invalid values");
    }

    private static void CheckScoreboardLayout(CombatPresentation display)
    {
        var hud = Field<RectTransform>(display, "_hud");
        var panel = Field<GameObject>(display, "_scoreboardPanel");
        var names = Field<TMP_Text>(display, "_scoreboardText");
        var stats = Field<TMP_Text>(display, "_scoreboardStats");
        var original = hud.sizeDelta;
        panel.SetActive(true);
        try
        {
            foreach (int width in new[] { 640, 1024, 1920 })
            {
                hud.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                Call(display, "UpdateScoreboard");
                names.ForceMeshUpdate();
                stats.ForceMeshUpdate();
                if (names.text != MatchScoreboard.Instance.PlayerNamesText || names.richText || names.parseCtrlCharacters ||
                    names.isTextTruncated || names.preferredWidth > names.rectTransform.rect.width + 1f ||
                    stats.preferredWidth > stats.rectTransform.rect.width + 1f || names.fontSize != stats.fontSize ||
                    names.textInfo.lineCount != stats.textInfo.lineCount || names.fontSize < (width < 1024 ? 12f : 20f))
                    throw new Exception($"scoreboard columns at width {width} and font size {names.fontSize}");
            }
        }
        finally
        {
            hud.sizeDelta = original;
            panel.SetActive(false);
        }
        Debug.Log("[Multiplayer check] Passed: longest host name and stats fit at 640, 1024 and 1920");
    }

    private static async Task Until(Func<bool> test, string label, int seconds = 45)
    {
        double deadline = EditorApplication.timeSinceStartup + seconds;
        while (!test())
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(label);
            await Task.Delay(50);
        }
        Debug.Log("[Multiplayer check] Passed: " + label);
    }

    private static async Task<MapNetworkSync> StartWithHeldFingerprint(NetworkLobbyUI lobby, int priorMatch)
    {
        // Delay just the fingerprint report while real LAN authentication, scene presence,
        // the terrain and the seed handshake all complete. Release it on the normal send path.
        MapNetworkSync map = null;
        var sent = typeof(MapNetworkSync).GetField("sentMatch", Hidden);
        void HoldReport(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (scene.name != "RoundImplementation") return;
            map = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<MapNetworkSync>()).First(v => v != null);
            map.OnLocalMapBuilt += _ => sent.SetValue(map, map.Match);
        }
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += HoldReport;
        try
        {
            lobby.StartGameClicked();
            if ((bool)Call(lobby, "TrySetMatchMinutes", 3) || lobby.MatchMinutes != 12 ||
                Field<Button>(lobby, "_shorter").interactable) throw new Exception("Transition changed settings");
            await Until(() => map != null && map.LocalFingerprint.Length > 0, "production map built with delayed report", 120);
        }
        finally { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HoldReport; }
        if (map.Match <= priorMatch) throw new Exception("Map number reused across scenes");
        var serverHost = InstanceFinder.ServerManager.Clients.Values.Single(c => c.IsLocalClient);
        var spawner = Find<GameplayPlayerSpawner>();
        await Until(() => serverHost.Scenes.Contains(map.gameObject.scene) &&
            Field<Dictionary<NetworkConnection, int>>(spawner, "_terrainReady")
                .TryGetValue(serverHost, out int seed) && seed == map.generator.Seed, "scene and correct seed reported");
        // A report for a previous round must not unlock this one, even with the correct fingerprint.
        Call(map, "OnBuilt", serverHost, new MapNetworkSync.MapBuiltMessage
            { Match = priorMatch, Fingerprint = map.LocalFingerprint }, Channel.Reliable);
        Call(spawner, "TrySpawnPlayer", serverHost, map.gameObject.scene);
        if (map.IsClientOnSameMap(serverHost) || Find<Health>()?.IsSpawned == true)
            throw new Exception("Player spawned before fingerprint agreement");
        return map;
    }

    private static async void Exercise()
    {
        bool passed = false;
        var original = PluginManager.GetPlugin<ITransportPlugin>(PluginContract.PlayFab_Transport);
        var playFab = new LocalPlayFab();
        PluginManager.SetPlugin(playFab, PluginContract.PlayFab_Transport);
        try
        {
            await Until(() => Find<LobbyConnection>() != null && Find<AccountLoginRegister>() != null &&
                PlayfabLoginManager.Instance != null, "entry login");
            var voice = Find<VoiceChat>();
            if (voice != null) voice.enabled = false; // Automated menu tests need no microphone.
            var account = PlayfabLoginManager.Instance;
            Object.Instantiate(account);
            await Until(() => Object.FindObjectsByType<PlayfabLoginManager>(FindObjectsSortMode.None).Length == 1 &&
                account == PlayfabLoginManager.Instance, "duplicate account manager discarded");
            Click("CreateAccountButton");
            await Until(() => Find<AccountRegister>() != null &&
                Field<TMP_InputField>(Find<AccountRegister>(), "displayNameField") != null, "register prompt");
            Field<TMP_InputField>(Find<AccountRegister>(), "displayNameField").text = "North";
            Click("CreateAccountButton");
            var registration = playFab.Take<RegisterPlayFabUserRequest>();
            if (((RegisterPlayFabUserRequest)registration.ApiRequest).DisplayName != "North") throw new Exception("registration name");
            Reply(registration, new RegisterPlayFabUserResult());
            await Until(() => !account.loggedIn, "registration alone does not set multiplayer identity");
            Click("BackButton");
            Click("LoginButton");
            var superseded = playFab.Take<LoginWithEmailAddressRequest>();
            playFab.Login(null);
            await Until(() => playFab.Pending?.ApiRequest is GetPlayerProfileRequest, "missing profile triggers local lookup");
            var previous = playFab.Take<GetPlayerProfileRequest>();
            Click("AccountButton");
            await Until(() => Find<AccountLoginRegister>()?.mainMenuCanvas != null, "account switch prompt");
            playFab.Login("North");
            Reply(superseded, new LoginResult());
            Reply(previous, new GetPlayerProfileResult { PlayerProfile = new PlayerProfileModel { DisplayName = "Stale" } });
            await Until(() => account.username == "North", "previous profile ignored after account switch");
            Click("AccountButton");
            Click("LoginButton");
            playFab.Take<LoginWithEmailAddressRequest>().ErrorCallback(new PlayFabError { Error = PlayFabErrorCode.InvalidEmailOrPassword });
            Click("BackButton");
            await Until(() => account.loggedIn && account.username == "North", "failed switch retains authenticated profile");
            CheckMainMenuLayout();
            Click("PlayButton");
            var menu = Find<LobbyConnection>();
            var status = Field<TMP_Text>(menu, "statusText");
            var direct = Field<TMP_InputField>(menu, "lanHostInputField");
            var mp = InstanceFinder.NetworkManager.GetComponent<Multipass>();
            await Until(() => !mp.GlobalServerActions && mp.Transports.Count == 2 && direct.gameObject.activeInHierarchy, "LAN default and Multipass children");
            Click("INTERNET");
            menu.ipInputField.text = FixtureCode;
            await Until(() => menu.ipInputField.text == FixtureCode && !direct.gameObject.activeInHierarchy, "12-character invite entry");
            direct.text = "127.0.0.1:29989";
            menu.ipInputField.text = "X";
            Click("JoinButton");
            await Until(() => status.text.Contains("6–12"), "invalid invite rejects before networking despite stored direct IP");

            // Hold the real menu's awaited sign-in boundary, then leave and deliver a late result.
            var serviceTask = typeof(LobbyConnection).Assembly.GetType("RelayLobby")
                .GetField("_initializing", BindingFlags.NonPublic | BindingFlags.Static);
            var pending = new TaskCompletionSource<bool>();
            serviceTask.SetValue(null, pending.Task);
            menu.ipInputField.text = FixtureCode;
            Click("JoinButton");
            Click("JoinButton");
            Click("LAN");
            pending.SetResult(true);
            await Task.Delay(100);
            await Until(() => !LocalLobbySession.IsInternet && !InstanceFinder.IsClientStarted && direct.gameObject.activeInHierarchy, "late service completion after mode change");
            Click("INTERNET");
            pending = new TaskCompletionSource<bool>();
            serviceTask.SetValue(null, pending.Task);
            Click("HostButton");
            Click("CreateRoomButton");
            Field<GameObject>(menu, "hostOptions").transform.Find("HostOptionsWindow/CancelHostButton")
                .GetComponent<Button>().onClick.Invoke();
            pending.SetResult(true);
            await Until(() => status.text.Contains("cancelled"), "cancel CREATE before service completion");
            menu.ipInputField.text = FixtureCode;
            pending = new TaskCompletionSource<bool>();
            serviceTask.SetValue(null, pending.Task);
            Click("JoinButton");
            pending.SetException(new RelayServiceException(RelayExceptionReason.JoinCodeNotFound, "fixture"));
            await Until(() => status.text.Contains("JoinCodeNotFound"), "recoverable provider error");
            serviceTask.SetValue(null, null);

            Click("LAN");
            menu.ipInputField.text = "ZZZZZZ";
            direct.text = "";
            Click("JoinButton");
            await Until(() => status.text.Contains("0-9"), "LAN six-hex validator");
            direct.text = "127.0.0.1:29989";
            Click("JoinButton");
            await Until(() => status.text.Contains("full or unavailable") || status.text.Contains("timed out"), "unanswered direct LAN connection");
            Click("HostButton");
            Click("CreateRoomButton");
            Click("CreateRoomButton");
            await Until(() => Find<NetworkLobbyUI>()?.IsClientInitialized == true, "LAN host authenticated and in lobby after retry");
            await Until(() => Find<NetworkLobbyUI>().playerSlots[0].text == "<Host> North", "LAN host name");
            var lanLobby = Find<NetworkLobbyUI>();
            CheckDuration(lanLobby);
            await Until(() => mp.Transports[0].GetMaximumClients() == 4 && Field<int>(lanLobby, "maximumPlayers") == 4 &&
                InstanceFinder.ServerManager.Clients.Count == 1 && InstanceFinder.ClientManager.Connection.IsLocalClient,
                "LAN socket and lobby have four total slots including the host");
            CheckSenders();
            string lanCode = LocalLobbySession.LobbyCode;
            await Until(() => LocalLobbyRegistry.TryFindOpenRoom(lanCode, out var room, out _) && room.port == mp.Transports[0].GetPort(), "same-PC typed lookup and selected gameplay port");
            using (var discovery = new LanLobbyDiscovery(false))
            {
                discovery.Request();
                await Until(() => { discovery.Poll(); return discovery.GetRooms().Any(r => r.code == lanCode && r.port == LocalLobbySession.Port); }, "UDP server-list advertisement");
            }
            await Until(() => UnityServices.State == ServicesInitializationState.Uninitialized && mp.Transports[1].GetConnectionState(true) == LocalConnectionState.Stopped, "offline LAN with idle Relay and UGS");
            lanLobby.ReadyUpClicked();
            await Until(() => lanLobby.startGameButton.interactable, "LAN host ready");
            lanLobby.ReadyUpClicked();
            await Until(() => !lanLobby.startGameButton.interactable && lanLobby.playerSlots[0].text == "<Host> North",
                "unready disables start and preserves identity");
            lanLobby.ReadyUpClicked();
            await Until(() => lanLobby.startGameButton.interactable, "LAN host ready again");
            var map = await StartWithHeldFingerprint(lanLobby, 0);
            int firstMatch = map.Match;
            var serverHost = InstanceFinder.ServerManager.Clients.Values.Single(c => c.IsLocalClient);
            typeof(MapNetworkSync).GetField("sentMatch", Hidden).SetValue(map, 0);
            await Until(() => lanLobby == null && Find<Health>()?.IsSpawned == true &&
                MatchScoreboard.Instance?.PlayerNamesText.Contains("<Host> North") == true &&
                mp.Transports[0].GetMaximumClients() == 4, "LAN cap and identity survive lobby destruction", 120);
            await Until(() => map.IsClientOnSameMap(serverHost), "released fingerprint accepted and player spawned");
            var timer = Find<RoundTimer>();
            await Until(() => timer.gameLength == 720 && timer.preGameLength == 15 && timer.postGameLength == 15,
                "locked selection reaches the production round with unchanged outer phases");
            // Keep references to runtime assets only. Their GameObjects disappearing on
            // scene unload does not guarantee Unity destroyed the meshes and road field.
            var roads = map.GetComponent<RoadMeshBuilder>();
            var generated = new List<Object>
            {
                Field<Texture2D>(roads, "surfaceField"),
                Field<Mesh>(map.GetComponent<WaterSurface>(), "mesh")
            };
            generated.AddRange(Field<List<Mesh>>(roads, "builtMeshes"));
            generated.AddRange(Field<List<Mesh>>(map.GetComponent<StructureSpawner>(), "builtMeshes"));
            if (generated.All(asset => asset == null)) throw new Exception("No generated assets to check");
            Find<GameplayPlayerSpawner>().ReturnToLobby();
            await Until(() => Find<NetworkLobbyUI>()?.IsClientInitialized == true &&
                Find<NetworkLobbyUI>().playerSlots[0].text == "<Host> North" && mp.Transports[0].GetMaximumClients() == 4,
                "LAN cap and identity survive lobby recreation");
            await Until(() => generated.All(asset => asset == null), "scene unload releases generated meshes and road texture", 5);
            await Until(() => Find<NetworkLobbyUI>().MatchMinutes == 12 &&
                Field<Button>(Find<NetworkLobbyUI>(), "_shorter").interactable, "same lobby retains and unlocks duration");

            // Use the real transport. The first report is final, and a mismatched host
            // must safely abandon the map even if a second, correct report follows it.
            lanLobby = Find<NetworkLobbyUI>();
            lanLobby.ReadyUpClicked();
            await Until(() => lanLobby.startGameButton.interactable, "same LAN lobby ready for second match");
            map = await StartWithHeldFingerprint(lanLobby, firstMatch);
            bool? agreed = null;
            map.OnClientMapBuilt += (_, same) => agreed = same;
            string wrong = map.LocalFingerprint == "00000000" ? "00000001" : "00000000";
            InstanceFinder.ClientManager.Broadcast(new MapNetworkSync.MapBuiltMessage { Match = map.Match, Fingerprint = wrong });
            InstanceFinder.ClientManager.Broadcast(new MapNetworkSync.MapBuiltMessage { Match = map.Match, Fingerprint = map.LocalFingerprint });
            await Until(() => agreed == false, "same seed with mismatched geometry rejected");
            if (map.IsClientOnSameMap(serverHost) || Find<Health>()?.IsSpawned == true)
                throw new Exception("Duplicate fingerprint overrode mismatch");
            await Until(() => Find<NetworkLobbyUI>()?.IsClientInitialized == true &&
                Find<NetworkLobbyUI>().MatchMinutes == 12 && Find<Health>() == null,
                "host map failure returns to the same usable lobby without spawning");

            ClientDisconnectRecovery.ReturnToMenu();
            await Until(() => Find<LobbyConnection>() != null && !ClientDisconnectRecovery.InProgress, "host leave returns to reusable menu");

            await Until(() => account == null && PlayfabLoginManager.Instance != null && !PlayfabLoginManager.Instance.loggedIn &&
                Find<AccountLoginRegister>() != null, "fresh login after recovery");
            playFab.Login(null);
            Click("PlayButton");
            Click("INTERNET");
            Click("HostButton");
            menu = Find<LobbyConnection>();
            mp = InstanceFinder.NetworkManager.GetComponent<Multipass>();
            // Use the adapter's direct loopback protocol for this isolated FishNet test.
            // The shipping code always obtains DTLS credentials from Relay.
            var fishy = (FishyUnityTransport)mp.Transports[1];
            if (!fishy.UseEncryption || fishy.UseWebSockets) throw new Exception("DTLS configuration");
            var begin = typeof(LobbyConnection).GetMethod("Begin", Hidden);
            if (!(bool)begin.Invoke(menu, new object[] { true })) throw new Exception("begin offline bind");
            fishy.SetRelayServerData(new Unity.Networking.Transport.Relay.RelayServerData(
                "127.0.0.1", 29991, Guid.NewGuid().ToByteArray(), new byte[255], new byte[255], new byte[64], true));
            LocalLobbySession.BeginInternet(FixtureCode, true);
            typeof(LobbyConnection).GetMethod("StartRelayServer", Hidden).Invoke(menu, new object[] { fishy });
            status = Field<TMP_Text>(menu, "statusText");
            await Until(() => status.text.Contains("Waiting for Relay") && !InstanceFinder.IsClientStarted, "DTLS host waits for BIND from an offline endpoint");
            await Until(() => fishy.GetConnectionState(true) == LocalConnectionState.Stopped &&
                !LocalLobbySession.IsHosting && Find<LobbyConnection>() != null, "unreachable DTLS endpoint releases host for retry", 50);
            fishy.UseEncryption = false;
            fishy.SetConnectionData("127.0.0.1", 29990);
            if (!(bool)begin.Invoke(menu, new object[] { true })) throw new Exception("begin adapter host");
            LocalLobbySession.BeginInternet(FixtureCode, true);
            typeof(LobbyConnection).GetMethod("StartServer", Hidden).Invoke(menu, null);
            await Until(() => Find<NetworkLobbyUI>()?.IsClientInitialized == true && Find<LobbyCodeUI>()?.CurrentLobbyCode == FixtureCode, "Fishy host on index 1, authenticated and provider-length code replicated");
            await Until(() => mp.Transports[0].GetConnectionState(true) == LocalConnectionState.Stopped, "Tugboat idle during adapter session");
            var codeUi = Find<LobbyCodeUI>();
            var codeLabel = Field<TMP_Text>(codeUi, "lobbyCodeText");
            if (codeLabel.text == FixtureCode || codeLabel.text.Length != FixtureCode.Length) throw new Exception("invite mask");
            Field<Button>(codeUi, "visibilityButton").onClick.Invoke();
            await Until(() => codeLabel.text == FixtureCode, "eye reveals complete invite");
            var lobby = Find<NetworkLobbyUI>();
            await Until(() => lobby.MatchMinutes == 5, "new independent host session resets duration");
            string fallback = $"<Host> Player {InstanceFinder.ClientManager.Connection.ClientId}";
            await Until(() => lobby.playerSlots[0].text == fallback, "missing profile uses host fallback");
            lobby.ReadyUpClicked();
            await Until(() => lobby.startGameButton.interactable, "host ready");
            lobby.StartGameClicked();
            await Until(() => Find<Health>()?.IsSpawned == true, "authoritative gameplay player spawned", 120);
            await Until(() => Find<RoundTimer>().gameLength == 300, "default five-minute adapter match");
            await Until(() => MatchScoreboard.Instance.PlayerNamesText.Contains(fallback), "scoreboard fallback");
            string wide = new string('W', 25);
            var delayed = playFab.Take<GetPlayerProfileRequest>();
            if (((GetPlayerProfileRequest)delayed.ApiRequest).ProfileConstraints?.ShowDisplayName != true)
                throw new Exception("profile lookup must request display name");
            Reply(delayed, new GetPlayerProfileResult { PlayerProfile = new PlayerProfileModel { DisplayName = " " } });
            await Until(() => playFab.Pending?.ApiRequest is GetPlayerProfileRequest &&
                MatchScoreboard.Instance.PlayerNamesText.Contains(fallback), "empty profile keeps fallback and retries");
            Reply(playFab.Take<GetPlayerProfileRequest>(), new GetPlayerProfileResult { PlayerProfile = new PlayerProfileModel { DisplayName = wide } });
            await Until(() => MatchScoreboard.Instance.PlayerNamesText.Contains("<Host> " + wide) &&
                MatchScoreboard.Instance.toJson().Contains("<Host> " + wide), "late profile updates scoreboard and results");
            CheckScoreboardLayout(Find<CombatPresentation>());
            Find<GameplayPlayerSpawner>().ReturnToLobby();
            await Until(() => Find<LobbyCodeUI>()?.CurrentLobbyCode == FixtureCode, "same invite after return from match");
            await Until(() => Find<NetworkLobbyUI>().playerSlots[0].text == "<Host> " + wide,
                "new lobby retains name after round");
            ClientDisconnectRecovery.ReturnToMenu();
            await Until(() => Find<LobbyConnection>() != null && !ClientDisconnectRecovery.InProgress, "adapter host stopped and menu restored");
            passed = true;
        }
        catch (Exception error) { Debug.LogException(error); }
        finally { PluginManager.SetPlugin(original, PluginContract.PlayFab_Transport); }
        SessionState.SetBool(Running + ".passed", passed);
        EditorApplication.ExitPlaymode();
    }
}
