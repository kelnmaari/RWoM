# Mod release versions

The release format is `gameMajor.gameMinor.modMajor.modRevision`, for example **1.7.2.0**. Dots are intentional; the game prefix and mod suffix are not separated by a hyphen.

- `1.7`: the target RimWorld release branch.
- `2`: the major mod release line. Increase for a deliberately announced major release or incompatible change; reset the final number to zero.
- `0`: the release revision. Increase for each shipped update in that line, including fixes, compatible features, translations or textures: `1.7.2.1`, `1.7.2.2`, etc.

This is a four-part project convention, not Semantic Versioning. A major number alone does not authorize incompatible save changes.

## Authoritative record

`versions.json` records the current version of each package and the release history. Each package's `About/About.xml` must have the corresponding `modVersion`. Content, Core and Integrations start at `1.7.2.0`; subsequent releases may advance independently. Change only packages included in the release. Treat multiple fixes delivered together as one revision, rather than increasing it for every edit or test build.

The initial numbering replaces inconsistent old metadata: Content `3.0`, Core unset, Integrations `0.1`. It is a numbering reset, not a gameplay downgrade. It does **not** mean the proposed Progression 2.0 system has been implemented.

The main package still supports RimWorld 1.6 through its existing folders. Its shared About file identifies the current 1.7-led package release; it cannot independently label the embedded 1.6 binaries. Do not remove `supportedVersions` entries or rewrite the archived 1.6 assembly merely to change this label. A separately maintained 1.6 release would use its own `1.6.<major>.<revision>` record and distribution.

## Release procedure

Core and Integrations have independent nested Git repositories. The parent also tracks their files as ordinary files, not submodules. Preserve this layout when preparing a release: commit affected child repositories first, record their commit IDs in `repositories.json`, then commit the parent snapshot. Verify all three working trees are clean and that the parent snapshot matches the child files. Do not replace these folders with gitlinks or delete their Git history as routine housekeeping. The workspace `AGENTS.md` also requires this sequence. Pushing remains a separate action.

1. Finish and verify the update; identify affected packages.
2. Run `D:/golang/RWoM/scripts/Set-RWoMReleaseVersion.ps1` with `-Version`, `-Component` and a short `-Note`. Example: `-Version 1.7.2.1 -Component content,integrations -Note 'Fix spell ownership and search integration'`.
3. Run the same helper with `-Check`. It verifies package IDs, the four-part format, game-branch support and exact version agreement.
4. Include the version in release notes and use the manifest to identify which packages changed. Back up installed About files before copying the updated metadata and verify hashes.
5. Commit/tag/push/publish only when separately authorized. Suggested release tags: `content-v1.7.2.1`, `core-v1.7.2.1`, `integrations-v1.7.2.1`, or one explicitly documented bundle tag.

AssemblyVersion, FileVersion, save-schema versions and API protocol versions are separate contracts. This metadata update does not change assembly identities or require a DLL rebuild. Never automatically replace save schema versions with the public release number.

Before public release, inspect the manifest and changelog together. A version identifies a package, not proof that every open bug is fixed or every planned feature is implemented.
