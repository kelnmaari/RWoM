using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.ClassProgression
{
    public sealed class CompPowerPlant_FiniteNode : CompPowerPlant
    {
        protected override float DesiredPowerOutput => base.DesiredPowerOutput * ((Building_TMPowerNode)parent).outputFactor;
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.MaxHitPoints), MethodType.Getter)]
    internal static class FiniteBarrierHealth
    {
        internal static void Postfix(Thing __instance, ref int __result)
        {
            if (__instance is Building_TMBarrier barrier) __result = Mathf.RoundToInt(__result * barrier.strength);
        }
    }

    public sealed class DamageWorker_BreachingCharge : DamageWorker_AddInjury
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            if (victim is Building && victim.def.destroyable && dinfo.Instigator is Pawn caster)
                dinfo.SetAmount(dinfo.Amount * FiniteSkillEffects.Factor(SuperSoldierMartialPath.Owner(caster) ?? caster, "TM_BreachingCharge", 0, .05f));
            return base.Apply(dinfo, victim);
        }
    }

    [HarmonyPatch(typeof(AbilityUser.Projectile_AbilityBase), nameof(AbilityUser.Projectile_AbilityBase.ApplyHediffsAndMentalStates))]
    internal static class FiniteHerbalDuration
    {
        internal static void Postfix(Pawn victim, Pawn caster, AbilityUser.AbilityDef localAbilityDef)
        {
            string id = localAbilityDef?.defName;
            if (id != "TM_HerbalBliss" && id != "TM_HerbalClarity") return;
            var effect = id == "TM_HerbalBliss" ? TorannMagicDefOf.TM_HerbalBlissHD : TorannMagicDefOf.TM_HerbalClarityHD;
            var decay = victim?.health?.hediffSet?.GetFirstHediffOfDef(effect)?.TryGetComp<HediffComp_SeverityPerDay>();
            if (decay != null) decay.severityPerDay = ((HediffCompProperties_SeverityPerDay)decay.props).severityPerDay / FiniteSkillEffects.Factor(caster, id, 0, .05f);
        }
    }

    internal static class FiniteSoldierRound
    {
        private sealed class Training { internal int Rank; }
        private static readonly ConditionalWeakTable<Projectile, Training> Rounds = new();
        internal static void Set(Projectile shot, int rank)
        {
            if (rank > 0) Rounds.GetOrCreateValue(shot).Rank = rank;
        }
        [HarmonyPatch(typeof(Projectile), nameof(Projectile.DamageAmount), MethodType.Getter)]
        private static class Damage
        {
            internal static void Postfix(Projectile __instance, ref int __result)
            {
                if (Rounds.TryGetValue(__instance, out var trace)) __result = Mathf.RoundToInt(__result * (1f + .03f * trace.Rank));
            }
        }
        [HarmonyPatch(typeof(Projectile), nameof(Projectile.ExposeData))]
        private static class Save
        {
            internal static void Postfix(Projectile __instance)
            {
                int rank = Rounds.TryGetValue(__instance, out var trace) ? trace.Rank : 0;
                Scribe_Values.Look(ref rank, "finiteSoldierShotRank");
                if (Scribe.mode == LoadSaveMode.LoadingVars) Set(__instance, Mathf.Clamp(rank, 0, 3));
            }
        }
    }
}
