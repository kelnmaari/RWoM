#if RW17
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    // Defense identity only: the real DamageInfo and its owned authorization never change.
    internal static class FireDefenseFactors
    {
        internal static bool IsOwned(DamageDef damage)
        {
            return damage != null &&
                (ReferenceEquals(damage, DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireboltDamage")) ||
                 ReferenceEquals(damage, DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireballDamage")) ||
                 ReferenceEquals(damage, DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireclawDamage")) ||
                 ReferenceEquals(damage, DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeCrownDamage")) ||
                 ReferenceEquals(damage, DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeEmberWritBurn")));
        }

        internal static float ForSource(List<DamageFactor> factors, DamageDef damage)
        {
            float exact = 1f, flame = 1f;
            bool hasExact = false;
            if (factors == null) return 1f;
            for (int i = 0; i < factors.Count; i++)
            {
                DamageFactor entry = factors[i];
                if (entry.damageDef == damage)
                {
                    hasExact = true;
                    exact *= entry.factor;
                }
                else if (DamageDefOf.Flame != null && entry.damageDef == DamageDefOf.Flame)
                    flame *= entry.factor;
            }
            // Presence is separate from value: explicit zero and one are overrides too.
            return hasExact ? exact : flame;
        }
    }

    [HarmonyPatch(typeof(Pawn_GeneTracker), nameof(Pawn_GeneTracker.FactorForDamage))]
    internal static class FireDefenseGeneQueryPatch
    {
        internal static bool Prefix(Pawn_GeneTracker __instance, DamageInfo dinfo, ref float __result)
        {
            if (!FireDefenseFactors.IsOwned(dinfo.Def) || !ModLister.BiotechInstalled || __instance.GenesListForReading.NullOrEmpty())
                return true;
            float factor = 1f;
            List<Gene> genes = __instance.GenesListForReading;
            for (int i = 0; i < genes.Count; i++)
                if (genes[i].Active)
                    factor *= FireDefenseFactors.ForSource(genes[i].def.damageFactors, dinfo.Def);
            __result = factor;
            // Only these owned queries bypass native exact-Def caches. Ordinary postfixes still run.
            return false;
        }
    }

    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.FactorForDamage))]
    internal static class FireDefenseHediffQueryPatch
    {
        internal static bool Prefix(HediffSet __instance, DamageInfo dinfo, ref float __result)
        {
            if (!FireDefenseFactors.IsOwned(dinfo.Def) || __instance.hediffs.NullOrEmpty())
                return true;
            float factor = 1f;
            for (int i = 0; i < __instance.hediffs.Count; i++)
            {
                HediffStage stage = __instance.hediffs[i].CurStage;
                if (stage != null)
                    factor *= FireDefenseFactors.ForSource(stage.damageFactors, dinfo.Def);
            }
            __result = factor;
            return false;
        }
    }
}
#endif
