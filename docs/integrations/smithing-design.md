# Smithing integration contract

Target: installed Smithing Framework 0.2.0, evaluated on RimWorld 1.7. The integration extends the provider's existing equipment workflow; it does not replace its transactions, rank rules, minigame or rendering.

## Existing equipment

Review automatically imported models whose output belongs to the main RWoM package, is weapon/apparel, has a real crafting recipe and preserves native behavior. Enable both `nativeSmithing` and `supportsRefinement`. Preserve the original output definition, components, verbs, graphics, costs and research. Unrelated equipment and temporary technomancer copies are excluded.

The provider already has a second rank path for native equipment: `EnemyEquipmentRefinement.Rank` reads a native model's actual crafting rank as well as enemy ranks. Despite that class name, this path also serves player-made native equipment. Its melee/projectile/armour patches apply the remaining bonus once. Use this path rather than writing another damage multiplier or replacing RWoM verbs. Its rules currently give 2% damage/armour per rank, and its own configured penetration capstone. Rank limits, research, skills, fees and failure risks stay with Smithing.

The earlier investigation inspected only `CombatContact` and `StatPart_CreationProfile`; their native-behavior early returns were insufficient to establish that native ranking was impossible. The later native rank path above corrects that preliminary inference.

## Ownership and payments

- New charged-staff creation must pass its source `SpellItemRecipeRequirement` for the actual crafter, including after knowledge removal. Null-worker previews remain available.
- Refit and refinement mutate the original item. They retain charge count, cooldown, enchantments, quality and condition. They do not recharge a staff or copy its remaining charges into a newly crafted item.
- Technomancer copies are excluded from import, target selection and ordinary pending-order gates. Do not cancel escrow or interfere with already committed recovery.
- Leave payment, failed-refinement destruction and retry handling with the provider. Acceptance must exercise normal worker jobs and saved pending orders, not its developer instant-craft helpers.

## Materials and possible additional parts

Existing source recipes continue to consume magicyte and their other exact ingredients. The provider already imports eligible resources into material profiles, so a duplicate magicyte resource or second payment system is unnecessary.

New modular staff geometry is a separate content extension, not required to repair the existing-equipment workflows. A suitable later design is an ornamental socket/binding/charm profile on existing staff artwork. It must preserve spell family and charges, use distinct stable part IDs, price each added part explicitly, retain previously saved part choices, and receive texture/assembled-preview acceptance before installation. No such new part artwork or extra spell-power system is claimed in this release.

## Delivery gate

Required evidence: native knowledge admission/revocation; positive and negative proxy/foreign-item boundaries; real creation/refit payment and state retention; native melee, projectile and armour ranks without double scaling; successful and destructive refinement through save/load; absence of provider; final full regression and hash-verified installation. Detailed evidence is recorded in `smithing-findings.md`.

After this delivery the user requested a pause. Discord live-profile checking is deferred; 1.6 backport/legacy-tabs was cancelled and archived. Biotech Spirit remains unstarted.
