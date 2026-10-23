# Reforge foundation: live acceptance checks

Status: pending live execution. This increment implements startup/save boundaries, progression/tree/registration models and internal effect/paid-cast prototypes. It does not ship playable redesigned careers, active progression providers, conversion transactions, pilot ultimates or Multiplayer Reforge support. An internal effect passing headless tests does not make it available through the game's ability panel.

Use disposable copies of saves. Do not overwrite a player's source colony. Keep a Classic save from before this increment and a fresh test world for each mode.

## Immutable startup

1. Start without an existing Reforge preference: active mode is Classic.
2. Select Reforge for next startup. The active label remains Classic and restart guidance appears. Existing abilities, XP and Flesh Development retain their current behavior.
3. Save the test colony. Its profile records Classic despite the pending Reforge request.
4. Return to the main menu and reload: active mode remains Classic.
5. Fully exit the executable, restart, and confirm the active mode is Reforge if Multiplayer is absent.
6. Change the requested mode back to Classic. Reforge remains active until another full restart.

## Save compatibility

1. In Classic, load the markerless legacy copy: ordinary legacy loading succeeds.
2. In Reforge, attempt that same copy: refusal explains that conversion is unavailable and Classic restart is required. The source file's SHA256 remains unchanged.
3. Create and save a fresh Reforge test world. Reload it in the same process: matching profile loads without extra rewards or altered progress.
4. Restart in Classic and attempt the Reforge save: refuse before unloading the currently running disposable colony.
5. Test both the main-menu load list and loading while playing another disposable colony. On refusal, no world/map/component initialization or replacement should run.
6. On copies only, alter the profile schema, mode or policy to unsupported values, remove required marker fields, or duplicate the marker. Each explicit invalid marker is refused rather than treated as a legacy save.
7. Confirm a matching Classic save written by this build still loads normally. Do not interpret profile matching as proof of compatibility after removing content mods or DLC.

## Addons, UI and language

1. With Kure installed, confirm ordinary Classic class targeting, books and XP still work. No Kure career receives Reforge ranks.
2. With Multiplayer enabled, a Reforge request leaves active mode Classic and shows the unsupported-mode reason. The pending request remains visible. This is not certification of an MP session.
3. Inspect all seven settings localizations for clipping, missing keys, active/requested distinction and readable explanations at minimum UI size.
4. Confirm settings scrolling still reaches the existing last option; no overlapping rows.
5. Confirm Flesh Development remains available and unchanged in Classic.

Record game version, mod list, active/requested modes, source/output save hashes and observed results. Headless policy/Scribe tests do not replace these checks.
