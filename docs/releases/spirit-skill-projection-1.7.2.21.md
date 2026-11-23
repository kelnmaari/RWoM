# Spirit skill projection — Content 1.7.2.21 / 1.7.2.22

Status: installed locally on 2026-11-14. Final unfiltered regression **3004 passed, 0 failed**, with the 23 pre-existing quarantine exclusions recorded separately. Core 1.7.2.0 and Integrations 1.7.2.14 unchanged. No commit, push or Workshop publication; manual acceptance is the user's.

## English

- While a spirit possesses a pawn, the body now uses the soul's ordinary vanilla skills — work speeds, work gating, passions, social checks and shooting accuracy follow the possessing soul.
- XP earned by the possessed body trains the soul's skills; the host's own skill records are never rewritten and return untouched when the possession ends.
- Already-possessed legacy saves gain this immediately on load: the projection reads the existing possession container and adds no save data, so no re-possession or migration is needed.
- Class ability rules are unchanged (the soul owns ranks, payment and cooldowns; a host's own ability keeps priority), and a body still admits only one spirit.
- Character-card skill display still shows the body's own records; gameplay values use the projection. Non-spawned souls, empty containers and stale states degrade safely to the body's own skills.

## Русский

- Пока дух вселён в пешку, тело использует обычные ванильные навыки души: скорость и доступность работ, страсти, проверки общения и точность стрельбы следуют вселившемуся духу.
- Опыт, заработанный телом во время вселения, тренирует навыки духа; собственные записи навыков носителя не изменяются и возвращаются без изменений после выхода духа.
- Старые сохранения с уже вселёнными духами получают это сразу при загрузке: проекция читает существующий контейнер одержимости и не добавляет новых сохраняемых данных — повторное вселение и миграция не требуются.
- Правила классовых способностей не изменились (ранги, оплата и перезарядки принадлежат духу; собственная способность носителя сохраняет приоритет), и одно тело по-прежнему принимает только одного духа.
- Карточка персонажа продолжает показывать собственные навыки тела; игровые значения используют проекцию. Отсутствие духа в контейнере и устаревшие состояния безопасно откатываются к навыкам тела.

Install SHA-256 (Content DLL): `51A4885339D963254D8918A5AB9DDA7DA2E8F858198A9A6964E963D1A9585D43`. Backup: `artifacts/backups/spirit-skill-projection-20261114-220555/`. Evidence: `artifacts/spirit-skill-projection/REPORT.md`.

## 1.7.2.22 — possession hediff tooltip

- The possession hediff's tooltip (health tab, hover) now lists the possessing spirit's ordinary skills — level, passion marker and a disabled marker — via a pure-read `CompTipStringExtra`; degraded states contribute nothing.
- New keyed strings `TM_SpiritPossessionSkills*` added to all seven bundled Content languages (EN, RU, CN, PT, PT-BR, ES, UK) under `v1.7/Languages/*/Keyed/TM_SpiritPossessionSkills.xml`.
- Final unfiltered regression **3006 passed, 0 failed** (23 pre-existing quarantine exclusions separately). Ten files installed with backup/SHA verification: `artifacts/backups/spirit-skill-tip-20261114-230542/`. No commit, push or Workshop publication.

Install SHA-256 (Content DLL 1.7.2.22): `71E70BB5DF2806E963307DEB2F92ED6C992A8C7CCB5870D1B396F29DEF0B4A5B`.

## 1.7.2.23 — ghost restriction lift

- While a spirit possesses a body, its ghost-form work restrictions (which made most skills read "0 (недоступен)") no longer govern the borrowed body: projected skills read and train normally, and the tooltip shows real levels. Free spirits outside a body keep their restrictions.
- The possession container now exposes a correct ParentHolder chain for held souls.
- Final unfiltered regression **3007 passed, 0 failed** (23 pre-existing quarantine exclusions separately). Three files installed with backup/SHA verification: `artifacts/backups/spirit-skill-ghost-20261114-234729/`. No commit, push or Workshop publication.

Install SHA-256 (Content DLL 1.7.2.23): `C99A3D35CCD30DB6D482BF4DBCB0F91601F3BBC871ACC86DBE569B6171CBD7BB`.

## 1.7.2.24 — possession gizmo restored after leaving a body

- A spirit leaving its body now regains its learned spell abilities immediately: the runtime abilities are restored from the soul's learned rows on exit (both the legacy and the new-system exit paths).
- Root cause of the report: runtime spell abilities are rebuilt on load only for base mage classes, which spirit-progression souls do not use — the freed spirit kept its learned rows but had no runtime abilities, so the possession gizmo vanished (AbilityAI still listed the spell).
- Final unfiltered regression **3009 passed, 0 failed** (23 pre-existing quarantine exclusions separately). Three files installed with backup/SHA verification: `artifacts/backups/spirit-exit-restore-20261115-032851/`. No commit, push or Workshop publication.

Install SHA-256 (Content DLL 1.7.2.24): `DFC278EDD071F0C4C5A7C015783804239EC579272967F33634C5E8E57C48207A`.
