# Integration backlog delivery plan

Started 2026-11-12. User authorization: work through the Trello Integration & Compatibility list in stages, from simpler integrations to harder ones, maintaining a separate changelog. No commit/push authorization is implied.

Source of scope: the ten open cards and their latest comments, read on 2026-11-12. Existing Character Editor work is a preceding release, not part of this backlog's completed count.

## Sequence and acceptance

1. **Discord Presence** (#47): optional research-based status text using the vendor's XML mechanism. Respect private mode, mod-text disabling and higher-priority threat/world-map messages. Check actual vendor loading, English/Russian text and absent target; no independent Discord sender. Successful ritual event announcements remain a later extension rather than a claim of this first packet.
2. **Distinct Need Bars: Animated** (#102): inspect base and animation extension contracts; define styles/low-resource behavior for RWoM needs, with accurate thresholds and no resource changes. Check absent/base-only/base+animated, zero/full/max changes and actual UI. Do not invent dangerous-low semantics for needs that accumulate power.
3. **Jewelry** (#1): explicit gem alternatives for appropriate recipes and all three circle-material benefit paths. Jade behavior retained; ordinary stone excluded. Check payment, saved buildings, target absence and each accepted material.
4. **Vanilla Achievements Expanded** (#5): define a small coherent milestone set, report committed events exactly once, respect interrupted/retried actions and save/load. No fabricated retroactive rewards.
5. **Simple Sidearms** (#53): review current extracted adapter and installed fork; verify ordinary/conjured weapons, expiry, memory, save/load and body swaps. Fix demonstrated faults rather than duplicate existing support.
6. **MUGB Goblin** (#52): retrieve report and reproduce minimally; compare ordinary and goblin pawns, genes, class needs and saves. A passing narrow scenario does not close an unexplained report.
7. **Colony Manager Redux** (#49): inspect current package and existing production jobs before adding missing resource-management behavior. Normal bills own crafting/payment; reserve and map-transfer behavior must remain correct.
8. **Smithing Framework** (#28): verify 1.7 package first; design staff/material support around actual refit/refinement lifecycle, retained charges/enchantments and save/load.
9. **Biotech Spirit xenotype** (#70): separate gameplay block; settle genome/soul ownership, inheritance/extraction and migration before changes. Preserve no-DLC behavior.
10. **1.6 backport and legacy tabs** (#27): two deliverables, separate 1.6 runtime/build and shared progression ownership in alternate UI. Requires real 1.6 acceptance; 1.7 binaries are not a backport.

## Gates

Each packet: inspect current source/vendor, implement, focused checks, native checks where behavior warrants them, final regression before changed DLL delivery, version only affected packages, backup and verify installed files. Update the relevant Trello description with evidence and remaining work. No comments or unrelated status edits. Unavailable targets become documented dependencies while independent work continues.

Full task completion requires every card to have its requested outcome verified, or an explicit user-approved scope decision. Research notes alone are not implementation. Keep the goal active while work remains.

Jewelry delivered: 44 recipes including Arcane Inspiration, native circle/payment/old-bill/save acceptance, final full 2852/2852, installed Content 1.7.2.2 and Integrations 1.7.2.4. Evidence: jewelry-final-full.log, jewelry-native-delivery.log, jewelry-install.json under artifacts/integrations-roadmap/. Next: Vanilla Achievements Expanded.

## Current packet

Smithing delivered 2026-11-13 as Integrations 1.7.2.9: full 2862/2862, native production-startup ranks/knowledge/boundaries, exact paid creation, refinement success/failure and provider absence, four installed files with backup/hash verification. See `smithing-design.md` and `smithing-findings.md`. User-requested stop point reached: pause the integration goal now. Remaining development is Biotech Spirit; Discord live-profile checking is deferred; 1.6 backport/legacy tabs cancelled and archived. No other integration should start without the user's resumption.

User steering 2026-11-13: finish and install Smithing, then pause the integration goal. Do not start Biotech Spirit afterward. Discord live-profile acceptance is deferred by the user. The user cancelled the 1.6 backport/legacy-tabs card (#27); it was archived, not completed. The historical ten-card scope below is superseded by this explicit cancellation.

Urgent user-priority interruption, 2026-11-13: No Job Authors / Arcane Forge (#129) delivered as Content 1.7.2.4 and Integrations 1.7.2.8. Reproduced missing-integration failure and old per-recipe quality-policy bypass; full 2861/2861 plus native policy/absence/legacy-save checks passed, seven files installed with backup/hash verification. See `no-job-authors-findings.md`. Smithing's installed 1.6 package has since passed initial native admission/refit/paid-creation checks, but the candidate is inactive pending its remaining acceptance; resume that packet next. The older packet snapshots below are historical.

2026-11-13 update: Colony Manager Redux (#49) delivered as Integrations 1.7.2.7 / Content 1.7.2.3. Full 2860/2860 plus installed-Sidearms 3/3; native actual crafting/payment, new/legacy mining saves, optional-provider absence and two-map gravship transfer helpers passed. 23 files backed up and verified. Next: Smithing Framework (#28); current Workshop page still lists 1.6, package absent locally, local package/path requested. Biotech Spirit and 1.6 backport/legacy UI remain after that. Discord live-profile acceptance remains open.

Delivery status 2026-11-12: Discord Presence, Distinct Need Bars / Animated, Jewelry and Vanilla Achievements Expanded installed. Discord live-profile visual feedback remains outstanding; no live profile message was sent. Achievements delivered in Integrations 1.7.2.5: 21 focused checks, full 2860/2860, final native transaction/save/two-map/36-class packet, English/Russian UI and provider absence verified. Seven installed files backed up and hash-verified; details in CHANGELOG.md. Simple Sidearms (#53) delivered in Integrations 1.7.2.6: full 2861/2861, native weapon switching/techno-copy dismissal/save-load/Faceless body ownership, backed up and hash-verified. MUGB Goblin (#52) verified without a new patch: original dismissal report and 12 class/xenotype cases across two native loads; intentional empty-class recovery confirmed. Next packet: Colony Manager Redux (#49).

Discord Presence: vendor 1.7 DLL decompiled locally. PresenceTextDef supports requiredResearch and InGame context; the host bypasses mod text in private mode, gates it on showModTexts, and uses priority 40 for world map / 80 for threats. Implementing priorities 10/11/12 and state-only text avoids overriding those messages. Evidence: artifacts/integrations-roadmap/discord/.

Distinct Need Bars preflight and resolution: both base and Animated use their 1.6 folder on 1.7. The base patches `Need.DrawOnGUI`; RWoM's mana, stamina and spirit overrides needed a scoped adapter. Delivered adapter retains RWoM's capacity-dependent threshold calculations. Decompilation: artifacts/integrations-roadmap/need-bars/ and need-bars-animated/. Native loader compatibility was established in game rather than inferred from raw headless assembly loading.
