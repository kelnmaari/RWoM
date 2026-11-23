# Achievement transaction inventory

Reviewed 2026-11-12 against `RimWorldOfMagic/RimWorldOfMagic/ClassProgression` calls to `TryAdvanceAfterTrial`, `TryAddFoundation` and `ChooseMartialFoundation`. This is a source audit, not a claim that every class was played through.

| Path | Foundation | Mastery / ascension |
| --- | --- | --- |
| Mage profiles | `ClassInitiation.CompleteBook` | `CompleteBook` / `ClassAscension.Complete` |
| Gladiator | `JobDriver_GladiatorInitiation.Complete` | `GladiatorMastery.Choose` / `GladiatorAscension.Choose` |
| Blade | shared martial book transaction | `BladeMastery.Claim` / `BladeAscension.Choose` |
| Ranger | shared martial book transaction | `RangerMastery.Claim` / `RangerAscension.Choose` |
| Sniper | shared martial book transaction | `SniperMastery.Claim` / `SniperAscension.Choose` |
| Apothecary, Death Knight, Faceless, Monk, Psionic, Shadow Walker | shared martial book transaction | each `*MartialPath.Claim` |
| Commander | shared martial book transaction | instance `CommanderMartialPath.Claim` |
| Super Soldier | shared martial book transaction | `SuperSoldierMartialPath.Advance` |
| Wanderer | `ClassEnrollment.ChooseWanderer` | `WandererLessons.Read` (also nested under `CompleteBook`) |

The 21 installed class hooks cover these transaction boundaries. Foundation-to-adept-only operations (`BladeCareer`, `RangerCareer`, `GladiatorDefense`, `SniperSurvey`) are deliberately unhooked: there is no adept achievement. Shared paths may also emit no achievement for their adept transition.

Generated foundations, `LegacyClassConversion`, `LegacyMartialConversion`, editor grants and direct state storage are excluded. Shadow Walker's legacy dual-path import is not a gameplay foundation event. Only exact stage transitions 0→1, 2→3 and 3→4 qualify; an imported advanced stage does not itself award anything.

Native evidence currently covers mage book/ascension transactions, hybrid Wanderer nested book delivery, paid Spirit ritual, and ordinary versus magical ship departure. Native martial verification is tracked separately in CHANGELOG.md. Readiness seeded by a probe does not verify the underlying trial activities.
