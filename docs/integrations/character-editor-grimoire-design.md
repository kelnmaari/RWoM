# Character Editor: embedded RWoM summary and detailed editor

User-approved layout and explicit implementation goal, 2026-11-13. Release: Content 1.7.2.6 and Integrations 1.7.2.12. Verification and installation evidence: artifacts/ce-grimoire-editor/REPORT.md in the workspace.

## Entry point

Put a compact RWoM block immediately below Character Editor's trait list. Show the currently selected pawn's class/branch, progression rank when present, level and learned-skill count. Show magic and might levels separately for hybrid pawns. Count distinct learned ability families, not runtime buttons or individual rank definitions; include passives, exclude duplicate and unlearned entries.

One button: “Открыть редактор гримуара” / “Open grimoire editor”. A classless pawn still has the block, with “No class” and zero learned skills, so the editor remains discoverable before class assignment. Do not open extra windows automatically when CE starts.

The summary follows CE's selected pawn. An opened detailed editor is bound to the pawn named in its header; do not silently retarget unsaved edits if CE selection changes. Works before landing and in an established colony.

## Detailed window

Use the main grimoire's TMIsekaiUI panels, gold headings, blue corner borders and actual spell icons. Every editable field and skill has a tooltip explaining its meaning, range and reset consequences. A development-only gizmo opens the same editor for the selected pawn when Prefs.DevMode is enabled; never enable god mode implicitly. The development gizmo is independent of whether CE is installed.

Keep all detailed controls out of the embedded summary. Use searchable, scrolling sections for class/progression, XP/levels/points, learned spells and techniques, individual upgrades, resources and cooldowns. Present changes before applying them; cancel leaves the pawn unchanged. Normal and advanced controls must make bypasses of progression requirements explicit.

Preserve the already approved policy: classic class changes reset XP and upgrades; beta same-domain changes retain XP/level with reset upgrades; another domain starts from zero. Preserve separately learned scroll ownership. No duplicate ability families, passive effects, resource payments or rewards from editor operations. Spirit/lich transformations need dedicated supported actions, not arbitrary trait/state writes. Do not globally enable developer/god mode to make the editor work.

## Implementation boundaries and acceptance plan

1. Integrations owns the CE layout hook and selection lookup. The inspected installed CE draws traits in `CEditor+EditorUI+BlockBio.DrawTraits(int x, int y, int h)`, allocating the remaining column height to the trait scroller. Reserve bounded space below that scroller; do not overlay long trait lists or adjacent skill controls. Validate the method signature before patching.
2. Content owns neutral read-only summaries and explicit editing transactions over its class/ability state. Reuse existing class/knowledge contracts; never alter progression while drawing the summary.
3. Detailed editor UI uses those transactions with a per-pawn draft, validation and cancellation. Reuse grimoire terminology and labels, but keep editor permissions separate from ordinary gameplay.
4. Focused tests: read-only rendering data, family counts, pending-edit cancellation, resets/XP credit, knowledge and runtime consistency, duplicate edits, unsupported transformations, save/load. Verify optional CE absence.
5. Native UI: inspect Russian and English, short/long trait lists, classless/mage/warrior/hybrid pawns, selected-pawn changes, prelanding and colony contexts, and smaller window sizes. Use one guarded muted graphical process. Show final screenshots to the user.
6. Run the full regression gate once the editor block is complete; back up and hash-verify installation. Update package versions only for delivered components. No commit/push/publication without authorization.

