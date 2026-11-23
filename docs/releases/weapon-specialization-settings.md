# Weapon specialization settings and Classic Super Soldier correction

Installed locally on 2026-11-13: **Content 1.7.2.20 / Integrations 1.7.2.14**. Core stays **1.7.2.0**. Final unfiltered regression: **3002 passed, 0 failed**, with 23 existing quarantine exclusions separately recorded. Exact tested binary pair passed native acceptance; nine files backed up, installed and SHA-256 verified. Backup: `artifacts/backups/weapon-specialization-20261113-225353/`. No commit, push or Workshop publication.

## English

- Add a weapon compatibility browser to RWoM Integrations settings: search by weapon name, internal ID or mod, filter by mod, and set Auto, Disabled, Pistol, Rifle or Shotgun without editing XML.
- Add a definition-based specialization preview using the same Power formulas as real enhancement, with baseline/enhanced/difference, rounding explanations and explicit unknown forecasts for custom attack mechanics.
- Keep missing-mod overrides and provide selected/all reset. Active Multiplayer sessions allow preview but lock category changes; peers must match settings before starting.
- Fix Classic Super Soldier startup skipping its original-weapon enhancement patches while no longer creating legacy weapon copies. Keep unrelated beta hooks disabled.
- Correct equipped-weapon infocard range/warmup presentation without changing shared weapon definitions. Keep dynamic specialization stats out of the native permanent immutable-stat cache so cooldown and other bonuses follow equipment, rank and settings changes.

## Русский

- В настройки RWoM Integrations добавлен каталог совместимости оружия: поиск по названию, внутреннему имени и моду, фильтр мода, выбор «Авто», запрета или пистолетной/винтовочной/дробовой категории без правки XML.
- Добавлен предпросмотр специализации по тем же формулам Power, что используются в игре: базовое значение, усиленное и разница, объяснение округления и честный неизвестный результат для нестандартной механики стрельбы.
- Настройки отсутствующих оружейных модов сохраняются; доступны сброс выбранного и всех переопределений. Во время MP-сессии предпросмотр доступен, изменение категорий заблокировано; до запуска настройки участников должны совпадать.
- Исправлено отсутствие обработчиков бонусов исходного оружия Super Soldier при запуске классической прогрессии. Остальные beta-механики не включаются.
- Исправлено отображение дальности/подготовки экипированного оружия в инфокарточке без изменения общих определений. Динамические характеристики специализации исключены из постоянного ванильного кэша, чтобы задержка атаки и другие бонусы пересчитывались при смене оружия, ранга и настроек.

No commit, push or Workshop publication authorized/performed. Implementation, automated checks, native acceptance and local installation are separate gates; see artifacts/weapon-specialization-settings/PROGRESS.md.
