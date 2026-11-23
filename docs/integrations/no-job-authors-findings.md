# No Job Authors / Arcane Forge — 2026-11-13

User-confirmed provider: Workshop 2009825774, package `Doug.NoJobAuthors`. Local 1.6 DLL is inspected and tested in isolated RimWorld 1.7.5005. Trello: https://trello.com/c/FFGSv4qh . Evidence lives in `D:/golang/RWoM/artifacts/no-job-authors/`.

## Reproduction

- `native-baseline-without-integration`: real Elephant Spear recipe starts normally and consumes work/mana; interrupted unfinished item has a null exposed Creator and cannot resume even for its original worker. Expected failure reproduced.
- `native-baseline-with-integration`: existing shipped Integrations 1.7.2.7 already restores the legacy sharing gate. Same item resumes, survives native save/load and completes once (0 -> 1 spear), with retained work and no new ingredients supplied. FINISHED / exit 0.
- This distinction matters: asking a reporter to enable matching RWoM Integrations is a valid immediate workaround. The primary symptom does not prove the installed integration itself fails.
- Provider decompilation confirms `NJA_Features.ShouldUseSharedAuthoring(RecipeDef)` is the actual policy used by its Creator and BoundWorker patches. Its optional quality exclusion cannot be represented by a global mod-present boolean.
- Initial other-worker fixtures were invalid: ending the first worker's job automatically scheduled another job and retained reservations. They correctly failed reservation checks. The fixture now ends work without scheduling a replacement before attempting transfer; failed evidence is retained.
- `native-baseline-policy-released`: after correcting that fixture, the old integration demonstrably bypassed the provider's quality exclusion. This is the red baseline for the new per-recipe adapter.

## Candidate changes

Content exposes a neutral per-recipe unfinished-work capability, default false. Integrations opts in only with the active package and loaded provider, forwarding its live policy (older providers without per-recipe settings share all recipes). Bound and unbound magical-work paths use that policy. Unbound shared searches retain reservation checks. Shared authorship no longer bypasses the magic circle's required participant selection.

Matching Content and Integrations are required. No vendor files, save schemas, recipe prices, work amounts, mana costs, quality generation or ingredient consumption are changed. Smithing's unfinished candidate is not activated by this delivery.

## Verification / delivery

Focused initial build/regression passed 8/8. `native-candidate-policy` and final-build `native-delivery-policy` passed shared and excluded ownership (bound and unbound search), selected-worker restrictions, low mana, forbidden items, reservations, actual work by a second mage, saved ingredient identities/counts and consumption, retained progress and exactly one completion. The baseline policy test fails on the old build and passes on the candidate. Final full regression passed **2861/2861**, exit 0 (`full.log`), including the new absent-provider capability check. `native-delivery-absent` passed normal forge work/save/load/completion without No Job Authors. `native-delivery-legacy` resumed the same unfinished item from the old release's native save and completed exactly one product with retained progress. All delivery probes FINISHED / exit 0.

Installed **Content 1.7.2.4 / Integrations 1.7.2.8**, Core unchanged at 1.7.2.0. Seven files backed up and hash-verified; `artifacts/no-job-authors/install.json` and `artifacts/backups/no-job-authors-20261113-005057/`. The installer initially stopped before copying due to an incorrectly positional log-check argument; corrected to an explicit LiteralPath and rerun successfully. No commit, push or Workshop publication. User saves and vendor files untouched. Native scope is normal Elephant Spear crafting; no separate Replicate or exhaustive recipe matrix is claimed.

Provider DLL tested: `1.6/Assemblies/NoJobAuthors.dll`, SHA256 `FCA57D1937010FCFB70354729B4FFB79299B39CB19C86F34D11B76FE8F4AF335`.

Final candidate Content SHA256: `48933DFEF7CBCED687127AC000C7F6F5026BB211DF0AAA53574D87D48CE4F403`; Integrations: `4D1B158C6CE4F708C7F23236986CE368434EAF1B2825993EF28B962E9FED33C3`.
