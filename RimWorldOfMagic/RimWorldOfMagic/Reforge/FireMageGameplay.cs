#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.AI;

namespace TorannMagic.Reforge
{
    // One production registration and live authority source. A saved binding is only identity.
    internal static class FireMageGameplay
    {
        internal const string RegistrationId = "TorannMagic.InnerFire.Gameplay";
        internal const string ProviderId = "Reforge.InnerFire.Gameplay";
        internal const string ProviderVersion = "1";
        internal const string PilotPolicy = "fire-mage-pilot-v1";
        internal const string PackageId = "torann.arimworldofmagic";
        // Integrated contribution, assessment, prepaid NPC and failure routes passed focused gates.
        internal static bool ReleaseRoutesComplete => true;
        static readonly CareerSelector selector = new CareerSelector(PackageId, "InnerFire", 0);
        static readonly ConditionalWeakTable<PawnCareerArchive, Session> sessions = new ConditionalWeakTable<PawnCareerArchive, Session>();
        static readonly ConditionalWeakTable<Pawn, object> enrollment = new ConditionalWeakTable<Pawn, object>();
        static readonly object enrollmentToken = new object();
        static CareerRegistry registry;
        internal static CareerRegistry Registry
        {
            get
            {
                if (registry == null)
                {
                    bool ready = ReleaseRoutesComplete && FireMageLoadedContract.Valid(out _);
                    registry = new CareerRegistry(new[] { new CareerRegistration(RegistrationId, "InnerFire", new[] { selector },
                        CareerRegistry.ClassicCompatibilityProviderId, ProviderId, ProviderVersion,
                        ready ? CareerReadiness.Ready : CareerReadiness.Unvalidated, new string[0]) });
                }
                return registry;
            }
        }
        internal static bool Available(out string reason)
        {
            if (ProcessStartup.ActiveMode != "Reforge" || ProcessStartup.Configuration.MultiplayerPresent)
            { reason = "Reforge requires a supported single-player process restart."; return false; }
            if (!ReleaseRoutesComplete) { reason = "The experimental Fire Mage gameplay routes have not passed their release gate."; return false; }
            if (!FireMageLoadedContract.Valid(out reason)) return false;
            if (Registry.Resolve(ProcessStartup.ActiveMode, new[] { selector }).Owner != CareerOwner.Reforge)
            { reason = "The immutable provider registration is unavailable."; return false; }
            reason = null; return true;
        }
        internal static bool IsProductionBinding(PawnCareerArchive a)
            => a?.Binding != null && (a.Binding.RegistrationId == RegistrationId || a.Binding.ProviderId == ProviderId);
        internal static bool IsProductionIdentity(string registration, string provider, string version)
            => registration == RegistrationId && provider == ProviderId && version == ProviderVersion;
        internal static bool BlocksClassic(Pawn p)
            => p != null && (IsProductionBinding(PawnCareerRepository.TryGet(p)) || enrollment.TryGetValue(p, out _)
                || FireMageRaid.BlocksLegacyBeforeEnrollment(p));
        internal static CareerSelector[] Selectors(Pawn p) => ProductionCareers.Selectors(p);
        internal static bool ExactIdentity(Pawn p)
        {
            var live = Selectors(p);
            var comp = InnerFireSourceCast.Comp(p);
            return live.Length == 1 && live[0].Equals(selector) && comp != null && comp.customClass == null
                && (comp.AdvancedClasses == null || comp.AdvancedClasses.Count == 0)
                && p.GetCompAbilityUserMight()?.customClass == null;
        }
        sealed class Session
        {
            internal Pawn Pawn;
            internal PawnCareerArchive Archive;
            internal bool Bound, Retired, Retiring, Rebuilding;
            internal string Reason;
        }
        // Called by repository attachment/reference binding. Does not confer live authority.
        internal static void ObserveArchive(Pawn p, PawnCareerArchive a)
        {
            if (p == null || a == null || !IsProductionBinding(a)) return;
            if (!sessions.TryGetValue(a, out var s))
                sessions.Add(a, new Session { Pawn = p, Archive = a, Reason = "Runtime ownership has not been reconstructed." });
            else if (s.Pawn != p) Retire(s, "The saved career was attached to another pawn.");
        }
        // CareerAuthority invokes this only for the production IDs, before consulting a caller snapshot.
        internal static bool CurrentEvidence(PawnCareerArchive a, CareerRegistry suppliedRegistry, string mode, out string reason)
        {
            if (!IsProductionBinding(a)) { reason = null; return true; }
            if (!sessions.TryGetValue(a, out var s)) { reason = "Missing live production owner."; return false; }
            reason = s.Reason;
            if (s.Retired || !s.Bound || s.Retiring) return false;
            if(!a.IsValid)
            {
                reason="The saved career data no longer satisfies its committed contract.";
                Retire(s,reason);return false;
            }
            if (PawnCareerRepository.TryGet(s.Pawn) != a || !ReferenceEquals(suppliedRegistry, Registry)
                || mode != ProcessStartup.ActiveMode || !Available(out reason)
                || CampaignBoundary.PolicyFor(Current.Game) != PilotPolicy || !ExactIdentity(s.Pawn) || !FireMageLoadedContract.NativePawn(s.Pawn)
                || a.CareerOrigin == null || !a.CareerOrigin.Matches(a) || a.Assessment == null || a.CombatContribution == null || a.ResearchContribution == null
                || a.CareerOrigin.RequestId != null && a.NpcState?.Matches(s.Pawn,a) != true)
            {
                reason = reason ?? "The actual campaign, class or provider no longer matches this career.";
                Retire(s, reason); return false;
            }
            reason = null; return true;
        }
        static void Retire(Session s, string reason)
        {
            if (s.Retired || s.Retiring) return;
            s.Retiring = true; s.Retired = true; s.Bound = false; s.Reason = reason;
            try
            {
                // Settle the frozen native fee before invalidating native resource evidence.
                CrownCast.Withdraw(s.Pawn);
                FireMageAssessment.Lost(s.Pawn);
                InnerFireSourceCast.Off(s.Pawn);
                ResourceDiscipline.Forget(s.Pawn);
                AshReader.Forget(s.Pawn);
                FireMageResearch.Unbind(s.Pawn);
                FireMageCombat.Unbind(s.Pawn);
                FireMageAppraisal.PermanentChanged(s.Pawn);
                s.Archive.FireboltPreparation?.Cancel();
                s.Archive.FireballPreparation?.Cancel();
            }
            finally { s.Retiring = false; }
        }
        internal static void ForgetRuntime(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            if (a != null && sessions.TryGetValue(a, out var s)) Retire(s, "Runtime reconstruction is required.");
        }
        internal static CareerAuthorityDecision Owner(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            return CareerAuthority.Resolve(a, Registry, ProcessStartup.ActiveMode, Selectors(p));
        }
        internal static bool EffectOwnerCurrent(Pawn p, PawnCareerArchive a)
            => !IsProductionBinding(a) || p != null && PawnCareerRepository.TryGet(p) == a
                && CurrentEvidence(a, Registry, ProcessStartup.ActiveMode, out _);
        internal static bool ConfigureMap(Map map)
        {
            if(map==null || Current.Game?.Maps?.Contains(map)!=true)return false;
            if(CampaignBoundary.PolicyFor(Current.Game)!=PilotPolicy || !Available(out _))
            {FireMageCombatMap.Disable(map);return false;}
            return FireMageCombatMap.Enable(map);
        }
        internal static string Suspension(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            if (a != null && sessions.TryGetValue(a, out var s) && s.Reason != null) return s.Reason;
            return Owner(p).Reason.ToString();
        }
        internal static void OfferNewPlayerCareer(Pawn p)
        {
            if (p == null || PawnCareerRepository.TryGet(p) != null || !p.IsColonist || !ExactIdentity(p)
                || !FireMageLoadedContract.NativeBody(p) || CampaignBoundary.PolicyFor(Current.Game) != PilotPolicy || !Available(out _)) return;
            enrollment.GetValue(p, _ => enrollmentToken);
        }
        internal static void OfferStartingCareer(Pawn p)
        {
            if (p == null || PawnCareerRepository.TryGet(p) != null || !ExactIdentity(p)
                || !FireMageLoadedContract.NativeBody(p) || CampaignBoundary.PolicyFor(Current.Game) != PilotPolicy || !Available(out _)) return;
            enrollment.GetValue(p, _ => enrollmentToken);
        }
        internal static void IdentityChanged(Pawn p)
        {
            if (p != null && !ExactIdentity(p)) enrollment.Remove(p);
            var a = PawnCareerRepository.TryGet(p);
            if (IsProductionBinding(a)) CurrentEvidence(a, Registry, ProcessStartup.ActiveMode, out _);
        }
        internal static bool Initialize(Pawn p)
        {
            if (p == null) return false;
            var a = PawnCareerRepository.TryGet(p);
            if (IsProductionBinding(a)) return Rebind(p);
            if (!enrollment.TryGetValue(p, out _) || a != null || !ExactIdentity(p) || !Available(out _)
                || CampaignBoundary.PolicyFor(Current.Game) != PilotPolicy || !FireMageLoadedContract.NativePawn(p)) return false;
            return InitializeFresh(p,null);
        }
        internal static bool InitializeNpc(Pawn p,string requestId)
        {
            if (p == null || !FireMageRaid.Authorizes(p,requestId) || PawnCareerRepository.TryGet(p) != null
                || !ExactIdentity(p) || !Available(out _) || CampaignBoundary.PolicyFor(Current.Game) != PilotPolicy
                || !FireMageLoadedContract.NativePawn(p)) return false;
            return InitializeFresh(p,requestId);
        }
        internal static bool RevokeNpcAdmission(Pawn p,string requestId)
            => RevokeNpcAdmissions(new[]{p},requestId)>0;
        internal static int RevokeNpcAdmissions(IEnumerable<Pawn> pawns,string requestId)
        {
            var retire=new List<Session>();int count=0;
            // The caller snapshots its owned roster and latches the request terminal first.
            // This complete pass is pure saved-state invalidation, before any native callback.
            foreach(var p in pawns.Distinct())
            {
                var a=PawnCareerRepository.TryGet(p);
                if(!IsProductionBinding(a) || a.CareerOrigin?.RevokeNpcAdmission(a,requestId)!=true)continue;
                count++;
                if(sessions.TryGetValue(a,out var s))retire.Add(s);
            }
            Exception failure=null;
            foreach(var s in retire)
                try{Retire(s,"The exact prepaid NPC request failed.");}
                catch(Exception e){if(failure==null)failure=e;}
            if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            return count;
        }
        internal static void InitializePending(Pawn p)
        {
            // Acquiring a class after the native comp's one-time initialization may add
            // its need later in the same tick. Retry only the explicit admission token.
            if(p!=null && enrollment.TryGetValue(p,out _))Initialize(p);
        }
        static bool InitializeFresh(Pawn p,string npcRequest)
        {
            var ledger = new ProgressionLedger("firemage:" + Guid.NewGuid().ToString("N"));
            ledger.ActivateFamily("InnerFire");
            var a = PawnCareerRepository.Attach(p, ledger);
            a.AttachBinding(Registry.Resolve(ProcessStartup.ActiveMode, Selectors(p)));
            a.AttachCareerOrigin(npcRequest==null?FireMageOrigin.CreatePlayer(a):FireMageOrigin.CreateNpc(a,npcRequest));
            if(npcRequest!=null)a.AttachNpcState(FireMageNpcState.Create(p,a,npcRequest));
            ObserveArchive(p, a);
            var s = sessions.GetValue(a, _ => null);
            s.Bound = true; s.Retired = false; s.Reason = null;
            try
            {
                a.AttachResearchContribution(FireMageResearchState.Create(p, a));
                a.AttachAssessment(FireMageAssessmentState.Create(p, a));
                a.AttachCombatContribution(FireMageCombatState.Create(p, a));
                if (!ResourceDiscipline.TryBind(p, a, Registry, ProcessStartup.ActiveMode, Selectors(p)))
                    throw new InvalidOperationException("The native mana profile could not be bound.");
                InnerFireSourceCast.Comp(p).ResolveEnchantments();
                if (!ResourceDiscipline.TryGetRevision(p, out _) || !FireMageResearch.Bind(p, a.ResearchContribution, Registry,
                    ProcessStartup.ActiveMode, Selectors(p))) throw new InvalidOperationException("Native gameplay evidence could not be initialized.");
                if (!FireMageAssessment.Bind(p, a.Assessment, Registry, ProcessStartup.ActiveMode, Selectors(p))
                    || !FireMageCombat.Bind(p, a.CombatContribution, Registry, ProcessStartup.ActiveMode, Selectors(p), q => FireMageAssessment.View(q)?.Active == true))
                    throw new InvalidOperationException("Contribution/assessment ownership could not be initialized.");
                ConfigureMap(p.Map);
                AshReader.TryBind(p, a, Registry, ProcessStartup.ActiveMode, Selectors(p));
                FireMageAppraisal.PermanentChanged(p);
                enrollment.Remove(p); return true;
            }
            catch (Exception e) { enrollment.Remove(p); Retire(s, e.Message); return false; }
        }
        internal static bool Rebind(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            if (!IsProductionBinding(a)) return false;
            ObserveArchive(p, a); var s = sessions.GetValue(a, _ => null);
            if (s.Rebuilding) return false;
            if (s.Bound && !s.Retired) return CurrentEvidence(a, Registry, ProcessStartup.ActiveMode, out _);
            string reason = null;
            if (!a.IsValid || !ExactIdentity(p) || !Available(out reason) || CampaignBoundary.PolicyFor(Current.Game) != PilotPolicy
                || !FireMageLoadedContract.NativePawn(p) || a.ManaProfile == null || a.ResearchContribution == null
                || a.CareerOrigin == null || !a.CareerOrigin.Matches(a) || a.Assessment == null || a.CombatContribution == null
                || a.CareerOrigin.RequestId != null && a.NpcState?.Matches(p,a) != true)
            { s.Reason = reason ?? "The saved gameplay profile cannot be reconstructed."; return false; }
            s.Rebuilding = true; s.Bound = true; s.Retired = false; s.Reason = null;
            try
            {
                var selectors = Selectors(p); var comp = InnerFireSourceCast.Comp(p);
                if (!ResourceDiscipline.TryRebind(p, a, Registry, ProcessStartup.ActiveMode, selectors))
                    throw new InvalidOperationException("Saved native mana identity is unavailable.");
                // Rebuild the selected aura frame before comparing a saved Crown N/S hold.
                if (a.InnerFireSource?.Phase == InnerFireSourcePhase.Active)
                {
                    if (!InnerFireSourceCast.RebindActive(p, a.InnerFireSource.Generation, Registry, ProcessStartup.ActiveMode, selectors))
                        comp.ResolveEnchantments();
                }
                else comp.ResolveEnchantments();
                if (!ResourceDiscipline.TryGetRevision(p, out _)) throw new InvalidOperationException("The final native resource frame is unavailable.");
                var driver = p.jobs?.curDriver;
                if (driver is JobDriver_CastCrown crown)
                {
                    if (!CrownCast.Rebind(crown, crown.Generation, Registry, ProcessStartup.ActiveMode, selectors)) CrownCast.CancelLoaded(p);
                }
                else if (a.Crown?.Phase == CrownPhase.Preparing) CrownCast.CancelLoaded(p);
                if (driver is JobDriver_CastFirebolt bolt)
                    PaidFireboltCast.Rebind(bolt, bolt.Generation, Registry, ProcessStartup.ActiveMode, selectors);
                else a.FireboltPreparation?.Cancel();
                if (driver is JobDriver_CastFireball ball)
                {
                    if (a.FireballPreparation?.Kind == FireballCastKind.Fireclaw)
                        PaidFireballCast.RebindFireclaw(ball, ball.Generation, Registry, ProcessStartup.ActiveMode, selectors);
                    else PaidFireballCast.Rebind(ball, ball.Generation, Registry, ProcessStartup.ActiveMode, selectors);
                }
                else a.FireballPreparation?.Cancel();
                if (driver is JobDriver_CastInnerFire inner)
                    InnerFireSourceCast.Rebind(inner, inner.Generation, Registry, ProcessStartup.ActiveMode, selectors);
                if (!FireMageResearch.Bind(p, a.ResearchContribution, Registry, ProcessStartup.ActiveMode, selectors))
                    throw new InvalidOperationException("The exact saved research state could not be rebound.");
                if (!FireMageAssessment.Bind(p, a.Assessment, Registry, ProcessStartup.ActiveMode, selectors)
                    || !FireMageCombat.Bind(p, a.CombatContribution, Registry, ProcessStartup.ActiveMode, selectors, q => FireMageAssessment.View(q)?.Active == true))
                    throw new InvalidOperationException("The exact saved contribution/assessment states could not be rebound.");
                ConfigureMap(p.Map);
                AshReader.TryBind(p, a, Registry, ProcessStartup.ActiveMode, selectors); return true;
            }
            catch (Exception e) { Retire(s, e.Message); return false; }
            finally { s.Rebuilding = false; }
        }
        internal static bool Purchase(Pawn p, string line)
        {
            if (Owner(p).Owner != CareerOwner.Reforge || FireMageNpc.EnemyOnly(p)) return false;
            var a = PawnCareerRepository.TryGet(p);
            if (!a.Ledger.PurchaseRank("InnerFire", line, FireMageLoadedContract.NativePawn(p))) return false;
            InnerFireSourceCast.Comp(p).ResolveEnchantments();
            AshReader.TryBind(p, a, Registry, ProcessStartup.ActiveMode, Selectors(p));
            FireMageAppraisal.PermanentChanged(p);
            return true;
        }
        internal static void ProgressChanged(Pawn p, int beforeLevel)
        {
            if (Owner(p).Owner != CareerOwner.Reforge) return;
            var f = PawnCareerRepository.TryGet(p).Ledger.GetFamily("InnerFire");
            if (f.Level == beforeLevel) return;
            InnerFireSourceCast.Comp(p).ResolveEnchantments();
            FireMageAppraisal.PermanentChanged(p);
        }
    }
}
#endif
