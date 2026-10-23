# Flesh Development icon previews

Open `index.html` to view all 11 approved icons at 64/32 px; click an icon for its original PNG.

Runtime copies are in `Textures/UI/FleshDevelopment`. This local preview directory retains the generated originals and gallery. Style references were the existing `consumecorpse.png`, `raiseundead.png` and `stoneskin.png`; subsequent icons used the first Devour icon as a shared style reference. Existing artwork was not overwritten.

1. Devour Flesh
2. Restore Flesh
3. Empower Flesh
4. Harden Skin
5. Feast of Flesh
6. Mobile Flesh
7. Mighty Flesh
8. Industrious Flesh
9. Flesh Capacity
10. Flesh Development grimoire
11. Stop Feast command

`manifest.json` records image dimensions and SHA256 hashes. The gallery only displays source images at different sizes. Actual in-game appearance still requires a live check. Current skill descriptions are in `Languages/English/Keyed/TM_FleshDevelopment.xml`; the live checklist is `tests/smoke-tests/flesh-development.md`.
