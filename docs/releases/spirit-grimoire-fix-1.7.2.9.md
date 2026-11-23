# Content 1.7.2.9 — spirit grimoire and hosted energy

## English
- Fixed the missing Grimoire button for classless spirits when resource gizmos are enabled.
- Fixed the spirit Grimoire tab when the ability-bar button is disabled.
- Spirits now slowly recover energy inside a host, including a reanimated corpse: 10 energy per game day before bonuses.
- The host displays and uses the original spirit's energy. Creating the display, saving/loading and leaving the body no longer create a separate balance or reset it.
- Recovery is capped at maximum energy and protected against duplicate updates.

## Русский
- Исправлена пропавшая кнопка гримуара у бесклассового духа при включённых панелях ресурсов.
- Исправлена вкладка гримуара духа при отключённой кнопке на панели способностей.
- Внутри носителя, включая оживлённый труп, дух постепенно восстанавливает энергию: 10 единиц в игровые сутки без учёта бонусов.
- Носитель показывает и использует запас исходного духа. Создание индикатора, сохранение/загрузка и выход из тела не создают отдельный запас и не сбрасывают его.
- Восстановление ограничено максимумом и защищено от повторного начисления.

Core and Integrations versions are unchanged by this release. Verification and installation evidence: `D:/golang/RWoM/artifacts/spirit-grimoire-fix/REPORT.md`.
