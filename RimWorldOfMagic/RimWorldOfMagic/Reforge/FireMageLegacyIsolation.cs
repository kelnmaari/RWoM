#if RW17
using System.Collections.Generic;
using System.Reflection;
using AbilityUser;
using HarmonyLib;
using Verse;

namespace TorannMagic.Reforge
{
    [HarmonyPatch(typeof(CompAbilityUser), nameof(CompAbilityUser.AddPawnAbility))]
    internal static class FireMageLegacyGrantPatch
    {
        static bool Prefix(CompAbilityUser __instance, AbilityDef abilityDef)
            => !(__instance is CompAbilityUserMagic magic) || !(abilityDef is TMAbilityDef) || !ProductionCareers.BlocksClassic(magic.Pawn);
    }
    [HarmonyPatch(typeof(CompAbilityUser), nameof(CompAbilityUser.CompGetGizmosExtra))]
    internal static class FireMageLegacyGizmosPatch
    {
        static bool Prefix(CompAbilityUser __instance, ref IEnumerable<Gizmo> __result)
        {
            if (!(__instance is CompAbilityUserMagic magic) || !ProductionCareers.BlocksClassic(magic.Pawn)) return true;
            __result = new Gizmo[0]; return false;
        }
    }
    [HarmonyPatch]
    internal static class FireMageLegacyStudyPatch
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach(var type in new[]{typeof(CompUseEffect_LearnSpell),typeof(CompUseEffect_LearnSkill),typeof(CompUseEffect_LearnMagic),typeof(CompUseEffect_LearnMight)})
                yield return AccessTools.DeclaredMethod(type,"DoEffect",new[]{typeof(Pawn)});
        }
        static bool Prefix(Pawn user) => !ProductionCareers.BlocksClassic(user);
    }
}
#endif
