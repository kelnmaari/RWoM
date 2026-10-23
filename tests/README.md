# RWoM 1.7 regression checks

`-Filter ReforgeCrown.` exercises the native Crown reservation, 300-tick preparation and 1200-tick stationary effect. It covers exact nominal affordability, held ordinary-payment availability/revisions, one-time cancellation, unavoidable native reductions, fee-before-capacity reconciliation (including direct aura release and saturated refresh), player/NPC native recovery, fixed cohort/rain/corridor behavior, fire teardown/guards, callback-safe dispatch and actual archive/need/job-driver Scribe reconstruction. `ReforgeTree.UltimateReachableWithOnlyActiveB` checks the shared either-active ultimate prerequisite.

The fixture runs actual native job timing, needs, fire destruction and patched defense queries. Map registration, rendering, final pawn injury storage and selected world collaborators remain controlled. These checks do not establish rendered targeting/progress, a complete colony save, multiplayer compatibility or earned Crown trial routes. Production profile/bootstrap/UI and progression integration belong to the complete playable block; these dependency tests do not activate a Ready profile.

Run from PowerShell 7 with the .NET 10 SDK and a local RimWorld 1.7 installation:

```powershell
pwsh -NoProfile -File tests/run-regression-tests.ps1
```

The runner builds the 1.7 mod and harness into a new temporary directory. It does not install the DLL, start RimWorld, load a colony, or build 1.6. Production packages must already be in the local NuGet cache. Existing project compile-time references under `../refs/out` and Harmony must also be available.

Default runtime locations match this checkout's development installation. Override them when needed:

```powershell
pwsh -NoProfile -File tests/run-regression-tests.ps1 `
  -GameDir 'D:/Games/RimWorld' `
  -JecsDir 'D:/SteamLibrary/steamapps/workshop/content/294100/3312959701/1.7/Assemblies' `
  -HarmonyDir 'D:/SteamLibrary/steamapps/workshop/content/294100/2009463077/1.7/Assemblies'
```

To run a focused group or compare an existing production DLL:

```powershell
pwsh -NoProfile -File tests/run-regression-tests.ps1 -Filter 'MagicData.'
pwsh -NoProfile -File tests/run-regression-tests.ps1 `
  -ModAssembly 'C:/Temp/baseline/TorannMagic.dll' `
  -ArtifactsDir 'C:/Temp/rwom-baseline-check'
```

Use a fresh artifacts directory for each comparison. Build logs, test output and temporary Scribe fixtures are saved there. A nonzero exit code means a build/test failed; runtime warnings and errors captured during tests also fail the test. The production mod still has pre-existing compiler warnings, reported separately from test failures.

## Current verification status

The latest completed full run records **2290 passed / 0 failed / 2290 active tests**, at the reviewed playable Fire Mage checkpoint. Its verified production SHA256 is `7E3D6921ADC9AE7FB7B1708B82130CF48A80947F18739459E7D92765AB0F81BC`; the repository 1.7 DLL matches that checkpoint. The installed mod was not updated. The production build has 0 errors and 395 existing warnings. Older counts below describe earlier checkpoints.

Priest implementation is in progress and remains dormant. Its shared patient-care accounting passed 22 focused cases; its closed core policy and native wound operation passed 23 focused cases after an independently reviewed malformed-list refusal correction. These isolated candidates have not replaced the repository DLL and are not a new full-suite result. The completed Fire Mage suite order is preserved, with new groups appended. Full regression is reserved for the completed Priest block; focused checks cover intermediate work.

At the maintainer's request on 2026-10-22, the exact display-name assertion inside `Grimoire.Metadata` and the registration of `Grimoire.InstalledIsekaiExactNameGate` are temporarily commented out during coordination with the Isekai developers. The intentionally retained name `A RimWorld of Magic — 1.7 (Unofficial)` differs from the exact name expected by the tested Isekai XML integration. `Grimoire.Metadata` still checks the stable package ID and Workshop description budget. The runner prints a DEFERRED notice; restore both commented checks when the integration contract is agreed. Passing active tests does not establish Isekai compatibility.

## Reforge progression accounting

`ReforgeProgression` exercises the compiled explicit ledger using actual Verse Scribe round trips. It checks reference thresholds, fixed-point precision/storage exhaustion, 39 lifetime point entitlement with continued levels, shared family/source/day limits, training clipping at level 10, persistent encounter caps, service marks, replay protection, day rollover and fail-closed corrupt/unsupported records. Tests include reaching levels 40 and 41 via daily credited awards rather than only setting a level field.

There is no automatic pawn attachment, ownership lifecycle, real damage/healing/work eligibility adapter, skill spending or gameplay provider in this slice. Inputs are trusted receipts, not independently verified world actions. The 4,096 attempted-receipts/day operational ceiling is tested and exposed; batching, encounter closure and live event-volume profiling are required before integration. These tests do not prove campaign anti-farming, complete pawn-save migration or Multiplayer behavior. See [the accounting contract](../RimWorldOfMagic/RimWorldOfMagic/Reforge/README.md).

## Reforge legal trees and trials

`ReforgeTree` cases exercise sequential rank purchases against credited progression, active-family ownership, exclusive doctrines and 39-point budgets. All three authored pilot profiles can earn their ultimate at level 30 after the specified service, rank and trial gates; completing the whole tree gates the pure post-40 mastery query. Actual Verse Scribe round trips distinguish absent legacy builds from malformed explicit-null/duplicate builds and retain corruption rejection after re-save.

These are domain accounting tests. Trial receipts and native capability are trusted adapter inputs; they do not establish real trial performance, native resource changes, class abilities or tree UI. The registry and eventual gameplay adapters must enforce those separate boundaries.

## Reforge registration and single-owner decisions

`ReforgeRegistry` exercises exact package/trait/degree identity, authored aliases, whole-career fallback, readiness and dependency-exception decisions. Ambiguous registrations are rejected in either input order. Tests mutate the original arrays after construction and attempt writes through exposed collections to verify the snapshot remains immutable. Unknown or mixed selectors cannot partially select a Reforge owner.

These tests use explicit descriptors, not actual Kure loaded definitions or a running provider dispatcher. They establish the decision model only; automatic discovery, manifest inclusion, pawn lifecycle and consistent XP/stat/cast integration remain pending.

## Reforge ultimate reservations

`ReforgeReservation` exercises one- and two-pool reservations, insufficient-resource atomic rejection, ordinary spending and gains during preparation, warmup boundaries, success/interruption costs, cooldowns, attempt replay and integer exhaustion. Real Scribe round trips cover preparation and settled states plus persistent corruption refusal. Inputs are explicit domain pools; tests do not execute native needs, a cast job or an ultimate effect. Native overcharge, coherent ownership of every resource writer, discrete item costs and world-effect recovery require separate integration.

## Reforge pawn archive persistence

`ReforgePawn` verifies the actual Pawn.ExposeData patch metadata and invokes the repository through real Scribe envelopes. Absent records remain absent, cached state is cleared on repeated loading, attachment cannot replace state or share one ledger object across pawns, and valid XP/ranks/trials survive round trips. Separate checks cover dormant archives in both modes, dead/unspawned/trait-removed pawns, equal textual IDs on different objects and unchanged Classic component data. Invalid envelope identities, schemas, scalar literals and duplicate/null payloads remain invalid after re-save.

The fixture envelope does not load a complete Pawn graph or colony. Possession, cross-body evolution, worldwide duplicate-lineage detection, native reservations and live provider enrollment are not certified by these storage checks.

## Reforge scalar corruption handling

`ReforgeSerialization` reproduces the engine behavior where an explicit null scalar is read as zero, including a book subcap that could otherwise reopen. Reforge-only typed readers reject malformed, overflowing, duplicate, missing and null numeric fields before engine parsing and persist invalidity across a second save/load. Existing clean schema-1 records without the new invalid flags, empty families and legacy missing trees remain readable. Collection tests also reproduce discarded replay receipts and reopened encounter limits from duplicate list envelopes, then verify both duplicate orderings and durable refusal. Campaign checks reject explicitly null markers/scalars and nested scalar values through both direct validation and file preflight. These tests protect the new Reforge format; Classic serializers and user saves are not rewritten.

## Reforge saved provider authority

`ReforgeAuthority` tests exact persisted lineage/family/provider/version decisions, declared title aliases, unbound legacy archives and refused missing or incompatible providers. A durable commitment marker prevents a committed archive whose binding payload is lost or null from becoming ordinary Classic. Malformed fields, marker contradictions and second-roundtrip persistence are checked with real Scribe. Authority queries leave earned progression intact. This is not runtime enrollment, native spell dispatch or whole-campaign compatibility certification.

## Reforge Firebreak effect

`ReforgeFirebreak` tests the internal map-effect primitive, including complete selection validation, connected cells, range/line of sight, all rank/doctrine durations, overlapping expiry, real native ignition prefixes and unchanged RNG on pass-through. Attached-fire cases move the parent before its fire's grid position catches up. Real Scribe envelopes check absolute expiry, malformed data and durable invalidity; patch metadata confirms the map hook runs after map information is loaded.

These checks do not execute a playable cast, mana payment, cooldown or trial credit. Fire removal uses native destruction and attachment handling with a headless replacement for map despawning. Full rendered map lifecycle and whole-map save loading remain unverified.

## Reforge paid native Firebreak

`ReforgePaid` exercises actual Need_Mana amount access and Scribe, including nominal versus storable capacity, legal overcharge, finite/representable payment and a removed component still present in the old lookup cache. It checks rank/authority refusal before spending, pure immutable effect preparation, exact attempt sequence, saved cooldown, committed receipt corruption and saved Executing without replay. Native callback tests cover same-attempt and different-caster re-entry, finally-released map dispatch, retained charge/deadline after failure, bounded original exception detail and unchanged Classic XP/weakness.

The need tracker fixture bypasses UI/need creation while retaining its real lookup and actual need methods. It uses the installed engine's EnsureEnglish bootstrap culture and restores it afterward. Fire destruction uses the same headless DeSpawn replacement as Firebreak. These cases do not certify a visible command, complete campaign, ultimate escrow, cross-thread execution, full map teardown or Multiplayer.

## Reforge Ember Writ effect

`ReforgeEmberWrit` covers rank/doctrine values, complete target-list validation, per-caster ownership, one-shot consumption, expiry, refresh and nested damage suppression. A successful native hit may down its target before its bonus resolves. Real Scribe reference resolution and corrupted-envelope re-save checks cover ownership persistence. An unresolved source reference produces the expected engine load warning once; subsequent refused effect calls do not spam warnings. The owned damage XML is loaded through Verse inheritance and object creation, with seven localized labels checked.

Tests intercept the real `Thing.TakeDamage` boundary to inspect the bonus and re-entry behavior; full armor, injury, rendering and native projectile provenance are not simulated. No playable cast, mana payment, cooldown or general fire-hit hook is added by this effect primitive.

## Reforge startup/save foundation

`Reforge` tests cover once-only configuration capture, the next-start preference, explicit Multiplayer fallback, legacy/matching/malformed/unknown campaign markers and actual Scribe settings/marker round trips. Three discovered Harmony hooks are exercised: normal load refusal retains the current Game and source-file hash; direct file-load refusal occurs before replacement Game construction; the lower Scribe guard stops before saved component deserialization. The saving case executes the real production prefix while skipping the engine body because the headless Game lacks story/quest managers.

This increment enables no redesigned class providers or conversion transactions. Matching XML policy is not a full colony load, dependency certification or Multiplayer handshake. The Multiplayer null-file bypass may already clear its world before the lower refusal; Reforge startup is therefore disabled with Multiplayer present. The [live acceptance checklist](smoke-tests/reforge-foundation-1.7.md) remains pending.

## Coverage and limits

The harness loads real compiled RWoM code and installed RimWorld/JecsLite assemblies. Its controlled fixtures use actual game types and definitions derived from the shipped XML. Asset-dependent constructors are bypassed where no graphics engine exists; game effects that depend on a full map are not simulated as though they had run.

Skill round trips use real Verse Scribe saving, loading, cross-reference resolution and post-load initialization on `MagicData`. These are not complete pawn/map save-load tests. Skill levels already erased from an older save cannot be recovered by the fix; use an earlier save or manual compensation.

The suite deliberately avoids matching exact C# source text. Behavioral checks and metadata-contract checks protect the implemented save, targeting, registration and UI policies; human tooltip prose is verified separately for meaning and XML integrity.

For effects requiring a running game, use [the 1.7 smoke-test checklist](smoke-tests/validation-1.7.md). Command-line success does not claim a live 50×50 battle, camera/selection check, GUI rendering pass or performance benchmark.

## Successful-cast logging checks

CombatLog tests validate class-scanner metadata for Pawn.Kill and the three execution hooks, inspect the installed engine/JecsLite warmup IL, invoke both actual warmup prefixes with real PawnAbility verbs, and exercise the transient activation consumer. They verify matching caster/verb, original target capture after retargeting, one entry per burst, rearming, no captured activation for rejected requests/resumed bursts, cancellation replacement, and self/cell/friendly-support filtering. Constructor fixtures supply an in-memory Game clock and ID manager; no map, save, or settings file is loaded.

On 1.7, a cast entry means the engine reached Pawn.Notify_UsedVerb after Available() and TryCastShot() both succeeded. It does not prove that a projectile subsequently hit. Legacy verbs such as Hex/Enrage that apply an effect but return false remain unreported. Cell-only/AoE casts produce no invented primary-pawn cast entry; existing actual spell-damage attribution remains separate. Activation state is not serialized: a mid-burst load without WarmupComplete emits no new cast entry, avoiding guessed or duplicate events. Live game cancellation/scheduling, complete battle-log rendering/save-load, third-party Harmony interaction, and effect execution still require smoke tests.

## Grimoire and compatibility metadata checks

Grimoire tests call the compiled Magic/Might visibility getters with real pawn components, colonist/selection gates and controlled registered-tab lists. They cover Faceless both without a race Magic tab and after another same-race mage registered one. Ability-bar mode suppresses inspect entries. These checks do not render a window or exercise GUI tab deselection.

Before engine metadata static initialization, the harness redirects `GenFilePaths` mod/content/config paths into its isolated output directory and writes only a small controlled metadata/config fixture there. The installed Isekai `RoMTreePatches.xml` is read without modification. Its actual `PatchOperationFindMod` gate executes through the game engine with its original exact-name criteria and a marker match branch; former-name, inactive and canonical-active cases are checked. This verifies the native gate, not the full passive-tree patch or third-party Harmony execution. Touched translation keys are checked for uniqueness, nonempty values and matching placeholders; human prose is reviewed for meaning separately.

Native Isekai compatibility claims cover only maximum mana/stamina, regeneration, cooldowns and resource costs. The native gate test does not verify those bonuses in a running game. Live UI, map and complete save/load smoke tests have not been run.

## Need, class and localized skill initialization checks

Initialization tests invoke the real `Pawn_NeedsTracker.AddNeed` lifecycle, including the base `Need` constructor's early `SetInitialLevel` call. They check Faceless mana visibility without changing the shared `NeedDef`. Class assignment tests use shipped ability identities and the real JecsLite ability registration path with powers already leveled, covering the transition used by random debug class rolls.

The localized Empath checks load the shipped custom-power XML through Verse inheritance, object loading and cross-reference resolution, then apply the actual Russian `DefInjectionPackage` before invoking `HediffComp_Empath.Initialize`. They cover the language-injection stage that the earlier hand-built skill fixtures omitted. A separate check verifies that the engine rejects future translations of the `[NoTranslate]` skill identifier while valid description translations still apply.

The historical fixture records the 48 removed Russian identifier translations. Real Scribe tests migrate those exact aliases independently of the active language, preserve unknown skills and invested metadata, and keep the highest invested object when a canonical duplicate exists. The three aliases sharing built-in mage skill trees are saved through those trees; fighter aliases receive the same canonical identifiers on load. These checks do not load a complete colony or run a live battle.

## Magic shield off-map ticking

MagicShield tests run the real component on an unspawned pawn through its full lifetime, verifying normal expiry and uninterrupted ticking after a severity loss without accessing map effects. The baseline reaches graphics-dependent code and fails in the headless renderer before the live report's `FleckMaker.Static` null-map dereference. These checks cover the component's off-map behavior, not a complete WorldPawns tick, rendered shield effects, or Multiplayer synchronization.

## Fortitude damage and undead resource needs

Damage tests call the compiled `Pawn_PreApplyDamage` prefix with explosive damage and real pawn, MightData and need objects. The undead cases first execute RWoM's actual need policy to verify that stamina is forbidden, then verify that Fortitude still reduces or fully absorbs damage without creating that need. Living controls verify the same mitigation and real stamina restoration. The headless setup accepts only the exact expected `PawnKindDefOf` initialization warning; runtime warnings still fail tests. These checks reproduce a valid failure path matching the reported prefix stack; they do not identify the original damaged pawn or execute a complete explosion, raid, resurrection or Multiplayer pipeline.
Self-cast regression cases execute the production job driver's combat toil and cleanup with the installed engine's `TryStartCastOn`. They check initial and stale AI verb targets, colonist casting, valid cell targets, invalid target/unspawned caster rejection without charging, and positive warmup followed by one shot through the engine's real warmup stance. A controlled verb records the shot target; a fixed aiming stat avoids unrelated stat infrastructure. The harness does not simulate Advanced Heal's healing/graphics or the AI scheduler after job rejection.

## Shared cast safety and automatic line of sight

`CastSafety` cases exercise the real engine start method and JecsLite's direct pre-cast/blocked-projectile methods. A controlled 20-by-20 map contains actual Thing, Edifice and Cover grids and a full wall; the native shoot-line algorithm includes leaning. A deliberately permissive custom verb demonstrates that a missing custom self/LoS check cannot bypass the shared guard. Its shot records execution without applying spell effects or rendering anything. Message interception records feedback without displaying UI.

The self rule honors `canTargetSelf` while retaining explicit `TargetSelf` category semantics used by legacy self abilities; it does not infer targeting from `isViolent`. The Player/AI origin uses the matching executing cast job's count marker, not faction or `playerForced`. Automatic selection receives the actual verb, filters nearby pawn candidates before random selection, and revalidates the target at start. Spell LoS requirements use the engine shoot line, while spells configured to ignore LoS remain usable. Generic automatic projectile launches recheck sight when `stopBurstWithoutLos` requires it and reject quietly; manual launch feedback is retained.

Job-driver cases prepare a valid toil, insert a wall before init, then exercise real init/cleanup. They verify no shot or `PostAbilityAttempt` after rejection and one attempt after success. Separate fixture-scoped hooks observe that rejected starts never reach the private psionic/Hate deduction methods; they do not execute the health/resource mutation itself. Preflight preserves those deductions' timing for accepted zero-warmup casts. The accepted-start marker is serialized by the driver, but these cases do not establish a complete save/load round trip, live cancellation behavior, a rendered mass battle or Multiplayer synchronization. Use the [live checklist](smoke-tests/validation-1.7.md).

## Kure overhead ability projectiles

`AbilityProjectile` cases use the installed JecsLite `PawnAbility.GetJob` for Player and AI contexts, followed by its real generic `Projectile_AbilityBase.ImpactSomething` and `Impact_Override` methods on a controlled map with a seeded launch state. The effect-recipient boundary records the pawn without applying health/mental-state changes; impact teardown is isolated from graphics. This is not a complete verb launch, job scheduler or Kure XML-loading test.

On RimWorld 1.7, overhead projectiles expose `HitFlags.None` during flight. The tested JecsLite impact method consequently rejects even the selected pawn, then its generic fallback applies effects to the caster. The unchanged DLL reproduces seven failures in the initial eleven-case comparison; the compatibility patches resolve them while preserving thick-roof blocking, ordinary ground hits and real self buffs. Additional cases retain deliberately disabled hits, reject mismatched used/intended targets, preserve full-cover rejection and deliberate derived-projectile caster effects, and leave cell-only and non-RWoM ability behavior unchanged. The patches are compiled only with `RW17`; no 1.6 assembly is built or replaced.

The [Kure live checklist](smoke-tests/kure-targeting-1.7.md) covers manual casts, autocast, ally buffs, misses and roofs. Headless success does not establish full launch/flight behavior, rendered projectiles, every addon spell, complete save/load, or Multiplayer synchronization.

## Flesh Development

FleshTargeting cases run production UI activation and the installed engine's Targeter/TargetingParameters on controlled spawned pawn/corpse fixtures. They verify selection of corpses and neutral living targets, invalid-target rejection, Thirst sorting priority and all four other self-active skills with cooldown/repeat checks. The meat stat uses a fixed worker to isolate selection; these do not execute mouse input, pathfinding, or the complete consumption job. ThingDefOf is initialized once during harness setup, with only its expected headless initialization warning accepted.

FleshPresentation cases cover grimoire placement settings independently of ability/resource visibility, learned active skills including cooldown-blocked entries, point labels, active/passive labels, thirst capacity updates and mutation-free eligibility. An actual inspect-hook fixture checks insertion, duplicate avoidance, shared-race isolation and selected-pawn tab visibility after switching settings. It also verifies the patched declaring method against the installed engine. Window rendering, tab click/deselection and command targeting still require live checks.

FleshProgress tests exercise the production per-pawn repository through actual Verse Scribe loading, reference resolution and post-load initialization. An envelope substitutes for a full Pawn save: tests distinguish absent old-save data from existing progression, preserve ranks/XP/Thirst/deadlines, cover humanoid and animal undead markers, and verify that ordinary pawns are excluded. A metadata check verifies that the class scanner can discover the Pawn.ExposeData hook. These are not full-colony save/load tests.

Gameplay checks exercise freshness/reward arithmetic, timer catch-up and one-shot expiry bookkeeping, rank values, passive stat arithmetic, actual damage-result aggregation and rage ownership cleanup. UI contracts cover language keys/placeholders, runtime artwork and synchronized command signatures. Runtime fixtures bypass asset-dependent definition constructors; the harness assembly is registered for Scribe to resolve its envelope type normally.

The [in-game checklist](smoke-tests/flesh-development.md) covers actual corpse consumption, healing, damage, rendered UI, old-colony loading and two-client Multiplayer. Headless checks do not establish those live outcomes.


The restoration case also calls production activation and real RemoveHediff with injuries, a permanent scar, missing natural parts and implants. Temporary fixture-scoped Harmony patches suppress DirtyCache and CheckForStateChange; capacities, rendered body refresh and world health transitions remain live-test responsibilities.

FleshHealthEffects checks load shipped health definitions through Verse XML inheritance and reconcile actual descriptive Hediffs, including learned ranks, normal/debug level changes, existing progression without indicators and duplicate prevention. They suppress only fixture health caches/state transitions; the display entries grant no stat stages. Effect checks run real self-action success/rejection and gameplay ticks through the production emitter boundary, verify compiled consumption/bite hooks, off-map safety and throttling. Shipped Fleck definitions inherit from the installed game's actual FleckBase/FleckBase_Thrown XML; texture paths, graphic class and shader references are checked. A controlled renderer boundary consumes random values to verify emission restores gameplay RNG and never modifies shared definitions. These checks do not render particles, exercise a live consumption job or certify camera behavior, mass-battle performance or Multiplayer synchronization.

FleshCasting checks real UI dispatch to an ordered-job boundary, then run the actual JobDriver delay/transition engine for 120/300 ticks. They verify no early cost, completion timing/once, cleanup cancellation, invalid caster rejection, vanilla progress-bar callbacks and bounded preparation particles. A real Scribe envelope preserves the Job's skill field and the driver's current toil/remaining time; pawn target binding is supplied by the fixture, so it is not a full colony/target-reference round trip. Renderer callbacks, health cache transitions and subsequent AI scheduling are isolated. The optional MP registration's metadata and local MP ShouldSync guard are checked/read separately; a two-client live test is still required.

FleshStat checks exercise the registered stat hooks, explanations and cache invalidation, including dependent crafting stats. The Health entries describe progression and active effects without applying a second set of stat bonuses. FleshBite checks exercise conversion to vanilla Bite damage and combat-log rules, critical bites, toxicity, Feast body-part consumption and eligible wound infection. Controlled fixtures isolate hit orchestration, damage-worker and anatomy/death side effects; they do not prove full battle-log rendering or manual Devour behavior in a live battle.

UndeadRelease checks request collapse on the first normal/interval callback after confirmed owner death, preserve living/unresolved links and skeleton exclusions, and verify re-entry protection. Guest reset runs the real engine method with the production prefix. Recording Pawn overrides isolate Kill and SetFaction for other cases; injected failures before/after faction assignment verify one release attempt and preservation of the real exception stack. They do not establish full corpse creation, all third-party faction callbacks or actual world scheduling. The original reported NullReferenceException's exact source remains unproven because the old handler discarded its stack.

## Reforge owned precision Firebolt

`ReforgeFirebolt` executes the owned projectile impact and the engine's recipient selection on controlled maps. Cases cover all base/rank values, launch snapshots, real caster attribution, shields/misses/cover, ownership loss, readonly Writ queries, fractional Controlled Burn scaling and unscaled Writ bonus. Lifecycle and damage callback reentry/throwing cases verify consumption precedes callbacks and cannot replay.

Actual projectile Scribe and reference phases retain provenance and consumed state. Missing/null/duplicate/unsupported payloads remain disabled after resaving; the simulation clock is validated after load rather than against its provisional LoadingVars value. Shipped ThingDef/DamageDef XML is loaded with Verse inheritance, with seven visible-label translations checked. Renderer-heavy destruction/clamor and TakeDamage are controlled fixture boundaries: these are not full armor/injury, fire attachment, rendered flight, campaign save or Multiplayer tests. No live provider, launch command or paid cast is enabled by these tests.

## Reforge paid Ember Writ

`ReforgePaidWrit` checks 25% native payment, independently advancing Firebreak/Writ sequences and cooldowns, both same-tick cast orders, legacy Firebreak-only archives, and swapped/corrupt receipt rejection through repeated Scribe round trips. Actual need amounts and mark caster references persist separately. Prepared selections retain exact references and state, reject a newly downed caster, and are immutable, mutation-free during preparation, and single-use.

Controlled callback cases prove that a Firebreak destruction callback cannot pay Writ recursively, that both guards release after exceptions, and that post-debit invalidation/throwing retains the accepted debit and fault deadline. A paid mark followed by the owned Firebolt's actual Impact produces a 22-point Controlled Burn hit and one unscaled 8-point bonus. Damage, renderer and map cleanup boundaries remain controlled fixtures; these checks do not establish live commands, a paid projectile launch, complete campaign saves, armor/injury behavior or Multiplayer.

## Reforge paid Firebolt preparation

`ReforgePaidFirebolt` exercises actual native StartJob/MakeDriver/SetupToils/DriverTick transitions, retained ThingMaker/GenSpawn object dispatch and native Projectile.Launch. It checks exactly 60 elapsed ticks in both admission phases, progress before completion, interruption without payment, initial-down/new-down targeting, current range/line of sight, independent attempt/payment counters, 15% nominal native mana, legal overcharge and 240-tick cooldown. Failure callbacks cover handoff, debit, creation, spawn, launch, stamping and cleanup; partial candidates are revoked before cleanup and cannot use the standalone stamping seam.

Actual Scribe phases retain job/driver/projectile/need/archive fields with registered stable caster/target/map references. Cases distinguish explicit trusted rebind from unpaid cancellation after missing runtime evidence, and interrupted dispatch from finalized flight. Malformed committed envelopes remain unavailable after resave. Terminal target/map disappearance does not invalidate the career. Multiple finalized projectiles retain independent snapshots when a new cast launches; actual paid impact integrates Controlled Burn and the fixed Writ bonus without another payment.

The fixture substitutes headless map registration/cleanup, UI posture/ForcePaused, renderer/clamor and damage boundaries. It does not exercise full Game/Pawn/Map deep serialization, rendered progress/flight, complete armor/injury or multiplayer. Changed aiming data and simulation speed verify the owned fixed-duration design, not a full equipment/verb integration. Full-restart automatic authority rebind and live player/NPC commands remain future integration work. Run with `-Filter ReforgePaidFirebolt.`.

## Reforge owned Fireball

`ReforgeFireball` exercises native projectile Launch, Explosion.StartExplosion geometry, real wall occlusion, timed propagation, TakeDamage dispatch and non-pawn damage arithmetic. It covers actual versus intended recipients, damage ranks/falloff, Controlled Burn and Writ returns, shield/location impacts, collateral, legitimate nested explosions, copied-packet refusal, owner loss, failure cleanup and strict projectile/explosion Scribe state. The existing Symbiosis prefix runs in a bounded fixture to verify its transfer and single reduced host hit.

The tests retain native explosion geometry and timing while substituting map registration, rendering/audio/heat, fire creation, log storage and pawn injury collaborators. Building damage uses native arithmetic with controlled flammability and storage-only hit points. These are not proofs of live anatomy/armor, rendered fire/flight, full reconstructed world saves, third-party Harmony stacks or multiplayer. Run with `-Filter ReforgeFireball.`.

## Reforge fire-defense compatibility

`ReforgeFireDefense` invokes actual native gene and hediff FactorForDamage queries with the owned Firebolt, Fireball and Writ definitions. Installed Biotech/Anomaly XML supplies the resistance, weakness and Metalblood reference values. Cases cover per-source exact override precedence, duplicate factors, active/age-overridden genes, stage changes, empty guards, unrelated original/cache behavior, spoofed same-name objects, cache/table isolation and automatic Harmony discovery.

Bounded ordering cases execute Pawn.PreApplyDamage and the native AddInjury internal multiplication path: Metalblood's one fire factor and its independent general reduction combine once each. Hit-part choice, the health callback and final injury creation are controlled; armor is deliberately excluded. A normal temporary StatWorker supplies the verified generic factor. These tests establish query and multiplication behavior, not full anatomy, live addon stacks or naturally generated gene/hediff stat derivation. Run with `-Filter ReforgeFireDefense`.


## Reforge paid Fireball preparation

`ReforgePaidFireball` adds 138 cases for the actual native 90-tick preparation and paid launch. It checks Thing/location tags, moving Things, initial/new downing, current range/LOS, interrupted preparation,50% nominal mana with legal overcharge, 1200-tick cooldown, separate preparation/payment counters and callback failures through cleanup. Shared timing/parser extraction is also covered by the existing 124 Firebolt cases.

Real Scribe checks include strict optional archive slots, mixed-target rejection, malformed native delays, explicit trusted rebind, missing terminal references and interrupted/finalized projectile states. Older finalized flights survive later receipt changes. One integration follows native paid Launch into the owned blast, Controlled Burn and Writ. The Writ fault fixture hooks the real Prepared.Apply method so its original post-debit failure assertions remain effective after the longer test prefix.

Map registration/teardown, rendering and injury outcomes use controlled collaborators. These are not full game saves, rendered casting, live fog/invisibility/equipment eligibility or multiplayer tests. Run with `-Filter ReforgePaidFireball`.


## Reforge detached Inner Fire recipient

`ReforgeInnerFireRecipient` covers authored rank combinations, isolated stage values, exact owner/recipient identity, strict XML shape and real deep Scribe/reference resolution. Valid and invalid saved descriptors remain inert; corruption is local to the effect. Tests also preserve career serialization and Classic definitions.

Native HediffSet rest/hunger, StatWorker offsets, MentalBreaker thresholds and both pawn temperature-range overloads consume the neutral stage. A bounded native HealthTickInterval fixture executes the natural-stage multiplier and separate tending branch, with a plain authored Hediff positive control. Immunity/bleeding/eligibility and terminal injury observation are controlled; native health-tick arithmetic and general stat queries are not replaced. Fixtures restore temporary definitions, current game and their narrow Harmony hooks.

These tests establish detached neutrality and authored values. Accepted membership and upkeep are exercised by the separate aura suite below. Run with `-Filter ReforgeInnerFireRecipient`.

## Reforge Inner Fire source

`ReforgeInnerFireSource` adds 116 cases for native 300-tick preparation, source attachment, exact generation authority, 600-tick activation cooldown and one-pass native enchantment upkeep. Tests cover callback reentry, shared paid-cast exclusion, actual Firebolt/Fireball debit boundaries, source removal and replacement, invalid definitions, Need replacement, insolvency, exceptions and real Scribe rebind-or-cancel behavior. Matching coefficient leases release only their own writes; loaded coefficients are never guessed back to a baseline.

Native health insertion/removal and resolver bodies execute with bounded graphics/capacity notification collaborators. Lifecycle hooks run while unavailable world/lord transition bodies are suppressed. These are not full-world saves, rendered-map or multiplayer certification. Source-only fixtures do not themselves supply finalized recipient membership.

Flesh stat tests preserve native calculations while scoped late patch registration regenerates its native caller chain. A permanent same-pawn two-scope control checks restoration and exact bonus application; no returned stat value is substituted. Earlier diagnostic processes also exposed intermittent Firebolt fixture-hook failures; they did not recur in the integrated 1616-case run and are not claimed repaired by the stat fixture correction.

## Reforge maintained Inner Fire aura

`ReforgeInnerFireAura` adds 166 cases using real accepted source activation, native insertion and upkeep. Coverage includes all 24 rank combinations, one precommitted attempt per 4,800 ticks, cap three, deterministic selection, pending callbacks, exact winner ownership, Classic takeover, targeted populated-cache invalidation, native rest/hunger/healing readers, real Scribe history and trusted rebind. Removal callbacks exercise bounded reentry and later retry after failure. Two-source tests preserve an incoming ally aura when the recipient switches off its own source or loses its own upkeep; real pawn lifecycle transitions still retire it eagerly.

Earlier processes intermittently bypassed expected Firebolt damage/destruction or source health fixture hooks. After further recurrences, separately reviewed test-only changes register Firebolt's four existing boundaries and source CheckForStateChange once, with explicit active-scope routing. Inactive prefixes preserve native behavior. Real impact and source/recipient cycles, native inactive controls, foreign-owner coexistence and exception/disposal checks cover those lifetimes. Source's DirtyCache and caller patches remain scoped; no production caller body is replaced. The exact runtime cause is still unproven, and these bounded checks do not guarantee compatibility with arbitrary patch sets. Original failures and assertions are preserved. The final independently built full suite passed 1,859/1,859. Run with `-Filter ReforgeInnerFireAura` for this suite. Headless fixture limits above still apply.

## Reforge Ash Reader

`-Filter ReforgeAshReader` runs 69 cases covering the current unsaved career binding, actual Passive3 purchases, observed loss/rebind, LoadingVars invalidation, ordinary equipped weapon eligibility and the native BlindSmoke accuracy factor. Actual GasGrid, AddEquipment and ShotReport operations execute; rank 1 recovers .7 to .712 and rank 5 to .760. Every other report field is compared with an unbound native control, including cover, weather, darkness, posture, size and clamps. A skipped-original report is a negative control only.

The fixture supplies bounded stat/light inputs and minimal definition/world collaborators. It does not render smoke flecks, replay projectile scatter, certify full world loading or enable a player/NPC provider. Old and new archives require explicit trusted current-runtime binding. Tests do not claim observation of owner changes that occur and reverse between eligible reads.

## Reforge owned Fireclaw

`-Filter ReforgeFireclaw` runs 112 cases for the mastered-Core2 effect: deterministic three-branch routes, dynamic doors/walls/corners, native radius-.4 Start/Tick geometry and wall damage, shared six-pawn/32-object first-contact limits, native fire defenses and Writ receipts, exact callback authority, retained children, and quiescent/interrupted Scribe. Both cross-reference load orders and missing/corrupt live/terminal records are covered. The new suites run after the complete existing test prefix to preserve older first-initialization expectations.

Native spawn registration, visuals, final injury storage and roof-drop collaborators are bounded by the fixture; actual explosion Start/Tick and final TakeDamage paths execute. Tests do not certify rendered effects, full colony saves or multiplayer. The carrier retains native overhead roof behavior; paid targeting and shared Fireball preparation/cooldown are covered by the separate paid suite below. The reviewed effect checkpoint passed 1971/1971.

## Shared prepared-cast contracts

Firebolt and Fireball now execute one production preparation lifecycle and one matching native-delay/cancellation test implementation. The existing paid suites retain their names, order, native World/Run scopes, authored expectation vectors and specialty cases. The common contract still observes actual Begin, DriverTick, mana, pending state, receipts and projectiles. It does not simulate an ability or derive expected values from production policy.

The extraction preserves all 17 cancellation reasons and both admission-tick timing scenarios for each consumer. Exact source-expanded assertion/mutation equivalence and the full 1971-case order were checked. Driver types, saved fields/readers, typed coordinators and fixture patch lifetimes are unchanged. This behavior-preserving refactor uses existing characterization coverage rather than invented failing behavior tests.

## Shared paid Fireclaw alternative

`-Filter ReforgePaidFireclaw` runs 160 cases using the real shared Core2 coordinator and native preparation contract: both slot/cooldown orders, rank and target rules, genuine prior-DLL schema1 fixtures, schema2 corruption, payment/callback faults, interrupted saves and older finalized flight/controller persistence. The native-delay vector expects overhead effective flags None; original Bolt/Ball vectors retain All.

Native adjacent flights exercise open/thin/late-thick roofs, captured origin, non-homing targets and tagged locations. Real ListerThings/CoverGrid/GasGrid are used; roof-collapse and interceptor responses remain controlled collaborators. A fresh interceptor-group control prevents cross-map fixture leakage. Longer headless flight paths, arbitrary shield families, rendered effects and whole-world saves are not certified.

The related run initially failed1901/1902 at an original Fireball corruption test before the new suite ran. Exact-case and original-prefix diagnostics did not reproduce its preceding launch failure; safe live receipt/candidate prerequisites now preserve evidence before XML mutation. An earlier W post-stamp observation also remains unexplained. Original assertions are retained. Independent review found no code defect, and the final full run on the reviewed harness passed2131/2131 with both cases passing. This passing gate does not establish the cause of those earlier failures. Only the repository 1.7 DLL was updated.

## Shared projectile dispatch contract

The original Bolt/Ball `EarlyDispatchFault` cases now use one native-path body for create, candidate, unexpected spawn return and debit faults. Suite adapters preserve their existing World/Run scopes, callback hooks and literal mana/tick/cooldown expectations. Every original assertion and public position remains; W160 and the Ball preSave diagnostics are unchanged.

The production extraction shares actual debit/create/spawn/Launch/stamp sequencing while retaining concrete authority and cleanup. Expanded-source equivalence checks and independent review confirmed original evaluation/short-circuit order and unchanged surrounding source. Focused Bolt124/Ball138/Claw160 and the final full2131/2131 passed; the complete public case sequence matches the prior checkpoint exactly. No fixture lifetime changes or historical failure repairs are claimed.

## Playable experimental Fire Mage

The completed provider connects the existing cast components to new-campaign enrollment, grimoire commands, native mana and equipment, earned combat/research progression, practical assessments, appraisal and the separately budgeted named NPC raid. Earlier sections describe their original component checkpoints; their statements about future command/bootstrap integration are historical. The actual release-gate suite checks admission without overriding the production getter, together with Classic, multiplayer and loaded-definition refusals. Existing foundation campaigns are not converted.

Focused suites cover `ReforgeResourceDiscipline`, `ReforgeCrown`, `ReforgeResearchContribution`, `ReforgeFireMageAssessment`, `ReforgeAppraisal`, `ReforgeNpc`, `ReforgeCombatContribution`, `ReforgeRaidGeneration`, `ReforgeGameplay` and `ReforgeReleaseGate`. Preserve the complete existing case order. `ReforgeGameplay.CrossSuite.NativeScenarioAfterVisibility` reuses representative original cases after the real grimoire visibility fixture; its shared game supplies the required native Scenario parts so stat finalization and pawn-generation callbacks execute normally. Full-run failures and their focused reproductions remain recorded in external task artifacts; combined filtered results are not a passing full run.

The NPC raid fixtures execute the public native generation/request/admission paths while controlling private fresh-body materialization and arrival placement. Letters, hostile-lord presentation, world generation, rendered commands/effects, physical ingredient collection and full colony saves require the [live smoke checklist](smoke-tests/reforge-fire-mage-pilot-1.7.md). The named raid's contribution wiring is independently reviewed; ordinary paid-hit cases provide the executed damage-credit checks. Multiplayer and generic mixed Classic/Kure raid certification remain separate work. Only the two explicitly deferred Isekai checks are excluded while upstream coordination continues.
