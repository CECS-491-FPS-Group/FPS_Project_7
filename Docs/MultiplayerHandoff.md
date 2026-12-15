# Multiplayer and PlayFab handoff

The integrated four-player Free-for-All build includes the smaller procedural
maps from `fdd69035` through the team baseline `65958165`, PlayFab names,
lobby fixes and configurable match rules. See the
[expansion audit](MultiplayerExpansionAudit.md) for proposed follow-up work.
Use Unity **6000.3.8f1** and rebuild **every** peer from the same source. Both the
lobby SyncVar layout and round snapshot changed. Start at
`Assets/Scenes/MainMenu.unity`. The enabled build list also contains `SampleScene`,
`LobbyScene_v1` and `RoundImplementation`. Normal multiplayer skips `SampleScene`.

## From account to lobby

1. At launch select **Register**, enter email, password and a public display name,
   then **Register**. After confirmation choose **Back** and **Login** with the
   email and password. Existing accounts go straight to **Login**. Registration
   alone does not enter the game. **Account** allows another login before play.
2. Select **Play**. **LAN** is the default. For either mode the host selects
   **HOST GAME** then **CREATE**. The lobby eye reveals the invite.
3. For two machines on one LAN, publish a public room and use **SERVER LIST**,
   or enter the host's LAN IPv4 and selected UDP port in **LAN Host**, then
   **JOIN BY CODE**. Direct IP takes precedence and defaults to port 7770.
   The six-hex-character code alone searches a local file shared on the same
   computer. A private LAN room disables discovery but still accepts direct IP.
4. For different networks select **INTERNET** on both machines. Enter the host's
   complete Relay invite (6–12 characters) and select **JOIN BY CODE**.
   Relay rooms are invite-only. Do not publish codes or account credentials.

**Offline LAN caveat.** The shipped login screen requires PlayFab on a fresh
launch and after menu recovery. A cold offline LAN session cannot reach Play
through that screen. LAN transport and discovery themselves require neither
Unity Services sign-in nor Relay. No offline account path has been added.

## Connection and match lifecycle

- The persistent FishNet 4.6.22 NetworkManager uses Multipass with global server
  actions off. `LobbyConnection` starts only the selected child and cancels stale
  attempts. `LocalLobbySession` tracks the endpoint, mode and invite. `LobbyCodeUI`
  synchronizes and masks the code.
- Index 0 is Tugboat. `LocalLobbyRegistry` reserves UDP 7770–7799,
  `LocalLobbyPublisher` refreshes the record, and `LanLobbyDiscovery` uses UDP
  47777 for public rooms. Allow LAN traffic through local firewalls.
  Before starting the server, `LobbyConnection.ConfigureLan` sets Tugboat's
  maximum from the host's four-player setting. Its local client occupies one
  peer, leaving three for remote players. The socket checks incoming requests
  throughout scene changes, including direct IPv4 joins while the lobby is gone.
  The list and local file are only discovery aids. A refused direct join may also
  mean an unavailable host, so the menu explains both possibilities.
- Index 1 is FishyUnityTransport, pinned at `b3f6022d`. `RelayLobby` initializes
  Unity Services, signs in anonymously and creates or joins a DTLS allocation.
  The host reserves three remote slots and waits for Relay BIND confirmation
  before starting its local client. Keep the existing Cloud project link.
  Multiplayer Services 2.5.0 resolves Unity Transport 2.7.4 in the lockfile,
  above the manifest's 2.6.0 request.
- `NetworkLobbyUI` admits authenticated connections into four lobby slots.
  The host uses **− / +** beside **Match length** for 3–12 whole minutes
  (default 5). All peers see the selection, including late arrivals. Ready and ping
  remain independent. Each player selects **READY**. Only the host can select
  **START GAME** once everyone is ready. The server rechecks the roster and
  duration, locks the controls and loads `RoundImplementation` globally.
- `GameplayPlayerSpawner` waits for scene presence, terrain readiness and
  [map agreement](#production-maps).
  A departing peer frees its slot. A replacement can still join a running LAN
  match by direct address and goes through the same spawn checks.
  Hold **Tab** by default for scores. After postgame the server recreates the
  lobby with the same invite and duration and clears readiness. The next match
  starts with fresh scores, streaks and balances.
- **RETURN** in the lobby or **Esc** and the leave/stop action in a match invokes
  `ClientDisconnectRecovery`. Host departure ends the session. Recovery retires the
  old manager, clears session data and loads MainMenu for a new login. Rejoin
  manually. There is no host migration. Unexpected loss gets a neutral notice.
  Only explicit server reasons identify file verification, movement or map sync. See
  [disconnect messages](DisconnectRecovery.md#current-messages).

## Production maps

`RoundImplementation` uses the Full generator and collider LOD 0. Its **New
World Settings** selects 2×2 chunks of 196 m. The current square spans −294
through 98 m on both horizontal axes, with center (−98, −98) and width 392 m.
`WorldBoundary` follows the generated rectangle. Use `WorldRect` and
`ActiveWorldSettings.WorldCentre(MeshWorldSize)` for placement. The old
980 m square centered at zero is historical.

1. The server's `MapNetworkSync` selects a random supported climate and asks
   `MapDirector` for a recipe (24 candidates, 8 evaluated, up to 64 rescue
   attempts). `ResolvedMap` applies parameters and scales layout spacing and
   point counts for the active grid. The server broadcasts the recipe, sends it
   to late joiners and responds to retries from clients that missed it on load.
2. Every peer generates locally. The server requires an active, authenticated
   connection in the loaded scene, ready colliders, the recipe's seed and a
   matching completed `MapFingerprint` before spawning. Fingerprints include
   sampled heights, roads, points of interest and object counts. They wait for
   vegetation. Either side can finish first. The server numbers maps across
   scene recreation and accepts only the first current report per connection.
   This detects common generation differences. A sampled, client-reported hash
   cannot certify a build, every collider or an honest client.
3. A mismatch or a missing report after 90 seconds of gameplay scene presence
   ends the affected remote connection with a map notice. A local host failure
   returns the group to the lobby. This is independent of anti-cheat enforcement.
   The timer keeps running during generation. Never mix old and new builds.
4. Placement and respawn require map agreement, dry support, valid slope,
   clear capsule and at least four metres between players. Search continues
   past generated buildings, including flat roofs. Bridge decks remain eligible.
   Unavailable candidates are retried. Disconnect and lobby return remove
   per-player readiness. On scene unload the road, structure and water
   components release their generated textures and meshes. Climate surface
   arrays are cached for reuse.

For a mismatch, compare the host and affected client's `[MapNetworkSync] Built`
lines for the same round, including climate, seed and fingerprint. Compare
the source checksums and rebuild mismatched peers. Share only the relevant
redacted lines. Run `TerrainIntegrationChecks.Run` and
`MapMatchSoakTest.RunFromCommandLine -soakMaps 6` as separate Editor batch
methods. The soak report is under `Logs/MapQualitySelfTest/MatchSoakTest.md`.

## Round authority

The host's local setter needs an authenticated lobby member and a valid length.
There is no settings RPC. FishNet replicates the minutes on the lobby object.
When start is accepted, the persistent server `GameplayPlayerSpawner` keeps the
value until the server stops. The next lobby reads it back. Independent hosts
start at five. `RoundTimer` reads it before starting pregame and publishes
phase, running state, end tick and game length on changes and once per second.
Late listeners acquire the current clock automatically. Scene defaults are
15 / 300 / 15 seconds. Terrain generation and late joins do not reset the clock.

| Phase | Server behavior |
| --- | --- |
| PREGAME · 15 s | Living players can move and talk. No damage, armor loss, deaths, competitive scores, boosts or income. |
| GAME · 3–12 min | Normal combat, armor, pickups, streaks, respawns and kill rewards. Registered players receive 50 every 30 s strictly before expiry, at most one payout per frame. |
| POSTGAME · 15 s | Freeze the final labeled scoreboard including streaks. No damage, rewards, passive income or new lives. Living players can move and talk until the normal return lock. Dead owners see results instead of a respawn countdown. |

`RoundTimer.AllowsGameplay` requires a running GAME in the same scene with
server time strictly before its integer FishNet deadline. The server advances
phases before tick input and in Update, carrying deadlines forward. **The
server processing tick decides** even for delayed requests. The exact GAME end
tick cannot grant damage, score, a payout or a respawn. An eligible shot can
still animate and spend ammo outside GAME. Hit confirmation requires actual
HP or armor loss. `Health.CanAct` continues to govern living movement.

`MatchScoreboard` publishes value snapshots from live connection records.
During GAME a disconnect removes that row as before. Once time expires,
disconnect cleanup can retire the connection without changing the final names,
stats or local JSON. A postgame joiner sees that same result and gets their own
current lobby identity on return. Pending placements cannot revive a dead player
after expiry. Server teardown and scene destruction retire the old state.

## Display names and trust

`InstantiatePlayfab` creates one `PlayfabLoginManager` under the persistent network
manager. `AccountRegister` and `AccountLoginRegister` share it. The successful
email login exposes `login.InfoResultPayload.PlayerProfile.DisplayName` through
`username`. Failed switches retain the previous successful login. Stale responses
cannot replace a newer login. Missing profiles get up to three local, sequential
lookups with waits of 1, 4 and 10 seconds using the same login context.

`GameplayPlayerSpawner` installs `MultiplayerDisplayNames` on the manager. Every
client, including the host, sends only its public name after FishNet authentication
or when a delayed profile arrives. The server takes the current connection from
FishNet, checks it against the active connection object and accepts its first valid
name. It budgets submissions per connection. It alone adds `<Host>`. A missing or
rejected value displays `Player {clientId}` until a valid submission arrives.
Teardown removes the entry even when the numeric ID will be reused.

Names must fit 3–25 UTF-16 units, contain a letter or digit, and use letters,
digits, up to two combining marks per base, spaces or `. _ - ' ’ ! #`. Outer
spaces are trimmed. Controls, markup, escapes and unsupported characters fall
back safely. Font glyph coverage can vary. The lobby's existing SyncList and
`MatchScoreboard` snapshots use the same server labels. Late arrivals, respawn
and scene recreation preserve names. `CombatPresentation` keeps names and stats
aligned. Match JSON uses those labels locally. No history upload is wired.

**Names are unverified presentation data.** The player host authenticates the
FishNet connection and has no trusted PlayFab ownership check. A modified client
can claim another visible name for itself. Lookalikes and duplicates are possible.
Never use labels for access, scoring, moderation or anti-cheat. No PlayFab ID,
email, password, ticket or token belongs in a roster or diagnostic. Keep title
secrets off every distributed build, including player hosts.

## Verification and remaining acceptance

- **Integrated maps on Apple Silicon.** All nine standalone suites (2,464
  checks) and six Editor suites (471 checks) passed. The map soak passed
  54/54 across nine climates. Four local player processes agreed on all nine
  test maps, moved and respawned 36 times with no movement reports. A second
  run covered two respawn waves. Delayed, stale, missing and mismatched map
  reports exercised the spawn gate and recovery. Separate native ARM64 and
  Rosetta players agreed on 81/81 recipe fingerprints. Five offline Editor
  survey fingerprints differed from those players. Use matching standalone
  builds for acceptance and verify Windows against Mac over Relay.

- **Earlier match-rules run on Apple Silicon (`2ba67b69` plus local changes)** — Unity 6000.3.8f1 compiled and FishNet
  generated the round, identity and scoreboard serializers. All nine standalone
  suites passed (2,461 checks). Unity passed 51 menu checkpoints, 23 server
  checks, 61 gameplay decisions including the exact end tick, 19 load,
  29 incident, 121 integration, 72 audio lifecycle, 82 terrain and 15 wiring
  checks. The terrain count includes the 17 movement checks.
- The matched Development test player ran three local processes through
  **3 then 12 minutes on LAN** (307 checks) and **5 then 12 on unencrypted
  Fishy loopback** (321 checks). Profiles and server damage calls were
  simulated. Scene loads, timers, sockets, replication, pending death at
  expiry, postgame replacement, lobby return and fresh hosting were exercised.
  The full games paid 5 / 9 / 23 passive intervals for 3 / 5 / 12 minutes.
  A separate five-process LAN run passed 326 admission and recovery checks.
  The three-process map test agreed on two generated maps.
- The clean Apple Silicon Mono non-Development app launched to MainMenu in
  windowed and fullscreen modes. The original release and aim assembly checks
  passed. The exported data contained the corrected Play geometry and 15/300/15
  defaults. No test helpers or ignored local Firebase binaries were included.
- With Unity closed, run the Editor in batch mode with graphics,
  `-projectPath <project> -executeMethod MultiplayerMenuChecks.Run -logFile <new-log>`.
  The check exits itself. It uses an in-memory PlayFab transport, LAN, an
  unreachable DTLS endpoint and local adapter loopback. It exercises the login
  controls, account switches, invalid and delayed names, ID reuse, readiness,
  scoreboard widths, LAN cap across scene changes, scene return and recovery.
  It never allocates a live Relay room.
- The larger Play button stays outside the vertical group. Its centered anchors
  and offset (6.5027, 48.5) align with the group and balance the two visible gaps
  between the title and Customize. The Editor check uses TMP glyph metrics at
  eight sizes. Native Mac Development captures after simulated login differed
  by at most one pixel between gaps, including fullscreen. The older top-left
  version reproduced title overlap at 800×600. The intermediate centered
  version kept Play clear but left 34 px above and 12 below at that size.
  Check the native release menu after login too. If dragging is disabled, relaunch with
  `-screen-fullscreen 0 -screen-width 1280 -screen-height 720` and vary the size.
- For macOS choose Apple Silicon, for Windows choose x64. Use Mono, a fresh
  output folder and the same scenes, packages and Cloud link. Disable Development
  Build for acceptance. Voice chat's microphone purpose is in Player Settings
  and becomes `NSMicrophoneUsageDescription` in the Mac app. Test the permission
  prompt and two-way audio on real machines.
- The earlier December stabilization run passed 46 menu checkpoints and three-process sessions on
  Tugboat and local FishyUnityTransport with simulated accounts. Five concurrent
  local players reproduced a fifth gameplay spawn before the LAN fix. Three runs
  after the fix refused extra joins in both scenes and transitions. One replacement
  joined after a departure. When two clients raced for one vacancy, only one
  joined in each run. Repeat with four players and a fifth direct-IP attempt on a
  physical LAN. Check a fresh host after leaving.
- The Apple Silicon Mono release launched to MainMenu. The unchanged
  `ReleaseSurfaceChecks` rejected the previous export's map F6 handler and passed
  on the corrected one. In `MapMatchBootstrap`, F5 regenerates the current
  climate and F6 selects the next. These shortcuts and the overlay are available
  only in Editor and Development. Release keeps automatic generation and recipe selection.
  The map network and PlayFab test-scene drivers are development-only. The
  existing three-process Development map test agreed on both match fingerprints.
  All nine standalone suites passed, including 20 disconnect notice checks.
- Static and Dynamic default to **ReportOnly**. Keep movement on the existing
  client-authoritative NetworkTransform. Combat, health, boosts, currency,
  respawn, scores and lifecycle remain server-controlled. For Windows file
  verification generate a fresh approved manifest from the completed clean
  build as described in [StaticIntegrity](StaticIntegrity.md). A Windows manifest
  cannot validate macOS. Missing configuration is inconclusive. See also
  [AntiCheatHandoff](AntiCheatHandoff.md) and [MovementObserver](MovementObserver.md).
- **User-reported testing** — the developer created a real PlayFab account and
  tested multiplayer before this batch. No individual scenario or transport pass
  is inferred from that report.
- **Pending live gate** — use different real accounts and networks on Windows
  and macOS. Check both names and exactly one host marker on both screens,
  change 5 → 3 on the host, join late, try both range limits and toggle ready.
  Start at 3, check both clocks and try damage in warmup. Score, respawn, check
  income, then finish with one death inside the final five seconds. Compare the
  frozen score, health and balances through postgame. Verify the same invite,
  names and 3 minutes on return, then start at another length with reset scores.
  Leave, dismiss any connection-loss notice,
  log in again and swap hosts with a new invite. Check voice and both directions
  of Relay independently. Earlier cross-network success predates this change.
