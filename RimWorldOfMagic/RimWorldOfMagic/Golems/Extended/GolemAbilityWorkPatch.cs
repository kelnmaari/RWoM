using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic.Golems.Extended
{
    // Golem work types marked abilityWork run only through the golem's ability work giver; drop their vanilla givers
    // from the golem's cached giver lists. Runs only when the lists are rebuilt (priority changes), not per tick.
    public static class GolemAbilityWorkPatch
    {
        private static readonly AccessTools.FieldRef<Pawn_WorkSettings, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_WorkSettings, Pawn>("pawn");
        private static readonly AccessTools.FieldRef<Pawn_WorkSettings, List<WorkGiver>> normalRef =
            AccessTools.FieldRefAccess<Pawn_WorkSettings, List<WorkGiver>>("workGiversInOrderNormal");
        private static readonly AccessTools.FieldRef<Pawn_WorkSettings, List<WorkGiver>> emergRef =
            AccessTools.FieldRefAccess<Pawn_WorkSettings, List<WorkGiver>>("workGiversInOrderEmerg");

        public static void CacheWorkGivers_Postfix(Pawn_WorkSettings __instance)
        {
            try
            {
                if (!(pawnRef(__instance) is TMPawnGolem pg)) return;
                TM_GolemDef def = pg.Golem?.Golem?.golemDef ?? pg.GolemDef;
                if (def?.golemWorkTypes == null || def.golemWorkTypes.Count == 0) return;
                GolemAbilityWork.RemoveNonAbilityGivers(def, normalRef(__instance));
                GolemAbilityWork.RemoveNonAbilityGivers(def, emergRef(__instance));
                GolemWorkRules.RemoveBlockedGivers(def, normalRef(__instance));
                GolemWorkRules.RemoveBlockedGivers(def, emergRef(__instance));
            }
            catch (Exception e)
            {
                GolemLog.ErrorOnce("ability-work-givers", "Could not filter golem ability work givers; the golem keeps its normal work givers.", e);
            }
        }
    }
}
