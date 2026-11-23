using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using AbilityUser;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TorannMagic.ClassProgression
{
    internal static class InfiniteCombat
    {
        // Reading stats never unlocks progression or creates a save record.
        internal static float Power(Pawn pawn, bool magic) => (float)(
            InfiniteProgression.Bonus(pawn, magic ? InfiniteAttribute.MagicPower : InfiniteAttribute.CombatPower) +
            InfiniteProgression.Bonus(pawn, magic ? InfiniteAttribute.MagicArt : InfiniteAttribute.MartialArt));

        internal static bool Learned(PawnAbility ability)
        {
            var pawn = ability?.Pawn;
            if (pawn == null || ability.Def is not TMAbilityDef def || !ClassIdentity.TryGetState(pawn, out var career)) return false;
            if (ability is MagicAbility magic)
            {
                var comp = magic.MagicUser;
                if (comp?.ExistingMagicData == null || !comp.AbilityData.Powers.Contains(ability)) return false;
                if (ClassSpellAccess.FlagAbilities(comp).Contains(def) || career.NoviceSpells.Contains(def.defName)) return true;
                if (comp.mimicAbility == def) return false;
                var chaos = career.Find("rwom.chaos")?.Chaos;
                return comp.ExistingMagicData.AllMagicPowers.Any(p => p?.learned == true && p.TMabilityDefs.Contains(def) &&
                    chaos?.Contains(ChaosDiscipline.Id(p)) != true);
            }
            if (ability is MightAbility might && might.MightUser is CompAbilityUserMight fighter &&
                fighter.ExistingMightData != null && fighter.mimicAbility != def && fighter.AbilityData.Powers.Contains(ability))
                return CareerFiniteSkills.Owns(pawn, def.defName) || FiniteSkillTrees.Owns(pawn, def.defName) ||
                    fighter.ExistingMightData.AllMightPowers.Any(p => p?.learned == true && p.TMabilityDefs.Contains(def));
            return false;
        }

        internal static float SpellPower(PawnAbility ability)
        {
            float bonus = Power(ability?.Pawn, true);
            return bonus > 0 && ability is MagicAbility && Learned(ability) ? bonus : 0;
        }

        internal static void Technique(PawnAbility ability, ref DamageInfo hit)
        {
            if (hit.Amount <= 0 || !Physical(hit.Def)) return;
            float bonus = Power(ability?.Pawn, false);
            if (bonus > 0 && ability is MightAbility && Learned(ability)) hit.SetAmount(hit.Amount * (1 + bonus));
            // Some class techniques run in their own job instead of a casting verb.
            if (ability is MightAbility && !ClassLineageCombat.Current.Matches(hit.Instigator) &&
                ClassLineageCombat.Read(hit.Instigator) == null)
            {
                double lineage = ClassLineages.Damage(ability.Pawn, false);
                if (lineage > 0) hit.SetAmount(ClassLineageCombat.Damage(hit.Amount, lineage));
            }
        }

        internal static bool Physical(DamageDef damage) => damage?.defName is
            "Cut" or "Stab" or "Blunt" or "Bullet" or "Crush" or "Scratch" or "Bite" or "Arrow" or
            "TM_Cleave" or "TM_DisablingBlow" or "TM_PhaseStrike" or "TM_SeismicSlash" or "TM_BladeSpin";

        // Apply to the remaining share after Cover redirects its portion to its recipient.
        internal static void Defend(Pawn target, ref DamageInfo hit)
        {
            if (hit.Amount <= 0 || hit.Instigator is not Pawn attacker || attacker == target) return;
            if (!Physical(hit.Def) && hit.Def?.defName is not ("Firebolt" or "Iceshard" or "TM_MagicMissile" or "TM_MagicMissile_Weak" or "TM_Arcane" or "Burn" or "Bomb")) return;
            float reduction = (float)(InfiniteProgression.Bonus(target, InfiniteAttribute.Fortitude) +
                InfiniteProgression.Bonus(target, InfiniteAttribute.Composure));
            if (reduction > 0) hit.SetAmount(hit.Amount * (1 - reduction));
        }

        internal static int Disruption(Pawn target, int ticks) =>
            Mathf.Max(1, Mathf.RoundToInt(ticks * (1 - (float)InfiniteProgression.Bonus(target, InfiniteAttribute.Concentration))));

        internal static Toil CareerPreparation(this Toil toil, JobDriver driver, Pawn owner, string id)
        {
            toil.initAction += () =>
            {
                var power = owner?.GetCompAbilityUserMight()?.AbilityData?.Powers?.FirstOrDefault(a => a.Def?.defName == id);
                driver.ticksLeftThisToil = BeginPreparation(power, driver.ticksLeftThisToil, true);
            };
            return toil;
        }

        internal static int BeginPreparation(PawnAbility ability, int ticks, bool careerJob = false)
        {
            if (ticks <= 0 || ability?.Def is not TMAbilityDef def || def.MainVerb == null || (!careerJob && def.MainVerb.warmupTime <= 0) ||
                ability is not (MagicAbility or MightAbility)) return ticks;
            var owner = ability.Pawn;
            bool magic = ability is MagicAbility;
            var side = magic ? DisciplineDomain.Magic : DisciplineDomain.Might;
            float reduction = (float)InfiniteProgression.Bonus(owner, magic ? InfiniteAttribute.Focus : InfiniteAttribute.Technique);
            bool rhythm = InfiniteProgression.Bonus(owner, InfiniteAttribute.Rhythm) > 0;
            if (reduction == 0 && !rhythm) return ticks;
            // Research, global travel, teaching and class rituals use their own work contracts.
            string id = TMDefs.TM_AutocastDefaults.BaseName(def.defName);
            if (id.Contains("Global") || id.Contains("Ritual") || id.Contains("Research") || id.StartsWith("TM_Teach", StringComparison.Ordinal) ||
                id is "TM_FoldReality" or "TM_Portal" or "TM_Resurrection" or "TM_LichForm" or "TM_TeleportMass" ||
                !Learned(ability)) return ticks;
            if (rhythm) reduction += (float)InfiniteProgression.TryConsumeRhythm(owner, side);
            return Mathf.Max(1, Mathf.RoundToInt(ticks * (1 - reduction)));
        }
    }

    [HarmonyPatch(typeof(Pawn_StanceTracker), nameof(Pawn_StanceTracker.SetStance))]
    internal static class InfiniteAbilityPreparation
    {
        private sealed class Adjusted {}
        private static readonly ConditionalWeakTable<Stance_Warmup, Adjusted> adjusted = new();
        internal static int Duration(Pawn caster, Verb verb, int original) =>
            caster?.stances?.curStance is Stance_Warmup actual && actual.verb == verb && adjusted.TryGetValue(actual, out _)
                ? actual.ticksLeft : original;

        static void Prefix(Stance newStance)
        {
            if (newStance is Stance_Warmup stance && stance.verb is Verb_UseAbility verb &&
                ReferenceEquals(verb.CasterPawn?.CurJob?.verbToUse, verb))
            {
                int duration = InfiniteCombat.BeginPreparation(verb.Ability, stance.ticksLeft);
                if (duration == stance.ticksLeft) return;
                adjusted.GetOrCreateValue(stance);
                stance.ticksLeft = duration;
            }
        }
    }

    [HarmonyPatch(typeof(Verb_MeleeAttackDamage), "DamageInfosToApply")]
    internal static class InfiniteOrdinaryMelee
    {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(Verb_MeleeAttackDamage __instance, ref IEnumerable<DamageInfo> __result)
        {
            var pawn = __instance.CasterPawn;
            float power = InfiniteCombat.Power(pawn, false);
            if (power > 0 && (__instance.EquipmentSource == null || __instance.EquipmentSource == pawn?.equipment?.Primary))
                __result = Scale(__result, power);
        }

        private static IEnumerable<DamageInfo> Scale(IEnumerable<DamageInfo> packets, float power)
        {
            bool primary = true;
            foreach (var packet in packets)
            {
                var hit = packet;
                if (primary && hit.Amount > 0 && InfiniteCombat.Physical(hit.Def)) hit.SetAmount(hit.Amount * (1 + power));
                primary = false;
                yield return hit;
            }
        }
    }

    internal static class InfiniteGunfire
    {
        internal sealed class Snapshot { internal float Power; internal Type GetterOwner; }
        static readonly ConditionalWeakTable<Projectile, Snapshot> shots = new();

        internal static void Capture(Projectile shot, Thing shooter, Thing equipment)
        {
            if (shot is not Bullet || shooter is not Pawn body || equipment?.def.IsRangedWeapon != true ||
                !InfiniteCombat.Physical(shot.def.projectile.damageDef)) return;
            if (shot.GetType() != typeof(Bullet) && shot is not SniperWeaponBullet) return;
            var owner = shot is SniperWeaponBullet technique ? technique.InfiniteOwner(body) : body;
            float power = InfiniteCombat.Power(owner, false);
            if (power > 0) Set(shot, power);
        }
        private static void Set(Projectile shot, float power)
        {
            var snapshot = shots.GetOrCreateValue(shot);
            snapshot.Power = power;
            snapshot.GetterOwner = shot.GetType().GetProperty(nameof(Projectile.DamageAmount)).DeclaringType;
        }
        internal static void Apply(Projectile shot, MethodBase getter, ref int amount)
        {
            if (amount > 0 && shots.TryGetValue(shot, out var s) && getter.DeclaringType == s.GetterOwner)
                amount = Mathf.RoundToInt(amount * (1 + s.Power));
        }
        internal static void Save(Projectile shot)
        {
            bool has = shots.TryGetValue(shot, out var saved);
            if (Scribe.mode == LoadSaveMode.Saving && !has || Scribe.mode != LoadSaveMode.Saving && Scribe.mode != LoadSaveMode.LoadingVars) return;
            float value = has ? saved.Power : 0;
            Scribe_Values.Look(ref value, "TM_infiniteBulletPower");
            if (Scribe.mode == LoadSaveMode.LoadingVars && value > 0) Set(shot,value);
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch), new[] {typeof(Thing),typeof(Vector3),typeof(LocalTargetInfo),typeof(LocalTargetInfo),
        typeof(ProjectileHitFlags),typeof(bool),typeof(Thing),typeof(ThingDef)})]
    internal static class InfiniteGunLaunch
    {
        static void Postfix(Projectile __instance, Thing launcher, Thing equipment) => InfiniteGunfire.Capture(__instance, launcher, equipment);
    }
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.ExposeData))]
    internal static class InfiniteGunSave
    {
        static void Postfix(Projectile __instance) { if (__instance is Bullet) InfiniteGunfire.Save(__instance); }
    }
    [HarmonyPatch]
    internal static class InfiniteGunDamage
    {
        static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Projectile), typeof(SniperAimedBullet), typeof(SniperFractureBullet),
            typeof(SniperOpeningBullet), typeof(RangerHuntArrow) }.Select(t => t.GetProperty(nameof(Projectile.DamageAmount)).GetMethod).Distinct();
        static void Postfix(Projectile __instance, MethodBase __originalMethod, ref int __result) => InfiniteGunfire.Apply(__instance,__originalMethod,ref __result);
    }
}
