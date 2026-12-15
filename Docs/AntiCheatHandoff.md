# Anti-cheat continuation handoff

For December's PlayFab login, LAN capacity and mixed-platform tests see the
[multiplayer handoff](MultiplayerHandoff.md). [Disconnect recovery](DisconnectRecovery.md#current-messages)
lists the neutral fallback, the two explicit enforcement reasons and the
separate map synchronization notice. The [map agreement check](MultiplayerHandoff.md#production-maps)
controls placement independently of static integrity and movement policy.
Enforcement and both ReportOnly defaults are unchanged. The Windows build identities below
belong to their original test runs.

The December [round policy](MultiplayerHandoff.md#round-authority) supersedes
the earlier warmup and reward notes below. Server-side damage, scoring, grants,
income and respawn completion now require GAME before its exclusive end tick.
Movement observation remains active for living players in the outer phases.
The last competitive streak is retained in the final result until scene teardown.

## Current team closeout — 2026-11-23

Resumed **integration/anti-cheat-merged-test /b2b7343**, clean tree, no later/unrelated
work to discard. **No missing in-scope implementation or unwired planned protection
found.** No detector/gameplay/policy/network change added. Generic wall traversal
remains deliberately deferred. Comments explain trust, side-effect order, clocks,
grace, connection identity and thread/review boundaries at the decision points.

Local source checkpoints: **e1e7d9d** maintainability comments; **c536a5d** active
scene/prefab/registration and real installer checks, exported Release-surface checks,
shared finished-build manifest factory and fresh-path Editor-only export tool.
Use the **accepted final closeout HEAD including documentation** as the base for a
future multiplayer integration, not an older feature branch. No push/main merge,
vendor/scene/prefab/authority/AGENTS changes; no generated artifact in source commits.

### Evidence and candidate identity

| Candidate | Identity / status |
| --- | --- |
|AC09 comparison |**5fcabd3f39f84fee92c0a717aeb869bd**. User reports Windows procedure passed; no per-case metrics invented. Clean/Test, archive and installed default rechecked read-only; preserved. |
|AC10 Development |Automated source checks passed; **interactive acceptance pending**, no new user results supplied. Clean/Test/archive still absent locally. No installed AC10 manifest exists: default is still AC09. Build final closeout source and generate/install matching AC10 before acceptance. |
|AC11-Release-Clean |**f64c7d6b877842c68a3b65ba10f74c10**. Actual Windows x64 Mono non-Development export succeeded,26.29s. Finished output's three hashes/client metadata match separate approved-AC11-Release.json. Agent launched/rendered MainMenu/Theater entry, saw menu listener/no startup exception and closed normally. No host/join/startupVerified/gameplay/settings-click acceptance was performed. |

Release output and archive live under Desktop/Builds/AC11-Release-Clean and
Desktop/Builds/Manifests/approved-AC11-Release.json. Default Editor server baseline
**not changed**; AC10 remains reserved for Development acceptance. Never transfer an
AC09 live pass or AC11 launch result to a different binary/buildId. No hashes were
regenerated from a Test copy, no old pair overwritten. Release smoke screenshot/log
and generated files stay outside source control. Player and batch Editors closed.

Actual closeout checks passed: **341 deterministic,121 native,60 unconnected lifecycle,
82 terrain,22 original server/fixture,40 decision/installer,29 incident integration,
19 load,15 active serialized-wiring checks**. Full Unity6000.3.8f1 import/compile/
FishNet and147-source Editor/Development/Release profiles passed. Release exclusion
and aim/incident independence checked on profiles **and actual exported Mono DLL**.
The new test harness's malformed new GUID/untitled-scene restoration were corrected
before final success; no existing asset GUID changed. Current tests use actual
MainMenu/player installation and RoundTimer.Start, not only manually assembled helpers.
Historical performance figures below keep their original fixture/source attribution;
this closeout did not run a live Profiler capture or network simulation.

Both compiled defaults remain **ReportOnly**, threshold8 and host exemption retained.
Only eligible validated static mismatch/missing file or sustained horizontal evidence
can optionally disconnect. Rejections are nonpunitive; secondary movement/aim/review
notes never feed policy. Release removes F7–F10/modifier/menu probes, Inspector fixture/
grant controls and environment test readers, including reachability/state; normal
settings, disconnect notices, menu replay save and local Theater remain. Ordinary
remotes can open offline Theater on their own machine, with no server-archive RPC;
same-OS-account processes may share local archive files. Host-local is not encryption.

Full active-plan reconciliation/actions/evidence: [AntiCheatAudit.md](AntiCheatAudit.md).
Teammate source/edit/test map, Release inventory and trust/thread rules:
[AntiCheatMaintenance.md](AntiCheatMaintenance.md).
**One acceptance sheet:** [ReleaseCandidateRuntime.md](ReleaseCandidateRuntime.md),
with exact AC10 build/install/copy steps, origin rejection versus valid wall hit,
reachable/blocked/contested pickups, expected logs,60s profiler markers and safe
Release-host environment launch without replacing the Development server baseline.

### Remaining acceptance and merge gate

1. Build final-source AC10 Clean -> archive/client metadata -> preserve/install trusted
   server copy -> Test copy. All standalone peers use this same finished output.
   Editor host + A/B remotes: both startupVerified, legal near-cover combat, boosted
   death/respawn, reachable/contested pickup, clean corner, report-only fixture,
   F7 kick/MainMenu/manual rejoin while B continues, offline playback/Reviewed note.
2. Invalid obstructed origin and through-wall pickup already pass controlled actual
   server fixtures. If current map cannot reproduce a live case, label it untested
   with separate fixture evidence; do not force a threshold change or claim a pass.
3. Run the documented60-real-second Editor CPU/GC capture. Optional AC11 Release
   interaction/host/join/recovery needs its matching Release cohort/manifest and
   separate results; MainMenu rendering alone is not these passes.
4. Once accepted, branch from the final closeout commit printed in the user-facing
   handoff, preserving recovery branch/pairs. After future multiplayer scene/prefab/
   network changes rerun wiring/server/lifecycle/release gates and the small live
   batch, regenerating a baseline only from a new finished clean build.

No known implementation blocker. Sparse movement/contact history, client-reported
root/aim/hash claims, trusted player hosts/editable local archive and no lag rewind
remain architectural limits. Single approved buildId, no unverified-client admission
restriction, no generic noclip/silent-flight guarantee or attestation. Broader latency/
stress/macOS and Release multiplayer remain unverified. ML/full-match recording,
authority rewrite/host migration/bots/cosmetic crouch/balance/settings cleanup deferred.
Existing pre/postgame CanAct/reward policy preserved, not silently redesigned.

## Previous release-candidate batch — 2026-11-23

Resumed **integration/anti-cheat-merged-test /534ab8b**, initially clean, no newer or
unrelated work to discard. **AC09 live procedure worked per user report**. This is
aggregate user-reported acceptance, not new agent-run multiplayer/profiler evidence;
no detailed logs or measurements invented. Earlier AC09 pending labels below are
historical. Windows remains preferred; broad latency/macOS/Release export unverified.

Local checkpoints **ea9c839** (body-to-eye obstruction and atomic clear-space pickup
decision), **2cca814** (unsupported root geometry rejection) preserve working FishNet
authority/combat/lobby/recovery and server state. Invalid shots cannot spend ammo,
damage, award kills/streaks or dispatch accepted-shot effects. Valid wall hits still
spend ammo/play effects without damaging through cover. Server polling now requires
unexpired eligible pickup in range with clear body-to-pickup world segment; contention,
duplicates, death and previous-round absence tested in the actual server decision.
No collection RPC, new detector, punishment for rejection or new network layout.

Incident checkpoint **d706105**: two clips per participant within existing32/match cap prevents
one changing-encounter participant exhausting all evidence capacity. Clean target
churn reuses its lead ring, lazily allocates clip buffers only when flagged. Attribution,
gaps/partial finals, grouping, reused connection ID, worker persistence and Theater
review-note independence tested. Review remains host-local and always nonpunitive.
Profiler markers added; worker writes stay bounded/asynchronous. Development tools
and fixtures retained, excluded Release by checked compiler metadata.

Actual automated checks: **341 pure**, **121 native**, **60 unconnected lifecycle**,
**82 integrated-terrain**, existing **22 server/fixture**, **37 new server decision**,
**29 incident integration**, **19 load** assertions. Full Unity6000.3.8f1 import/
compile/FishNet and147-source Editor/Development/Release compiler profiles and release
exclusion checks passed. GUID/meta references and existing materials preserved.
No new standalone export, interactive play, live profiler or network simulation ran.

Actual map seed2385 seven native3s routes /84 synthetic fresh samples: no secondary
reports. No wall-traversal rule: same sparse endpoints support illegal straight crossing
or legal corner detour. Supported lobby default4/max16. Synthetic16-player5Hz/30virtual
seconds/2,400-call capture workload: clean3.361ms total, all qualifying4.312ms total;
active-clip finalize/submit.243ms for all16,17 worker writes86.324ms total/max12.647ms.
Clean target-churn heap delta fell79,544,320 ->131,072bytes,10.771 ->3.288ms total.
GC heap deltas are not exact allocation measurements. Actual-map synthetic16-player
PhysX:36,240 queries/2,416 evaluations,42.155ms total. No per-frame/live load claim;
the old14.426ms also meant total for2,416 fixture calls.

AC09 Clean/Test selected hashes and metadata, archived manifest and default installed
server copy all match **5fcabd3f39f84fee92c0a717aeb869bd**, read-only. No environment
FPS override found. No artifacts changed/regenerated. AC10 directories/archive absent
at final inspection: next acceptance number **AC10**, recheck before building. Exact
build/manifest/install/copy order and short must-pass then extended/profiler steps:
[ReleaseCandidateRuntime.md](ReleaseCandidateRuntime.md). All peers need new matching
build despite no new RPC/layout. Preserve AC09 as comparison; never baseline Test.

Recommendation: **scoped capstone implementation is release-candidate complete after
this new interactive acceptance passes**; no remaining automated blocker found.
Main fixed gameplay consequence: mounted eye beyond thin cover and distance-only
through-wall pickups were accepted; both now reject without gameplay side effects.
Residual falsifiable root/aim/hash claims, trusted host/local archive, no lag rewind,
sparse contact/path history remain architectural limits. Existing pre/postgame combat
follows CanAct until final lock; changing warmup/postgame rewards needs an explicit
gameplay decision, not an invented anti-cheat restriction. Cosmetic/settings/balance
pass is later; no branch integration/push/main merge/vendor or AGENTS changes.

### Next session

1. Verify current HEAD/status; keep checkpoints local until user pushes/merges.
2. Fresh AC10 Clean -> archived manifest/client metadata -> preserve/install trusted
   server copy -> Test copy. Both remote startupVerified; EditorSkipped not verified.
3. Editor host + A/B: combat near cover, legal boosted death/respawn, clean corner,
   saved report-only fixture, F7 kick/MainMenu/manual rejoin while B keeps playing,
   offline Theater playback/note, normal round/lobby/intentional leave.
4. Capture60 real seconds of CPU/GC timeline as documented; record live results
   separately from this batch's scripted/native measurements. Retain any clean-alert
   route/incident. Broader adverse network, macOS and Release runtime remain pending.

Details, evidence table/cost methodology and deferred traversal rationale:
[CapstoneDecisionValidation.md](CapstoneDecisionValidation.md), [AntiCheatAudit.md](AntiCheatAudit.md).
Both committed enforcement defaults remain **ReportOnly**, host exempt. Only eligible
static integrity and sustained horizontal evidence can optionally disconnect; aim,
review notes and all secondary movement observations never do.

## Historical checkpoint notes

## Previous closeout: reviewable aim incidents — 2026-11-21

Resumed integration/anti-cheat-merged-test at **152fc8e**, clean tree;170fafa present,
no later source/unrelated changes to discard. New local source checkpoints:
**81fddd9** capture model, **1c7f5b7** recorder/archive/Theater integration. No push,
main merge, branch integration, vendor/prefab/scene/authority rewrite. AGENTS unchanged.

Evidence boundary: **AC08 passed per user report**. AC09 had automated/scripted
fixture checks, **no reported live multiplayer pass**. That remains pending along
with new incident acceptance. Do not infer human play, real latency/load or macOS.

Existing occluded-aim alerts now flag the shooter in a server-local match incident.
Server match/participant/encounter/incident GUIDs; connection numbers debug-only,
actual connection-reference identity prevents reused IDs inheriting flags. Record
server poses, approved eye, reported aim, ages, cue/freshness, stance/effects and
cover/evidence decisions. Up to 10s lead,12s follow-up, grouped alerts,30s/160-frame/
4-alert clip cap.16 contexts,32 incidents/match. Life/target/leave/round/scene/server
end finalize usable partials; gap markers prevent invented continuity.

One writer,16 coalesced pending immutable snapshots, <=256 KiB/file,32 retained/7days;
normal archive Application.persistentDataPath/AimIncidents. Immediate incomplete
snapshot, then final revision. Worker/queue/disk failure is neutral, bounded and
cannot affect gameplay/policy. No hidden position broadcast, client read RPC or new
network component layout. Host/local files remain trusted, not tamper-proof evidence.

MainMenu -> Theater / Replays -> **Server aim incidents**, after leaving session.
Select match/player/incident; scrub/play Top XZ/Side XY, both actors' recorded sample
dots and reported aim ray. Explicit visibility/decision/age/cue and partial/gap/source
labels. No map reconstruction/client POV/full-match replay claim. Existing local
movement recorder/viewer retained. **Reviewed + Save note** writes a separate local,
revision-scoped280-character note; no policy or suspicion change. No manual UI wiring.

Script fixture is a separate synthetic match/actors, never flags context host/player.
Its actual coroutine -> archive -> Theater button/selection/playback/review-note path
tested automatically with Dynamic=Disconnect, plus reused-ID and round-end bridge
fixtures. All such bridge injections/archives isolated under project Temp. Human
clean/positive behavior is not established by this.

Actual checks: **337 deterministic**, **118 native**, **60 unconnected lifecycle**,
existing **22 server/fixture**, additional **29 incident integration assertions**.
Full Unity6000.3.8f1 import/compile/FishNet17,147-source Editor/Development/Release
compiler profiles and release exclusion/metadata checks passed. New incident classes
have no RPC/NetworkBehaviour/policy/disconnect/damage path. Abuse fixture controls/
state absent Release; legitimate local review stays. Actual Release export/runtime
pending. Existing unrelated warnings retained. Details: [AimIncidentReview.md](AimIncidentReview.md).

Measured fixtures at 16 actors /5 Hz /30 virtual seconds:2,416 samples,48 snapshots,
pure capture 3.595 ms; one151-frame serialization0.634 ms/71,388 bytes. Approx heap delta
536,576 bytes. Clean actual-prefab bridge 14.426 ms total, approximate heap delta524,288 bytes;
includes reflection/GetComponent/posture sampling, excludes spawn/network/physics
queries/disk/GC measurement. Not per-frame or real supported-size live profiling.

Preserved AC08 Clean/Test three hashes/descriptors and installed default server copy
still match archive **a70a4853fb014589aaa7e703be232ef2** (read-only). No baseline/build
regeneration or deployment edit. **AC09 folders/archive are still absent**, so next
unused number is9, not assumed 10. Recheck before building. Use the updated combined
[AimIncidentRuntime.md](AimIncidentRuntime.md), replacing the older pending AC09 run.

### Short next-session checklist

1. Verify current branch/status; keep source/checks local until user pushes/merges.
2. Build all peers fresh AC09-Clean (or next unused if9 now exists); finished Clean
   -> generate archive/client metadata -> preserve/install trusted server copy ->
   copy Test after metadata -> restart host -> both remotes startup Verified.
3. Editor host + A/B remotes: open-ground hit, solid exterior-wall block, clean
   exterior-corner holding/brief follow, fixture saved/playback/note, clean B continues,
   existing remote F7 disconnect/MainMenu/manual rejoin. Restore Dynamic=ReportOnly.
   Ordinary movement replay and normal boosts/respawn/round/intentional leave too.
4. Record actual observations separately from fixture evidence. Live acceptance,
   real load, adverse-network aim characterization, broad latency/macOS/Release
   remain pending. No more detectors/full-match replay/ML in this batch. Root/aim/hash
   claims remain falsifiable; trusted host, no lag rewind/contact truth/slow-hover
   guarantees. Windows preferred; Touch Bar alternatives optional future work.

Both committed enforcement defaults remain ReportOnly; host exemption and old speed
thresholds unchanged. A review flag or Reviewed note can never kick/ban/correct aim.
Earlier sections are historical and do not override this evidence status.

## AC09 occluded aim / obstruction — 2026-11-21

Resumed **integration/anti-cheat-merged-test / 384a6c6**, clean tree, no subsequent
commits at inspection. **User reports the AC08 checklist passed in aggregate**; no
per-case logs, measurements or optional-test breakdown invented. This supersedes
earlier AC08 pending labels below, not broader latency/macOS or new AC09 acceptance.

AC08 Clean/Test three hashes and client identities match archived
**a70a4853fb014589aaa7e703be232ef2**. Default installed
`<project>/IntegrityServer/approved.json` is byte-identical, verified read-only.
No build/manifest regenerated/installed. AC09 folders/archive unused at inspection.
AGENTS, recovery branch, Road/Water materials, scenes/prefabs/GUIDs and registration
unchanged. No branch integration, vendor changes, authority rewrite, push or main merge.

**Hard protection checkpoint 170fafa:** native PhysX reproduced the enclosing-origin
ray blind spot. CombatRayGeometry.OriginClear rejects an eye inside solid world cover
or saturated overlap before ammo/damage. Existing nearest-hit server obstruction is
retained. Real-prefab server-only Play Mode HP/ammo tests cover wall/open/exposed shots
and immediate approved crouch/stand. See [CombatObstruction.md](CombatObstruction.md).

**New review signal:** root yaw is replicated, full direction previously arrived
only at shots; local replay has no camera aim. A bounded owner-only 5Hz unreliable
direction/sequence RPC on existing HitscanShooter adds between-shot observation.
OccludedAimObserver uses fresh client-reported aim, recent target position receipts,
approved stance/effects and server geometry. Covered requires padded bounds behind
one static box; partial/mixed/mesh/moving/uncertain geometry suppresses. Stationary
observer/moving target, 2s grace then 6s correlated angular motion. Potential audio cues,
invisibility, stale data and lifecycle ambiguity suppress/reset. Maximum 16 actors,
one target/player, 5Hz, one report/10s, idempotent stop/owner/life/round cleanup.

Always ReportOnly, separate from punitive movement; no damage, aim correction,
admission restriction or disconnect path even Dynamic=Disconnect. Both committed
policy defaults remain ReportOnly; host exemption unchanged. Aim/root/hash reports
are falsifiable; physical occlusion is not proof of what a client saw or intent.

Actual checks: **312 pure assertions** (24 new), **118 Unity native** (16 new),
**60 unconnected Play Mode** lifecycle checks, separate **22 server-only Play Mode**
assertions with real prefab/HP/ammo and simulated owner identities (not transport).
Full Unity import/compile/FishNet processing (17 prefabs); 141-source Editor/Development/Release compile,
release fixture/punitive-call inspection and new metadata/GUID checks pass. Existing
unrelated warnings remain. Synthetic 800 evaluations/12,000 queries/16.759ms total is
fixture timing, not live performance. Details: [OccludedAimObservation.md](OccludedAimObservation.md).

Server Inspector development-only quality log and isolated 12s scripted fixture
run/stop: shared geometry/temporal logic with synthetic inputs bypassing live admission,
candidate/cue/freshness gates. Logs source=scripted-fixture, never human evidence.
Actual coroutine positive/scene cleanup tested automatically with Dynamic=Disconnect:
duration 6.00s, 31 samples, 5.60 matched seconds; no actor HP/position/activity change.
No new key/UI wiring/live actor changes; controls and fixture absent Release.
**All AC09 interactive acceptance remains pending.**

### Next session

1. Inspect source/status; follow [OccludedAimRuntime.md](OccludedAimRuntime.md).
   Recheck AC09 unused; rebuild all participants for the new aim RPC. Preserve AC08.
2. Finished Windows Mono Clean -> archive/client metadata -> preserve/install trusted
   server copy -> Test copy after metadata -> restart host -> both remotes startup Verified.
3. Editor host + A/B remotes: opening/solid/partial/crouch HP, doorway hold/brief follow/
   cue clean cases, labeled synthetic positive, no aim kick with Dynamic=Disconnect,
   then short existing plain F7 disconnect/MainMenu/manual rejoin. Restore ReportOnly.
4. Record human vs fixture evidence separately. Review clean alerts; live profiling
   and adverse-network aim characterization precede confidence expansion. Ranked gaps
   in AntiCheatAudit: forged poses, missing lag/contact truth, falsifiable telemetry/
   hashes, conservative cover/cue blind spots, slow/silent flight. No ML/filtering/
   authority rewrite. Defer cosmetic crouch, balance, bots/migration. Windows preferred;
   macOS and broad latency remain pending. Touch Bar F-key alternatives optional.

Earlier sections below are historical checkpoints.

## Current movement expansion — 2026-11-21

Resumed **integration/anti-cheat-merged-test / ad26fe8**. Since 28a3482 only the
user's Road/Water material commit existed; initial tree clean. That work, recovery
branch, scene/prefab references and all available build/manifest pairs are preserved.
No branch integration, vendor/authority/layout edits, push or main merge.

**AC07 latest runtime batch passed per user report**, in aggregate; this includes its
required remote F7 disconnect/MainMenu/rejoin regression carried from AC06. No detailed
logs/measurements or optional-fixture breakdown supplied; none invented. It is not
agent-run evidence and does not establish AC08/new network-simulation acceptance.

Implemented on existing SpeedHackDetector, separate from old punitive evidence:

- Copy FishNet OnDataReceived goals before smoothing, latest-slot/coalesced at <=4Hz;
  server receipt clock, remote owner validation, ticks for novelty only.
- Three independent unexplained large horizontal/upward changes in 15s, >=1s apart;
  raw-goal rebasing prevents render smoothing counting as extra events.
- Excessive unsupported ascent above approved launch/slope envelope; clear endpoint
  support proximity, fresh contiguous samples and elapsed evidence required.
- Unsupported level-motion candidate with changing positions and >=4s sufficient
  data. **Silent/stationary hovering is not reliably detected.** No generic noclip,
  strict ballistic replay or slow-fly coverage claimed.
- Conservative server collision queries: nearby geometry suppresses air inference;
  dynamic/actor/saturated/unready support ambiguous. Crouch feet reference invariant.
  Resets reuse spawn/death/respawn/ownership/despawn/scene lifecycle and phase changes;
  server stalls reset, network silence/unchanged goals never prove hovering.

All three rules **always report-only**, never call policy or add old suspicion.
Original HorizontalMovementObservation source, 6/9 limits, thresholds/decay/boost tail,
ReportOnly defaults and host exemption unchanged. New receive-based rules skip local
host (no remote sample stream). Existing optional horizontal/static disconnect remains.
Nothing corrects/prevents client-authoritative position changes themselves.

Development owner menu directly selects Repeated Teleports / Ascent / Level Motion /
Reset. Resume starts; auto-reset/return after 12s. Alt+F8 cycles, Alt+F7 disables all
movement probes/reset/returns active start; plain F7/F8 remain old speed/single jump.
Death/ownership loss cancels without overwriting respawn placement. Server Inspector
sample-quality snapshot available. New network-test profiles use installed FishNet
outgoing simulator; no jitter capability fabricated. All test controls excluded release.

Actual checks: **288 pure assertions** (230 previous + 58 new), Unity6000.3.8f1 full
import/compile/FishNet processing (**17 prefabs**), **102 native** support/geometry/
callback checks and **60 unconnected Play Mode** lifecycle checks. Editor/Development/
Release current-source compile (137 files) and probe/setting/state exclusion pass.
GUID/meta references checked; existing unrelated warnings remain. No new standalone,
interactive probe or simulated-network run performed. Source model, exact thresholds,
limitations and evidence: [MovementExpansion.md](MovementExpansion.md).

Read-only AC07 Clean/Test hashes/descriptors match archived
**84e29324cc274267be86f92042703d49**; default installed server approved.json is byte-
identical. No artifacts changed. AC08 folders/archive unused at inspection: recheck.
Next [MovementExpansionRuntime.md](MovementExpansionRuntime.md): build all peers,
finished Clean -> archived manifest/client descriptor -> preserve/install trusted
<project>/IntegrityServer/approved.json (or FPS_INTEGRITY_MANIFEST) -> copy Test after
metadata -> restart host -> each remote startup Verified. No manual UI wiring.

Run host + two remotes baseline, legitimate boosts/terrain/respawn, each 12s probe,
two small outgoing-delay/loss profiles, then plain F7 disconnect/MainMenu/manual rejoin
regression. All new acceptance pending. New rules remain report-only even after it.
Highest-value remaining gaps: slow/silent flight, missing contact/trajectory truth,
intra-frame coalescing, latency/cover geometry, falsifiable client hashes/trusted host.
Defer crouch animation, balance, bots/migration. Earlier sections below are historical.

## Current request/configuration/integrity hardening — 2026-11-13

Resumed **integration/anti-cheat-merged-test / 06595a6**; only unrelated Road.mat and
Water.mat edits existed, preserved byte-for-byte and excluded. AGENTS/vendor/player
prefab/scene/component-order/registration assets unchanged. Recovery branch stays
9570966; no push/main merge or generated build/baseline writes.

**AC06 user-reported smoke pass:** rebinding, effects, killstreaks, cosmetic ragdolls,
local replay, combat and match lifecycle. Not agent-run multiplayer evidence, no
exhaustive latency/power-up acceptance. **AC06 anti-cheat disconnect/rejoin was NOT
performed and remains pending**, explicitly carried into the next batch. Follow-ups
are tracked in [GameplayBacklog.md](GameplayBacklog.md): sprint zoom fixed narrowly;
proper crouch animation and power-up balancing deferred. User's shared-duration
suspicion is distinct from our source confirmation of current 20s normal timed grants.

Read-only checks: AC06 Clean/Test three selected hashes and descriptor identities
match archive **5d276f6feab646a3bbf210b8472fb738**. Installed default server manifest
is byte-identical to that archive; no inspected process/user policy/manifest override.
No manifest, build or backup was altered. AC07 folders/archive currently unused,
recheck before building. Default Editor trusted path <project>/IntegrityServer/approved.json.

Implemented (details and method references in [AntiCheatAudit.md](AntiCheatAudit.md)):

- Independent per-connection ready/ping budgets 2/s, burst 4, before lobby work;
  bounded rejection logs, no punishment. Lobby F10 demonstrates through existing RPCs.
- Validate finite server weapon/aim definitions, safe catalog/ammo/damage/pellet/
  cadence/reload/range/spread/zoom bounds; snapshot server values. Invalid definitions
  disable that shooter's combat with a developer error, never a cheating verdict.
- Remove separate sprint-only FOV 60 zoom; no default binding conflict found and no
  saved override/ID/key reset. Actual Aim and approved movement limits unchanged.
- Apply crouch geometry immediately and refresh approved server ray origin, avoiding
  RPC/Update ordering lag. No animation/authority/detector threshold change.
- Connection tables use reference identity (FishNet hashes mutable ClientId).
  Explicit boost removal on disconnect/server stop, score clearing on server stop;
  existing roster/currency/player/session teardown reused.
- Explicit terminal integrity outcomes, one missing report at 60s; sticky late matching
  reports say not verified. Release recheck rejection explicit. One-worker 60s watchdog,
  once-only unavailable result, retired-generation cleanup, no automatic retry loop.
  Duplicate Ctrl+F9 / fixed startup fixtures development-only. No admission policy.

Both committed modes **ReportOnly**, host exempt. Only prior on-time validated
HashMismatch/MissingRequiredFile remain statically enforceable; all inability-to-verify
categories nonpunitive. Client hashes are not trusted attestation; host is trusted.
Armor/invisibility/streak authority and reset paths were reviewed/reused, not rewritten.
Original four-reward pool and 5/10/15 PvP decision unchanged. Timing/balance untouched.

Actual validation: **230 deterministic assertions**, full Unity6000.3.8f1/FishNet
processing (**17 prefabs**), **89 native** and **60 unconnected Play Mode** assertions,
135-source Editor/Development/Release compilation. Metadata confirms Development
probes present, release F6-F10/grants/probes/startup-fixture setting/state absent.
Initial test-harness field/property, editor input-routing and missing-namespace issues
were corrected; final checks pass. Existing unrelated package/compiler/licensing
warnings remain. No new standalone build or interactive multiplayer pass claimed.

Next: [AntiCheatHardeningRuntime.md](AntiCheatHardeningRuntime.md), one AC07 gate with
host + two remotes: finished Clean -> generate archived manifest/client metadata ->
preserve/install trusted server copy -> copy Test -> startup Verified -> normal/probes
-> temporary host Dynamic Disconnect / remote F7 -> MainMenu/manual rejoin. Rebuild
all participants. No manual UI wiring. Then movement-focused terrain/boost/latency/
lifecycle characterization; add no speculative detector before evidence. Windows
preferred; wider latency/macOS/release tests and unreported regressions remain pending.

Historical checkpoints below retain their original status/build advice; this section
supersedes those current/next-step notes.

## Current combined integration — 2026-11-13

Resumed at 2130850, integration/anti-cheat-merged-test, with no partial source edits;
only pre-existing Road.mat/Water.mat edits remain preserved and excluded. AC05 audio
checklist is **fully passed per the user**, not tests executed by the agent. Previous
build/manifest pairs and recovery branch 9570966 remain untouched. Refreshed fetch
found no newer pinned team tips; remote integration branch now contains our existing
audio checkpoint. See [CombinedIntegration.md](CombinedIntegration.md) for refreshed
ancestry/content audit, explicit exclusions and source identities.

Controls/crouch stage implemented: project-owned input asset, owner-local rebinding/
menu, approved stance/clearance and capsule/eye/hitbox adaptation, source sprint FOV,
server-selected shot origin. No vendor or movement-authority change. Native input/
posture 19 + existing unconnected audio 48 checks pass; interactive multiplayer tests
remain pending for the combined build. New posture SyncVar/RPC requires all peers rebuilt.

Controls checkpoint: **4b8e275**. Effects/ragdoll checkpoint **3f22c28**: authoritative
armor, timed invisibility, PvP 5-kill rewards from original pool, per-player streaks and
cosmetic 11-body/10-joint corpses (layer/query/player collision exclusions; max 8/8s).
148 pure checks (112 + 36) pass; real multiplayer delivery/physics remain pending.
Local theater is now implemented from 8ee49ee: real local files, bounded top-down
movement path/marker, timeline/playback; not full match reconstruction. Final native
suite passes **73** assertions and unconnected Play Mode lifecycle suite **52**.
Full Unity/FishNet processing passes, registration remains 17. Editor/Development/
Release current-source compilation passes; Release metadata excludes development
grant/probe methods and F6-F10 inputs, retains menu replay saving. No vendor/root
authority change; no standalone build or interactive multiplayer pass claimed.

User decisions already confirmed: random original four buffs at every five consecutive
PvP kills, resetting on death/match boundary; cosmetic player death ragdolls. Source
pool is enum 1..4 (Random.Range(1,5)), excludes Armor/Invisibility. Next unfinished
work is the **user runtime gate**, [CombinedIntegrationRuntime.md](CombinedIntegrationRuntime.md).
AC06 folders/archive were absent at inspection: recheck, build Clean -> generate
archived manifest/client descriptor -> preserve/install server approved.json -> copy
Test after metadata -> restart hosting -> require each remote startup Verified.
Rebuild every participant (stance/armor/streak protocol changes). No manual UI wiring.
Read-only AC05 Clean/Test hashes/client identities and installed default server copy
match archived build 70cb725d6d834c51832442c0e4599570; all artifacts untouched.
Editor server default: <project>/IntegrityServer/approved.json unless
FPS_INTEGRITY_MANIFEST overrides it. Desktop archives alone are not installations.
Keep both policies ReportOnly (including environment overrides). Malicious clients
can falsify integrity reports; player-hosted servers assume a trusted host.
Do not restart finished terrain/audio/controls or ask these gameplay choices again.
Bots and rejoin/host migration remain deferred for concrete authority/identity/NavMesh
reasons in the audit. Broader latency/macOS/release runtime still pending.

Next session: inspect branch/status, preserve material edits and AC02-AC05, run the
single AC06 checklist with host + two remotes, record exact per-row evidence. Resolve
integration failures, then resume a bounded server-validation batch. Limited central
spawn variety remains separate follow-up. Windows preferred; Touch Bar F-key
alternatives optional. Historical checkpoint sections below retain their original
pending results; the current combined status above supersedes their next-build advice.

## Current: selected audio/settings stage — 2026-11-12

Branch **integration/anti-cheat-merged-test**, source base **17d2c02**, with recovery
`feature/anti-cheat-complete` still at **9570966**. Initial worktree contained only
pre-existing Road.mat and Water.mat serialization changes; they are preserved
byte-for-byte and excluded from this stage's commit. AGENTS.md is unchanged.
Fetched audio tip still matched pinned **11c62b658f40dcfa83f86f4154d8f9258dbf6507**.
See [AudioIntegrationStage.md](AudioIntegrationStage.md) for exact source attribution,
scope, lifecycle decisions, checks and the AC05 runtime batch. No push/main merge.

**AC04 user-tested evidence:** Editor host + two remotes. User reports movement,
shooting, power-up collection and F10 worked. User-described screenshot establishes
remote owner **1 startup Verified**, observer startup for owners **0/1/2** at **6/9**,
and both policies **ReportOnly**. The screenshot was not independently inspected in
this session. Do not infer owner 2 Verified, complete terrain collision/obstruction,
all power-up transitions, respawn/round/recovery, isolation or latency coverage.
Spawn logs show distinct but clustered central positions: owner 0 (-4,11.35,0),
owner 1 (4,10.49,0), owner 2 (0,11.04,-4). **Limited spawn variety remains follow-up;
the audio stage does not redesign spawning.** Terrain runtime checklist is updated.

Selective audio port: local music/SFX preferences and menu rows; source positional
falloff and hurt/death synthesis; existing byte-identical music/shot/shotgun/step
resources reused. The alternative shooter/projectile/local Health, unrestricted
shot-audio RPC, microphone/Gain and competing music manager were excluded. Current
combat/health/boost/currency/round and FishNet movement authority remain unchanged.
Shots still follow accepted server results, with no owner prediction/second host
playback. HP cues filter host duplicate callbacks and initial/healing/unchanged state.
Footsteps recognize static structure surfaces and respect SFX gain.

Listener investigation: AC04 logs place warnings before owner camera startup/scene
transitions; valid owner callback and serialized references support transient gaps,
not an established ongoing ownership failure. One persistent **local nonnetworked**
audio root/listener now bridges these gaps and follows the owner camera after look/
recoil. Player/scene listeners stay disabled. MainMenu Settings and lobby Audio rows
are created automatically; no Inspector wiring. Local preferences save on dismissal/
exit and never cross the network. Same-user copies share normal persisted PlayerPrefs.

**Rebuild all peers:** existing accepted-shot presentation RPC adds a server-selected
sound-kind boolean to avoid weapon-switch ordering races. No new NetworkBehaviour,
prefab ordering, registration or scene/prefab YAML change; registration remains 17.
Static/dynamic defaults remain **ReportOnly**, host exemption and all thresholds stay.

Actual checks: **112 pure suites**, current-source Editor/Development/Release compiler
checks, full Unity6000.3.8f1 compilation/FishNetILPP, **48 automated unconnected Play
Mode audio/lifecycle checks**, added meta/GUID and protected asset checks pass. The
source UI's missing legacy builtin sprites and an inactive-parent test lookup were
corrected. Null-graphics Play failed on URP render textures; graphics-enabled batch
passes without suppressed diagnostics. Existing package/compiler warnings remain.
Automated tests restore original audio preferences. **No audible/networked audio
runtime pass is claimed**; actual Windows build/host/remote/respawn/recovery tests are
pending in AudioIntegrationStage.md. Broader latency/macOS/release and unreported
terrain/power-up regressions remain pending.

Read-only AC04 inspection: both Clean/Test selected files and client identities match
archive **68eef2a27f65489d96b28e4bf08a48ff**; installed default server approved.json is
byte-identical to that archive. No inspected manifest/policy override was set. AC04,
all older pairs and deployment artifacts were left untouched. **AC05 verified unused**;
recheck before building. Build finished Clean -> generate archived matching manifest/
client descriptor -> preserve/install trusted server copy -> create Test after metadata
generation -> restart hosting, require remote startup Verified. Default Editor server
path remains `<project>/IntegrityServer/approved.json` unless FPS_INTEGRITY_MANIFEST
overrides it. Never regenerate from Test or mix AC04 with the changed RPC.

Next session: review this local checkpoint/status, run only the AC05 audio batch with
both modes ReportOnly, record audible behavior/listener continuity/normal combat/F10/
recovery and explicit startup Verified. Then consider the audited owner-scoped input/
crouch stage with separate authorization; clarify crawl and remaining boost tests.
Spawn variety is separate follow-up. Windows remains preferred; optional Touch Bar
test controls, macOS and broader latency remain unfinished. Hash reports are not
trusted attestation, and player-hosted servers assume a trusted host.

## Terrain implementation checkpoint — 2026-11-12 (historical; AC04 evidence above)

Working branch **`integration/anti-cheat-merged-test`**, created from verified
`9570966f11d59e8d5ddf19f58cd820d1e3089477` after confirming a clean checkpoint and
`91a420f` ancestry. Recovery branch `feature/anti-cheat-complete` remains at `9570966`.
Fetched origin; audited Soroush tip still **`3a52ecd03259820237fa62387c63a3a7679e13b4`**.
Only its terrain/water/road/bridge/structure stage was selectively ported; no other
branch was merged and nothing was pushed. See [TerrainIntegrationStage.md](TerrainIntegrationStage.md)
for source attribution, exact scope, decisions, automated evidence and AC04 runtime steps.

Active RoundImplementation now wires RoadMeshBuilder, WaterSurface, StructureSpawner
and existing WorldBoundary on its Map Generator, using the existing Building_01 collider
asset. Active bridges use grade-following procedural collider decks; imported sample
straight bridge prefabs are retained but unselected. Water is visual, without swimming,
forces or speed changes, so no anti-cheat allowance/threshold change was made. Spawn/
respawn now selects dry integrated surfaces with slope/capsule clearance; pickups also
avoid submerged/covered terrain. Clear/teardown removes companions and ignores disposed
chunk worker callbacks. Existing server authority, FishNet owner movement, request
limits, integrity/recovery protocol, **ReportOnly defaults and host exemption remain**.
Player prefab inheritance, network component layout and 17 prefab registrations remain.

Checks actually run: **112 pure checks passed**; current-source Editor/Development/
Release compiler checks passed with existing warnings; full-project Unity6000.3.8f1
batch import/compilation/IL postprocessing (FishNetILPP) completed. **65 native terrain/
PhysX checks passed**, including the actual server placement method with obstruction
and recovery, Full/ServerOnly parity, bridge collision and teardown. Pinned water-aware
MapValidation passes (max land-road error .167m, no under-bridge carve, 1,849 unchanged
outside-layout samples). The old land-only validator initially failed on intentional
bridge gaps; Soroush's corresponding water-aware checks were ported, not weakened
gameplay thresholds. Existing Cinemachine diagnostics and compiler warnings remain.

No standalone build or interactive multiplayer stage test was performed. New map
rendering, host/remote alignment/collision, spawn/respawn, combat obstruction, legitimate
Speed/Jump, F10 recovery/isolation, return-to-lobby and local disconnect recovery are
**pending**. Earlier AC03 normal shooting/movement/F10 logs and AC02 enforcement/recovery
remain **user-observed historical evidence**, not passes for this integrated map.
Broader latency, macOS, release runtime and unreported power-up regressions remain pending.

Desktop/Builds + Manifests inspection: AC01–03 occupied, **AC04 unused** (recheck before
building). All old builds/manifests/backups and installed AC03 server copy were left
alone. Rebuild every participant from this branch; generate approved-AC04 from the
finished Clean build, preserve/install the matching trusted server copy, then create
Test **after** integrity-client.json generation. Default Editor baseline remains
`<project>/IntegrityServer/approved.json`, unless server-process FPS_INTEGRITY_MANIFEST
overrides it; restart hosting after selection. No baseline regeneration from Test.

Next session: open this branch; review the local stage checkpoint/status; run the
single AC04 gate in TerrainIntegrationStage.md with both modes ReportOnly and explicit
remote startup Verified. Report map/boost/lifecycle results before another integration
stage or detector expansion. Windows remains preferred; Mac Touch Bar development
F-key alternatives remain optional future work. Client hash claims remain falsifiable
and a player-hosted server assumes a trusted host. Historical sections below retain
their checkpoint dates; their earlier “current/next build” labels are superseded here.

## AC03 checkpoint and branch inspection — 2026-11-12

**Checkpoint committed: `91a420f`**, `Bound gameplay requests and checkpoint AC03 validation`.
All 112 pure checks passed again; staged scope was inspected, and the worktree was
clean afterward. Fetched origin without switching/merging/pushing. Detailed fetched
tips, ancestry, source/asset comparisons and inclusion decisions are recorded in
[BranchIntegrationAudit.md](BranchIntegrationAudit.md).

**Recommendation B:** create a separate integration branch in a later authorized task,
based on `91a420f` (or the documentation-only audit descendant), rather than replace
the current branch with main/fullmerge. Existing combat/full-integration/round-control
tips are already included. No fetched main/develop/integration tip contains the current
AC03 protection plus all newer gameplay work. Fullmerge contains older main/Divyanshu/
audio snapshots and a conflicting local Health/MatchManager flow.

Proposed order: Soroush map/water/bridge/structures -> selected Audio_Management
presentation/settings -> owner-scoped crawl-and-crouch input/crouch changes -> only
agreed unique Divyanshu armor/invisibility/killstreak/ragdoll features. These require
selective ports/conflict resolution preserving current server authority, GUIDs and
active game-scene wiring, not blanket prototype replacement. Rejoin/host-migration,
AI, projectile redesign, theater playback and PlayFab need separate scope/security
decisions; historical prototype branches do not all need merging. No integration
branch was created and no merge was performed here.

Next: restart host with installed AC03, explicitly establish startup Verified, review
the integration feature choices, and execute the separate integration/runtime gates
before expanding detectors. Still pending: complete boosts/pickups/recovery,
second-clean-client isolation, broader latency, release runtime and macOS coverage.
AC03-Test now matches AC03-Clean's full 314-file inventory/hash comparison after only
the missing generated descriptor was copied; previous deployment remains backed up.

Starting branch `feature/anti-cheat-complete`, HEAD `e4d0e15`. The pending changes
were the completed request-admission/pickup/notice-test batch below. No unrelated
source or asset changes were present in git status. This task checkpoints that
batch before inspecting branches; it adds no detectors or gameplay refactors.

### New user-observed AC03 evidence

Editor host + one Windows Development standalone, run from AC03-Clean without file
tampering. The user reports normal movement/shooting worked, no disconnect occurred,
and host Console showed:

```text
Rejected shot shooter=1: invalid aim direction
Rejected switch shooter=1: request budget exceeded
kind=scoreboard rejected; no snapshot built
kind=balance rejected; no balance scan/reply
```

These establish the targeted F10 rejection paths and a basic normal-gameplay smoke
result, as user-observed evidence. They do **not** establish startup Verified,
complete boost/pickup/recovery behavior, second-clean-client isolation, exhaustive
reload/switch/cadence behavior or latency/macOS coverage. Those remain pending.

### Verified AC03 deployment setup

Archive `Desktop/Builds/Manifests/approved-AC03.json`: schema 1, Windows/Mono,
build `bac7c31cb0a74bb3bd60e50b1daad852`. All three selected files in AC03-Clean
and AC03-Test matched that archive during inspection. AC03-Clean's generated
`Project FPS 7_Data/integrity-client.json` matched the archive exactly.

The default installed `<project>/IntegrityServer/approved.json` was still AC02,
and no process/user/machine manifest override was found in the inspected environment.
The old installed file was preserved under an ignored `approved.json.before-AC03-...`
backup; the existing, clean-build-verified AC03 archive was then installed and its
bytes verified. No baseline was generated and no selected build file was changed.

AC03-Test was missing its client descriptor (the copy likely preceded generation;
the exact cause is unproven). Its missing descriptor was populated from the existing
verified AC03-Clean descriptor, with no overwrite. Clean, Test descriptor, archive
and installed baseline now agree. Restart hosting to load the newly selected server
manifest; launch/reconnect the desired client and explicitly record startup Verified.
File inspection cannot establish what baseline a currently running host has cached.

All 112 deterministic checks were rerun successfully before checkpointing. Earlier
compiler/metadata checks remain recorded below; no new interactive Unity test was
performed by the agent. The checkpoint excludes builds, tamper backups and ignored
local manifest deployment/backup files. Push remains explicitly deferred.

## Resumed weekend batch — 2026-11-12 (current status)

Inspected branch `feature/anti-cheat-complete`, commit
`e4d0e157bea4095350b08f4025530608c1d674f9`, clean starting worktree. Changes since
`fe0f922` were documentation only, so the recovery checkpoint's source protections
and the user's message edits were still current. See [AntiCheatAudit.md](AntiCheatAudit.md)
for the method/file-referenced trust audit, classifications, limitations and ranking.

### Baseline repair and implemented batch

- Repaired the exact static/fallback expectations in Tests/DisconnectNoticeChecks.cs
  for the November wording. All 18 reason-selection, fallback, dismissal/reconnect
  and lifecycle checks passed at that checkpoint. December's copy supersedes it.
- Added a small pure ServerGameplayValidation helper: elapsed token budgets and
  finite positive pickup-distance eligibility. A new script `.meta` is included.
- Shot/reload/switch requests now share a per-connection budget owned by the existing
  GameplayPlayerSpawner, before reconciliation/physics. Rate/burst floor 60, increased
  from the server's fastest configured weapon (`max(60, 2*rate+8)`), without changing
  authoritative fire cadence, ammo, reload, switch deadlines or accepted damage.
- Balance and scoreboard queries each admit 2/s with burst 4 before scans/snapshot
  allocation/replies; logs cap at once/5s per connection/category. Disconnect, server
  stop and scene lifecycle remove budgets. Ordinary server payouts/snapshots continue.
- Fixed pickup eligibility's NaN fail-open comparison: non-finite/overflow distances
  are ineligible; the existing 2.5m 3D radius, single consumption and server boost
  state stay authoritative. No new movement detector or trust in client limits.
- Invalid requests are rejected regardless of punitive modes, without treating them
  as cheating or disconnecting. Both committed modes still default ReportOnly, with
  local-host punitive exemption. No vendor/prefab/scene/authority changes.
- Development-only F10 cycles existing-API probes: invalid NaN shot, invalid-index
  switch burst, scoreboard/balance bursts. No privileged RPC was added. Fixtures,
  expected logs and exactly what they prove are in WindowsAntiCheatBatch.md.

### Checks actually run and limits

18 notice + 31 integrity + 33 movement + 30 new gameplay-admission checks passed
(112 total). Run `powershell -NoProfile -ExecutionPolicy Bypass -File Tests/RunAntiCheatChecks.ps1` from this checkout to
repeat the pure suites using Unity's installed Roslyn/Mono. The local default script
policy blocked the first runner launch; the process-only override above succeeded
without changing persistent machine/user policy. Editor/development/release
symbol compiler checks and Editor-tool compilation passed with existing warnings;
F7/F8/F9/F10/probe method exclusion was checked in release metadata. These do not run
Unity import, FishNet codegen, real RPCs, physics or interactive gameplay.

All new batch runtime tests are pending. Historical AC02 static/dynamic enforcement,
messages and local recovery remain **user-tested** evidence, not fresh agent passes.
Unreported power-up/respawn/geometry, broader latency/race, release runtime and macOS
coverage are still pending. Client hash reports can be falsified; hosted servers trust
the host; smoothed owner positions are not authoritative physics/grounding evidence.

### Current baseline and next runtime batch

Read-only inspection reconfirmed AC02-Clean and AC02-Test's three files match installed
AC02 approved hashes; archive names remain approved-AC01/AC02.json. No preserved build,
backup, descriptor, manifest or server configuration was changed. Windows remains
preferred. Directory/archive inspection found **AC03 unused**, but recheck before
building in case another session creates it.

Follow [WindowsAntiCheatBatch.md](WindowsAntiCheatBatch.md): rebuild all participants,
generate from AC03-Clean's completed Mono development build, archive approved-AC03.json,
install a separate trusted server copy while preserving the old deployment, and copy
Clean to AC03-Test. No new wire schema/NetworkBehaviour ordering change is involved.
Never regenerate from a tampered copy or assume independent rebuild hashes match.

Next: run that one batch (normal weapons/reload/switch, F10 invalid/flood probes,
recovery/isolation, Shield/Damage/Speed transitions, death/respawn/pickup race) and
review evidence. Then consider ready/ping churn limits + server profile validation
and static unavailable/error cases; geometry/latency validation precedes speculative
vertical or repeated-teleport detectors. Keep uncertain future observations ReportOnly.
Mac Touch Bar alternatives remain optional future work. No commit/push performed.

## End-of-day handoff — 2026-10-27 (historical checkpoint)

Windows is currently the preferred testing environment. Unity 6000.3.8f1, Windows
Mono; branch `feature/anti-cheat-complete`, current code commit `fe0f922`. The source,
new script metadata, recovery tests and custom message text are already committed.
This end-of-day update changes documentation only; no features/gameplay changes,
manifest regeneration, AGENTS.md edits, staging, commits or pushes by the agent.

### Current architecture and completed behavior

- Movement remains owner-driven/client-authoritative NetworkTransform. Server
  gameplay authority and the existing lobby/match/respawn architecture are preserved.
- SpeedHackDetector observes server-replicated XZ positions. Approved limits are
  selected from server boost state, including the bounded Speed transition tail.
  Actual elapsed, non-overlapping windows drive suspicion (reports at 4, cap 10).
  Optional sustained-speed disconnect threshold defaults to 8, constrained to 5–10.
  Displacement alone never disconnects. Spawn/death/respawn/match exceptions remain.
- FileAntiCheat on the persistent manager loads a developer-deployed manifest and
  compares bounded, connection-attributed reports for Assembly-CSharp.dll,
  globalgamemanagers and resources.assets. Only validated, on-time hash mismatch or
  missing-file evidence is eligible for static disconnect. Unsupported/unreadable/
  malformed/late/missing-report/configuration failures stay log-only.
- Static and Dynamic independently default to **ReportOnly in committed source**
  (`FileAntiCheat.cs:22–23`). Inspector/runtime or server environment overrides can
  enable Disconnect; they are not client RPC settings. Local host stays exempt.
- Enforcement queues a targeted fixed reason code, then uses installed FishNet
  Disconnect(false): immediate IsActive=false, queued output flushed, transport close
  after about 100ms/minimum two ticks. No ACK, ban, correction or global match reset.
  Existing remote-stop callbacks update roster, scores/currency and owned objects.
- ClientDisconnectRecovery retains a reason, drains in-flight FishNet scene work,
  destroys the old client-only manager, clears session state, and loads MainMenu
  locally with fresh manager, cursor and dismissible TMP/uGUI notice. Intentional
  leave/quit is separate; dismissal/new attempts clear old reasons. No UI wiring.

### User-tested manual results (not automated or agent-observed runtime passes)

The user reports completing the instructed disconnect-recovery tests successfully.
This is an aggregate manual checklist pass, not an independently captured result for
every edge case. User-reported screenshots specifically confirm:

| Scenario | Reported result |
| --- | --- |
| Clean remote startup / Editor host | Verified / EditorSkipped (not a verified build) |
| ReportOnly after-load tamper and original-file recovery | Passed |
| Static after-load hash mismatch | Enforcement stopped remote connection; usable MainMenu explanation |
| Reconnect while selected file still modified | Startup mismatch rejection confirmed |
| Dynamic sustained speed above suspicion threshold 8 | Remote enforcement confirmed (earlier evidence 8.07) |
| Dynamic disconnect recovery | MainMenu explanation confirmed |
| Instructed recovery checklist | User reports passed; covers local UI/session recovery and prescribed cleanup/rejoin/leave checks |

Earlier static Id 1 and dynamic Id 2 server-stop logs succeeded while client UI
remained stale; those failures predate the recovery change. They are no longer the
latest recovery status. Do not extend this manual coverage to unreported power-up
regressions, broader latency/burst/stress tests, or macOS.

### AC02 clean/test/manifest workflow and stop state

- `Desktop/Builds/AC02-Clean` is the untouched known-good build. Run tamper tests on
  its separate copy `Desktop/Builds/AC02-Test`; never regenerate the baseline from it.
- Archive: `Desktop/Builds/Manifests/approved-AC02.json`. Installed trusted server
  copy: `<project>/IntegrityServer/approved.json` (ignored deployment directory).
  Both copies are byte-identical at end-of-day inspection. No manifest override was
  present in the inspected process environment. Server loads configuration at start;
  an independently launched process may have its own environment.
- AC02 identity: `96d48de44b8e41b2aeae868704157912`, schema 1, Windows/Mono. Both
  clean/test client descriptors identify that build. Selected paths are under
  `Project FPS 7_Data`: `Managed/Assembly-CSharp.dll`, `globalgamemanagers`,
  `resources.assets`. Verify them against the trusted copy, not client expected hashes.
- The standalone was closed at inspection. AC02-Test's globalgamemanagers already
  matched its preserved original backup byte-for-byte (249,844 bytes), so no further
  restoration write was needed. All three test files SHA-256 matched the installed
  trusted AC02 manifest. Clean build, descriptors, manifests and backups were not changed.
- Backup retained outside test build at
  `Desktop/Builds/AC02-TamperBackups/20261027-222103-b0a8ac8b/globalgamemanagers.original`.
  Future rebuilds need a new completed-clean-build manifest and matching clients;
  do not expect independently rebuilt binaries to match AC02 hashes.

### Text editing locations (current source)

| Visible text | Source |
| --- | --- |
| Static disconnect message | `Assets/Scripts/DisconnectNoticeState.cs:10` |
| Dynamic disconnect message | `Assets/Scripts/DisconnectNoticeState.cs:11` |
| Missing/unknown-reason fallback | `Assets/Scripts/DisconnectNoticeState.cs:12` |
| Visible Dismiss button label | `ClientDisconnectRecovery.ShowNotice` |

The fallback covers ordinary connection loss and missing or unknown reasons.
Only an explicit server reason selects a file or movement explanation.
Client message edits require rebuilding clients to appear in their UI; they also
change Assembly-CSharp.dll, so generate a new clean-build manifest for that rebuild.

### Automated checks versus remaining work

Historical implementation checks: compiler checks for Editor/development/release
symbols and Editor tool; 31 integrity, 33 movement and 18 notice-state checks passed
before the user's message-copy edits. Release metadata excluded F7/F8/F9.
Today: committed ReportOnly defaults inspected, restored-file/three-file manifest
comparisons passed, and documentation diff checked. The current notice suite compiles
but fails its old exact fallback-text assertion (`unauthenticated reason ignored`)
because the fallback now includes the user's suffix. Tests/source were left unchanged;
this is not a fresh 18-check pass. Update exact-copy expectations next session.

Remaining: unreported Speed expiry/replacement/other-boost combat and boosted-respawn
regressions; broader latency/backlog and scene-race stress; missing/unreadable/late/
malformed/configuration static cases where not separately reported; release-player
runtime controls exclusion; macOS builds/runtime. Static reports can be falsified by
a malicious client: this is not trusted remote attestation. Dynamic detection is
horizontal observation after replication/smoothing, with conservative tolerances;
it misses some modest advantages/loops and does not detect fly/aim/runtime injection.
The player-hosted model trusts its host; reason delivery is best-effort.

Mac Touch Bar F-key controls were inconvenient. Alternate development-only controls
are optional future work, not implemented or required before continuing Windows tests.

### Next-session checklist

1. Inspect branch/status and preserve local work; confirm server modes/overrides.
2. Align notice-test exact strings with the intentional copy, then rerun relevant checks.
3. Reuse the verified AC02 pair for existing-build tests, or rebuild all participants
   and generate/install a separately versioned clean manifest if code/text changes.
4. Prioritize unreported clean boost/respawn regressions on Windows with ReportOnly.
5. Record specific latency/error/release cases next; leave macOS coverage pending.
6. Keep test copies restored and artifacts outside Git; the user commits/pushes.

## Historical implementation context (statuses below are superseded above)

### Branch, scope and Friday goal

- Branch: `feature/anti-cheat-complete`.
- Implementation base: `63532e17b425058c9bdd078da9f4d75dab27b6e6` (`63532e1`, LAN discovery test).
- Unity: **6000.3.8f1**; FishNet is vendored in this repository.
- Friday goal: substantially complete both **Dynamic Anti-Cheat** (server gameplay
  detection) and **Static Anti-Cheat** (defined client/build file integrity).
- Current delivery: horizontal movement observer plus the small
  Windows Mono build-file integrity system, both defaulting to ReportOnly, described in
  [StaticIntegrity.md](StaticIntegrity.md). Clean static runtime and ReportOnly
  tamper/recovery passed per the user; server disconnects succeeded, but the new
  disconnected-client menu/message recovery remains pending runtime validation.

See [MovementObserver.md](MovementObserver.md) for measurement details, formulas,
full acceptance steps, and the Mac command for repeating deterministic checks.

## Files needed to reproduce this chunk

The implementation commit includes only the following changes and documentation:

| Path | Purpose |
| --- | --- |
| `Assets/Scripts/SpeedHackDetector.cs` | Refactored server observer; startup, ownership, respawn hooks, evidence logs and host development context menus |
| `Assets/Scripts/HorizontalMovementObservation.cs` | New pure XZ measurement, allowance integration, suspicion and rebase logic |
| `Assets/Scripts/HorizontalMovementObservation.cs.meta` | Required new Unity script GUID `e3cc7eec217b49bb91d902933db9b1c4` |
| `Assets/Scripts/ApprovedMovementLimits.cs` | New shared base movement values and boost multipliers |
| `Assets/Scripts/ApprovedMovementLimits.cs.meta` | Required new Unity script GUID `7cff5dbe69b74b5580fd46b57c908e87` |
| `Assets/Scripts/ApprovedMovementBoost.cs` | Applies shared values to owner controller; development-only excessive-speed/teleport controls |
| `Assets/Scripts/MatchBoosts.cs` | Minimal server Speed-state accessor and development-only server test grants |
| `Assets/Health.cs` | Two observer notifications around existing server respawn placement and validated acknowledgment |
| `Assets/Prefabs/Player.prefab` | Observer added to active player root through a prefab variant override |
| `Tests/MovementObserverChecks.cs` | Standalone deterministic checks; outside Assets, not a Unity runtime test assembly |
| `Docs/MovementObserver.md` | Detailed observer reference and runtime acceptance matrix |
| `Docs/AntiCheatHandoff.md` | This Windows continuation guide |

Existing `.meta` files for modified scripts/prefab are already tracked and unchanged.
In particular, `SpeedHackDetector.cs.meta` retains GUID
`4d39abcfeddf4c9d8166dbcb6da9956e`, used by the new prefab attachment. Do not regenerate
script GUIDs. Docs and Tests are outside Assets and do not require Unity metadata.

Two pre-existing untracked files are deliberately **not** part of the commit:

```text
Assets/FishNet/CodeGenerating/cecil-0.11.4/Mono.Cecil.sln.meta
Assets/FishNet/Runtime/Transporting/Transports/Tugboat/LiteNetLib/LiteNetLib.csproj.meta
```

They remain on the Mac working tree and are not transferred by this branch push.
No other unrelated modifications were present when preparing this handoff; preserve
any unrelated Windows working-tree changes before switching or pulling.

## Architecture and behavior

MainMenu's `GameplayPlayerSpawner` already points to `Assets/Prefabs/Player.prefab`.
The active prefab inherits `Assets/PlayerCapsule Variant.prefab`, which inherits
Starter Assets' first-person capsule prefab. Its added SpeedHackDetector observes
the server's replicated XZ position in LateUpdate. No manual component addition is needed.

Preserve the existing owner-driven Starter Assets CharacterController movement,
client-authoritative NetworkTransform, input/ownership gating, server combat/damage,
health/currency/scoreboard/match authority, and token-based respawn handshake.
The installed FishNet source was inspected; its client-authoritative owner ignores
observer transform updates, so a server position assignment is not an owner correction.
Do not redesign movement or edit FishNet vendor code to implement this observer.

`GetServerHorizontalSpeed()` is the single authoritative allowance selector. It uses
this server's compiled shared constants and `MatchBoosts.ServerHasSpeedBoost(Owner)`,
which checks server effect state/deadlines. Owner controller settings, client ping,
LocalKind snapshots and client-reported limits are not trusted inputs.

- Walk/sprint remain 4/6 m/s; Speed multiplies both by 1.5, permitting sprint at 9.
- Shield, Damage and Jump retain the 6 m/s horizontal ceiling. Existing immunity,
  2x damage and 1.5x jump-height behavior remain; base jump height is 1.2.
- Boosts never disable observation. Speed removal/expiry/replacement starts a
  bounded one-second old-limit tail for delivery/deceleration, driven by server state.
  Continued client movement/requests cannot renew the tail. Windows integrate limits.
- Spawn and server ownership changes acquire a baseline for 1.5 seconds. Death,
  invalid owner, match end and teardown discard measurements/suspicion. Normal
  pregame/postgame movement remains observed until Health locks gameplay.
- Server-issued respawn placement starts 1.5 seconds of bounded grace. A valid
  acknowledgment rebases after server placement without extending that deadline.
  Existing RPC validation and revival behavior are unchanged.

Initial thresholds: sample at least .25s; sustained windows approximately 2s; 10%
speed margin; .35s peak-speed replication slack plus .5m per sustained window;
12m additional displacement slack. Suspicion rises/decays by completed-window elapsed
seconds, reports at 4 and caps at 10. Server frame gaps over 1s reacquire an
inconclusive baseline. Warnings are capped at one per player per 5s, with suppressed
counts and bounded state. All decisions use actual monotonic server elapsed time.

Known limitations: reporting occurs after transforms are accepted/smoothed. Modest
speed advantages and loops between samples can be missed; delivery backlogs can
look suspicious. Invalid movement can still affect shots and pickup proximity.
There is no vertical/fly/aim detector, correction or ban. Optional sustained-speed
disconnect policy now exists; see AntiCheatEnforcement.md. Existing respawn has
no acknowledgment timeout: a non-acknowledging player stays dead. Late stale transform
delivery after the grace deadline needs testing. Future approved teleports/recovery
need explicit bounded server hooks; the older TerrainSpawnPlacer is not attached.

## Development controls

Only `UNITY_EDITOR || DEVELOPMENT_BUILD` includes these controls:

- On the owning client, **F7** toggles 3x local movement (18 m/s normal sprint,
  27 boosted). This simulates a modified client; detection remains on the server.
- **F8** moves the owner +30m in world X and sends its transform. Choose generated
  terrain with a safe destination. This grants no exemption.
- On the host Inspector's runtime player SpeedHackDetector component, use
  `Development/Grant Speed/Shield/Jump/Damage (8 seconds)`. Grants use server effect
  state and normal broadcasts, work only for a living player during GAME, and expose
  no client grant RPC. F7 resets on death/control lock/disable.
- Test-control logs use `[Movement AC TEST]` / `[Boost TEST]`; detection uses
  `[Movement AC]`. Leave F7 off during legitimate-movement tests.

## Evidence and validation status

### Actually executed during implementation

- Compiled the project's Assembly-CSharp sources against installed Unity references
  with Editor, development-player and release-player symbols using bundled Roslyn:
  all passed, with existing unrelated warnings.
- Ran **26 deterministic C# checks** against the actual measurement class using
  bundled Mono: all passed. These exercise measurement logic and lifecycle-reset
  primitives; they do not instantiate FishNet/MatchBoosts or execute health RPCs.
- Checked prefab override references/unique IDs and unchanged inheritance,
  NetworkTransform, input and combat serialized blocks.
- Checked compiled metadata: test controls present in Editor/development and absent
  with release symbols.
- `git diff --check` passed; no FishNet vendor or static-integrity changes.

These are compiler/measurement/serialization checks, not Unity integration passes.
During handoff preparation the branch, diff, tracked/new metadata and staging scope
were re-inspected. The earlier compilation/runtime-measurement checks were not rerun
merely to prepare documentation and commit.

### User-supplied runtime results

Windows two-player movement smoke test was performed and supplied by the user:
startup owner 0/object 1 and owner 1/object 2, base/boosted limits 6/9;
remote owner 1 sustained-horizontal-speed reports at roughly 34-35m over 2s
against roughly 16m allowed; F8 horizontal-displacement reports around 30m.
The user reports the basic test seemed to work. This is supplied runtime evidence,
not an independently observed full acceptance pass. The inspected build is
`Desktop/DevelopmentBuild`, Windows Mono. Do not mark boost transitions, respawns,
match cycles, isolation, late join, or latency as passed from this smoke test.

### Still pending

For the movement change, this Windows Editor log showed successful Unity import,
compilation and FishNet IL postprocessing; the user supplied the Windows two-player
smoke results above. Full power-up/respawn compatibility, three-player isolation,
match cycles, late join, latency, macOS builds/runtime, and release input exclusion
in use remain pending. The new static-integrity changes need fresh Unity import,
FishNet processing, player builds, and runtime tests; see StaticIntegrity.md.

## Original Windows movement smoke procedure (basic results recorded above)

From this repository in PowerShell, first inspect `git status`. Preserve any local
work; do not reset or discard it. With a clean/safely preserved working tree:

```powershell
git fetch origin
git switch feature/anti-cheat-complete
git pull --ff-only origin feature/anti-cheat-complete
```

If the local branch does not yet exist, `git switch` normally creates it tracking
the matching origin branch. Do not merge/force-reset a diverged local branch.
Open this project using Unity **6000.3.8f1**, then:

1. Allow import and FishNet postprocessing to finish. Resolve/report compilation
   errors before testing; do not change working networking to work around them.
2. Confirm the active `Assets/Prefabs/Player.prefab` root has one enabled observer
   override; keep its inherited components/settings. Build a Windows standalone
   **Development Build** from the same checkout, outside Assets. Old clients must
   be rebuilt because the network prefab gained a NetworkBehaviour.
3. Open `Assets/Scenes/MainMenu.unity` in the Editor, enter Play Mode and host through
   the existing UI. Launch one standalone client, join through the existing lobby
   flow, ready both players and start the match normally.
4. On the Editor host Console, enable warnings, disable Collapse and filter
   `[Movement AC]`. Expect two startup entries with distinct owner/object IDs and
   base/boosted ceilings 6/9. Wait at least two seconds after spawning.
5. Focus the standalone window. Sprint/strafe/jump normally for 15s: expect no
   movement warning. Press F7 and sprint unobstructed for 8-12s: expect a server
   sustained-speed report attributed to this remote player, with no kick/correction.
   Toggle F7 off; move normally and let suspicion decay.
6. Wait at least 6s after the last warning, then press F8 once from a safe location:
   expect one server displacement report. Verify subsequent ordinary movement stays
   quiet and both players can still shoot, take damage and respawn normally.
7. Record actual results, owner IDs, relevant logs, Unity/build/backend versions and
   failures here or in a follow-up test record. A two-player smoke pass is not a
   substitute for the remaining acceptance matrix.

Continue with the full [MovementObserver.md runtime matrix](MovementObserver.md):
host plus at least two remote clients; normal/boosted sprint; Speed expiry while
sprinting; Speed replacement by each other effect; Jump while moving; Shield and
Damage combat behavior; death/respawn while boosted; excessive speed beyond 9;
post-anomaly recovery; match return/restart; late join where supported; network
delay/bursts; host-vs-remote behavior; and non-development builds. Do not tune from
one clean local run or treat these pending tests as passed.

## Static Anti-Cheat continuation

### Latest runtime evidence and disconnect recovery chunk

The user subsequently supplied clean remote startup Verified (owner 1), local Editor
EditorSkipped (owner 0), and a passing ReportOnly after-load tamper/recovery test.
Static lobby enforcement logged HashMismatch -> Disconnect -> remote Id 1 stopped;
dynamic gameplay enforcement logged suspicion 8.07, threshold 8 -> Disconnect ->
remote Id 2 stopped. Host continued and later returned to lobby without that player.
These establish successful server disconnects. The disconnected standalone remained
in stale lobby UI or a frozen gameplay view; usable client recovery was **not passed**.
Immediate host roster behavior and a second clean client were not established.

The current chunk sends a targeted fixed-code server notice before the existing
FishNet graceful disconnect, reusing its ~100ms/minimum-two-tick delivery interval.
Disconnecting immediately makes IsActive false; existing gameplay request guards and
strengthened lobby guards reject inactive senders. ClientDisconnectRecovery installs
once, retains/dismisses the reason, drains current FishNet scene work, disposes the old
client-only manager, clears session state and loads MainMenu locally. Runtime TMP/UI
notice requires no manual wiring. Explicit menu return is an intentional leave.
Existing server roster/despawn/match paths and host exemption are preserved.

See [DisconnectRecovery.md](DisconnectRecovery.md) for inspected FishNet APIs, changed
paths, exact messages, rebuild/manifest instructions and the pending manual matrix.
Host and all clients require rebuilding for the new Notice broadcast; generate a
matching manifest only from the clean final rebuild. No installed or Desktop manifest
or external test file was changed in this implementation chunk.

Executed: compiler checks and 18 notice-state / 31 integrity / 33 movement checks.
Pending: Unity import/FishNet processing, fresh builds, targeted delivery, local scene
recovery/UI/cursor, reconnect/races, ordinary leave, host/second-client survival and
prompt roster/owned-player cleanup. Do not infer these passes from server-stop logs.

### Earlier bounded chunk: optional enforcement

The user reports successful Desktop manifest generation, **not runtime static
verification**. Offline inspection found the Desktop manifest valid for all three
current DevelopmentBuild files, with an identical client descriptor. Default
`<project>/IntegrityServer/approved.json` was missing; no manifest environment override
was found in the inspected process/user/machine environment. No approved server load
is established. The known-good Desktop copy was left untouched. Do not commit machine
deployment paths or manifests. A fresh build from the enforcement code needs a new
separately named manifest; preserve the old build/manifest pair.

`FileAntiCheat` now exposes independent server Static/Dynamic Mode fields, both
ReportOnly by default, plus a dynamic threshold defaulting to 8 (effective 5–10,
report threshold 4, cap 10). Optional server-start environment overrides and exact
Windows test steps are in [AntiCheatEnforcement.md](AntiCheatEnforcement.md).
No client policy RPC exists. Static enforcement permits only validated, on-time
HashMismatch/MissingRequiredFile; unreadable and all other failure categories stay
log-only. Late startup status persists through rechecks. Dynamic enforcement uses
only fresh sustained-speed windows at threshold; displacement/invalid positions
never qualify, and measurement allowances/lifecycle behavior are unchanged.

The connection session guards disconnect once across both systems, logs before
FishNet Disconnect(false), and exempts the local host with HostReportOnly. Existing
roster/match/disconnect handlers are preserved. A player-hosted server trusts its host.
No new network messages or prefab changes were added in the enforcement chunk;
rebuild all clients to exercise current code and generate a matching clean manifest.

Executed this chunk: 31 integrity and 33 movement deterministic checks; compiler
checks for Editor/development/release symbols and Editor tool. Runtime static
verification, enforcement, host safety, disconnect cleanup and boost/respawn/match
regression are pending. Leave enforcement off until ReportOnly runtime tests pass.

### Initial static implementation context

The user authorized static implementation after reviewing the limited movement smoke
results. `FileAntiCheat` now runs via authenticated connection broadcasts on the
existing persistent NetworkManager, installed by GameplayPlayerSpawner. Its old
dummy-file creation, self-baselining, and disconnect code are removed. No prefab
inheritance/GUID, movement, combat, or FishNet vendor changes were made.

New files: `Assets/Scripts/BuildIntegrity.cs` (+meta),
`Assets/Scripts/Editor/BuildIntegrityManifestTool.cs` (+folder/script metadata),
`Tests/BuildIntegrityChecks.cs`, and `Docs/StaticIntegrity.md`.
`IntegrityServer/` is ignored as local deployment configuration.

See [StaticIntegrity.md](StaticIntegrity.md) for exact Windows build, generation,
trusted server installation, clean startup and after-load F9 tamper/missing-file
recheck steps. Rebuild all test clients for the added broadcast protocol; this
chunk adds no NetworkBehaviour or prefab modifications. Keep the trusted server
copy separate from the client tamper directory. Only one approved Windows/Mono
build is needed for the demonstration; macOS layout is structured but unverified,
and IL2CPP is unsupported by this first schema.

Executed: 19 real C# policy/hash checks, Editor/development/release compiler checks,
Editor menu compilation, and F9 release metadata exclusion checks. Static Unity
import, FishNet broadcast generation, builds and multiplayer demonstrations remain
pending. The older cached release response file omitted existing scripts; release
compiler validation used the current development source/reference list without
DEVELOPMENT_BUILD. No static runtime pass is claimed.

The original static design context (the later explicit enforcement authorization
above supersedes its no-disconnect restriction) was:

Implement versioned **platform/backend-specific file-integrity manifests generated
from final known-good builds**. Identify build version, target platform, scripting
backend and manifest schema; select an explicit small allowlist of meaningful shipped
code/data artifacts and resolve paths for Windows and macOS. The server owns trusted
expected hashes/manifests; do not derive its baseline from a joining client or
auto-create missing files as the old FileAntiCheat prototype does.

Use bounded, sender-attributed client reports and request frequency/size limits.
Distinguish pass, mismatch, missing/unreadable file, unsupported build and timeout.
Start report-only with demonstrable logs; add no automatic enforcement. **A compromised
client can falsify these reports or submit known-good hashes: this is not trusted
remote attestation or arbitrary runtime-injection detection.** Nonces can correlate
requests but do not make a compromised client honest.

Preserve working movement/combat/respawn architecture throughout continuation.
No FishNet vendor edits, movement redesign, automatic disconnects/corrections/bans,
kernel drivers or invasive OS monitoring are authorized by this chunk.
