#if RW17
using System;
using System.Runtime.CompilerServices;
using Verse;
namespace TorannMagic.Reforge
{
    // Dormant native ownership/resource and paid support lane. No campaign/UI/NPC release here.
    internal static class PriestGameplay
    {
        internal const string RegistrationId="TorannMagic.Priest.Gameplay", ProviderId="Reforge.Priest.Gameplay", ProviderVersion="1";
        static readonly CareerSelector selector=new CareerSelector(FireMageGameplay.PackageId,"Priest",0);
        static CareerRegistry registry;
        internal static CareerRegistry Registry => registry ?? (registry=new CareerRegistry(new[]{new CareerRegistration(
            RegistrationId,"Priest",new[]{selector},CareerRegistry.ClassicCompatibilityProviderId,ProviderId,ProviderVersion,CareerReadiness.Unvalidated,new string[0])}));
        // Task6 alone may replace this with a supported, separately versioned campaign policy.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool CampaignPermitted(Game game)=>false;
        sealed class Admission { internal Game Game; }
        sealed class Session
        {
            internal Pawn Pawn; internal PawnCareerArchive Archive; internal Game Game;
            internal bool Bound, Retired, Rebuilding, Initializing;
        }
        static readonly ConditionalWeakTable<Pawn,Admission> enrollment=new ConditionalWeakTable<Pawn,Admission>();
        static readonly ConditionalWeakTable<PawnCareerArchive,Session> sessions=new ConditionalWeakTable<PawnCareerArchive,Session>();
        internal static bool IsProductionBinding(PawnCareerArchive a)=>a?.Binding!=null
            && (a.Binding.RegistrationId==RegistrationId || a.Binding.ProviderId==ProviderId);
        internal static bool IsProductionIdentity(string registration,string provider,string version)
            =>registration==RegistrationId && provider==ProviderId && version==ProviderVersion;
        internal static bool BlocksClassic(Pawn p)=>p!=null && (IsProductionBinding(PawnCareerRepository.TryGet(p)) || enrollment.TryGetValue(p,out _));
        internal static bool ExactIdentity(Pawn p)
        {
            var selectors=ProductionCareers.Selectors(p);var c=InnerFireSourceCast.Comp(p);
            return selectors.Length==1 && selectors[0].Equals(selector) && c!=null && c.customClass==null
                && (c.AdvancedClasses==null || c.AdvancedClasses.Count==0) && p.GetCompAbilityUserMight()?.customClass==null
                && p.story.traits.allTraits.TrueForAll(t=>t.def.defName!="Priest" || t.def==TorannMagicDefOf.Priest);
        }
        static bool Available()=>Current.Game!=null && CampaignPermitted(Current.Game) && ProcessStartup.ActiveMode=="Reforge"
            && !ProcessStartup.Configuration.MultiplayerPresent && PriestLoadedContract.Valid()
            && Registry.Resolve(ProcessStartup.ActiveMode,new[]{selector}).Owner==CareerOwner.Reforge;
        internal static bool PatientObservationPermitted=>Available();
        internal static void ObserveArchive(Pawn p,PawnCareerArchive a)
        {
            if(p==null || !IsProductionBinding(a))return;
            if(!sessions.TryGetValue(a,out var s))sessions.Add(a,new Session{Pawn=p,Archive=a,Game=Current.Game});
            else if(s.Pawn!=p)Retire(s);
        }
        static void Retire(Session s){PriestVigilNative.Retire(s.Pawn);s.Retired=true;s.Bound=false;s.Archive?.PriestCore?.Retire();PriestNativePotency.Forget(s.Pawn);ResourceDiscipline.Forget(s.Pawn);enrollment.Remove(s.Pawn);}
        internal static void ForgetRuntime(Pawn p)
        {
            var a=PawnCareerRepository.TryGet(p);
            // LoadingVars forgets old memory; it is not live owner loss and must
            // never settle against the old pre-load native objects.
            if(a!=null && sessions.TryGetValue(a,out var s)){s.Retired=true;s.Bound=false;}
            PriestVigilNative.Forget(p);PriestNativePotency.Forget(p);ResourceDiscipline.Forget(p);if(p!=null)enrollment.Remove(p);
        }
        internal static bool CurrentEvidence(PawnCareerArchive a,CareerRegistry suppliedRegistry,string mode,out string reason)
        {
            reason="The native Priest owner is unavailable.";
            if(!IsProductionBinding(a) || !sessions.TryGetValue(a,out var s) || !s.Bound || s.Retired)return false;
            var b=a.Binding;
            if(!a.IsValid || b?.FamilyId!="Priest" || !IsProductionIdentity(b.RegistrationId,b.ProviderId,b.ProviderVersion)
                || !ReferenceEquals(suppliedRegistry,Registry) || mode!=ProcessStartup.ActiveMode || s.Game!=Current.Game
                || !Available() || PawnCareerRepository.TryGet(s.Pawn)!=a || a.OriginalPawnId!=s.Pawn.GetUniqueLoadID()
                || !ExactIdentity(s.Pawn) || !PriestLoadedContract.NativePawn(s.Pawn) || a.HasFireMagePayload
                || (!s.Initializing && a.PriestManaProfile?.Matches(b)!=true))
            { Retire(s);return false; }
            reason=null;return true;
        }
        internal static CareerAuthorityDecision Owner(Pawn p)=>CareerAuthority.Resolve(PawnCareerRepository.TryGet(p),Registry,ProcessStartup.ActiveMode,ProductionCareers.Selectors(p));
        internal static bool TryGetMedicalRanks(Pawn pawn,out int rehabilitation,out int quietMinistry)
        {
            rehabilitation=quietMinistry=0;var a=PawnCareerRepository.TryGet(pawn);
            if(pawn==null || a==null || !a.IsValid || !IsProductionBinding(a) || Owner(pawn).Owner!=CareerOwner.Reforge
                || a.Ledger.ActiveFamilyId!="Priest")return false;
            var build=a.Ledger.GetFamily("Priest")?.Build;if(build==null)return false;
            int r=build.Rank("Passive2"),q=build.Rank("Passive3");if(r<0 || r>5 || q<0 || q>5)return false;
            rehabilitation=r;quietMinistry=q;return true;
        }
        static void Offer(Pawn p,bool player)
        {
            if(p==null || PawnCareerRepository.TryGet(p)!=null || player && !p.IsColonist || !ExactIdentity(p)
                || !PriestLoadedContract.NativeBody(p) || !Available())return;
            enrollment.GetValue(p,_=>new Admission{Game=Current.Game});
        }
        internal static void OfferStartingCareer(Pawn p)=>Offer(p,false);
        internal static void OfferNewPlayerCareer(Pawn p)=>Offer(p,true);
        internal static void IdentityChanged(Pawn p)
        {
            if(p==null)return;
            if(!ExactIdentity(p))enrollment.Remove(p);
            var a=PawnCareerRepository.TryGet(p);if(IsProductionBinding(a))CurrentEvidence(a,Registry,ProcessStartup.ActiveMode,out _);
        }
        internal static void InitializePending(Pawn p){if(p!=null && enrollment.TryGetValue(p,out _))Initialize(p);}
        internal static bool Initialize(Pawn p)
        {
            if(p==null)return false;
            var a=PawnCareerRepository.TryGet(p);if(IsProductionBinding(a))return Rebind(p);
            if(a!=null || !enrollment.TryGetValue(p,out var admission) || admission.Game!=Current.Game
                || !Available() || !ExactIdentity(p) || !PriestLoadedContract.NativePawn(p))return false;
            var ledger=new ProgressionLedger("priest:"+Guid.NewGuid().ToString("N"));ledger.ActivateFamily("Priest");
            a=PawnCareerRepository.Attach(p,ledger);a.AttachBinding(Registry.Resolve(ProcessStartup.ActiveMode,ProductionCareers.Selectors(p)));
            ObserveArchive(p,a);var s=sessions.GetValue(a,_=>null);s.Bound=true;s.Initializing=true;
            try
            {
                if(!ResourceDiscipline.TryBind(p,a,Registry,ProcessStartup.ActiveMode,ProductionCareers.Selectors(p)))return Fail(s);
                s.Initializing=false;InnerFireSourceCast.Comp(p).ResolveEnchantments();
                if(!ResourceDiscipline.TryGetRevision(p,out _))return Fail(s);
                enrollment.Remove(p);return true;
            }
            catch { return Fail(s); }
            finally { s.Initializing=false; }
        }
        static bool Fail(Session s){Retire(s);return false;}
        internal static bool Rebind(Pawn p)
        {
            var a=PawnCareerRepository.TryGet(p);if(!IsProductionBinding(a))return false;
            ObserveArchive(p,a);var s=sessions.GetValue(a,_=>null);
            if(s.Rebuilding)return false;
            if(s.Bound && !s.Retired)return CurrentEvidence(a,Registry,ProcessStartup.ActiveMode,out _);
            if(!a.IsValid || !Available() || !ExactIdentity(p) || !PriestLoadedContract.NativePawn(p)
                || a.PriestManaProfile?.Matches(a.Binding)!=true || a.HasFireMagePayload)return Fail(s);
            s.Rebuilding=true;s.Bound=true;s.Retired=false;s.Game=Current.Game;
            try
            {
                if(!ResourceDiscipline.TryRebind(p,a,Registry,ProcessStartup.ActiveMode,ProductionCareers.Selectors(p)))return Fail(s);
                if(!PriestVigilNative.SettleLoaded(p,a))return Fail(s);
                InnerFireSourceCast.Comp(p).ResolveEnchantments();
                if(!ResourceDiscipline.TryGetRevision(p,out _))return Fail(s);
                var pending=a.PriestCore?.Pending;
                if(pending?.Preparing==true && (!(p.jobs?.curDriver is JobDriver_CastPriestCore driver) || !PaidPriestCoreCast.Rebind(driver)))pending.Cancel();
                PriestDefensiveNative.Rebind(p,a);
                PriestVigilNative.Rebind(p,a);
                return true;
            }
            catch { return Fail(s); }
            finally { s.Rebuilding=false; }
        }
        internal static void Tick(Pawn pawn)
        {
            if(pawn==null || Scribe.mode!=LoadSaveMode.Inactive || Current.Game==null)return;
            var archive=PawnCareerRepository.TryGet(pawn);
            if(archive?.PriestCore==null)return;
            if(Owner(pawn).Owner!=CareerOwner.Reforge){archive.PriestCore.Retire();return;}
            PaidPriestCoreCast.TickCircle(pawn,archive);
            PriestDefensiveNative.Tick(pawn,archive);
            PriestVigilNative.Tick(pawn,archive);
        }
    }
}
#endif
