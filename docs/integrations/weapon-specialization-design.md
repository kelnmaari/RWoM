# Super Soldier weapon compatibility and preview

Approved in conversation on 2026-11-13: implement through RWoM Integrations. This is a weapon-settings feature, not confirmation or repair of the earlier community report.

## User flow

RWoM Integrations settings expose an independent weapon-compatibility entry, available without Gizmo Finder or any weapon mod. A single centered window combines a searchable weapon list and details/preview. Search matches translated label, defName and originating mod name/package identifier; a mod filter narrows results. Only ordinary ranged equipment appears; internal Spec_Base and temporary technomancer copies never become normal compatibility targets.

Search and preview remain usable during an active Multiplayer session, but category/reset edits are blocked there to prevent unsynchronized local combat changes. All peers must configure matching overrides before starting; this feature does not introduce automatic ModSettings synchronization.

Each weapon has an override stored by defName: Auto, Disabled, Pistol, Rifle or Shotgun. Auto removes the override and preserves existing name/XML/wildcard rules. Explicit categories are exclusive and take priority over names, wildcard categories and legacy equipment-container shortcuts. Disabled removes specialization compatibility, not the item itself. Settings do not grant abilities/ranks. Reset selected/all restores defaults; reset all requires confirmation. Changes persist through ModSettings without editing XML or the game save; entries for absent mods remain stored for their return. Corrupt/unknown values normalize safely.

## Preview

Details show a simulated school and Power from zero to the real maximum. Rows show baseline, enhanced and delta for damage multiplier, cooldown, touch/short/medium/long accuracy, range, warmup, burst count and burst interval. Clearly identify that this is a definition-based comparison, not a particular pawn's actual combat damage: quality, material, target, other effects and third-party verb behavior are not guaranteed. Use the shared actual enhancement formula, not a copy. Nonmatching/disabled/rank-zero states show unchanged values and a reason. Integer rounding may leave burst size/interval unchanged and is explained. Multiple usable attack verbs need explicit selection or a clear identification of the selected verb. Unsupported custom verb mechanics receive a warning; never simulate firing.

Preview must not create/equip weapons, alter pawns, consume resources, alter random state, modify ThingDef/VerbProperties, or save any game data. Setting edits change only the settings overrides and normal gameplay eligibility/profile on subsequent reads.

## Boundaries

- Integrations owns UI, persisted overrides, catalog and display model.
- Content provides one optional override seam and public shared pure stat/verb formula functions; Content never references Integrations. Existing live profile consumes those formulas. Category override also controls the existing pistol/rifle/shotgun checks used by abilities. Existing ownership, learned-source, migration and duplicate-effect protections stay intact.
- Core remains unchanged.
- Preserve existing behavior when Integrations is absent or no override exists. No unrelated compatibility roadmap work is resumed.
- Native Verse UI follows existing dark/gold mod windows where practical, readable at 1024x768 with scrolling, native tooltips on every control. English and Russian plus all currently bundled Integrations languages must have real translations for new keys.

## Verification and delivery

TDD for matching/override, live/preview formula parity and immutable baseline; settings/Scribe including missing mods; catalog filtering/search; classic/beta already-equipped transitions and no compounding. Preserve failed test evidence and distinguish fixture failures. Focused packets during implementation, then one complete final regression gate for the completed block before repository DLL updates. One graphical acceptance game maximum, shared guard and muted isolated profile; defer if user game is open. Inspect screenshots once directly for this native UI (not a document visual-judge deliverable).

Version only affected packages once at delivery with Set-RWoMReleaseVersion.ps1 and -Check; back up installed targets under artifacts/backups and verify SHA-256 against tested builds. Local installation authorized by workspace policy; commit, push, publication and external comments are not authorized. Track scope/results on Trello card https://trello.com/c/1zbZrSAy . Detailed output belongs in artifacts/weapon-specialization-settings/; reusable helpers in scripts/.
