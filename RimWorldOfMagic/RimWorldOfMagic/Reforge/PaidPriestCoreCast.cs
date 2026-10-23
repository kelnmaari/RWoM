#if RW17
using System;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal static class PaidPriestCoreCast
    {
        static string Ability(PriestCoreKind kind)=>kind==PriestCoreKind.AdvancedHeal?PriestCastPolicy.AdvancedHeal
            :kind==PriestCoreKind.HealingCircle?PriestCastPolicy.HealingCircle:kind==PriestCoreKind.Purify?PriestCastPolicy.Purify:null;
        static bool ExactDef(out JobDef def)
        {def=DefDatabase<JobDef>.GetNamedSilentFail("TM_ReforgePriestCore");return def!=null && def.driverClass==typeof(JobDriver_CastPriestCore) && !def.suspendable && def.playerInterruptible && !def.casualInterruptible;}
        static bool CasterValid(Pawn pawn)=>pawn!=null && !pawn.Destroyed && pawn.Spawned && !pawn.Dead && !pawn.Downed
            && pawn.Map!=null && pawn.Position.InBounds(pawn.Map) && pawn.stances!=null && !pawn.stances.stunner.Stunned && !pawn.stances.curStance.StanceBusy;
        static bool TargetValid(Pawn pawn,PriestCoreKind kind,LocalTargetInfo target,PriestCorePolicy policy)
        {
            if(policy==null || !target.IsValid)return false;
            if(kind==PriestCoreKind.HealingCircle)return !target.HasThing && PriestHealingCircle.CanTarget(pawn,pawn.Map,target.Cell,policy);
            if(!(target.Thing is Pawn patient))return false;
            return kind==PriestCoreKind.AdvancedHeal?SupportPatientPolicy.AdvancedHealTarget(pawn,patient,policy)
                :kind==PriestCoreKind.Purify && PriestPurify.Create(pawn,patient,policy,()=>true)!=null;
        }
        internal static bool Begin(Pawn pawn,PriestCoreKind kind,LocalTargetInfo target,long expectedGeneration,long expectedPaidSequence)
            =>PriestCoreExecutionState.KindValid(kind) && BeginOrdinary(pawn,(PriestCastKind)(int)kind,target,expectedGeneration,expectedPaidSequence);
        static bool TargetOrdinary(Pawn pawn,PriestCastKind kind,LocalTargetInfo target,int doctrine)
        {
            if(PriestOwnedCastPolicy.TryCore(kind,out var core))return TargetValid(pawn,core,target,PriestCoreExecutionState.Neutral(core));
            if(kind==PriestCastKind.Vigil)return PriestVigilNative.Target(pawn,target);
            return target.Thing is Pawn patient && PriestDefensiveNative.Target(pawn,patient,kind,doctrine,true);
        }
        internal static bool BeginOrdinary(Pawn pawn,PriestCastKind kind,LocalTargetInfo target,long expectedGeneration,long expectedPaidSequence)
        {
            if(pawn==null || !PaidCastDispatch.TryEnter(pawn))return false;
            PriestCorePreparationState pending=null;
            try
            {
                int tick=FireboltHitDescriptor.Now;PriestOwnedCastPolicy.TryGet(kind,out var policy);
                var evidence=PriestCoreCastEvidence.CaptureCast(pawn,kind);var archive=PawnCareerRepository.TryGet(pawn);
                if(archive?.PriestCore?.VigilEffect!=null && !archive.PriestCore.VigilEffect.Ended)return false;
                if(kind==PriestCastKind.Vigil && archive?.PriestCore?.Circle!=null && !archive.PriestCore.Circle.Ended)return false;
                if(evidence==null || !CasterValid(pawn) || !ExactDef(out var def) || policy==null || !evidence.ResolveCast(pawn,archive,kind,out _,out _,out int doctrine)
                    || !TargetOrdinary(pawn,kind,target,doctrine) || !NativeManaPayment.TryPrepareFor(pawn,policy.AbilityId,out _))return false;
                var core=archive.PriestCore;
                if(core==null)
                {
                    if(expectedGeneration!=1 || expectedPaidSequence!=1)return false;
                    core=PriestCoreExecutionState.Create(pawn,archive.Binding);
                }
                var old=core.Pending;
                if(old?.Preparing==true && (!(pawn.jobs.curDriver is JobDriver_CastPriestCore existing) || existing.Generation!=old.Generation
                    || !old.Owns(pawn,pawn.CurJob,old.Generation)))old.Cancel();
                if(archive.PriestCore!=null)PriestDefensiveNative.Tick(pawn,archive);
                if(!core.CanPrepareOrdinary(kind,expectedGeneration,expectedPaidSequence,tick))return false;
                if(kind==PriestCastKind.HealingCircle && PriestHealingCircle.Create(pawn,pawn.Map,target.Cell,PriestCoreExecutionState.Neutral(PriestCoreKind.HealingCircle),core.EffectSequence+1,archive.Binding,tick)==null)return false;
                if(kind==PriestCastKind.Vigil?!core.UpgradeForVigil(archive.Binding,pawn.GetUniqueLoadID()):(int)kind>=3 && !core.UpgradeForDefense(archive.Binding,pawn.GetUniqueLoadID()))return false;
                if(archive.PriestCore==null)archive.AttachPriestCore(core);
                var job=JobMaker.MakeJob(def,target);
                pending=PriestCorePreparationState.CreateOrdinary(pawn,kind,target,job,expectedGeneration,expectedPaidSequence,core.EffectSequence+1,tick);
                core.Prepare(pending);
                if(kind==PriestCastKind.Vigil && !PriestVigilNative.Install(pawn,archive,pending)){pending.Cancel();return false;}
                pawn.jobs.StartJob(job,JobCondition.InterruptForced,resumeCurJobAfterwards:false);
                if(pawn.CurJob!=job || !(pawn.jobs.curDriver is JobDriver_CastPriestCore driver) || driver.job!=job || !driver.Bind(evidence))
                {pending.Cancel();return false;}
                return true;
            }
            catch {pending?.Cancel();return false;}
            finally {PaidCastDispatch.Exit(pawn);}
        }
        internal static bool Validate(JobDriver_CastPriestCore driver,bool handoff)
        {
            if(driver?.DispatchLatched==true)return PriestVigilNative.IsChannel(driver);
            var pawn=driver?.pawn;var a=PawnCareerRepository.TryGet(pawn);var core=a?.PriestCore;var p=core?.Pending;
            var evidence=handoff?PriestCoreCastEvidence.CaptureCast(pawn,p?.CastKind??(PriestCastKind)(-1)):driver?.Evidence;
            if(pawn==null || a==null || !a.IsValid || p==null || !p.Preparing || !p.Owns(pawn,driver.job,driver.Generation)
                || driver.CastKind!=p.CastKind || pawn.CurJob!=driver.job || pawn.jobs.curDriver!=driver || !CasterValid(pawn)
                || pawn.Map!=p.Map || pawn.Position!=p.Source || !driver.TimingValid(p) || !ExactDef(out var def) || driver.job.def!=def
                || evidence==null || !evidence.ResolveCast(pawn,a,p.CastKind,out _,out _,out int doctrine)
                || !TargetOrdinary(pawn,p.CastKind,p.TargetInfo,doctrine) || !PriestOwnedCastPolicy.TryGet(p.CastKind,out var metadata)
                || p.CastKind==PriestCastKind.Vigil && !PriestVigilNative.PreparingCurrent(pawn)
                || !NativeManaPayment.TryPrepareFor(pawn,metadata.AbilityId,out _))return false;
            // Initial StartJob pre-toil check precedes the caller's opaque bind. It still needs live production ownership.
            return true;
        }
        internal static void Cancel(JobDriver_CastPriestCore driver)
        {
            var p=PawnCareerRepository.TryGet(driver?.pawn)?.PriestCore?.Pending;
            if(p!=null && p.Owns(driver.pawn,driver.job,driver.Generation))
            {p.Cancel();if(p.CastKind==PriestCastKind.Vigil)PawnCareerRepository.TryGet(driver.pawn)?.PriestCore?.VigilEffect?.Retire();}
        }
        internal static bool Rebind(JobDriver_CastPriestCore driver)
        {
            if(driver==null)return false;var p=PawnCareerRepository.TryGet(driver.pawn)?.PriestCore?.Pending;
            if(p==null || !p.Preparing || !p.RebindJob(driver.pawn,driver.job,driver.Generation))return false;
            return driver.Bind(PriestCoreCastEvidence.CaptureCast(driver.pawn,p.CastKind));
        }
        sealed class Plan
        {
            internal readonly JobDriver_CastPriestCore Driver;internal readonly PawnCareerArchive Archive;internal readonly PriestCoreExecutionState Core;
            internal readonly PriestCorePreparationState Pending;internal readonly PriestNativePotency.Evidence Potency;
            internal readonly int Rank,Hands,Doctrine,Tick;internal readonly PriestCorePolicy Policy;internal readonly IntVec3 TargetCell;
            internal PriestCastReceipt Receipt;internal PriestAdvancedHeal Heal;internal PriestPurify Purify;internal PriestHealingCircle Circle;internal PriestDefensiveState Defense;
            internal PriestVigilState Vigil;
            PatientLifeToken sourceLife,targetLife;
            internal Plan(JobDriver_CastPriestCore driver,PawnCareerArchive archive,PriestNativePotency.Evidence potency,int rank,int hands,int doctrine,int tick)
            {Driver=driver;Archive=archive;Core=archive.PriestCore;Pending=Core.Pending;Potency=potency;Rank=rank;Hands=hands;Tick=tick;
                Doctrine=doctrine;Policy=potency==null?null:PriestCorePolicy.Create(Pending.Kind,rank,hands,potency.ArcaneFactor);TargetCell=Pending.TargetInfo.Cell;}
            bool BaseCurrent()
            {
                var pawn=Driver.pawn;
                return FireboltHitDescriptor.Now==Tick && PawnCareerRepository.TryGet(pawn)==Archive && Archive.PriestCore==Core && Archive.IsValid
                    && (sourceLife==null || PatientLifeRepository.Matches(pawn,sourceLife)) && (targetLife==null || PatientLifeRepository.Matches(Pending.Target,targetLife))
                    && Core.Pending==Pending && Pending.Owns(pawn,Driver.job,Driver.Generation) && pawn.CurJob==Driver.job && pawn.jobs.curDriver==Driver && !Driver.ended
                    && CasterValid(pawn) && pawn.Map==Pending.Map && pawn.Position==Pending.Source && Pending.TargetInfo.Cell==TargetCell
                    && (Policy!=null?TargetValid(pawn,Pending.Kind,Pending.TargetInfo,Policy):TargetOrdinary(pawn,Pending.CastKind,Pending.TargetInfo,Doctrine))
                    && Driver.Evidence!=null && Driver.Evidence.ResolveCast(pawn,Archive,Pending.CastKind,out int rank,out int hands,out int doctrine) && rank==Rank && hands==Hands && doctrine==Doctrine;
            }
            bool PotencyCurrent()=>Potency!=null?Policy!=null && Potency.Current():(int)Pending.CastKind>=3 && (int)Pending.CastKind<=5;
            internal bool Admission()=>Pending.Preparing && BaseCurrent() && PotencyCurrent() && (Circle==null || Circle.ReadyForCommit()) && (Defense==null || Defense.ReadyForCommit()) && (Vigil==null || Vigil.ReadyForCommit());
            internal bool DebitCurrent()=>Pending.Dispatching && Driver.DispatchLatched && Receipt!=null && Receipt.Same(Core.ReceiptOrdinary(Pending.CastKind))
                && Receipt.Status==PriestCoreReceiptStatus.Claimed && BaseCurrent() && PotencyCurrent() && (Circle==null || Circle.ReadyForCommit()) && (Defense==null || Defense.ReadyForCommit()) && (Vigil==null || Vigil.ReadyForCommit());
            internal bool EffectCurrent()=>Pending.Dispatching && Driver.DispatchLatched && Receipt!=null && Receipt.Same(Core.ReceiptOrdinary(Pending.CastKind))
                && Receipt.Status==PriestCoreReceiptStatus.Paid && Receipt.PaidConfirmed && BaseCurrent()
                && (Pending.Kind!=PriestCoreKind.HealingCircle || Core.Canonical(Circle,Receipt.Core))
                && (Defense==null || Core.CanonicalDefense(Defense,Receipt)) && (Vigil==null || Core.CanonicalVigil(Vigil,Receipt));
            internal bool Prepare()
            {
                if(!Admission())return false;
                sourceLife=PatientLifeRepository.ObserveLiving(Driver.pawn);if(sourceLife==null)return false;
                if(Pending.Kind==PriestCoreKind.AdvancedHeal || Pending.Kind==PriestCoreKind.Purify){targetLife=PatientLifeRepository.ObserveLiving(Pending.Target);if(targetLife==null)return false;}
                if(Pending.Kind==PriestCoreKind.AdvancedHeal)Heal=PriestAdvancedHeal.Create(Driver.pawn,Pending.Target,Policy,EffectCurrent);
                else if(Pending.Kind==PriestCoreKind.Purify)Purify=PriestPurify.Create(Driver.pawn,Pending.Target,Policy,EffectCurrent);
                else if(Pending.CastKind==PriestCastKind.HealingCircle)Circle=PriestHealingCircle.Create(Driver.pawn,Pending.Map,Pending.Center,Policy,Pending.EffectIdentity,Archive.Binding,Tick);
                else if(Pending.CastKind==PriestCastKind.Vigil)Vigil=PriestVigilNative.Plan(Pending,Archive.Binding,Tick);
                else Defense=PriestDefensiveNative.Plan(Driver.pawn,Pending.Target,Pending.CastKind,Rank,Doctrine,Pending.EffectIdentity,Archive.Binding,Tick);
                if(Circle!=null && !Circle.BindLife() || Defense!=null && !Defense.BindLife() || Vigil!=null && !Vigil.BindLife())return false;
                return (Heal!=null || Purify!=null || Circle!=null || Defense!=null || Vigil!=null) && Admission();
            }
            internal bool Execute()
            {
                if(!EffectCurrent())return false;
                if(Heal!=null){var result=Heal.Execute();return result.AuthorityCurrent && result.NativeOperationsCompleted;}
                if(Purify!=null){var result=Purify.Execute();return result.AuthorityCurrent && result.NativeOperationsCompleted;}
                if(Defense!=null)return Defense.Attach(EffectCurrent) && EffectCurrent();
                if(Vigil!=null)return Vigil.ReadyForCommit() && EffectCurrent();
                Circle.Visit(Driver.pawn,Pending.Map,Receipt.EffectIdentity,Archive.Binding,"Priest.tree.v1",Tick,EffectCurrent);
                // A lawful first pulse can exhaust its budget without ending. An ended
                // first Visit signals terminal failure, including untrusted native observation.
                return Circle.IsValid && !Circle.Ended && EffectCurrent();
            }
        }
        internal static bool Complete(JobDriver_CastPriestCore driver)
        {
            var pawn=driver?.pawn;if(pawn==null || !PaidCastDispatch.TryEnter(pawn))return false;
            PriestCastReceipt receipt=null;PriestCoreExecutionState core=null;PriestCorePreparationState pending=null;
            try
            {
                if(!Validate(driver,false)){Cancel(driver);return false;}
                var a=PawnCareerRepository.TryGet(pawn);core=a.PriestCore;pending=core.Pending;int tick=FireboltHitDescriptor.Now;
                if(tick!=pending.StartTick+pending.Duration){pending.Cancel();return false;}
                PriestNativePotency.Evidence potency=null;
                if(!PriestOwnedCastPolicy.TryGet(pending.CastKind,out var metadata)){pending.Cancel();return false;}
                bool refreshed;
                if(metadata.RequiresNativePotency)refreshed=PriestNativePotency.TryCapture(pawn,out potency);
                else{InnerFireSourceCast.Comp(pawn).ResolveEnchantments();refreshed=ResourceDiscipline.TryGetRevision(pawn,out var revision) && revision!=null;}
                if(!refreshed
                    || !Validate(driver,false) || !driver.Evidence.ResolveCast(pawn,a,pending.CastKind,out int rank,out int hands,out int doctrine))
                {pending.Cancel();return false;}
                var plan=new Plan(driver,a,potency,rank,hands,doctrine,tick);
                if(!plan.Prepare() || !NativeManaPayment.TryPrepareFor(pawn,metadata.AbilityId,out var payment) || !plan.Admission())
                {pending.Cancel();return false;}
                receipt=core.ClaimOrdinary(pending,rank,hands,doctrine,potency?.ArcaneFactor??1f,tick);driver.LatchDispatch();plan.Receipt=receipt;
                if(!plan.DebitCurrent() || !payment.TryDebit()){core.FinishOrdinary(receipt,false);return false;}
                if(plan.Vigil!=null)core.ConfirmVigil(receipt,plan.Vigil,a.Binding);else core.ConfirmOrdinary(receipt,plan.Circle,plan.Defense,a.Binding);
                bool success=plan.Execute();core.FinishOrdinary(receipt,success);
                if(success && plan.Defense!=null)PriestDefensiveNative.Register(pawn,a,plan.Defense);
                return success;
            }
            catch {if(receipt!=null)core?.FinishOrdinary(receipt,false);else {pending?.Cancel();Cancel(driver);}return false;}
            finally {PaidCastDispatch.Exit(pawn);}
        }
        internal static void TickCircle(Pawn pawn,PawnCareerArchive archive)
        {
            var core=archive?.PriestCore;var circle=core?.Circle;var receipt=core?.Receipt(PriestCoreKind.HealingCircle);
            if(circle==null || circle.Ended)return;
            Func<bool> current=()=>PawnCareerRepository.TryGet(pawn)==archive && archive.PriestCore==core && archive.IsValid
                && circle.LifeCurrent
                && core.Canonical(circle,receipt) && receipt!=null && receipt.Status==PriestCoreReceiptStatus.Completed && receipt.PaidConfirmed
                && receipt.Caster==pawn && pawn.Map==receipt.Map && receipt.CircleMatches(circle,archive.Binding)
                && PriestGameplay.Owner(pawn).Owner==CareerOwner.Reforge;
            // A first-pulse callback can reenter CompTick before dispatch completes. It is already in progress.
            if(receipt?.Status==PriestCoreReceiptStatus.Paid && core.Pending?.Dispatching==true)return;
            if(!current()){circle.Retire();return;}
            try {circle.Visit(pawn,receipt.Map,receipt.EffectIdentity,archive.Binding,"Priest.tree.v1",FireboltHitDescriptor.Now,current);}
            catch {circle.Retire();}
        }
    }
}
#endif
