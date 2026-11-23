# Grimoire editor implementation plan

Approved scope: character-editor-grimoire-design.md and user goal of 2026-11-13.

1. Neutral Content read model: class/branch, rank, magic/might level and distinct learned ability-family count. Never initialize data while reading. Add focused tests for classless, hybrid, duplicate rank definitions and passive ownership.
2. Content editing service and draft: hold a pawn-specific edit snapshot; validate ownership/version before commit; reject dead/transforming/gene-owned class changes through existing contracts. Explicit admin actions must preserve scroll ownership and never emit gameplay achievements. Reuse EditorClassChange for class selection and existing knowledge/rank synchronization for skills. Test cancel, stale draft, same/cross-domain transfer, resource limits, runtime refresh and save/load before UI.
3. Detailed Content window: reuse main-grimoire graphics, searchable skill cards, class/progression and XP/points sections, tooltips, explicit apply/cancel and reset consequences. Bind to pawn shown in header. No mutations from draw or selection preview. Dev gizmo uses the identical window and is absent without Dev mode.
4. CE integration summary: guarded reflection patch of DrawTraits, retain the host trait scroller with reserved space, read CE-selected pawn each draw. Show summary and one open button. Verify no collisions with trait controls, skill column or many-trait lists.
5. Native acceptance: RU/EN screenshots, prelanding/colony, small/normal resolution, selection switching, classless/mage/might/hybrid, edits and cancel, duplicate passive checks, save/load, CE-absent Dev gizmo. Use shared graphical slot and muted isolated profile.
6. Whole-block regression, versioning, backed-up hash-verified installation, changelog and Trello evidence. User screenshots requested for feedback; do not conflate passing native assertions with user visual acceptance. No commits or publication authorized.

Avoid treating a simple field write as sufficient for advancement, passive removal or supernatural transformations. Review each state owner and runtime refresh contract before exposing its edit.
