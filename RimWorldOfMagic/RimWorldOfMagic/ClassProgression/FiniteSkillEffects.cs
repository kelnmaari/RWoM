using System;
using System.Linq;
using AbilityUser;
using HarmonyLib;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class FiniteSkillEffects
    {
        internal static float Factor(Pawn owner, string ability, int line, float step)
            => 1f + step * FiniteSkillTrees.Rank(owner, ability, line);

        internal static bool AllowsActivationExperience(Pawn pawn, Pawn body, TMAbilityDef def)
        {
            if (!ClassIdentity.TryGetState(pawn, out _)) return true;
            if (def.defName == "TM_SpellMending")
            {
                var target = body?.CurJob?.targetA.Pawn;
                var weapon = target?.equipment?.Primary;
                return (weapon != null && weapon.HitPoints < weapon.MaxHitPoints)
                    || target?.apparel?.WornApparel?.Any(a => a.HitPoints < a.MaxHitPoints) == true;
            }
            return def.defName is not ("TM_ChargeBattery" or "TM_SiphonMana" or "TM_DryGround" or "TM_WetGround");
        }

        internal static float Warmup(Pawn pawn, string id)
        {
            switch (id)
            {
                case "TM_AwarenessBrand":
                case "TM_EmotionBrand":
                case "TM_FitnessBrand":
                case "TM_ProtectionBrand":
                case "TM_SiphonBrand":
                case "TM_VitalityBrand":
                    return Factor(pawn, id, 1, -.03f);
                case "TM_AlterStorm":
                case "TM_MagicWardrobe":
                case "TM_MechaniteReprogramming":
                    return Factor(pawn, id, 0, -.05f);
                case "TM_Buckshot":
                case "TM_CauterizeWound":
                case "TM_DryGround":
                case "TM_FadeEmotions":
                case "TM_FertileLands":
                case "TM_HerbalBliss":
                case "TM_HerbalClarity":
                case "TM_Legion":
                case "TM_LightSkipGlobal":
                case "TM_LightSkipMass":
                case "TM_Mk203GL":
                case "TM_NanoStimulant":
                case "TM_SpellMending":
                case "TM_Sunlight":
                case "TM_SuppressingFire":
                case "TM_TimeMark":
                case "TM_WetGround":
                case "TM_ApothecaryAntitoxin":
                case "TM_CommanderRally":
                case "TM_GladiatorManeuver":
                case "TM_MonkPalmSeal":
                case "TM_SuperSoldierFieldDressing":
                case "TM_SniperAimedShot":
                    return Factor(pawn, id, 1, -.05f);
                case "TM_Mimic": return Factor(pawn, "TM_FacelessEcho", 1, -.05f);
                default: return 1f;
            }
        }

        internal static float CastCost(Pawn pawn, string id)
        {
            switch (id)
            {
                case "TM_AlterStorm":
                case "TM_BlankMind":
                case "TM_EMP":
                case "TM_Flight":
                case "TM_HeatShield":
                case "TM_Ignite":
                case "TM_Invisibility":
                case "TM_MagicWardrobe":
                case "TM_ManaShield":
                case "TM_MechaniteReprogramming":
                case "TM_PistolWhip":
                case "TM_PommelStrike":
                case "TM_ShapeshiftDW":
                case "TM_SnapFreeze":
                case "TM_TempestStrike":
                case "TM_BladePassage":
                case "TM_BladeSevenSteps":
                case "TM_GladiatorSweep":
                case "TM_RangerBreakthrough":
                case "TM_SniperArmorFracture":
                case "TM_SniperSingleOpening":
                    return Factor(pawn, id, 1, -.04f);
                case "TM_GladiatorManeuver": return Factor(pawn, id, 0, -.04f);
                default: return 1f;
            }
        }
        internal static float Reserve(Pawn pawn, string id)
        {
            switch (id)
            {
                case "TM_Blur":
                case "TM_EnchantedAura":
                case "TM_FightersFocus":
                case "TM_GearRepair":
                case "TM_HeavyBlow":
                case "TM_InnerHealing":
                    return Factor(pawn, id, 1, -.05f);
                default: return 1f;
            }
        }
        internal static float Range(Pawn pawn, string id)
        {
            switch (id)
            {
                case "TM_ChargeBattery":
                case "TM_LightningTrap":
                case "TM_PowerNode":
                case "TM_SiphonMana":
                case "TM_TeachMagic":
                case "TM_TeachMight":
                case "TM_ThrowingKnife":
                case "TM_TransferMana":
                    return FiniteSkillTrees.Rank(pawn, id, 1);
                case "TM_BreachingCharge": return .5f * FiniteSkillTrees.Rank(pawn, id, 1);

                case "TM_Flight":
                case "TM_Legion":
                case "TM_Sunlight":
                    return FiniteSkillTrees.Rank(pawn, id, 0);
                default: return 0f;
            }
        }
        internal static System.Collections.Generic.List<IntVec3> Area(IntVec3 center, float radius, Map map, int extra, Func<IntVec3, bool> valid)
        {
            var result = new System.Collections.Generic.List<IntVec3>();
            int ordinary = GenRadial.NumCellsInRadius(radius);
            int count = extra == 0 ? ordinary : GenRadial.NumCellsInRadius(radius + 1f);
            for (int i = 0; i < count; i++)
            {
                var cell = center + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map) || !valid(cell)) continue;
                result.Add(cell);
                if (i >= ordinary && --extra == 0) break;
            }
            return result;
        }
        internal static float Transfer(float removed, float baseline, int rank)
        {
            removed = Math.Max(0f, removed);
            float delivered = Math.Max(0f, Math.Min(removed, baseline));
            return delivered + (removed - delivered) * (.05f * rank);
        }
    }

    [HarmonyPatch(typeof(PawnAbility), nameof(PawnAbility.Verb), MethodType.Getter)]
    internal static class FiniteSkillRangePatch
    {
        private sealed class Adjustment { internal VerbProperties Original, Adjusted; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Verb, Adjustment> Adjustments = new();
        internal static void Postfix(PawnAbility __instance, Verb_UseAbility __result)
        {
            if (!(__instance.Def is TMAbilityDef def) || __result?.verbProps == null) return;
            float bonus = FiniteSkillEffects.Range(__instance.Pawn, def.defName);
            if (!Adjustments.TryGetValue(__result, out var adjustment))
            {
                if (bonus == 0f) return;
                adjustment = Adjustments.GetOrCreateValue(__result);
            }
            if (!ReferenceEquals(__result.verbProps, adjustment.Adjusted))
            {
                adjustment.Original = __result.verbProps;
                adjustment.Adjusted = adjustment.Original.MemberwiseClone();
            }
            if (bonus == 0f)
            {
                __result.verbProps = adjustment.Original;
                Adjustments.Remove(__result);
                return;
            }
            adjustment.Adjusted.range = adjustment.Original.range + bonus;
            __result.verbProps = adjustment.Adjusted;
        }
    }
}
