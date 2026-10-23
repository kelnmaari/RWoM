#if RW17
using System;
using RimWorld;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    // Trusted dormant self-toggle. No ability grant, command, selector UI, recipient or XP dispatch.
    internal static class InnerFireSourceCast
    {
        // GetComp<T>'s cached index can outlive a native component-list replacement.
        internal static CompAbilityUserMagic Comp(Pawn p)
        { if (p?.AllComps != null) foreach (var c in p.AllComps) if (c is CompAbilityUserMagic magic) return magic; return null; }
        internal static bool Supported(Pawn p) => FireboltHitDescriptor.Living(p) && !p.Downed && p.IsColonist && p.thingIDNumber > 0
            && p.ageTracker != null && p.needs != null && p.needs.TryGetNeed<Need_Mana>() != null && Comp(p) != null;
        static bool Preparing(Pawn p) => Supported(p) && p.jobs != null && p.pather != null && !p.pather.Moving
            && p.GetPosture() == PawnPosture.Standing && p.stances != null && !p.stances.stunner.Stunned && !p.stances.curStance.StanceBusy;
        static bool Defs(out JobDef job, out HediffDef source)
        {
            job = DefDatabase<JobDef>.GetNamedSilentFail("TM_ReforgeInnerFire");
            bool sourceValid = SourceDef(out source);
            return sourceValid && job != null && job.driverClass == typeof(JobDriver_CastInnerFire) && !job.suspendable;
        }
        static bool SourceDef(out HediffDef source)
        {
            source = DefDatabase<HediffDef>.GetNamedSilentFail("TM_ReforgeInnerFireSourceV1");
            return source != null && source.hediffClass == typeof(Hediff_InnerFireSource) && (source.comps == null || source.comps.Count == 0)
                && (source.stages == null || source.stages.Count == 0) && source.GetModExtension<TMDefs.DefModExtension_HediffEnchantments>() == null;
        }
        internal static bool ExactSourceDef(Hediff_InnerFireSource actual)
            => actual != null && SourceDef(out var registered) && actual.def == registered;
        internal static bool Begin(Pawn p, long generation, CareerRegistry registry, string mode, CareerSelector[] selectors)
        {
            if (p == null || InnerFireUpkeep.Busy(p) || !PaidCastDispatch.TryEnter(p)) return false;
            InnerFireSourceState state = null;
            try
            {
                int now = FireboltHitDescriptor.Now; var a = PawnCareerRepository.TryGet(p); var evidence = new InnerFireSourceEvidence(registry,mode,selectors);
                if (!Preparing(p) || !evidence.Resolve(p,a) || !a.CanPrepareInnerFire(generation,now) || !Defs(out var jobDef,out _)) return false;
                var job = JobMaker.MakeJob(jobDef,p);
                state = InnerFireSourceState.Create(p,job,generation,a.Binding,now,a.InnerFireSource?.CooldownUntil ?? 0);
                a.PrepareInnerFire(state);
                FireMageAssessment.AuraPrepared(p, generation);
                p.jobs.StartJob(job,JobCondition.InterruptForced,resumeCurJobAfterwards:false);
                if (p.CurJob != job || !(p.jobs.curDriver is JobDriver_CastInnerFire driver) || driver.job != job || !driver.Bind(generation,evidence))
                { state.Revoke(); return false; }
                return true;
            }
            catch { state?.Revoke(); return false; }
            finally { PaidCastDispatch.Exit(p); }
        }
        internal static bool Rebind(JobDriver_CastInnerFire driver, long key, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => driver != null && driver.Bind(key,new InnerFireSourceEvidence(registry,mode,selectors));
        internal static bool Validate(JobDriver_CastInnerFire d, bool handoff, bool pending = false)
        {
            var p = d.pawn; var a = PawnCareerRepository.TryGet(p); var s = a?.InnerFireSource;
            return a != null && a.IsValid && s != null && s.Phase == (pending ? InnerFireSourcePhase.Pending : InnerFireSourcePhase.Preparing)
                && s.Matches(a.Binding) && s.Owns(p,d.job,d.Generation) && !d.ended && p.CurJob == d.job && p.jobs.curDriver == d
                && Preparing(p) && p.Map == s.Map && p.Position == s.Position && d.TimingValid(s)
                && Defs(out var job,out _) && d.job.def == job && (handoff || d.Evidence != null && d.Evidence.Resolve(p,a));
        }
        internal static void Cancel(JobDriver_CastInnerFire d)
        {
            var s = PawnCareerRepository.TryGet(d.pawn)?.InnerFireSource;
            if (s != null && s.Owns(d.pawn,d.job,d.Generation) && s.Phase == InnerFireSourcePhase.Preparing) s.Revoke();
        }
        internal static void Off(Pawn p) => InnerFireUpkeep.Off(p);
        internal static bool Complete(JobDriver_CastInnerFire d)
        {
            var p = d.pawn;
            if (!PaidCastDispatch.TryEnter(p)) { Cancel(d); return false; }
            InnerFireUpkeep.Runtime runtime = null;
            InnerFireSourceState attempt = null;
            bool accepted = false;
            try
            {
                if (!Validate(d,false)) { Cancel(d); return false; }
                var a = PawnCareerRepository.TryGet(p); var s = a.InnerFireSource; attempt = s; int now = FireboltHitDescriptor.Now;
                if (now != s.StartTick + 300 || !Defs(out _,out var def)) { s.Revoke(); return false; }
                var comp = Comp(p); var need = p.needs.TryGetNeed<Need_Mana>();
                s.Pending();
                runtime = InnerFireUpkeep.Bind(comp,s,d.Evidence,need);
                var activation = runtime == null ? null : InnerFireUpkeep.StartActivation(runtime);
                if (activation == null) { s.Revoke(); return false; }
                var source = HediffMaker.MakeHediff(def,p) as Hediff_InnerFireSource;
                if (source == null) return false;
                source.Bind(s); s.Record(source);
                p.health.AddHediff(source);
                if (FireboltHitDescriptor.Now != now || !Validate(d,false,true) || !InnerFireUpkeep.Current(runtime) || !activation.Arm()) return false;
                comp.ResolveEnchantments();
                // Completion callbacks can cancel another prepared cast and thereby change this job.
                if (FireboltHitDescriptor.Now != now || !Validate(d,false,true) || Comp(p) != comp
                    || p.needs.TryGetNeed<Need_Mana>() != need || !InnerFireUpkeep.CandidateReady(runtime)) return false;
                s.Accept(now); accepted = true; return true;
            }
            finally
            {
                try { if (!accepted) { attempt?.Revoke(); if (runtime != null) InnerFireUpkeep.Abort(runtime); } }
                finally { if (runtime != null) InnerFireUpkeep.EndActivation(runtime); PaidCastDispatch.Exit(p); }
            }
        }
        // Explicit trusted load bootstrap; no saved coefficient or reconstructed registry is accepted as evidence.
        internal static bool RebindActive(Pawn p, long generation, CareerRegistry registry, string mode, CareerSelector[] selectors)
        {
            if (p == null || InnerFireUpkeep.Busy(p) || !PaidCastDispatch.TryEnter(p)) return false;
            InnerFireUpkeep.Runtime r = null; InnerFireSourceState attempt = null; bool success = false;
            try
            {
                var a = PawnCareerRepository.TryGet(p); var s = a?.InnerFireSource; var e = new InnerFireSourceEvidence(registry,mode,selectors);
                if (s?.Phase != InnerFireSourcePhase.Active || s.Generation != generation || !s.Owns(p)) return false;
                attempt = s;
                if (!Supported(p) || !s.Matches(a.Binding) || !e.Resolve(p,a) || !ExactSourceDef(s.Source) || !s.Source.Rebind(s)) return false;
                r = InnerFireUpkeep.Bind(Comp(p),s,e,p.needs.TryGetNeed<Need_Mana>());
                // Rebind uses a dedicated one-use arm while retaining the original phase and cooldown.
                if (r == null || !InnerFireUpkeep.ArmRebind(r)) return false;
                Comp(p).ResolveEnchantments(); success = InnerFireUpkeep.CandidateReady(r); return success;
            }
            finally
            {
                try { if (!success && attempt != null) { attempt.Revoke(); if (r != null) InnerFireUpkeep.Abort(r); else if (PawnCareerRepository.TryGet(p)?.InnerFireSource == attempt) Off(p); } }
                finally { if (r != null) InnerFireUpkeep.EndActivation(r); PaidCastDispatch.Exit(p); }
            }
        }
    }
}
#endif
