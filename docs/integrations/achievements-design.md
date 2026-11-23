# Vanilla Achievements Expanded integration

Scope: optional 1.7 adapter for `vanillaexpanded.achievements`. Six colony milestones: first class dedication, first mastery, first ascension, hybrid mastery, successful Spirit rebirth, first magical gravship launch. Existing artwork, English and Russian labels/descriptions, a dedicated RWoM tab. No vendor binaries bundled.

## Ownership and delivery

Use a separate conditional assembly inheriting the installed vendor's `TrackerBase`. Persist a committed receipt on that tracker. `AchievementCard.UnlockCard` owns points, display, and the saved unlocked flag; do not award points independently. A matching receipt remains deliverable until the host card is unlocked. A saved receipt may finish delivery on startup, but advanced pawn state alone must never manufacture one.

Class outcomes must be observed at actual gameplay transactions. Low-level `TryAddFoundation` is also used by legacy conversion and starting-class generation, so it is not a valid standalone event source. Exclude editor changes, migration and generated starting classes. Read-only conditions and menu opening are not events. Cover mage and martial paths, including Wanderer; verify the full source call-site inventory before claiming whole-class support. Hybrid mastery requires both domains actually earned during the tracked game, not an imported higher-level path.

Spirit credit requires a committed, paid conversion, not eligibility, a queued ritual, refunded payment or merely finding a Spirit in a loaded save. Ship credit requires successful departure of a player-owned magical gravengine ship, not opening its launch interface or ordinary ships. Vanilla Odyssey is optional; avoid requiring the separate Vanilla Gravship Expanded mod.

## Gates

User clarification, 2026-11-12: debug roster grants may unlock achievements when they reuse normal gameplay transactions. Do not add a debug-only suppression layer. Use the existing roster for batch class preparation and verify one colony reward across repeated grants. Character Editor/import/generated-state exclusions remain; mage roster grants use starting-class creation and do not by themselves verify paid book reading.

- Receipt tests: rejected/mismatched action has no effect, matching committed outcome persists through native Scribe, pending delivery survives reload.
- Vendor tests: one unlock/point award across duplicate events, load and retry; independent games do not share receipts.
- Hooks: exact accepted outcomes, cancellation/failure, imported state/editor excluded, mage/martial paths, two maps, spirit conversion/recovery, magical/ordinary ship departure.
- Native UI: six cards, correct icons/text, actual gameplay unlock and save/load on the final DLL; absent VAE does not load the adapter.
- Final full regression, release version update, backed-up installation with SHA-256 verification, changelog and Trello evidence. Current implementation is not a delivered release.

Evidence: decompiled installed 1.7 contracts under `artifacts/integrations-roadmap/achievements/`. `ResearchTracker.UnlockOnStartup` reads existing research and therefore does not satisfy the no-historical-class-award requirement. `AchievementCard.UnlockCard` guards its saved `unlocked` flag and owns `AddPoints`; the adapter must use this path.
