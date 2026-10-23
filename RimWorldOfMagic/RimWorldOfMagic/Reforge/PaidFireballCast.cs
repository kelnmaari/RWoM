#if RW17
using System;
using RimWorld;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    // Internal dormant entry points only; no provider/bootstrap/UI authorizes a campaign cast.
    internal static class PaidFireballCast
    {
        internal static bool Begin(Pawn pawn, LocalTargetInfo target, long expectedPreparationGeneration, long expectedPaidSequence,
            CareerRegistry registry, string mode, CareerSelector[] selectors)
            => BeginKind(FireballCastKind.Fireball, pawn, target, expectedPreparationGeneration, expectedPaidSequence, registry, mode, selectors);
        internal static bool BeginFireclaw(Pawn pawn, LocalTargetInfo target, long expectedPreparationGeneration, long expectedPaidSequence,
            CareerRegistry registry, string mode, CareerSelector[] selectors)
            => BeginKind(FireballCastKind.Fireclaw, pawn, target, expectedPreparationGeneration, expectedPaidSequence, registry, mode, selectors);
        static bool BeginKind(FireballCastKind kind, Pawn pawn, LocalTargetInfo target, long expectedPreparationGeneration, long expectedPaidSequence,
            CareerRegistry registry, string mode, CareerSelector[] selectors)
        {
            if (!PaidCastDispatch.TryEnter(pawn)) return false;
            FireballPreparationState pending = null;
            try
            {
                int tick = FireboltHitDescriptor.Now;
                var archive = PawnCareerRepository.TryGet(pawn);
                var evidence = new FireballCastEvidence(registry, mode, selectors);
                int duration = kind == FireballCastKind.Fireball ? 90 : 60;
                if (!CasterValid(pawn) || pawn.jobs == null || pawn.pather == null || tick < 0 || tick > int.MaxValue - 1200 - duration
                    || !evidence.Resolve(pawn, archive, out _, out _) || !KindAccess(kind, archive) || !TargetValid(kind, pawn, target)
                    || !ExactDefs(kind, out var jobDef, out _) || !archive.CanBeginFireball(expectedPaidSequence, tick)
                    || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.Fireball, out _)) return false;
                var old = archive.FireballPreparation;
                // Reconcile only a valid orphan, never repair corrupted archive data.
                if (old?.Status == FireballPreparationStatus.Preparing
                    && (!(pawn.jobs.curDriver is JobDriver_CastFireball driver) || driver.Generation != old.Generation
                        || !old.Owns(pawn, pawn.CurJob, old.Generation))) old.Cancel();
                if (!archive.CanPrepareFireball(expectedPreparationGeneration)) return false;
                var job = JobMaker.MakeJob(jobDef, target);
                pending = FireballPreparationState.CreateFor(kind, pawn, target, job, expectedPreparationGeneration, expectedPaidSequence, archive.Binding, tick);
                archive.PrepareFireball(pending);
                pawn.jobs.StartJob(job, JobCondition.InterruptForced, resumeCurJobAfterwards: false);
                if (pawn.CurJob != job || !(pawn.jobs.curDriver is JobDriver_CastFireball current) || current.job != job
                    || !current.Bind(expectedPreparationGeneration, evidence)) { pending.Cancel(); return false; }
                return true;
            }
            catch { pending?.Cancel(); return false; }
            finally { PaidCastDispatch.Exit(pawn); }
        }
        internal static bool Rebind(JobDriver_CastFireball driver, long preparationKey, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => RebindKind(FireballCastKind.Fireball, driver, preparationKey, registry, mode, selectors);
        internal static bool RebindFireclaw(JobDriver_CastFireball driver, long preparationKey, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => RebindKind(FireballCastKind.Fireclaw, driver, preparationKey, registry, mode, selectors);
        static bool RebindKind(FireballCastKind kind, JobDriver_CastFireball driver, long key, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => driver != null && PawnCareerRepository.TryGet(driver.pawn)?.FireballPreparation?.Kind == kind
                && driver.Bind(key, new FireballCastEvidence(registry, mode, selectors));
        static bool KindAccess(FireballCastKind kind, PawnCareerArchive archive) => kind == FireballCastKind.Fireball
            || (kind == FireballCastKind.Fireclaw && archive?.Ledger.GetFamily("InnerFire")?.Build?.Rank("Core2") == 3);
        internal static bool CasterValid(Pawn pawn) => FireboltHitDescriptor.Living(pawn) && pawn.thingIDNumber > 0 && !pawn.Downed
            && pawn.stances != null && !pawn.stances.stunner.Stunned && !pawn.stances.curStance.StanceBusy;
        internal static bool TargetValid(Pawn pawn, LocalTargetInfo target)
            => TargetValid(FireballCastKind.Fireball, pawn, target);
        static bool TargetValid(FireballCastKind kind, Pawn pawn, LocalTargetInfo target)
        {
            if (!target.IsValid || pawn?.Map == null) return false;
            if (target.HasThing) {
                var thing = target.Thing;
                if (thing == pawn || thing.Destroyed || !thing.Spawned || thing.Map != pawn.Map
                    || !(thing is Pawn victim ? !victim.Dead : thing is Building)) return false;
            } else if (target.Cell == pawn.Position) return false;
            if (!target.Cell.InBounds(pawn.Map)) return false;
            if (kind == FireballCastKind.Fireclaw && (target.Cell == pawn.Position || pawn.Map.roofGrid.RoofAt(target.Cell)?.isThickRoof == true)) return false;
            return pawn.Position.InBounds(pawn.Map) && target.Cell.InBounds(pawn.Map)
                && pawn.Position.DistanceToSquared(target.Cell) <= (kind == FireballCastKind.Fireball ? 14400 : 1600)
                && GenSight.LineOfSight(pawn.Position, target.Cell, pawn.Map)
                && FireMageTargeting.Allows(pawn, target, kind == FireballCastKind.Fireball ? 120f : 40f, true, true);
        }
        static bool ExactDefs(FireballCastKind kind, out JobDef job, out ThingDef projectile)
        {
            if (kind == FireballCastKind.Fireclaw)
            {
                job = DefDatabase<JobDef>.GetNamedSilentFail("TM_ReforgeFireclaw");
                projectile = DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawProjectile");
                var clawDamage = DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireclawDamage");
                return job != null && job.driverClass == typeof(JobDriver_CastFireball) && !job.suspendable
                    && projectile != null && projectile.thingClass == typeof(Projectile_Fireclaw) && projectile.category == ThingCategory.Projectile
                    && projectile.projectile != null && projectile.projectile.speed == 200f && projectile.projectile.flyOverhead
                    && !projectile.projectile.alwaysFreeIntercept && projectile.projectile.explosionRadius == 0f
                    && clawDamage != null && clawDamage.workerClass == typeof(DamageWorker_Fireclaw) && projectile.projectile.damageDef == clawDamage;
            }
            job = DefDatabase<JobDef>.GetNamedSilentFail("TM_ReforgeFireball");
            projectile = DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballProjectile");
            var damage = DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireballDamage");
            return kind == FireballCastKind.Fireball && job != null && job.driverClass == typeof(JobDriver_CastFireball) && !job.suspendable
                && projectile != null && projectile.thingClass == typeof(Projectile_Fireball) && projectile.category == ThingCategory.Projectile
                && projectile.projectile != null && projectile.projectile.speed == 20f && !projectile.projectile.flyOverhead
                && projectile.projectile.explosionRadius == 0f && damage != null && damage.workerClass == typeof(DamageWorker_Fireball)
                && projectile.projectile.damageDef == damage;
        }
        internal static bool Validate(JobDriver_CastFireball driver, bool handoff)
        {
            var pawn = driver.pawn;
            var archive = PawnCareerRepository.TryGet(pawn);
            var p = archive?.FireballPreparation;
            if (archive == null || !archive.IsValid || p == null || p.Status != FireballPreparationStatus.Preparing
                || !p.Owns(pawn, driver.job, driver.Generation) || pawn.CurJob != driver.job || pawn.jobs.curDriver != driver
                || !CasterValid(pawn) || pawn.Map != p.Map || pawn.Position != p.Source || !KindAccess(p.Kind, archive) || !TargetValid(p.Kind, pawn, p.Target)
                || (p.Target.Thing is Pawn target && target.Downed && !p.StartedDowned) || !driver.TimingValid(p)
                || !ExactDefs(p.Kind, out var jobDef, out _) || driver.job.def != jobDef
                || !archive.CanBeginFireball(p.PaidSequence, FireboltHitDescriptor.Now)
                || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.Fireball, out _)) return false;
            return handoff || (driver.Evidence != null && driver.Evidence.Resolve(pawn, archive, out _, out _));
        }
        internal static void Cancel(JobDriver_CastFireball driver)
        {
            var pending = PawnCareerRepository.TryGet(driver.pawn)?.FireballPreparation;
            if (pending != null && pending.Owns(driver.pawn, driver.job, driver.Generation)) pending.Cancel();
        }
        // Immutable completion snapshot: current ranks may improve during preparation, never during dispatch.
        internal class LaunchPlan : IPaidProjectileLaunch<Projectile>
        {
            internal readonly JobDriver_CastFireball Driver;
            internal readonly PawnCareerArchive Archive;
            internal readonly FireballPreparationState Pending;
            internal readonly CareerProviderBinding Binding;
            internal readonly ThingDef Def;
            internal readonly IntVec3 TargetCell;
            internal readonly int Tick, Core, Passive;
            internal readonly float EquipmentFactor;
            internal readonly CastExecutionState Receipt;
            internal LaunchPlan(JobDriver_CastFireball driver, PawnCareerArchive archive, ThingDef def, int core, int passive, CastExecutionState receipt)
            { Driver = driver; Archive = archive; Pending = archive.FireballPreparation; Binding = archive.Binding;
                Receipt = receipt; Def = def; Tick = FireboltHitDescriptor.Now; Core = core; Passive = passive; TargetCell = Pending.Target.Cell;
                if (!FireMageEquipment.TryCapture(driver.pawn, out EquipmentFactor)) throw new InvalidOperationException("Invalid equipment power snapshot"); }
            ThingDef IPaidProjectileLaunch<Projectile>.Def => Def;
            IntVec3 IPaidProjectileLaunch<Projectile>.Source => Pending.Source;
            Map IPaidProjectileLaunch<Projectile>.Map => Pending.Map;
            LocalTargetInfo IPaidProjectileLaunch<Projectile>.Target => Pending.Target;
            string IPaidProjectileLaunch<Projectile>.CreationFailure => "Unexpected Core2 creation result";
            string IPaidProjectileLaunch<Projectile>.BoundaryName => "Fireball";
            bool IPaidProjectileLaunch<Projectile>.CreationMatches(Projectile candidate) => Pending.CandidateMatches(candidate);
            void IPaidProjectileLaunch<Projectile>.BeginPaidDispatch(Projectile candidate)
            {
                if (candidate is Projectile_Fireball ball) ball.BeginPaidDispatch();
                else ((Projectile_Fireclaw)candidate).BeginPaidDispatch();
            }
            void IPaidProjectileLaunch<Projectile>.RecordCandidate(Projectile candidate) => Pending.RecordCandidate(candidate);
            bool IPaidProjectileLaunch<Projectile>.Matches(Projectile candidate, bool launched) => Matches(candidate, launched);
            bool IPaidProjectileLaunch<Projectile>.TryStampAndMatch(Projectile candidate)
                => candidate is Projectile_Fireball fireball ? fireball.TryStampPaid(this) && fireball.PaidSnapshotMatches(this)
                    : ((Projectile_Fireclaw)candidate).TryStampPaid((FireclawLaunchPlan)this) && ((Projectile_Fireclaw)candidate).PaidSnapshotMatches((FireclawLaunchPlan)this);
            internal bool Matches(Projectile bolt, bool launched)
            {
                var pawn = Driver.pawn;
                return FireboltHitDescriptor.Now == Tick && PawnCareerRepository.TryGet(pawn) == Archive && Archive.IsValid
                    && Archive.FireballPreparation == Pending && Archive.FireballCast == Receipt && Pending.Matches(Archive.Binding)
                    && Receipt.Status == CastExecutionStatus.Executing && Pending.Status == FireballPreparationStatus.Dispatching
                    && Driver.DispatchLatched && Pending.Owns(pawn, Driver.job, Driver.Generation)
                    && pawn.CurJob == Driver.job && pawn.jobs.curDriver == Driver && !Driver.ended
                    && CasterValid(pawn) && pawn.Map == Pending.Map && pawn.Position == Pending.Source
                    && KindAccess(Pending.Kind, Archive) && TargetValid(Pending.Kind, pawn, Pending.Target) && Pending.Target.Cell == TargetCell
                    && (!(Pending.Target.Thing is Pawn victim) || !victim.Downed || Pending.StartedDowned)
                    && Driver.Evidence.Resolve(pawn, Archive, out int core, out int passive) && core == Core && passive == Passive
                    && FireMageEquipment.TryCapture(pawn, out float equipment) && equipment == EquipmentFactor
                    && ExactDefs(Pending.Kind, out var currentDef, out var currentProjectile) && Driver.job.def == currentDef && currentProjectile == Def && Pending.CandidateMatches(bolt)
                    && Pending.Candidate == bolt && !bolt.Destroyed && bolt.Spawned && bolt.Map == Pending.Map && bolt.Position == Pending.Source
                    && (!launched || (Pending.Kind == FireballCastKind.Fireball
                        ? ((Projectile_Fireball)bolt).NativeLaunchMatches(pawn, Pending.Source, Pending.Target)
                        : ((Projectile_Fireclaw)bolt).NativeLaunchMatches(pawn, Pending.Source, Pending.Target)));
            }
            internal FireballDescriptor CreateDescriptor(Projectile_Fireball bolt)
                => FireballDescriptor.CreatePaid(bolt, Driver.pawn, Binding, Core, Passive, Pending.PaidSequence, Pending.Generation, EquipmentFactor);
        }
        internal sealed class FireclawLaunchPlan : LaunchPlan
        {
            internal FireclawLaunchPlan(JobDriver_CastFireball driver, PawnCareerArchive archive, ThingDef def, int core, int passive, CastExecutionState receipt)
                : base(driver, archive, def, core, passive, receipt) { }
            internal FireclawBinding CreateBinding(Projectile_Fireclaw carrier)
            {
                if (Core != 3 || Pending.Kind != FireballCastKind.Fireclaw || !carrier.NativeLaunchMatches(Driver.pawn, out var actualSource)
                    || actualSource != Pending.Source) return null;
                return FireclawBinding.CreatePaid(carrier, Driver.pawn, Binding, Passive, actualSource, Pending.PaidSequence, Pending.Generation, EquipmentFactor);
            }
        }
        internal static bool Complete(JobDriver_CastFireball driver)
        {
            var pawn = driver.pawn;
            if (!PaidCastDispatch.TryEnter(pawn)) { Cancel(driver); return false; }
            Projectile candidate = null;
            CastExecutionState receipt = null;
            FireballPreparationState pending = null;
            try
            {
                if (!Validate(driver, false)) { Cancel(driver); return false; }
                var archive = PawnCareerRepository.TryGet(pawn); pending = archive.FireballPreparation;
                int tick = FireboltHitDescriptor.Now;
                if (tick != pending.StartTick + pending.Duration || !driver.Evidence.Resolve(pawn, archive, out int core, out int passive)
                    || !ExactDefs(pending.Kind, out _, out var def) || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.Fireball, out var payment))
                { pending.Cancel(); return false; }
                receipt = archive.BeginFireball(pending.PaidSequence, tick);
                pending.Dispatch(); driver.LatchDispatch();
                var plan = pending.Kind == FireballCastKind.Fireclaw ? new FireclawLaunchPlan(driver, archive, def, core, passive, receipt)
                    : new LaunchPlan(driver, archive, def, core, passive, receipt);
                PaidProjectileDispatch.Dispatch(plan, payment, pawn, ref candidate);
                receipt.Finish(true); pending.Finish(true);
                if (candidate is Projectile_Fireball finishedBall) finishedBall.FinishPaidLaunch();
                else ((Projectile_Fireclaw)candidate).FinishPaidLaunch();
                return true;
            }
            catch (Exception exception)
            {
                FireballPreparationState.RevokeAndClean(candidate);
                if (receipt != null) { receipt.Finish(false, exception.ToString()); pending?.Finish(false); }
                else pending?.Cancel();
                return false;
            }
            finally { PaidCastDispatch.Exit(pawn); }
        }
    }
}
#endif
