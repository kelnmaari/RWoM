#if RW17
using System;
using RimWorld;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    // Shared paid cast transaction. Production callers also require the live gameplay authority.
    internal static class PaidFireboltCast
    {
        internal static bool Begin(Pawn pawn, Thing target, long expectedPreparationGeneration, long expectedPaidSequence,
            CareerRegistry registry, string mode, CareerSelector[] selectors)
        {
            if (!PaidCastDispatch.TryEnter(pawn)) return false;
            FireboltPreparationState pending = null;
            try
            {
                int tick = FireboltHitDescriptor.Now;
                var archive = PawnCareerRepository.TryGet(pawn);
                var evidence = new FireboltCastEvidence(registry, mode, selectors);
                if (!CasterValid(pawn) || pawn.jobs == null || pawn.pather == null || tick < 0 || tick > int.MaxValue - 300
                    || !evidence.Resolve(pawn, archive, out _, out _) || !TargetValid(pawn, target)
                    || !ExactDefs(out var jobDef, out _) || !archive.CanBeginFirebolt(expectedPaidSequence, tick)
                    || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.Firebolt, out _)) return false;
                var old = archive.FireboltPreparation;
                // Reconcile only a valid orphan, never repair corrupted archive data.
                if (old?.Status == FireboltPreparationStatus.Preparing
                    && (!(pawn.jobs.curDriver is JobDriver_CastFirebolt driver) || driver.Generation != old.Generation
                        || !old.Owns(pawn, pawn.CurJob, old.Generation))) old.Cancel();
                if (!archive.CanPrepareFirebolt(expectedPreparationGeneration)) return false;
                var job = JobMaker.MakeJob(jobDef, target);
                pending = FireboltPreparationState.Create(pawn, target, job, expectedPreparationGeneration, expectedPaidSequence, archive.Binding, tick);
                archive.PrepareFirebolt(pending);
                pawn.jobs.StartJob(job, JobCondition.InterruptForced, resumeCurJobAfterwards: false);
                if (pawn.CurJob != job || !(pawn.jobs.curDriver is JobDriver_CastFirebolt current) || current.job != job
                    || !current.Bind(expectedPreparationGeneration, evidence)) { pending.Cancel(); return false; }
                return true;
            }
            catch { pending?.Cancel(); return false; }
            finally { PaidCastDispatch.Exit(pawn); }
        }
        internal static bool Rebind(JobDriver_CastFirebolt driver, long preparationKey, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => driver != null && driver.Bind(preparationKey, new FireboltCastEvidence(registry, mode, selectors));
        internal static bool CasterValid(Pawn pawn) => FireboltHitDescriptor.Living(pawn) && pawn.thingIDNumber > 0 && !pawn.Downed
            && pawn.stances != null && !pawn.stances.stunner.Stunned && !pawn.stances.curStance.StanceBusy;
        internal static bool TargetValid(Pawn pawn, Thing target)
        {
            if (target == null || target == pawn || target.Destroyed || !target.Spawned || target.Map != pawn.Map
                || !(target is Pawn victim ? !victim.Dead : target is Building)) return false;
            return pawn.Position.InBounds(pawn.Map) && target.Position.InBounds(pawn.Map)
                && pawn.Position.DistanceToSquared(target.Position) <= 1600
                && GenSight.LineOfSight(pawn.Position, target.Position, pawn.Map)
                && FireMageTargeting.Allows(pawn, target, 40f, false, true);
        }
        static bool ExactDefs(out JobDef job, out ThingDef projectile)
        {
            job = DefDatabase<JobDef>.GetNamedSilentFail("TM_ReforgeFirebolt");
            projectile = DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireboltProjectile");
            var damage = DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireboltDamage");
            return job != null && job.driverClass == typeof(JobDriver_CastFirebolt) && !job.suspendable
                && projectile != null && projectile.thingClass == typeof(Projectile_Firebolt) && projectile.category == ThingCategory.Projectile
                && projectile.projectile != null && projectile.projectile.speed == 80f && !projectile.projectile.flyOverhead
                && projectile.projectile.explosionRadius == 0f && damage != null && damage.workerClass == typeof(DamageWorker_Flame)
                && projectile.projectile.damageDef == damage;
        }
        internal static bool Validate(JobDriver_CastFirebolt driver, bool handoff)
        {
            var pawn = driver.pawn;
            var archive = PawnCareerRepository.TryGet(pawn);
            var p = archive?.FireboltPreparation;
            if (archive == null || !archive.IsValid || p == null || p.Status != FireboltPreparationStatus.Preparing
                || !p.Owns(pawn, driver.job, driver.Generation) || pawn.CurJob != driver.job || pawn.jobs.curDriver != driver
                || !CasterValid(pawn) || pawn.Map != p.Map || pawn.Position != p.Source || !TargetValid(pawn, p.Target)
                || (p.Target is Pawn target && target.Downed && !p.StartedDowned) || !driver.TimingValid(p)
                || !ExactDefs(out var jobDef, out _) || driver.job.def != jobDef
                || !archive.CanBeginFirebolt(p.PaidSequence, FireboltHitDescriptor.Now)
                || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.Firebolt, out _)) return false;
            return handoff || (driver.Evidence != null && driver.Evidence.Resolve(pawn, archive, out _, out _));
        }
        internal static void Cancel(JobDriver_CastFirebolt driver)
        {
            var pending = PawnCareerRepository.TryGet(driver.pawn)?.FireboltPreparation;
            if (pending != null && pending.Owns(driver.pawn, driver.job, driver.Generation)) pending.Cancel();
        }
        // Immutable completion snapshot: current ranks may improve during preparation, never during dispatch.
        internal sealed class LaunchPlan : IPaidProjectileLaunch<Projectile_Firebolt>
        {
            internal readonly JobDriver_CastFirebolt Driver;
            internal readonly PawnCareerArchive Archive;
            internal readonly FireboltPreparationState Pending;
            internal readonly CareerProviderBinding Binding;
            internal readonly ThingDef Def;
            internal readonly IntVec3 TargetCell;
            internal readonly int Tick, Core, Passive;
            internal readonly float EquipmentFactor;
            internal CastExecutionState Receipt;
            internal LaunchPlan(JobDriver_CastFirebolt driver, PawnCareerArchive archive, ThingDef def, int core, int passive)
            { Driver = driver; Archive = archive; Pending = archive.FireboltPreparation; Binding = archive.Binding;
                Def = def; Tick = FireboltHitDescriptor.Now; Core = core; Passive = passive; TargetCell = Pending.Target.Position;
                if (!FireMageEquipment.TryCapture(driver.pawn, out EquipmentFactor)) throw new InvalidOperationException("Invalid equipment power snapshot"); }
            ThingDef IPaidProjectileLaunch<Projectile_Firebolt>.Def => Def;
            IntVec3 IPaidProjectileLaunch<Projectile_Firebolt>.Source => Pending.Source;
            Map IPaidProjectileLaunch<Projectile_Firebolt>.Map => Pending.Map;
            LocalTargetInfo IPaidProjectileLaunch<Projectile_Firebolt>.Target => Pending.Target;
            string IPaidProjectileLaunch<Projectile_Firebolt>.CreationFailure => "Unexpected Firebolt creation result";
            string IPaidProjectileLaunch<Projectile_Firebolt>.BoundaryName => "Firebolt";
            bool IPaidProjectileLaunch<Projectile_Firebolt>.CreationMatches(Projectile_Firebolt candidate) => candidate != null;
            void IPaidProjectileLaunch<Projectile_Firebolt>.BeginPaidDispatch(Projectile_Firebolt candidate) => candidate.BeginPaidDispatch();
            void IPaidProjectileLaunch<Projectile_Firebolt>.RecordCandidate(Projectile_Firebolt candidate) => Pending.RecordCandidate(candidate);
            bool IPaidProjectileLaunch<Projectile_Firebolt>.Matches(Projectile_Firebolt candidate, bool launched) => Matches(candidate, launched);
            bool IPaidProjectileLaunch<Projectile_Firebolt>.TryStampAndMatch(Projectile_Firebolt candidate)
                => candidate.TryStampPaid(this) && candidate.PaidSnapshotMatches(this);
            internal bool Matches(Projectile_Firebolt bolt, bool launched)
            {
                var pawn = Driver.pawn;
                return FireboltHitDescriptor.Now == Tick && PawnCareerRepository.TryGet(pawn) == Archive && Archive.IsValid
                    && Archive.FireboltPreparation == Pending && Archive.FireboltCast == Receipt && Pending.Matches(Archive.Binding)
                    && Receipt.Status == CastExecutionStatus.Executing && Pending.Status == FireboltPreparationStatus.Dispatching
                    && Driver.DispatchLatched && Pending.Owns(pawn, Driver.job, Driver.Generation)
                    && pawn.CurJob == Driver.job && pawn.jobs.curDriver == Driver && !Driver.ended
                    && CasterValid(pawn) && pawn.Map == Pending.Map && pawn.Position == Pending.Source
                    && TargetValid(pawn, Pending.Target) && Pending.Target.Position == TargetCell
                    && (!(Pending.Target is Pawn victim) || !victim.Downed || Pending.StartedDowned)
                    && Driver.Evidence.Resolve(pawn, Archive, out int core, out int passive) && core == Core && passive == Passive
                    && FireMageEquipment.TryCapture(pawn, out float equipment) && equipment == EquipmentFactor
                    && ExactDefs(out _, out var currentDef) && currentDef == Def && bolt != null && bolt.def == Def
                    && Pending.Candidate == bolt && !bolt.Destroyed && bolt.Spawned && bolt.Map == Pending.Map && bolt.Position == Pending.Source
                    && (!launched || bolt.NativeLaunchMatches(pawn, Pending.Source, Pending.Target));
            }
            internal FireboltHitDescriptor CreateDescriptor(Projectile_Firebolt bolt)
                => FireboltHitDescriptor.CreatePaid(bolt, Driver.pawn, Binding, Core, Passive, Pending.PaidSequence, Pending.Generation, EquipmentFactor);
        }
        internal static bool Complete(JobDriver_CastFirebolt driver)
        {
            var pawn = driver.pawn;
            if (!PaidCastDispatch.TryEnter(pawn)) { Cancel(driver); return false; }
            Projectile_Firebolt candidate = null;
            CastExecutionState receipt = null;
            FireboltPreparationState pending = null;
            try
            {
                if (!Validate(driver, false)) { Cancel(driver); return false; }
                var archive = PawnCareerRepository.TryGet(pawn); pending = archive.FireboltPreparation;
                int tick = FireboltHitDescriptor.Now;
                if (tick != pending.StartTick + 60 || !driver.Evidence.Resolve(pawn, archive, out int core, out int passive)
                    || !ExactDefs(out _, out var def) || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.Firebolt, out var payment))
                { pending.Cancel(); return false; }
                var plan = new LaunchPlan(driver, archive, def, core, passive);
                receipt = archive.BeginFirebolt(pending.PaidSequence, tick);
                pending.Dispatch(); driver.LatchDispatch(); plan.Receipt = receipt;
                PaidProjectileDispatch.Dispatch(plan, payment, pawn, ref candidate);
                receipt.Finish(true); pending.Finish(true); candidate.FinishPaidLaunch(); return true;
            }
            catch (Exception exception)
            {
                FireboltPreparationState.RevokeAndClean(candidate);
                if (receipt != null) { receipt.Finish(false, exception.ToString()); pending?.Finish(false); }
                else pending?.Cancel();
                return false;
            }
            finally { PaidCastDispatch.Exit(pawn); }
        }
    }
}
#endif
