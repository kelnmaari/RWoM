using AbilityUser;
using HarmonyLib;
using RimWorld;
using System.Runtime.CompilerServices;
using Verse;
using Verse.AI;

namespace TorannMagic.ClassProgression
{
    // An ability award requires two independent receipts from the same job: the
    // ordinary XP granted on payment, and a verified change at the effect site.
    internal static class InfiniteActionExperience
    {
        private static bool Tracked(PawnAbility ability) => ability?.Def is TMAbilityDef def &&
            (def.MainVerb?.verbClass == typeof(Verb_Heal) || def.MainVerb?.verbClass == typeof(Verb_BladeSpin) ||
             def.MainVerb?.verbClass == typeof(Verb_PhaseStrike) || def.MainVerb?.verbClass == typeof(Verb_BladePassage) ||
             def.MainVerb?.verbClass == typeof(Verb_PommelStrike) || def.MainVerb?.defaultProjectile?.thingClass == typeof(Projectile_Firebolt) ||
             def.MainVerb?.defaultProjectile?.thingClass == typeof(Projectile_Fireball) ||
             def.MainVerb?.defaultProjectile?.thingClass == typeof(Projectile_SpiritMissile));

        internal static void Work(Pawn owner, Job job, DisciplineDomain side, double xp, bool training)
        {
            if (job == null || xp <= 0) return;
            InfiniteProgression.For(owner)?.Credit(job.loadID, job.startTick, Find.TickManager.TicksGame, side, xp, training);
        }

        internal static Job CastJob(Pawn body, PawnAbility ability)
        {
            if (ability == null || InfiniteProgression.For(ability.Pawn) == null) return null;
            var job = body?.CurJob;
            if (job == null || job.loadID < 0 || !Tracked(ability)) return null;
            if (job.verbToUse is Verb_UseAbility verb && ReferenceEquals(verb.Ability, ability)) return job;
            // Hosted jobs keep their ability on the soul and execute an explicit verb.
            return ability.Pawn != body && body.jobs?.curDriver is (JobDriver_SpiritHostedMartial or JobDriver_SpiritBolt) &&
                SpiritRebirthState.TryGetPossessingSpirit(body, out var spirit) && spirit == ability.Pawn ? job : null;
        }

        internal static void Cast(Pawn body, PawnAbility ability, double xp, bool useful)
        {
            var job = CastJob(body, ability);
            if (job != null) Observe(ability.Pawn, ability.Def.defName, ability is MagicAbility ? DisciplineDomain.Magic : DisciplineDomain.Might,
                job.loadID, job.startTick, xp, useful);
        }

        internal static void Observe(Pawn owner, string family, DisciplineDomain side, int root, int start, double xp, bool useful)
            => InfiniteProgression.For(owner)?.Observe(root, start, Find.TickManager.TicksGame, side, xp, false, useful, family);

        internal static bool Opponent(Pawn body, Pawn victim) => body != null && victim != null && body != victim &&
            body.Spawned && victim.Spawned && body.Map == victim.Map && body.Faction != null && !victim.Dead && !victim.IsPrisoner && !victim.IsSlave &&
            body.Faction != victim.Faction && victim.HostileTo(body) &&
            (victim.Faction == null ? victim.InAggroMentalState : victim.Faction.HostileTo(body.Faction)) && !SpiritSummonedHost.IsSummoned(victim);

        internal static DamageWorker.DamageResult Strike(Pawn body, PawnAbility ability, Pawn target, DamageInfo damage)
        {
            var job = CastJob(body, ability);
            bool eligible = job != null && Opponent(body, target);
            InfiniteCombat.Technique(ability, ref damage);
            var result = target.TakeDamage(damage);
            if (eligible && result?.totalDamageDealt > 0)
                Observe(ability.Pawn, ability.Def.defName, DisciplineDomain.Might, job.loadID, job.startTick, 0, true);
            return result;
        }
    }

    // Only wounds caused by a confirmed hostile pawn support a healing award.
    // Merging unverifiable or friendly wounds invalidates provenance for that wound.
    internal static class InfiniteWounds
    {
        private sealed class Mark {}
        private static readonly ConditionalWeakTable<Hediff_Injury, Mark> marks = new();
        internal static bool Eligible(Hediff_Injury wound) => marks.TryGetValue(wound, out _);
        internal static void Stamp(Hediff_Injury wound) => marks.GetOrCreateValue(wound);
        internal static void Clear(Hediff_Injury wound) => marks.Remove(wound);
    }

    [HarmonyPatch(typeof(Hediff_Injury), nameof(Hediff_Injury.PostAdd))]
    internal static class InfiniteWoundAdded
    {
        static void Postfix(Hediff_Injury __instance, DamageInfo? dinfo)
        {
            if (ClassProgressionFeature.Enabled && dinfo?.Instigator is Pawn enemy &&
                InfiniteActionExperience.Opponent(__instance.pawn, enemy)) InfiniteWounds.Stamp(__instance);
        }
    }

    [HarmonyPatch(typeof(Hediff_Injury), nameof(Hediff_Injury.TryMergeWith))]
    internal static class InfiniteWoundMerge
    {
        static void Postfix(Hediff_Injury __instance, bool __result)
        {
            if (__result) InfiniteWounds.Clear(__instance);
        }
    }

    [HarmonyPatch(typeof(Hediff_Injury), nameof(Hediff_Injury.ExposeData))]
    internal static class InfiniteWoundSave
    {
        static void Postfix(Hediff_Injury __instance)
        {
            bool valid = InfiniteWounds.Eligible(__instance);
            if (Scribe.mode == LoadSaveMode.Saving && !valid) return;
            Scribe_Values.Look(ref valid, "TM_infiniteHostileWound");
            if (Scribe.mode == LoadSaveMode.LoadingVars && valid) InfiniteWounds.Stamp(__instance);
        }
    }
}
