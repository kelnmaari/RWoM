using System;
using System.Collections.Generic;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic.Golems.Extended
{
    // On a TM_GolemUpgradeDef: the listed work types stay off until this upgrade (or another upgrade unlocking them) is installed.
    // Unlike requiresUpgrade, the golemWorkTypes entry can keep another upgrade (e.g. skill enhancement) for its skill bonus.
    public class GolemWorkUnlockExtension : DefModExtension
    {
        public List<WorkTypeDef> workTypes;
    }

    public static class GolemWorkUnlock
    {
        // Hook at the end of TMPawnGolem.SetGolemWorkPrioritiesAndSkills, after RoM sets the work priorities
        public static void Apply(Pawn golem, TM_GolemDef def, List<TM_GolemUpgrade> ups)
        {
            if (golem?.workSettings == null || def?.upgrades == null) return;
            try
            {
                for (int i = 0; i < def.upgrades.Count; i++)
                {
                    GolemWorkUnlockExtension ext = def.upgrades[i]?.GetModExtension<GolemWorkUnlockExtension>();
                    if (ext?.workTypes == null || Installed(ups, def.upgrades[i])) continue;
                    for (int j = 0; j < ext.workTypes.Count; j++)
                        if (ext.workTypes[j] != null && !UnlockedByAny(def.upgrades, ups, ext.workTypes[j])) golem.workSettings.SetPriority(ext.workTypes[j], 0);
                }
            }
            catch (Exception e) { GolemLog.ErrorOnce("work-unlock", "Golem upgrade work unlock could not be applied.", e); }
        }

        // Several upgrades may unlock the same work type (e.g. different tools): one installed is enough
        public static bool UnlockedByAny(List<TM_GolemUpgradeDef> upgrades, List<TM_GolemUpgrade> ups, WorkTypeDef work)
        {
            if (upgrades == null || work == null) return false;
            for (int i = 0; i < upgrades.Count; i++)
            {
                List<WorkTypeDef> unlocks = upgrades[i]?.GetModExtension<GolemWorkUnlockExtension>()?.workTypes;
                if (unlocks != null && unlocks.Contains(work) && Installed(ups, upgrades[i])) return true;
            }
            return false;
        }

        private static bool Installed(List<TM_GolemUpgrade> ups, TM_GolemUpgradeDef ud)
        {
            if (ups == null) return false;
            for (int i = 0; i < ups.Count; i++)
                if (ups[i]?.golemUpgradeDef == ud && ups[i].currentLevel > 0) return true;
            return false;
        }
    }
}
