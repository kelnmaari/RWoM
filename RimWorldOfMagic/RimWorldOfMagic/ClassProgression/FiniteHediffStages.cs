using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    // Base stages belong to definitions and are shared by every pawn. Cache a
    // private view per effect; severity changes select another original stage.
    [HarmonyPatch(typeof(Hediff), nameof(Hediff.CurStage), MethodType.Getter)]
    internal static class FiniteHediffStages
    {
        private sealed class View { internal HediffStage Source, Result; internal int A, B; }
        private static readonly ConditionalWeakTable<Hediff, View> Views = new();
        internal static Pawn StanceOwner(Hediff effect)
        {
            var stance = effect.TryGetComp<HediffComp_HostedStance>();
            return stance?.Projected == true ? stance.TrainingOwner?.Pawn : effect.pawn;
        }
        internal static void Postfix(Hediff __instance, ref HediffStage __result)
        {
            if (__result == null) return;
            string defName = __instance.def?.defName;
            // Shortest targeted defName is "TM_FitnessBrandHD" (17 chars).
            if (defName == null || defName.Length < 17 || defName[0] != 'T' || defName[1] != 'M' || defName[2] != '_')
                return;
            string skill = defName switch {
                "TM_HediffHeavyBlow" => "TM_HeavyBlow",
                "TM_HediffStrongBack" => "TM_StrongBack",
                "TM_HediffFightersFocus" => "TM_FightersFocus",
                "TM_HediffThickSkin" => "TM_ThickSkin",
                "TM_EnchantedAuraHD" => "TM_EnchantedAura",
                "TM_AwarenessBrandHD" => "TM_AwarenessBrand",
                "TM_FitnessBrandHD" => "TM_FitnessBrand",
                "TM_VitalityBrandHD" => "TM_VitalityBrand",
                _ => null
            };
            if (skill == null) return;
            var owner = skill == "TM_EnchantedAura" ? HediffComp_EnchanterAspect.Owner(__instance) :
                skill.EndsWith("Brand", System.StringComparison.Ordinal) ? __instance.TryGetComp<HediffComp_BrandingBase>()?.BranderPawn : StanceOwner(__instance);
            int a = FiniteSkillTrees.Rank(owner, skill, 0);
            int b = skill == "TM_StrongBack" || skill == "TM_ThickSkin" ? FiniteSkillTrees.Rank(owner, skill, 1) : 0;
            if (a == 0 && b == 0) return;
            var view = Views.GetOrCreateValue(__instance);
            if (view.Source != __result || view.A != a || view.B != b)
            {
                view.Source = __result;
                view.A = a;
                view.B = b;
                view.Result = Adjust(__result, skill, a, b);
            }
            __result = view.Result;
        }

        private static readonly System.Reflection.MethodInfo CloneMethod = AccessTools.Method(typeof(object), "MemberwiseClone");
        private static readonly System.Func<object, object> CloneDelegate =
            (System.Func<object, object>)System.Delegate.CreateDelegate(typeof(System.Func<object, object>), CloneMethod);
        private static T Copy<T>(T original) where T : class => (T)CloneDelegate(original);

        internal static HediffStage Adjust(HediffStage source, string skill, int a, int b)
        {
            var result = Copy(source);
            if (source.statOffsets != null)
            {
                result.statOffsets = new List<StatModifier>(source.statOffsets.Count);
                foreach (var previous in source.statOffsets)
                {
                    var entry = Copy(previous);
                    string stat = entry.stat?.defName;
                    if (skill == "TM_HeavyBlow" && stat == "MeleeWeapon_DamageMultiplier" ||
                        skill == "TM_FightersFocus" && stat == "PainShockThreshold" ||
                        skill == "TM_ThickSkin" && stat is "ArmorRating_Blunt" or "ArmorRating_Sharp" or "ArmorRating_Heat") entry.value += .01f * a;
                    if (skill == "TM_StrongBack" && stat == "CarryingCapacity") entry.value += 2f * a;
                    if (skill == "TM_ThickSkin" && stat == "ComfyTemperatureMin") entry.value -= b;
                    if (skill == "TM_ThickSkin" && stat == "ComfyTemperatureMax") entry.value += b;
                    if (skill == "TM_EnchantedAura" && stat is "SocialImpact" or "TradePriceImprovement" or "NegotiationAbility") entry.value *= 1f + .03f * a;
                    result.statOffsets.Add(entry);
                }
            }
            if (skill == "TM_StrongBack" && source.restFallFactor > 1f)
                result.restFallFactor = 1f + (source.restFallFactor - 1f) * (1f - .05f * b);
            if (skill is "TM_FitnessBrand" or "TM_AwarenessBrand" && source.capMods != null)
            {
                result.capMods = new List<PawnCapacityModifier>(source.capMods.Count);
                foreach (var previous in source.capMods)
                {
                    var entry = Copy(previous);
                    if (entry.offset > 0f) entry.offset *= 1f + .03f * a;
                    result.capMods.Add(entry);
                }
            }
            if (skill == "TM_VitalityBrand" && source.statFactors != null)
            {
                result.statFactors = new List<StatModifier>(source.statFactors.Count);
                foreach (var previous in source.statFactors)
                {
                    var entry = Copy(previous);
                    if (entry.value > 1f) entry.value = 1f + (entry.value - 1f) * (1f + .03f * a);
                    result.statFactors.Add(entry);
                }
            }
            return result;
        }
    }
}
