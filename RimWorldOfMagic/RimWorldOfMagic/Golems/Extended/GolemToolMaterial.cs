using System;
using System.Collections.Generic;
using RimWorld;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic.Golems.Extended
{
    // On a tool RecipeDef: the material the tool is made of. A variant recipe names the upgrade's own recipe in baseRecipe;
    // installing it counts as that upgrade. skillBonus is added to the tool's skills (GolemUpgradeGroupExtension.toolSkills).
    public class GolemToolMaterialExtension : DefModExtension
    {
        public RecipeDef baseRecipe;
        public int skillBonus;
    }

    public static class GolemToolMaterial
    {
        // Variant recipe -> the upgrade's recipe; every other recipe is returned unchanged
        public static RecipeDef Resolve(RecipeDef rec)
        {
            RecipeDef b = rec?.GetModExtension<GolemToolMaterialExtension>()?.baseRecipe;
            return b ?? rec;
        }

        public static bool Matches(TM_GolemUpgradeDef ud, RecipeDef rec) => ud?.recipe != null && rec != null && ud.recipe == Resolve(rec);

        // Highest material bonus of an installed tool that works with this skill
        public static int Bonus(List<TM_GolemUpgrade> ups, SkillDef skill)
        {
            if (ups == null || skill == null) return 0;
            int bonus = 0;
            try
            {
                for (int i = 0; i < ups.Count; i++)
                {
                    TM_GolemUpgrade u = ups[i];
                    if (u?.golemUpgradeDef == null || u.currentLevel <= 0) continue;
                    List<SkillDef> skills = u.golemUpgradeDef.GetModExtension<GolemUpgradeGroupExtension>()?.toolSkills;
                    if (skills == null || !skills.Contains(skill)) continue;
                    RecipeDef made = u.materialRecipe ?? u.golemUpgradeDef.recipe;
                    GolemToolMaterialExtension m = made?.GetModExtension<GolemToolMaterialExtension>();
                    if (m != null && m.skillBonus > bonus) bonus = m.skillBonus;
                }
            }
            catch (Exception e) { GolemLog.ErrorOnce("tool-material", "Golem tool material bonus could not be read.", e); }
            return bonus;
        }

        // Lowest toolSkillMax of an installed tool that works with this skill (20 if none)
        public static int Max(List<TM_GolemUpgrade> ups, SkillDef skill)
        {
            int max = 20;
            if (ups == null || skill == null) return max;
            for (int i = 0; i < ups.Count; i++)
            {
                TM_GolemUpgrade u = ups[i];
                if (u?.golemUpgradeDef == null || u.currentLevel <= 0) continue;
                GolemUpgradeGroupExtension g = u.golemUpgradeDef.GetModExtension<GolemUpgradeGroupExtension>();
                if (g?.toolSkills == null || !g.toolSkills.Contains(skill)) continue;
                if (g.toolSkillMax < max) max = g.toolSkillMax;
            }
            return max;
        }
    }
}
