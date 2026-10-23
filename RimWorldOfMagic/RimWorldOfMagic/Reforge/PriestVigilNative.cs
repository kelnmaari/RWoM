#if RW17
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    // Exact selected Priest reservation and active-job witnesses. Native Need remains
    // the only amount; this table contains references, never a balance or allocator.
    internal static class PriestVigilNative
    {
        sealed class Runtime
        {
            internal Pawn Pawn;internal PawnCareerArchive Archive;internal PriestCoreExecutionState Core;internal PriestCorePreparationState Pending;
            internal Need_Mana Need;internal CompAbilityUserMagic Comp;internal Game Game;
        }
        static readonly ConditionalWeakTable<Pawn,Runtime> owners=new ConditionalWeakTable<Pawn,Runtime>();
        static bool Finite(float value)=>SupportWoundHealing.Finite(value);
        static Runtime Capture(Pawn p,PawnCareerArchive a,PriestCorePreparationState pending)=>new Runtime{Pawn=p,Archive=a,Core=a?.PriestCore,Pending=pending,
            Need=p?.needs?.TryGetNeed<Need_Mana>(),Comp=p?.GetCompAbilityUserMagic(),Game=Current.Game};
        static bool Identity(Runtime r)=>r!=null && r.Pawn!=null && r.Game!=null && r.Game==Current.Game && PawnCareerRepository.TryGet(r.Pawn)==r.Archive
            && r.Archive?.PriestCore==r.Core && r.Core?.Pending==r.Pending && r.Pending?.Caster==r.Pawn && r.Pending.PawnId==r.Pawn.GetUniqueLoadID()
            && r.Need!=null && r.Need.GetType()==typeof(Need_Mana) && r.Pawn.needs?.TryGetNeed<Need_Mana>()==r.Need && r.Comp!=null
            && r.Comp.parent==r.Pawn && r.Pawn.GetCompAbilityUserMagic()==r.Comp && r.Pawn.AllComps.Contains(r.Comp);
        static bool Frame(Runtime r)=>Identity(r) && Finite(r.Need.CurLevel) && r.Need.CurLevel>=0 && r.Need.CurLevel<=r.Pending.Storage
            && r.Need.MaxLevel==r.Pending.Nominal && 2f*r.Comp.maxMP==r.Pending.Storage;
        internal static bool Install(Pawn p,PawnCareerArchive a,PriestCorePreparationState pending)
        {
            var r=Capture(p,a,pending);if(!Frame(r) || !a.IsValid || pending.CastKind!=PriestCastKind.Vigil || !pending.Preparing)return false;
            owners.Remove(p);owners.Add(p,r);return true;
        }
        internal static void Forget(Pawn p){if(p!=null)owners.Remove(p);}
        internal static bool PreparingCurrent(Pawn p)
        {
            var a=PawnCareerRepository.TryGet(p);var pending=a?.PriestCore?.Pending;
            return pending?.CastKind==PriestCastKind.Vigil && pending.Preparing && owners.TryGetValue(p,out var r) && r.Pending==pending && Frame(r)
                && a.IsValid && PriestGameplay.Owner(p).Owner==CareerOwner.Reforge && ResourceDiscipline.TryGetRevision(p,out _);
        }
        internal static bool PaymentReady(Pawn p,Need_Mana need,string ability,out PriestCorePreparationState token,out float held)
        {
            token=null;held=0;var core=PawnCareerRepository.TryGet(p)?.PriestCore;var pending=core?.Pending;
            if(pending?.CastKind!=PriestCastKind.Vigil || !pending.Preparing && !pending.Dispatching)return true;
            if(!owners.TryGetValue(p,out var r) || r.Pending!=pending || r.Need!=need || !Frame(r))return false;
            var receipt=core.ReceiptOrdinary(PriestCastKind.Vigil)?.Vigil;
            if(pending.Dispatching && (receipt==null || receipt.Fee || receipt.Status!=PriestCoreReceiptStatus.Claimed))return false;
            token=pending;held=ability==PriestCastPolicy.Vigil?0f:.60f*pending.Nominal;return true;
        }
        internal static bool PaymentCurrent(Pawn p,Need_Mana need,string ability,PriestCorePreparationState token,float held)
            =>PaymentReady(p,need,ability,out var now,out float amount) && token==now && held==amount
                && (token==null || ability!=PriestCastPolicy.Vigil || token.Dispatching);
        // No recursive Owner resolution here: retirement uses the already captured
        // native reservation before destroying the failing ownership evidence.
        static bool Settle(Runtime r)
        {
            var p=r?.Pending;if(p==null || !p.Preparing)return true;
            if(r.Archive?.PriestCore!=r.Core || r.Core.Pending!=p || PawnCareerRepository.TryGet(r.Pawn)!=r.Archive)return false;
            bool exact=Frame(r);int tick=FireboltHitDescriptor.Now;
            if(tick<p.StartTick || tick>int.MaxValue-6000){r.Core.RejectVigil();return false;}
            PriestCastReceipt receipt=null;
            try
            {
                receipt=r.Core.ClaimVigil(p,true,tick);
                if(!exact || !r.Need.TryCrownDebit(r.Comp,r.Need.CurLevel,.06f*p.Nominal)){r.Core.FinishOrdinary(receipt,false);return false;}
                r.Core.ConfirmVigil(receipt,null,r.Archive.Binding);r.Core.FinishOrdinary(receipt,true);return true;
            }
            catch {if(receipt!=null)r.Core.FinishOrdinary(receipt,false);else r.Core.RejectVigil();return false;}
        }
        internal static void Cancel(Pawn pawn,PriestCorePreparationState pending)
        {
            if(pending==null || pending.CastKind!=PriestCastKind.Vigil || !pending.Preparing)return;
            if(pawn!=null && owners.TryGetValue(pawn,out var r) && r.Pending==pending){Settle(r);return;}
            // A missing runtime witness can claim a terminal failure, never spend
            // a replacement Need or turn an interrupted published hold free.
            var a=PawnCareerRepository.TryGet(pawn);if(a?.PriestCore?.Pending!=pending)return;
            var missing=Capture(pawn,a,pending);missing.Need=null;Settle(missing);
        }
        internal static void Retire(Pawn pawn)
        {
            var core=PawnCareerRepository.TryGet(pawn)?.PriestCore;if(core==null)return;
            if(core.Pending?.CastKind==PriestCastKind.Vigil && core.Pending.Preparing)Cancel(pawn,core.Pending);
            core.VigilEffect?.Retire();Forget(pawn);
        }
        internal static bool SettleLoaded(Pawn pawn,PawnCareerArchive archive)
        {
            var pending=archive?.PriestCore?.Pending;if(pending?.CastKind!=PriestCastKind.Vigil || !pending.Preparing)return true;
            var r=Capture(pawn,archive,pending);
            // Called only after trusted ResourceDiscipline.TryRebind, before Enter.
            if(!archive.IsValid || archive.PriestManaProfile?.Matches(archive.Binding)!=true || !PriestGameplay.ExactIdentity(pawn))return false;
            owners.Remove(pawn);owners.Add(pawn,r);return Settle(r);
        }
        internal static bool BeforeCapacityChange(Pawn p,Need_Mana need,CompAbilityUserMagic comp,float nominal,float storage)
        {
            if(p==null || !owners.TryGetValue(p,out var r) || !r.Pending.Preparing)return true;
            if(r.Need!=need || r.Comp!=comp){Settle(r);return false;}
            return nominal==r.Pending.Nominal && storage==r.Pending.Storage || Settle(r);
        }
        internal static float BeforeNativeReduction(Pawn p,Need_Mana need,float before,float requested)
        {
            float delta=requested-before;
            if(delta>=0 || p==null)return requested;
            if(!owners.TryGetValue(p,out var r))
            {
                var pending=PawnCareerRepository.TryGet(p)?.PriestCore?.Pending;
                return pending?.CastKind==PriestCastKind.Vigil && pending.Preparing?before:requested;
            }
            if(!r.Pending.Preparing)return requested;
            if(r.Need!=need){Settle(r);return requested;}
            return requested<.60f*r.Pending.Nominal && Settle(r)?need.CurLevel+delta:requested;
        }
        internal static float BeforeNativeDebit(Pawn p,Need_Mana need,float before,float debit)
            =>BeforeNativeReduction(p,need,before,before-debit);
        internal static bool AllowNeedTick(Pawn p)
        {
            var pending=PawnCareerRepository.TryGet(p)?.PriestCore?.Pending;
            return pending?.CastKind!=PriestCastKind.Vigil || !pending.Preparing || owners.TryGetValue(p,out var r) && r.Pending==pending;
        }
        sealed class TargetVerb:Verb{protected override bool TryCastShot()=>false;}
        internal static bool Target(Pawn caster,LocalTargetInfo target)
        {
            var map=caster?.Map;var center=target.Cell;
            if(caster==null || map==null || target.HasThing || !target.IsValid || !center.InBounds(map) || center.Fogged(map) || !center.Walkable(map)
                || (caster.Position-center).LengthHorizontalSquared>=625 || (caster.Position-center).LengthHorizontalSquared>25)return false;
            var verb=new TargetVerb{caster=caster,verbTracker=new VerbTracker(caster),verbProps=new VerbProperties{verbClass=typeof(TargetVerb),range=25,requireLineOfSight=true}};
            return verb.TryFindShootLineFromTo(caster.Position,target,out _);
        }
        internal static PriestVigilState Plan(PriestCorePreparationState pending,CareerProviderBinding binding,int tick)
        {
            if(pending==null || !Target(pending.Caster,pending.TargetInfo))return null;
            var all=pending.Map.mapPawns.AllPawnsSpawned.ToArray();
            if(all.Any(p=>p==null || p.thingIDNumber<0) || all.Select(p=>p.thingIDNumber).Distinct().Count()!=all.Length || all.Count(p=>p==pending.Caster)!=1)return null;
            var eligible=all.Where(p=>SupportPatientPolicy.Valid(pending.Caster,p,SupportPatientMode.Allied) && (p.Position-pending.Center).LengthHorizontalSquared<=25)
                .Select(p=>new {Pawn=p,Score=Score(p),Distance=(p.Position-pending.Center).LengthHorizontalSquared}).ToArray();
            if(eligible.Any(x=>double.IsNaN(x.Score) || double.IsInfinity(x.Score) || x.Score<0))return null;
            return PriestVigilState.Create(pending,binding,tick,eligible.OrderByDescending(x=>x.Score).ThenBy(x=>x.Distance).ThenBy(x=>x.Pawn.thingIDNumber).Take(4).Select(x=>x.Pawn).ToArray());
        }
        static double Score(Pawn patient)
        {
            var list=patient.health.hediffSet.hediffs;if(list.Any(h=>h==null || h.pawn!=patient || h.loadID<0 || !Finite(h.Severity)) || list.Select(h=>h.loadID).Distinct().Count()!=list.Count)return double.NaN;
            return list.OfType<Hediff_Injury>().Where(h=>SupportWoundHealing.Eligible(patient,h)).Sum(h=>(double)h.Severity);
        }
        internal static bool ActiveCurrent(Pawn p,PawnCareerArchive a,PriestVigilState effect,object pressure=null)
        {
            var core=a?.PriestCore;var receipt=core?.ReceiptOrdinary(PriestCastKind.Vigil);var pending=core?.Pending;
            if(effect==null || effect.Ended || !effect.LifeCurrent || effect.Pressure!=null && effect.Pressure!=pressure || p==null || p.Destroyed || !p.Spawned || p.Dead || p.Downed
                || p.Map!=effect.Map || p.Position!=effect.Source || p.stances==null || p.stances.stunner.Stunned || PawnCareerRepository.TryGet(p)!=a
                || !core.CanonicalVigil(effect,receipt) || receipt.Status!=PriestCoreReceiptStatus.Completed || !receipt.PaidConfirmed || receipt.Vigil.Fee
                || !effect.MatchesCommit(receipt.Vigil,a.Binding) || !a.IsValid || !(p.jobs?.curDriver is JobDriver_CastPriestCore driver)
                || !driver.ActiveTiming(pending) || p.CurJob!=driver.job || !pending.Owns(p,driver.job,driver.Generation)
                || driver.Evidence==null || !driver.Evidence.ResolveCast(p,a,PriestCastKind.Vigil,out int rank,out _,out _) || rank!=1
                || !owners.TryGetValue(p,out var r) || r.Pending!=pending || !Identity(r))return false;
            return PriestGameplay.Owner(p).Owner==CareerOwner.Reforge && ResourceDiscipline.TryGetRevision(p,out _);
        }
        internal static bool IsChannel(JobDriver_CastPriestCore driver)
        {
            var a=PawnCareerRepository.TryGet(driver?.pawn);var effect=a?.PriestCore?.VigilEffect;
            // Keeping the exact native job alive while its hit is pending is not
            // pulse/pool authority. Tick and candidate checks still reject nested use.
            return driver!=null && ActiveCurrent(driver.pawn,a,effect,effect?.Pressure);
        }
        internal static void Tick(Pawn p,PawnCareerArchive a)
        {
            var effect=a?.PriestCore?.VigilEffect;if(effect==null || effect.Ended)return;
            // Original harmful pressure blocks nested pulses without retiring its
            // triggering pool before the enclosing damage settlement.
            if(effect.Pressure!=null)return;
            if(!ActiveCurrent(p,a,effect)){effect.Retire();return;}
            PriestDefensiveNative.RegisterVigil(p,a,effect);
            effect.Visit(FireboltHitDescriptor.Now,()=>ActiveCurrent(p,a,effect));
        }
        internal static void Rebind(Pawn p,PawnCareerArchive a)
        {
            var core=a?.PriestCore;var effect=core?.VigilEffect;if(effect==null || effect.Ended)return;
            var pending=core.Pending;
            if(pending==null || !(p.jobs?.curDriver is JobDriver_CastPriestCore d) || !pending.RebindJob(p,d.job,d.Generation)){effect.Retire();return;}
            owners.Remove(p);owners.Add(p,Capture(p,a,pending));
            if(!d.BindActive() || !ActiveCurrent(p,a,effect)){effect.Retire();return;}PriestDefensiveNative.RegisterVigil(p,a,effect);
        }
        internal static PriestVigilState PressureEnter(Pawn pawn,object scope)
        {
            var a=PawnCareerRepository.TryGet(pawn);var effect=a?.PriestCore?.VigilEffect;
            if(!ActiveCurrent(pawn,a,effect))return null;effect.Pressure=scope;return effect;
        }
        internal static void PressureClose(PriestVigilState effect,object scope)
        {if(effect!=null && effect.Pressure==scope){effect.Retire();effect.Pressure=null;}}
    }
}
#endif
