using UnityEngine;
using Verse;

namespace TorannMagic.ModOptions
{
    // Settings Hub cards for the golem roster, golem balance, Golemancer brands and start (values in ExtendedSettings),
    // plus the spell bar rows drawn under the collapsible spell bar switch.
    public static partial class SettingsHubDrawer
    {
        private static readonly Color RestartNoteColor = new Color(1f, 0.88f, 0.35f);

        private static void XCheck(string key, string label, string tip, ref bool value, float x, float w, ref float y, string q, bool disabled = false)
            => DrawCheckbox(key, label, key + "Desc", ref value, x, w, ref y, q, disabled, tip);

        private static float XSlider(string key, string label, string tip, string shown, float cur, float min, float max,
            string left, string right, float roundTo, float x, float w, ref float y, string q)
            => DrawSlider(key, label, shown, key + "Desc", cur, min, max, left, right, roundTo, x, w, ref y, q, tip);

        private static string Pct(float v) => v.ToStringPercent();

        // Yellow note line under rows that only apply after a restart (same look as the Class Progression note)
        private static void DrawNoteLine(string key, string fallback, float x, float w, ref float y)
        {
            string note = Tr(key, fallback);
            GUI.color = RestartNoteColor;
            Text.Font = GameFont.Tiny;
            float h = Mathf.Max(18f, Text.CalcHeight(note, w - 18f));
            Widgets.Label(new Rect(x + 14f, y - 3f, w - 18f, h), note);
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            y += h;
        }

        private static void DrawRestartNoteIfDrawn(float rowsTop, float x, float w, ref float y)
        {
            if (y > rowsTop + 0.5f)
                DrawNoteLine("TM_Ext_RestartNote", "Note: restart the game after changing this.", x, w, ref y);
        }

        // World & Events tab, right after "Golems & Colonist Bar"
        private static void DrawExtendedGolemCards(Settings s, float w, ref float y, string q)
        {
            ExtendedSettings e = s.extended ?? (s.extended = new ExtendedSettings());

            if (string.IsNullOrEmpty(q))
            {
                float btnW = Mathf.Min(220f, (w - 16f) / 3f);
                if (Widgets.ButtonText(new Rect(2f, y, btnW, 26f), Tr("TM_Ext_AllOn", "Enable All Golems")))
                    SetAllGolems(e, true);
                if (Widgets.ButtonText(new Rect(8f + btnW, y, btnW, 26f), Tr("TM_Ext_AllOff", "Disable All Golems")))
                    SetAllGolems(e, false);
                if (Widgets.ButtonText(new Rect(14f + btnW * 2f, y, btnW, 26f), Tr("TM_Ext_Reset", "Reset Golem Options")))
                    ResetGolemOptions(s);
                y += 30f;
                DrawNoteLine("TM_Ext_ResetNote", "Note: Reset also restores options that need a restart; restart the game afterwards.", 0f, w, ref y);
                y += 4f;
                e = s.extended;
            }

            DrawCard("evt_golem_roster", "TM_Ext_SubNewGolems", "Golem Roster & Workstations",
                "TM_Ext_SubNewGolemsHint", "Which golems, golem upgrades and golem buildings can be made.",
                w, ref y, q, (float x, float iw, ref float cy) =>
            {
                XCheck("TM_Ext_GhostGolem", "Ghost golem", "Off: the ghost workstation recipe and its upgrade bills are hidden.", ref e.ghostGolem, x, iw, ref cy, q);
                XCheck("TM_Ext_MagicSphere", "Magic sphere", "Off: the magic sphere workstation recipe and its attunement and upgrade bills are hidden.", ref e.magicSphere, x, iw, ref cy, q);
                XCheck("TM_Ext_WardSphere", "Ward sphere", "Off: the ward sphere workstation recipe and its upgrade bills are hidden.", ref e.wardSphere, x, iw, ref cy, q);
                XCheck("TM_Ext_ManaSphere", "Mana sphere", "Off: the mana sphere workstation recipe and its upgrade bills are hidden.", ref e.manaSphere, x, iw, ref cy, q);
                XCheck("TM_Ext_CrabHauler", "Crab hauler", "Off: the crab hauler workstation recipe and its upgrade bills are hidden.", ref e.crabHauler, x, iw, ref cy, q);
                XCheck("TM_Ext_CrabCarapaces", "Crab carapaces: carrier, wing runes, mana well", "Off: these crab upgrade bills are hidden. The pylon carapace stays.", ref e.crabCarapaces, x, iw, ref cy, q, !e.crabHauler);
                XCheck("TM_Ext_BoneGolem", "Bone golem", "Off: the bone golem bill and its upgrade bills are hidden. Its research stays in the tree.", ref e.boneGolem, x, iw, ref cy, q);
                XCheck("TM_Ext_WoodGolemAxe", "Wood golem tools (axe, pickaxe, shovel or multi-tool)", "Off: the woodcutter's axe, pickaxe, shovel and multi-tool upgrade bills are hidden.", ref e.woodGolemAxe, x, iw, ref cy, q);
                XCheck("TM_Ext_GolemEnchanting", "Gem enchanting of golems", "Off: the \"enchant golem\" order is hidden. Enchantments already applied stay.", ref e.golemEnchanting, x, iw, ref cy, q);
                XCheck("TM_Ext_ManaConcentrator", "Mana concentrator", "Off: the mana concentrator is hidden in the build menu. Built ones keep working.", ref e.manaConcentrator, x, iw, ref cy, q);
                float mechaTop = cy;
                DrawCheckbox("TM_MechaGolemMedievalResearch", "Medieval mecha golem", "TM_MechaGolemMedievalResearchDesc",
                    ref s.mechaGolemMedievalResearch, x, iw, ref cy, q);
                DrawRestartNoteIfDrawn(mechaTop, x, iw, ref cy);
            });

            DrawCard("evt_golem_labor", "TM_Ext_SubGolemBehavior", "Golem Labor & Rest",
                "TM_Ext_SubGolemBehaviorHint", "Golem work types, resting when idle and waking for caravans.",
                w, ref y, q, (float x, float iw, ref float cy) =>
            {
                float laborTop = cy;
                XCheck("TM_Ext_GolemExtraLabor", "Stone and Maharal golems mine, haul and do basic work; flesh golems haul and do basic work", "Off: these golems get no Mining, Hauling or BasicWorker work types after the next restart. Golems pick up the change when they next wake.", ref e.golemExtraLabor, x, iw, ref cy, q);
                XCheck("TM_Ext_FleshGolemMining", "Flesh golems also mine, at mining skill 2", "On: flesh golems get the Mining work type at skill 2 after the next restart. Needs the golem labor setting above.", ref e.fleshGolemMining, x, iw, ref cy, q, !e.golemExtraLabor);
                DrawRestartNoteIfDrawn(laborTop, x, iw, ref cy);
                XCheck("TM_Ext_GolemRestIdleDefault", "Support golems start with \"rest when idle\" on", "Off: new ghosts and spheres keep RoM's normal settings. The button still works on each golem.", ref e.golemRestIdleDefault, x, iw, ref cy, q);
                e.golemIdleSeconds = XSlider("TM_Ext_GolemIdleSeconds", "Idle time before a golem rests:", "How long a golem with \"rest when idle\" waits with nothing to do before it goes dormant.",
                    e.golemIdleSeconds.ToString("0") + " s", e.golemIdleSeconds, 5f, 60f, "5 s", "60 s", 1f, x, iw, ref cy, q);
                XCheck("TM_Ext_GolemCaravanWake", "Wake dormant golems when forming a caravan", "Off: dormant golems are not woken when the caravan window opens. The warning about dormant golems stays.", ref e.golemCaravanWake, x, iw, ref cy, q);
            });

            DrawCard("evt_golem_combat", "TM_Ext_SubGolemCombat", "Golem Combat & Enchanting",
                "TM_Ext_SubGolemCombatHint", "Golem parry, counterattacks and gem enchantment strength.",
                w, ref y, q, (float x, float iw, ref float cy) =>
            {
                e.stoneParryChance = XSlider("TM_Ext_StoneParryChance", "Golem parry chance:", "Chance that a golem with melee attacks parries a melee hit from the front. 0 turns parry off.",
                    Pct(e.stoneParryChance), e.stoneParryChance, 0f, 0.75f, "0%", "75%", 0.01f, x, iw, ref cy, q);
                if (e.stoneParryChance > 0f)
                {
                    e.stoneParryReduction = XSlider("TM_Ext_StoneParryReduction", "Damage blocked by a parry:", "How much of a parried hit's damage is blocked.",
                        Pct(e.stoneParryReduction), e.stoneParryReduction, 0f, 1f, "0%", "100%", 0.05f, x, iw, ref cy, q);
                    e.stoneCounterChance = XSlider("TM_Ext_StoneCounterChance", "Counterattack chance after a parry:", "Chance that a golem strikes back after a parry.",
                        Pct(e.stoneCounterChance), e.stoneCounterChance, 0f, 1f, "0%", "100%", 0.05f, x, iw, ref cy, q);
                }
                e.enchantStrength = XSlider("TM_Ext_EnchantStrength", "Gem enchanting strength:", "Scales every gem enchantment effect on golems. 1 = as designed.",
                    "x" + e.enchantStrength.ToString("0.0#"), e.enchantStrength, 0f, 2f, "0", "2", 0.05f, x, iw, ref cy, q);
            });

            DrawCard("evt_golem_energy", "TM_Ext_SubGolemEnergy", "Golem Energy, Concentrators & Hauling",
                "TM_Ext_SubGolemEnergyHint", "Golem energy bar, energy cores, mana concentrators and crab hauler capacity.",
                w, ref y, q, (float x, float iw, ref float cy) =>
            {
                XCheck("TM_Ext_GolemEnergyGizmo", "Show the golem energy bar", "Off: the energy bar button on golems is hidden.", ref e.golemEnergyGizmo, x, iw, ref cy, q);
                e.energyCoreRegen = XSlider("TM_Ext_EnergyCoreRegen", "Energy core recharge multiplier:", "Recharge speed of a golem with an energy core installed.",
                    "x" + e.energyCoreRegen.ToString("0.#"), e.energyCoreRegen, 1f, 20f, "x1", "x20", 0.5f, x, iw, ref cy, q);
                e.energyCoreCapacity = XSlider("TM_Ext_EnergyCoreCapacity", "Energy core capacity multiplier:", "Stored energy of a golem with an energy core installed.",
                    "x" + e.energyCoreCapacity.ToString("0.#"), e.energyCoreCapacity, 1f, 5f, "x1", "x5", 0.1f, x, iw, ref cy, q);
                e.concentratorBonus = XSlider("TM_Ext_ConcentratorBonus", "Mana concentrator recharge bonus:", "Extra workstation recharge from each active mana concentrator.",
                    "+" + Pct(e.concentratorBonus), e.concentratorBonus, 0f, 2f, "0%", "200%", 0.05f, x, iw, ref cy, q);
                e.concentratorMaxPerMap = Mathf.RoundToInt(XSlider("TM_Ext_ConcentratorMax", "Active mana concentrators per map:", "Only this many concentrators count on one map; the oldest stay active.",
                    e.concentratorMaxPerMap.ToString(), e.concentratorMaxPerMap, 1f, 5f, "1", "5", 1f, x, iw, ref cy, q));
                e.crabCaravanCapacity = XSlider("TM_Ext_CrabCapacity", "Crab hauler caravan capacity:", "How much a crab hauler carries in a caravan. A crab with the pylon carapace carries nothing.",
                    e.crabCaravanCapacity.ToString("0") + " kg", e.crabCaravanCapacity, 100f, 1000f, "100", "1000", 10f, x, iw, ref cy, q);
            });

            DrawCard("evt_golem_brands", "TM_Ext_SubBrands", "Golemancer Brands",
                "TM_Ext_SubBrandsHint", "Melee and Arcane Brand strength and caps, battle branding and brand upkeep.",
                w, ref y, q, (float x, float iw, ref float cy) =>
            {
                XCheck("TM_Ext_MeleeBrand", "Melee Brand", "Off: the scroll can't be made, the brand can't be cast, and brands already placed give no bonus.", ref e.meleeBrand, x, iw, ref cy, q);
                if (e.meleeBrand)
                {
                    e.meleeBrandStrength = XSlider("TM_Ext_MeleeBrandStrength", "Melee Brand strength:", "Scales the bonus: brander's Melee skill x 1% x (2 + Branding level).",
                        "x" + e.meleeBrandStrength.ToString("0.0#"), e.meleeBrandStrength, 0f, 3f, "0", "3", 0.05f, x, iw, ref cy, q);
                    e.meleeBrandHitCap = XSlider("TM_Ext_MeleeBrandHitCap", "Melee Brand hit chance cap:", "Highest melee hit chance bonus Melee Brand can give.",
                        Pct(e.meleeBrandHitCap), e.meleeBrandHitCap, 0f, 1f, "0%", "100%", 0.05f, x, iw, ref cy, q);
                    e.meleeBrandDodgeCap = XSlider("TM_Ext_MeleeBrandDodgeCap", "Melee Brand dodge chance cap:", "Highest melee dodge chance bonus Melee Brand can give.",
                        Pct(e.meleeBrandDodgeCap), e.meleeBrandDodgeCap, 0f, 1f, "0%", "100%", 0.05f, x, iw, ref cy, q);
                    if (MeleeBrandHasOtherStats())   // e.g. Vanilla Melee Modes parry/counter, added by RWOM-Integrations
                        e.meleeBrandOtherCap = XSlider("TM_Ext_MeleeBrandOtherCap", "Melee Brand cap for other stats (parry, counter):", "Cap for stats other mods add to Melee Brand, such as Vanilla Melee Modes parry and counter.",
                            Pct(e.meleeBrandOtherCap), e.meleeBrandOtherCap, 0f, 1f, "0%", "100%", 0.05f, x, iw, ref cy, q);
                }
                XCheck("TM_Ext_ArcaneBrand", "Arcane Brand", "Off: the scroll can't be made, the brand can't be cast, and brands already placed give no bonus.", ref e.arcaneBrand, x, iw, ref cy, q);
                if (e.arcaneBrand)
                {
                    e.arcaneBrandStrength = XSlider("TM_Ext_ArcaneBrandStrength", "Arcane Brand strength:", "Scales the bonus: brander's Intellectual skill x 1% x (2 + Branding level).",
                        "x" + e.arcaneBrandStrength.ToString("0.0#"), e.arcaneBrandStrength, 0f, 3f, "0", "3", 0.05f, x, iw, ref cy, q);
                    e.arcaneBrandCap = XSlider("TM_Ext_ArcaneBrandCap", "Arcane Brand cap:", "Highest arcane damage (and golem spell power) bonus Arcane Brand can give.",
                        "+" + Pct(e.arcaneBrandCap), e.arcaneBrandCap, 0.1f, 2f, "10%", "200%", 0.05f, x, iw, ref cy, q);
                }
                XCheck("TM_Ext_BattleBranding", "Battle branding", "Off: no battle branding button, and drafted branders don't brand allies on their own.", ref e.battleBranding, x, iw, ref cy, q);
                XCheck("TM_Ext_BattleBrandingDefaultOn", "Battle branding starts on for new branders", "On: a colonist who knows a brand gets battle branding switched on once. You can still turn it off per pawn.", ref e.battleBrandingDefaultOn, x, iw, ref cy, q, !e.battleBranding);
                if (e.battleBranding)
                {
                    e.brandManaReserve = XSlider("TM_Ext_BrandManaReserve", "Mana battle branding keeps in reserve:", "Battle branding stops casting below this much mana.",
                        Pct(e.brandManaReserve), e.brandManaReserve, 0f, 0.8f, "0%", "80%", 0.01f, x, iw, ref cy, q);
                }
                e.brandMinRegen = XSlider("TM_Ext_BrandMinRegen", "Lowest mana regen a new brand may leave:", "A new brand link is refused if the brander's mana regen would drop below this. 0 turns the guard off.",
                    Pct(e.brandMinRegen), e.brandMinRegen, 0f, 0.5f, "0%", "50%", 0.01f, x, iw, ref cy, q);
                XCheck("TM_Ext_BrandRegenGuardManual", "Also apply the mana regen guard to manual brand casts", "Off: the guard only stops battle branding.", ref e.brandRegenGuardManual, x, iw, ref cy, q, e.brandMinRegen <= 0f);
                XCheck("TM_Ext_BrandAutoDispel", "Dispel brands when brander and target are apart", "Off: brands stay when brander and target are on different maps.", ref e.brandAutoDispel, x, iw, ref cy, q);
                if (e.brandAutoDispel)
                {
                    e.brandAutoDispelHours = XSlider("TM_Ext_BrandAutoDispelHours", "Dispel after being apart for:", "In-game hours apart before a brand is dispelled.",
                        e.brandAutoDispelHours.ToString("0.#") + " h", e.brandAutoDispelHours, 0.5f, 24f, "0.5 h", "24 h", 0.5f, x, iw, ref cy, q);
                }
                XCheck("TM_Ext_BrandMagicUse", "A live brand counts as magic use (precepts)", "Off: placed brands don't satisfy the magic use precepts.", ref e.brandMagicUse, x, iw, ref cy, q);
            });

            DrawCard("evt_golem_start", "TM_Ext_SubStart", "Golemancer Start",
                "TM_Ext_SubStartHint", "The Exiled Golemancer scenario and the Arcane Aristocracy ideoligion.",
                w, ref y, q, (float x, float iw, ref float cy) =>
            {
                float scenarioTop = cy;
                XCheck("TM_Ext_ExiledGolemancer", "Exiled Golemancer scenario", "Off: the scenario is not listed when you start a new game. Games started with it still load.", ref e.exiledGolemancerScenario, x, iw, ref cy, q);
                DrawRestartNoteIfDrawn(scenarioTop, x, iw, ref cy);
                XCheck("TM_Ext_AristocracyAutoPick", "Exiled Golemancer starts with an Arcane Aristocracy ideoligion", "Off: the Exiled Golemancer start keeps the ideoligion you chose. Needs the Ideology DLC.", ref e.arcaneAristocracyAutoPick, x, iw, ref cy, q, !e.exiledGolemancerScenario);
                float aiTop = cy;
                XCheck("TM_Ext_AristocracyForAI", "Random ideoligions may use Arcane Aristocracy", "Off: generated ideoligions (other factions, random player ideoligions) never pick the meme. You can still choose it yourself. Needs the Ideology DLC.", ref e.arcaneAristocracyForAI, x, iw, ref cy, q);
                DrawRestartNoteIfDrawn(aiTop, x, iw, ref cy);
            });
        }

        // Visuals & UI tab, "HUD, Icons & Windows": rows under the collapsible spell bar switch
        private static void DrawSpellBarRows(Settings s, float x, float iw, ref float cy, string q)
        {
            if (!s.enableCollapsibleSpellBar) return;
            ExtendedSettings e = s.extended ?? (s.extended = new ExtendedSettings());
            e.spellBarRecent = Mathf.RoundToInt(XSlider("TM_Ext_SpellBarRecent", "Recent spells kept visible:", "How many recently cast spells stay visible while the bar is collapsed.",
                e.spellBarRecent.ToString(), e.spellBarRecent, 1f, 8f, "1", "8", 1f, x, iw, ref cy, q));
            XCheck("TM_Ext_SpellBarStartExpanded", "Spell bar starts expanded", "On: each pawn's spell bar starts expanded the first time. The button still switches it.", ref e.spellBarStartExpanded, x, iw, ref cy, q);
        }

        private static bool MeleeBrandHasOtherStats()
        {
            var ext = DefDatabase<HediffDef>.GetNamedSilentFail("TM_MeleeBrandHD")?.GetModExtension<Golems.Extended.MeleeBrandExtension>();
            return ext?.stats != null && ext.stats.Count > 2;
        }

        private static void SetAllGolems(ExtendedSettings e, bool on)
        {
            e.ghostGolem = e.magicSphere = e.wardSphere = e.manaSphere = e.crabHauler = e.crabCarapaces = on;
            e.boneGolem = e.golemEnchanting = e.woodGolemAxe = e.manaConcentrator = on;
        }

        // Resets every option on the golem and Golemancer cards; the spell bar rows (Visuals & UI) keep their values
        private static void ResetGolemOptions(Settings s)
        {
            ExtendedSettings old = s.extended;
            ExtendedSettings fresh = new ExtendedSettings();
            if (old != null)
            {
                fresh.spellBarRecent = old.spellBarRecent;
                fresh.spellBarStartExpanded = old.spellBarStartExpanded;
            }
            s.extended = fresh;
            s.mechaGolemMedievalResearch = false;
        }
    }
}
