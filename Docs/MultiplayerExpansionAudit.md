# Multiplayer expansion decisions

**Expansion remains planned.** The [playable version](MultiplayerHandoff.md)
is four-human Free-for-All. The December 14 audit compared `2ba67b69` with
isolated copies of `fdd69035` and `origin/cosmetics-test` at `b6e910eb`.
The smaller maps are now integrated through `65958165`. Cosmetics, teams,
larger rooms and bots remain separate work.

## Recommended sequence

| Next increment | Relative effort | Risk | Evidence to require before expanding |
| --- | --- | --- | --- |
| Accept four-player FFA on the integrated maps using matching Mac and Windows builds | Small | Medium | Two natural rounds each way over Relay, late join, voice and LAN overflow checks |
| Two hats and none, coordinated with James | Medium | Medium | Working selection and login, fitted models and correct visibility across clients |
| Selectable four/eight rooms, flexible rosters, measure voice | Medium–large | High | Eight physical clients, bounded voice traffic, one winner for the last slot, playable frame and tick times |
| Two-team mode for humans, first at four | Large | High | FFA unchanged, fair reachable maps, correct scores and lifecycle under churn |
| Qualify up to 16 humans | Large | Very high | Repeat the load and acceptance matrix on the slowest target host and uplink |
| Server bots | Very large | Very high | Separate navigation and replication prototypes, then gameplay integration |

For the semester deadline, protect the four-player submission. Hats are the
smallest visible follow-up if the menu and fit are ready. Treat eight as a
measurement milestone. Defer 16, bots and any mode without a tested map fallback.

## Capacity and traffic

The proposed setting is one immutable **human** count N, including the player-host.
Offer 4 and 8 initially with 8 the intended default after qualification, then
allow up to 16. Set it before **CREATE**, independently of match length.
Persist the accepted value on the host's existing manager for the session.

| Current dependency | Change needed |
| --- | --- |
| `LobbyConnection.maximumPlayers` defaults to 4 and `MainMenu.unity` serializes 4. `NetworkLobbyUI.maximumPlayers` independently defaults to 4, inspector range 1–16, `LobbyScene_v1.unity` serializes 4. | Validate once on creation. Use the same N for admission, transport, discovery and UI even while the lobby is unloaded. Reset on a new session. Count actual authenticated connection objects once, reserve the host place during startup, release on disconnect, and keep the transport check before admission. |
| Multipass has global server actions off. Index 0 Tugboat serializes 4095, then `ConfigureLan` sets 4 before start. Its socket checks connected peers including the local client. | Keep setting the selected child to **N** before opening. Direct IPv4 can skip discovery and lobby UI. Keep the fifth-player fix for N+1, including both scene transitions and concurrent last-slot attempts. The spawner itself has no four-player limit. |
| Index 1 FishyUnityTransport serializes **4** in MainMenu. Its connection map includes the local host via `k_ClientHostId`. `RelayLobby.ConfigureHost` receives `maximumPlayers - 1` (3). | Set Fishy to **N** while stopped. Request **N−1** Relay joiners (3 / 7 / 15). Keep DTLS, wait for BIND, then start the local client. Test both allocation exhaustion and adapter refusal. |
| `LocalLobbyRegistry`, `LocalLobbyRecord`, `LocalLobbyPublisher`, `LanLobbyDiscovery` and `LobbyRoomRowUI` carry counts. Discovery accepts capacities through 128. File lookup and list buttons reject full rooms. | Pass N into the existing record and verify advertised count during loading, gameplay, departures and return. Keep these counts advisory. No extra discovery service is needed. |
| Four named `PlayerSlot` rows, four references each in `playerSlots`, `statusSlots` and `connectionBars`, a four-element bars-array initializer and a 600 × 180 roster panel. | Use one reusable row with name, status and signal, in a scroll view. Pool N rows. Preserve server SyncLists, ping dictionary and all-ready validation. Four images **per signal icon** denote strength. The four active boost pickups are also unrelated to player count. |
| `MultiplayerDisplayNames` and `MatchScoreboard` use connection references. The scoreboard sends full sorted snapshots on changes and answers budgeted requests. `CombatPresentation` fits width with a shared font size, but the panel is 340 high with 292 usable. | Keep one validated label per connection. Use vertical scrolling or paged rows with fixed column headers, visible local row and accessible postgame navigation. Avoid refreshing all text on every ping. Preserve fallback, duplicate and long names and the single host marker. |
| `MultiplayerMenuChecks` expects 4, `CapstoneLoadChecks` reads the serialized count, `AntiCheatCloseoutChecks` bounds it at 16. | Parameterize the tests when capacity changes. Keep a dedicated four-player regression. Recovery copies, test scenes and vendor demos are outside the enabled multiplayer path. |

The [Unity allocation flow](https://docs.unity.com/en-us/mps-sdk/advanced-config/allocating-binding-joining)
reserves joining connections in addition to the host. The [Relay service ceiling](https://docs.unity.com/en-us/mps-sdk/relay-limitations)
is above 15 joiners. Single-region routing and the host's uplink still need real measurements.

**Measured in Unity with synthetic scoreboard rows.** At HUD widths 640, 1024
and 1920, typical 22-point content needed 151 / 252 / 455 units at 4 / 8 / 16
respectively. Sixteen overflowed. Serialized FishNet broadcasts measured
61 / 110 / 212 bytes for the example names and 134 / 254 / 494 with 25 wide
ASCII characters. Different scripts and larger integers change those sizes.
These are message sizes before transport framing. The tested round snapshot was
12 bytes. The normal connection limit was never raised.

The Player variant uses client-authoritative NetworkTransform with position and
rotation, interval 1, interpolation 2 and no scale synchronization. With all
actors moving and observing one another, potential peer updates grow roughly
as N(N−1) per tick. Measure packed deltas, accepted effects, reliable scoreboard
bursts, spawns, joins and voice together. Check Fishy's 128-packet queues and
6144-byte payload setting under load before considering changes. Do not change
movement authority to solve throughput.

`OccludedAimObserver.MaximumActors`, `AimIncidentRecorder` participants and
target maps, and `AimIncidentCapture` contexts are capped at 16. Two clips per
participant share a 32-clip match limit. The archive queue can reach 16.
Keep budgets, integrity and movement histories scoped to the live connection.
Recheck saturation, leavers and replacements. On this Mac the existing 5 Hz
synthetic 30-second fixture at 16 performed 2,400 observations, and its all-alert
run reached a queue high of 16. The integrated terrain fixture issued 9,060
and 36,240 physics queries at 4 and 16 respectively. These exercises isolate
parts of the workload. They cannot establish network or host capacity.

### Voice is the main uplink risk

`VoiceChatCodec` emits 16 kHz mono, 320 samples of 16-bit PCM every 20 ms.
That is 640 bytes × 50 = **256 kbit/s per active speaker per recipient**.
The current activity detector has a 300 ms tail. `VoiceChat.OnServerFrame`
checks size and authenticated sender, replaces the sender ID, then broadcasts
unreliably to everyone else. The current budget allows 60 frames/s per sender
with a burst of 100. The player's own host connection is local.

Host external PCM upload in decimal Mbit/s is
`0.256 × (h × (N−1) + r × (N−2))`, with h = 1 if the host speaks and r the
number of remote speakers. Host external receive is `0.256 × r`.

| Humans | One remote | Two remotes | Host alone | Example average at 10% activity each | All speaking | Host receive or one remote download when all speak |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 4 | 0.512 | 1.024 | 0.768 | 0.230 | 2.304 | 0.768 |
| 8 | 1.536 | 3.072 | 1.792 | 1.254 | 12.544 | 1.792 |
| 16 | 3.584 | 7.168 | 3.840 | 5.760 | 57.600 | 3.840 |

The average assumes a hypothetical activity level. All talking at
normal cadence gives 450 / 2,450 / 11,250 external frame deliveries per second.
Including local recipients, logical server forwarding is 3.072 / 14.336 /
61.440 Mbit/s. A measured FishNet message was 651 bytes for small IDs, 652 for
4094. At 651 bytes external upload becomes 2.344 / 12.760 / 58.590 Mbit/s
before transport, UDP/IP, DTLS and Relay overhead. At the sustained 60-frame
budget for remote senders with a normal 50-frame host, PCM upload could reach
2.611 / 14.694 / 68.352 Mbit/s. Short bursts can be higher.

**Four-process check.** An external Development fixture used the production
server forwarder and synthetic PCM frames, with microphone and playback
disabled. Six-second samples covered silence, the host, one remote, two
remotes and all four. Tugboat and unencrypted local FishyUnityTransport each
delivered 7,200 of 7,200 expected recipient frames with no duplicates or wrong
sender IDs. During the all-speaker interval, each client received 900 frames.
Summing the three remote transport receive counters, subtracting the quiet
interval and dividing by six seconds gave 2.358 Mbit/s on each adapter.
This is a local framing and routing measurement. Real Relay overhead, voice
quality, 8 and 16 remain untested.

Playback starts after 80 ms and discards old audio past 300 ms. Each accepted
frame also allocates 320 floats, about 64 kB/s per speaker or 960 kB/s for 15
others before arrays and capture buffers. Muting playback alone saves no upload.
First profile real traffic with quiet, one, two and overlapping speakers,
including noisy microphones. Record per-peer delivery, loss, jitter, RTT,
host frame/tick percentiles, GC, queue pressure and voice quality. Reuse buffers
where lifetime permits. Consider push-to-talk, explicit recipient subscriptions
and a fair two- or three-speaker limit with short holds. Test team routing
separately. Evaluate a smaller speech representation only after measurements.

## Team Deathmatch for humans

1. Keep FFA as the default. Add a small mode enum beside the duration in
   `NetworkLobbyUI`. Allow host changes until start. Recheck readiness and
   **at least two authenticated humans** on the server at start and before
   opening a team round. Return to the lobby if that minimum disappears during
   loading. Never change the mode silently.
2. Carry the committed mode through `GameplayPlayerSpawner`. Keep one
   round-scoped membership table. Shuffle the live connections once on the
   server before the first spawn and alternate Red and Blue with a random
   starting side. Initial sizes differ by at most one. Queue joins during
   initialization, assign later players to the smaller team and randomize
   ties. Never reshuffle survivors. Keep teams across placement and respawn.
   A reconnect is a new admission. Clear assignments at round teardown.
3. Key live membership by connection reference. Give each admission a fresh
   match participant ID for results, independent of display name and reusable
   FishNet ID. Include team and participant ID in the existing scoreboard
   snapshot. Let player presentation read the authoritative assignment on
   spawn and changes. Keep gameplay authority on the server. Postgame arrivals
   must see the locked result without being added to it.
4. In GAME check both participants in the current match at the server damage
   decision, before armor or HP changes. Reject missing assignments and same-team
   hits in TDM. Preserve ordinary FFA validation. Award one team point and the
   existing individual credit once per eligible enemy elimination. Keep team
   totals independent of live rows so leavers cannot subtract points. No points,
   streaks, rewards or damage feedback for allies. Leave ordinary pickups,
   passive income, movement allowances and respawn checks in their existing paths.
5. Extend `MatchScoreboard`, local JSON and `CombatPresentation` with individual
   stats, both totals and the frozen winner or draw. Pair Red/Blue colors with
   labels or icons. In `PlayerCameraSetup` respect owner, dead and invisible
   presentation. Avoid markers that reveal hidden opponents through terrain.
   Keep global voice initially. If private team chat is chosen, filter recipients
   on the server using live teams. Preserve connection-based observer histories,
   file checks, budgets and ReportOnly defaults.

### Terrain dependency and team spawn regions

`fdd69035` changes 92 files including painted roads, new building interiors,
lighting, terrain settings and standalone showcase tools. `ResolvedMap` also
scales point-of-interest count, spacing and edge inset down for smaller worlds.
The enabled match uses `MapNetworkSync`
and `MapDirector` (random climate, 24 candidates, 8 evaluated and up to 64
rescue attempts). The server publishes a recipe and resends it for late joins.
`GameplayPlayerSpawner` now requires both the current seed and completed
fingerprint for the actual connection and round. The former seed-only check
allowed a different grid into gameplay. See [production maps](MultiplayerHandoff.md#production-maps).
Build every device from the same revision. Slow generation consumes pregame time.

The existing FFA search uses 12 central offsets then rings starting at 18 m,
spaced 8 m out to half-width minus 12 m. It requires at least 4 m horizontal
separation and calls `TerrainGenerator.TryGetDrySurface` on ready colliders.
That selects the highest eligible generated surface above sea level + 0.05 m,
including bridges and roofs. It skips unwalkable vegetation. The spawner now
excludes generated building surfaces, including enclosed roofs, and
checks controller slope, scaled feet clearance and capsule overlap, ignoring
triggers and the respawning actor itself. It retries after one second.

**Earlier isolated Unity spatial survey.** Used the production generator with Full
profile, nine climates and three reproducible director RNG inputs per climate
(2385, 7161, 49107). The baseline geometry was verified identical in the
cosmetics archive. Enumerated the real spawn candidates, mirrored the current
surface, slope, clearance and separation checks, and verified the first point
against the actual spawner on each map. No network players or teams were added.

| Per revision, 27 maps | Grid, width and center | Candidate count per map | Valid static sites per map | Farthest of first 16 separated sites |
| --- | --- | ---: | ---: | ---: |
| `2ba67b69` geometry | 5×5, 980 m, (0, 0) | 8,979 | 2,947–8,265 | 18–66 m |
| `fdd69035` | 2×2, 392 m, (−98, −98) | 1,307 | 411–1,235 | 18–58 m |

All 54 had at least 16 separated sites. Two example bands west/east of center,
16–30% of world width along X and within 20% along Z, had at least 174 static
sites per side on the older maps and 18 on the newer ones. Those raw band
counts do not establish simultaneous occupancy, walkable routes or fairness.

**Integrated occupancy tests.** Across 81 climate and seed combinations,
the real placement search using simulated player entries and occupied
CharacterControllers found 4, 8 and 16 clear, separated positions. Every
controller could move at least 4 m while the others remained present. A
temporary full-world navigation mesh using terrain and structure colliders,
capsule dimensions and liquid exclusions found one shared walking region for
81/81 groups of four, 79/81 groups of eight and 78/81 groups of sixteen.
Recheck Mountains seeds `679154192` and `-1646149398` for eight and sixteen,
and Swamp `-1389943337` for sixteen. This graph approximates walking without
jumps. Only four participants were networked. Validate connected regions,
traversal with live players and sufficient reserve sites before raising the cap.

For TDM, derive mirrored region pairs from **active** `WorldCentre` and
`WorldRect` after generation. Try several orientations and band widths. Factor
the existing safety checks into one function shared with FFA. Require enough
mutually separated sites for the selected side size plus reserves. Reject
isolated roofs, trapped interiors and disconnected land. Score both sides for
access to a common playable area, similar travel time and cover, and limited
immediate line of sight. Randomize which color takes which side. Reserve initial
positions before spawning. For late joins and respawns revalidate occupancy and
clearance, preferring distance and cover from enemies. Widen within that half
or retry when temporarily blocked. If no safe pair exists, retry a bounded
number of recipes before GAME or return to the lobby with an explanation.
Never skip water, slope or collision checks. Keep the current FFA path intact.

## James's hats

**Observed at `b6e910eb`.** In an isolated Unity run, MainMenu started on
Customize with Login and Main Menu disabled. The three buttons existed, but
there were zero `CustomizeMenu` components including inactive objects. Each
button had zero serialized listeners and invoking each left the selection
unchanged. Direct `changeHat(beanie)` worked. Check for unpushed scene wiring
with James. His script binds in Start and looks up `CosmeticsManager(Clone)`
by name. The scene and installer are the two integration overlaps.

`InstantiatePlayfab.Start` on NetworkManager creates two separate persistent
roots. The cosmetics manager survives a scene load. Retiring the network
manager and loading MainMenu again left **two login and two cosmetics
managers**, with conflicting beanie/topHat selections. The prefab has no
serialized `currentHat`, so `hatsList` defaults to topHat (0), followed by
beanie (1) and none (2). Selection is process memory only. It has no PlayFab
storage, account reset, observer replication or attachment logic.

**Fit verified in the isolated player prefab.** Both hat roots carry a scene
position near (574.274, 253.551, 0), identity rotation and unit scale. Each
has one URP Lit renderer and no scripts or colliders. Measurements below are
relative to an unparented root. Child rotations use authored X angles.

| Asset under `Assets/Hats` | Child offset, X rotation, scale | Rendered bounds center and size |
| --- | --- | --- |
| `top-hat/TopHat.prefab` | `hat` (0, 2.596, 0.020), −96.19°, 20 uniform | (0, 2.585, 0.021), 0.623 × 0.478 × 0.682 |
| `winter-hat/WinterHat.prefab` | `Hat_Final_LoPoly` (0, −0.959, −0.373), 5.89°, (2.31, 2, 2) | (0, 2.474, 0.025), 0.481 × 0.409 × 0.465 |

The generic Soldier_demo rig is non-humanoid. The actual bone path below
`Assets/Prefabs/Player.prefab` is
`SoldierVisual/Bip001/Bip001 Pelvis/Bip001 Spine/Bip001 Spine1/Bip001 Neck/Bip001 Head`.
HeadNub is a useful fit reference. The head starts roughly 1.67 m above the
root with rotated axes and moves with animation. `SetupSoldierVisual` uses
renderer bounds to fit the body to the capsule (observed scale 0.7771).
Crouch halves visual Y scale to 0.38855. Parenting either whole model at zero
would leave a large vertical offset. Test a fitted local socket across pose,
animation and nonuniform scale. Keep it separate from PlayerCameraRoot.

**Suggested next change set, with matching Unity metadata**

- **James** owns `Assets/Scripts/Playfab/CosmeticsManager.cs`, `CustomizeMenu.cs`,
  `Assets/Scenes/Prefabs/CosmeticsManager.prefab`, the hat assets and selection UI.
  Attach the component, bind once through an explicit manager reference, set
  **none** explicitly, and expose a local selection-changed event. Calibrate
  per-hat local position, rotation and scale against the animated head. Keep
  prefab references local. Confirm whether selections should persist after logout.
- **Joint scene review** for `Assets/Scenes/MainMenu.unity` and
  `Assets/Scripts/Playfab/InstantiatePlayfab.cs`. Bring over only the needed
  customization children, listeners, references and `cm` field. Preserve the
  login-first canvas state, Play's corrected RectTransform and our guarded
  Awake installer. Parent one of each manager under the persistent NetworkManager
  so recovery retires both. In `PlayfabLoginManager.cs`, clear stale selection
  on an accepted account change and teardown. Ignore stale callbacks and
  preserve the active selection on a failed switch.
- **Networking** adds a small `MultiplayerCosmetics.cs` alongside
  `MultiplayerDisplayNames.cs`, installed by `GameplayPlayerSpawner.cs`. Map
  `none → 0`, `topHat → 1`, `beanie → 2` explicitly as stable wire bytes.
  Submit only the local identifier on authentication and selection changes.
  Verify the current authenticated sender by reference, budget changes, ignore
  duplicates and map missing or invalid IDs to none. Cache by connection across
  scenes, clear on disconnect/server stop, and initialize the spawned player
  from the cache even when selection arrives before spawn.
- **Player presentation** uses one server-written `SyncVar<byte>` on an existing
  player NetworkBehaviour such as `PlayerCameraSetup.cs`. Apply the initial
  value on client start and listen for changes. Keep the same selection across
  respawn. Bind a socket and local catalog in `Player.prefab`. Attach after
  body normalization, replace only on actual ID change, and clean up on despawn.
  The body renderer cache excludes later attachments. Explicitly apply
  `UpdateBodyVisibility` to hat renderers as well. Hide for the owner, dead or
  invisible players. Leave cosmetic corpses bare until separately supported.
  Do not add physics, network objects per hat or per-frame submissions.
- Extend `MultiplayerMenuChecks.cs` and the local player test with repeated
  menu recovery, account switches, delayed selection, invalid IDs, observer
  joins, crouch, invisibility, death and respawn. An allow-list only validates
  presentation. It cannot prove ownership. Keep secrets, private identifiers,
  prefab paths and asset names off the wire. Add other clothing slots only
  when assets exist, using separate stable category IDs.

## Bot feasibility

**Defer for the submission.** `origin/Divyanshu_Mehta` at `c2f15e1f` retains
the `b9147af` BotAI. Older `9328999`, `3885b09`, `e56ee5d`, `2a00d78` and
`origin/fullmerge-test` at `122ebf71` show the same lineage. The animation
adapter is unchanged from `e56ee5d`. The reusable pieces are state transitions,
patrol/search concepts, animation parameters and art after rig checks.
`Assets/Scripts/AI BOT/BotAI.cs` runs locally as a MonoBehaviour, scans the
Player tag, expects older Health and PlayerBoosts APIs and depends on a
NavMeshAgent. `AIBotAnimation.cs` reads local agent velocity, so passive clients
need a replicated movement/animation source. The branch's Health and random
respawn flow and `MatchManager`'s separate soldier rounds, XP and shared
statistics conflict with the current player-specific authority and timer.
Its baked Playground navigation cannot cover new terrain. Main's `MapPatrols`
is a showcase effect. No working procedural network bot was found.

1. First prove runtime navigation on the host using the existing AI Navigation
   package (2.0.10). Build after generated geometry and obstacles settle.
   Validate disconnected islands, bridges, doorways, slopes, water and team
   routes. Bound generation time and release navigation data on every reload.
   Start with a single server-controlled traversal on several small maps.
2. Separate a round participant from a human connection. Use a registered
   server-owned bot NetworkObject, server-authoritative transform, distinct
   participant ID and bot marker. Replicate presentation to observers. Share
   server team, health, damage, scoring, safe placement and expiry rules.
   Bot respawn uses server placement without an owner ACK. Exclude human input,
   PlayFab, Relay slots, voice, ready checks, file challenges and client movement
   verdicts. Decide explicitly whether bot eliminations can earn human rewards.
3. Keep filling off by default and retain the two-human TDM minimum. Initially
   balance humans first. Automatic mode adds one bot on the smaller side for
   odd counts. With a target of 1–8 per side, use at least the larger human
   count at assignment and fill deficits. Seven humans at target 4 gives
   4H vs 3H+1B. At target 6 it gives 4H+2B vs 3H+3B. Limit the combined
   participant count to 16. Reserve human room capacity independently. Retire
   a suitable bot before spawning an incoming human, count only connected
   humans toward Relay, and never force human reshuffles after departures.
   Reconcile vacancies at safe lifecycle points, keep earned team totals and
   tear down every bot and navigation job with the match.

The map teammate should own navigable surfaces and route validation. Divyanshu
can isolate behavior and animation prototypes. Networking should own admission,
team and participant lifetimes, authoritative decisions and replication.
If runtime navigation or observer parity fails, ship human-only TDM.
