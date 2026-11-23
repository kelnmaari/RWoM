# Weapon specialization settings implementation plan

> **For agentic workers:** Execute the approved design task-by-task with RED–GREEN tests, preserving all unrelated working-tree changes. No commits are authorized.

**Goal:** Search and configure weapon specialization compatibility and preview exact shared enhancement formulas from RWoM Integrations settings.

**Architecture:** Integrations stores per-defName enum overrides and patches a default-Auto Content seam. Content's existing profile and Integrations preview call one pure formula implementation. A catalog/view-model separates native UI from search/filter and definition-only preview.

**Tech stack:** C# net10.0, RimWorld 1.7 Verse UI/Scribe, Harmony, existing regression runner.

**Spec:** docs/integrations/weapon-specialization-design.md (user-approved conversation 2026-11-13).

## Global constraints

- Core unchanged; Content has no dependency on Integrations.
- XML not rewritten; no ability/rank grants, no preview item creation/equipment/payment/random state.
- Auto preserves existing behavior, including literal `*`; explicit category/Disabled wins consistently.
- All isolated outputs in D:/golang/RWoM/artifacts/weapon-specialization-settings/; helpers in scripts/.
- Focused checks during work; full suite only at completed block/delivery gate.
- At most one graphical process; shared guard + muted isolated profile, never stop the user's game.
- Full gate precedes repository DLL changes; release helper + Check, backup and installed SHA verification.
- No commits/push/Workshop publication or external comments.

## Task 1: Authoritative Content seam and formulas

Files: new ClassProgression/SuperSoldierWeapons.cs; modify ClassProgression/SuperSoldierWeaponProfile.cs and TM_Calc.cs; new tests/WeaponSpecializationCoreTests.cs; register Cases in tests/Program.cs.

Interface: enum SuperSoldierWeaponCategory { Auto, Disabled, Pistol, Rifle, Shotgun }; public static SuperSoldierWeapons.CategoryOverride(ThingDef) default Auto with NoInlining; Matches(ThingDef,string); StatFactor(string,int,StatDef); Enhance(VerbProperties,string,int) returns an independent shallow clone; MaxPowerRank(string).

- [ ] Write reflection-based failing tests against installed Content for absent seam and behavioral contracts, self-initialize DefOf rather than relying on predecessor tests.
- [ ] Register Cases; run supported tests/run-regression-tests.ps1 -ModAssembly v1.7/Assemblies/TorannMagic.dll -Filter WeaponSpecializationCore -ArtifactsDir ../artifacts/weapon-specialization-settings/core-red and retain expected missing-feature RED.
- [ ] Implement default matching with literal wildcard and exclusive overrides; keep live owner/learned gates and baseline immutability. Shared stat and verb formulas preserve current coefficients/rounding.
- [ ] Add explicit overrides before legacy TM_Calc pistol/rifle/shotgun shortcuts; Auto keeps original logic.
- [ ] Run focused current-source build/tests externally, including classic already-equipped transitions and a representative shared profile packet. Preserve evidence.

## Task 2: Integrations settings/model/browser

Files: IntegrationSettings.cs; new WeaponSpecializationSettings.cs, WeaponSpecializationCatalog.cs, WeaponSpecializationPreview.cs and Window_WeaponSpecialization.cs; new WeaponSpecializationIntegrationTests.cs; languages under existing Integrations language roots.

Consumes Content public interface above. Overrides persist keyed by defName; Harmony postfix returns configured value without touching XML. Catalog exposes safe ranged candidates, mod identities, search/filter; preview returns baseline/enhanced/delta rows from authoritative formulas.

- [ ] Write failing tests for settings roundtrip, absent mod retention, reset and normalization, override live matching, search/filter, unsupported/disabled/rank-zero/rounding explanations and definition immutability. Use reflection to run RED before new types exist.
- [ ] Implement settings/model and normalization; never delete absent-mod entries on load. Auto resets remove the dictionary entry. Flush ModSettings on real UI changes without overwriting user settings during tests.
- [ ] Build native window with search + mod filter, scrollable list/details, category/reset controls, school/Power/verb selectors and clear conditional forecast. Add tooltips and complete translations.
- [ ] Make settings entry independent of Gizmo Finder availability and preserve existing Finder settings. Keep controls single-column, wide and readable.
- [ ] Run focused settings/catalog/preview and shared Content tests, then representative forward/reverse packets to expose state leaks. Repair the correction batch with focused runs.

## Task 3: Native acceptance and final gate

Files: reusable scripts/Run-WeaponSpecializationCheck.ps1 and task-specific acceptance probe under scripts/; evidence only in task artifacts.

- [ ] Use existing isolated bootstrap template; stage candidate Content/Integrations/translations without touching installed files. Launcher must use Enter-GraphicalTestSlot.ps1 and Set-GraphicalTestMute.ps1.
- [ ] Native settings entry without Gizmo Finder, EN/RU at 1024x768 and larger screen, search/filter/selection/override and reset controls, scrolling and tooltips. Capture/read screenshots and fix clipping.
- [ ] Native classic/beta original weapon enhancement/disable/reset plus immutable Def baseline, repeated reads and save/settings reload. Clearly separate programmatic native UI calls from physical click/manual acceptance.
- [ ] Run full supported regression to task final-gate directory with exact candidate. Do not aggregate filtered runs into a full green claim. Preserve exclusions/failures explicitly.

## Task 4: Version and verified local delivery

Files: docs/releases/versions.json, affected About files, Integrations README/docs changelog, repository DLLs only after final gate; scripts/Install-WeaponSpecializationRelease.ps1.

- [ ] Advance Content and Integrations final revision once independently; Core unchanged. Run Set-RWoMReleaseVersion.ps1 -Check.
- [ ] Inspect every installed target and back up before replacement. Install the tested candidate DLLs, metadata and translations; verify all SHA-256 values. Do not install other unverified files from the dirty tree.
- [ ] Write task REPORT.md/installation-manifest.json, update Trello description with actual checks and remaining manual acceptance. Do not mark unfinished acceptance complete.
