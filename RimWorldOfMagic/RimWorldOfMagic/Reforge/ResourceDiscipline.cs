#if RW17
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;
namespace TorannMagic.Reforge
{
    // Trusted ordinary-adult InnerFire capacity: Discipline plus earned post-tree mastery.
    // Both are additive against the frozen base; Native Need_Mana is the sole spendable balance.
    internal static class ResourceDiscipline
    {
        internal abstract class Frame { }
        internal abstract class Revision { }
        sealed class RevisionData : Revision { }
        sealed class Evidence
        {
            internal readonly Pawn Pawn;
            internal readonly PawnCareerArchive Archive;
            internal readonly CompAbilityUserMagic Comp;
            internal readonly Need_Mana Need;
            internal readonly TrustedManaProfile Profile;
            readonly CareerRegistry registry;
            readonly string mode;
            readonly CareerSelector[] selectors;
            internal int AppliedRank;
            internal double AppliedMastery;
            internal bool Reconstructing;
            internal float Capacity;
            internal Revision Version;
            internal FrameData Active;
            internal Evidence(Pawn pawn, PawnCareerArchive archive, CareerRegistry registry, string mode, CareerSelector[] selectors,
                CompAbilityUserMagic comp, Need_Mana need, TrustedManaProfile profile, int rank, bool reconstructing)
            {
                Pawn=pawn; Archive=archive; this.registry=registry; this.mode=mode; this.selectors=selectors?.ToArray();
                Comp=comp; Need=need; Profile=profile; AppliedRank=rank; Reconstructing=reconstructing;
                AppliedMastery=reconstructing ? archive.Ledger.MasteryPercent(profile.Family,true,false) : 0d;
            }
            internal bool Resolve(out int rank, out double mastery)
            {
                rank=0; mastery=0d;
                if (!Eligible(Pawn,Archive,Comp,Need) || !Profile.Matches(Archive)) return false;
                var authority=CareerAuthority.Resolve(Archive,registry,mode,selectors);
                if (authority.Owner != CareerOwner.Reforge || authority.Reason != CareerAuthorityReason.Ready || authority.FamilyId != Profile.Family) return false;
                rank=Archive.Ledger.GetFamily(Profile.Family).Build.Rank("ResourceDiscipline");
                mastery=Archive.Ledger.MasteryPercent(Profile.Family,true,false);
                return rank >= 0 && rank <= 5 && !double.IsNaN(mastery) && !double.IsInfinity(mastery) && mastery >= 0d && mastery < 30d;
            }
        }
        sealed class FrameData : Frame
        {
            internal readonly Evidence E;
            internal readonly int Rank;
            internal readonly double Mastery;
            internal readonly float OldM, OldR, Nominal, Storage;
            internal float Amount;
            internal readonly bool Reconcile;
            internal bool Valid=true, Prepared, Committed, Completed;
            internal float Candidate, CandidateM, CandidateR;
            internal FrameData(Evidence e, int rank, double mastery)
            {
                E=e; Rank=rank; Mastery=mastery; Amount=e.Need.CurLevel; OldM=e.Comp.maxMP; OldR=e.Comp.mpRegenRate;
                Nominal=e.Need.MaxLevel; Storage=2f*OldM; Reconcile=!e.Reconstructing && (rank != e.AppliedRank || mastery != e.AppliedMastery);
                Valid=Finite(Amount) && Amount >= 0f && Finite(OldM) && OldM > 0f && Finite(OldR)
                    && Finite(Nominal) && Nominal > 0f && Finite(Storage) && Storage > 0f
                    && (e.Reconstructing || Amount <= Storage);
            }
        }
        static readonly ConditionalWeakTable<Pawn,Evidence> states=new ConditionalWeakTable<Pawn,Evidence>();
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Eligible(Pawn p, PawnCareerArchive a, CompAbilityUserMagic c, Need_Mana n)
            => p != null && p.thingIDNumber > 0 && !p.Destroyed && !p.Dead
                && p.RaceProps?.Humanlike == true && p.ageTracker != null && p.ageTracker.AgeBiologicalYears >= 13
                && a != null && ReferenceEquals(a,PawnCareerRepository.TryGet(p)) && a.IsValid
                && a.OriginalPawnId == p.GetUniqueLoadID() && (a.Ledger.ActiveFamilyId == "InnerFire" || a.Ledger.ActiveFamilyId == "Priest")
                && c != null && c.parent == p && p.AllComps.Contains(c) && p.GetCompAbilityUserMagic() == c
                && n != null && n.GetType() == typeof(Need_Mana) && p.needs?.TryGetNeed<Need_Mana>() == n;

        // First enrollment creates the descriptor explicitly. No startup/provider/UI caller is enabled here.
        internal static bool TryBind(Pawn pawn, PawnCareerArchive archive, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => Bind(pawn,archive,registry,mode,selectors,false);
        // After loading, fresh raw native inputs reconstruct capacity while preserving the saved amount.
        // This deliberately does not infer an old applied rank or baseline from loaded/default maxMP.
        internal static bool TryRebind(Pawn pawn, PawnCareerArchive archive, CareerRegistry registry, string mode, CareerSelector[] selectors)
            => Bind(pawn,archive,registry,mode,selectors,true);
        static bool Bind(Pawn pawn, PawnCareerArchive archive, CareerRegistry registry, string mode, CareerSelector[] selectors, bool reconstruct)
        {
            if (pawn == null) return false;
            states.TryGetValue(pawn,out var old);
            if (old?.Active != null) { old.Active.Valid=false; Forget(pawn); return false; }
            var c=pawn.GetCompAbilityUserMagic(); var n=pawn.needs?.TryGetNeed<Need_Mana>();
            if (!Eligible(pawn,archive,c,n)) { Forget(pawn); return false; }
            var authority=CareerAuthority.Resolve(archive,registry,mode,selectors);
            var profile=TrustedManaProfile.Read(archive);
            if (authority.Owner != CareerOwner.Reforge || authority.Reason != CareerAuthorityReason.Ready || (authority.FamilyId != "InnerFire" && authority.FamilyId != "Priest")
                || reconstruct && profile == null || profile != null && !profile.Matches(archive))
            { Forget(pawn); return false; }
            // Exact repeated binds retain observed bonuses/revision; they cannot erase a pending loss.
            if (old != null && old.Archive == archive && old.Comp == c && old.Need == n && old.Resolve(out _,out _)) return true;
            if (!reconstruct && profile != null) { Forget(pawn); return false; }
            Forget(pawn);
            if (profile == null) { TrustedManaProfile.Attach(archive); profile=TrustedManaProfile.Read(archive); }
            if (profile == null) return false;
            int rank=archive.Ledger.GetFamily(profile.Family).Build.Rank("ResourceDiscipline");
            var e=new Evidence(pawn,archive,registry,mode,selectors,c,n,profile,reconstruct?rank:0,reconstruct);
            if (!e.Resolve(out _,out _)) return false;
            states.Add(pawn,e);return true;
        }
        internal static void Forget(Pawn pawn)
        {
            if (pawn == null) return;
            if (states.TryGetValue(pawn,out var e)) { if (e.Active != null)e.Active.Valid=false; e.Version=null; }
            states.Remove(pawn);
        }
        internal static Frame Enter(CompAbilityUserMagic comp)
        {
            var p=comp.Pawn;
            if (p == null || !states.TryGetValue(p,out var e)) return null;
            if (e.Active != null) { e.Active.Valid=false; e.Version=null; return new FrameData(e,0,0d) { Valid=false }; }
            if (e.Comp != comp || !e.Resolve(out int rank,out double mastery)) { Forget(p); return null; }
            var f=new FrameData(e,rank,mastery);e.Active=f;
            if (!f.Valid)e.Version=null;
            return f;
        }
        internal static void Contribute(Frame frame, ref float raw)
        { if (frame is FrameData f && f.Valid)raw += f.E.Profile.Base * (.02f*f.Rank + (float)(f.Mastery/100d)); }
        static bool Before(FrameData f) => f.Valid && f.E.Active == f && !f.Committed && f.E.Resolve(out int rank,out double mastery) && rank == f.Rank && mastery == f.Mastery
            && f.E.Need.CurLevel == f.Amount && f.E.Need.MaxLevel == f.Nominal && f.E.Comp.maxMP == f.OldM
            && f.E.Comp.mpRegenRate == f.OldR && 2f*f.E.Comp.maxMP == f.Storage;
        // Called once with the final prospective aura branch, before its first Budget check.
        // Settle against the validated old native identity before recapturing its fee-adjusted amount.
        internal static void Prepare(CompAbilityUserMagic comp, float nominal)
        {
            if (comp.Pawn == null || !states.TryGetValue(comp.Pawn,out var e) || e.Active == null)return;
            var f=e.Active;
            if (f.Prepared || !Before(f)) { f.Valid=false;e.Version=null;return; }
            if (e.Profile.Family == "InnerFire" ? !CrownCast.BeforeCapacityChange(comp.Pawn,e.Need,comp,nominal,2f*nominal)
                : e.Archive.HasFireMagePayload || !PriestVigilNative.BeforeCapacityChange(comp.Pawn,e.Need,comp,nominal,2f*nominal)) {f.Valid=false;e.Version=null;return;}
            f.Amount=e.Need.CurLevel;
            f.Prepared=true;
        }
        static bool Candidate(FrameData f, float nominal, out float amount)
        {
            amount=f.Amount;
            float storage=2f*nominal;
            if (!Before(f) || !Finite(nominal) || nominal <= 0f || !Finite(storage) || storage <= 0f) return false;
            // Capacity-neutral refresh is an exact no-op. In particular it does not repeat rounded division.
            if (f.Reconcile && nominal != f.Nominal)
            {
                float fraction=f.Amount/f.Nominal, scaled=nominal*fraction;
                if (!Finite(fraction) || !Finite(scaled) || f.Amount > 0f && (fraction <= 0f || scaled <= 0f)) return false;
                amount=Math.Min(f.Amount,scaled);
            }
            return Finite(amount) && amount >= 0f && amount <= f.Amount && amount <= storage;
        }
        // The upkeep resolver asks for the prospective amount repeatedly, before any native field write.
        internal static bool BudgetAmount(CompAbilityUserMagic comp, float nominal, out float amount)
        {
            amount=0f;
            if (comp.Pawn == null || !states.TryGetValue(comp.Pawn,out var e) || e.Comp != comp || e.Active == null)
            { amount=comp.Pawn?.needs?.TryGetNeed<Need_Mana>()?.CurLevel ?? float.NaN;return true; }
            var f=e.Active;
            if (f.Committed) { amount=e.Need.CurLevel;return f.Valid && nominal == f.CandidateM && amount == f.Candidate; }
            return Candidate(f,nominal,out amount);
        }
        // Own the adjacent native plain-field writes plus the one direct, non-increasing setter.
        // There is no caller callback between the exact old snapshot check and assignment.
        internal static bool Commit(Frame frame, CompAbilityUserMagic comp, float nominal, float regen)
        {
            if (frame == null) { comp.maxMP=nominal;comp.mpRegenRate=regen;return true; }
            var f=(FrameData)frame;
            if (f.E.Comp != comp || !f.Prepared || !Finite(regen) || !Candidate(f,nominal,out float amount)) { f.Valid=false;f.E.Version=null;return false; }
            f.Candidate=amount;f.CandidateM=nominal;f.CandidateR=regen;
            comp.maxMP=nominal;comp.mpRegenRate=regen;
            if (amount != f.Amount)f.E.Need.CurLevel=amount;
            f.Committed=true;
            if (f.E.Need.CurLevel != amount) { f.Valid=false;f.E.Version=null;return false; }
            return true;
        }
        internal static bool Complete(Frame frame)
        {
            if (frame == null)return true;
            var f=(FrameData)frame;var e=f.E;
            if (!f.Valid || !f.Committed || e.Active != f || !e.Resolve(out int rank,out double mastery) || rank != f.Rank || mastery != f.Mastery
                || e.Comp.maxMP != f.CandidateM || e.Comp.mpRegenRate != f.CandidateR || e.Need.MaxLevel != f.CandidateM || e.Need.CurLevel != f.Candidate)
            { f.Valid=false;e.Version=null;return false; }
            if (e.Version == null || e.AppliedRank != f.Rank || e.AppliedMastery != f.Mastery || e.Capacity != f.CandidateM)e.Version=new RevisionData();
            e.AppliedRank=f.Rank;e.AppliedMastery=f.Mastery;e.Capacity=f.CandidateM;e.Reconstructing=false;f.Completed=true;return true;
        }
        internal static void Exit(Frame frame)
        {
            if (!(frame is FrameData f))return;
            if (f.E.Active != f)return;
            f.E.Active=null;
            if (!f.Completed || !f.Valid)Forget(f.E.Pawn);
        }
        // Opaque runtime revision: loading or earned bonus/identity/capacity changes invalidate old prices.
        internal static bool TryGetRevision(Pawn pawn, out Revision revision)
        {
            revision=null;
            if (pawn == null || !states.TryGetValue(pawn,out var e) || e.Active != null || e.Version == null) return false;
            if (!e.Resolve(out int rank,out double mastery)) { Forget(pawn);return false; }
            if (rank != e.AppliedRank || mastery != e.AppliedMastery || e.Comp.maxMP != e.Capacity
                || e.Need.MaxLevel != e.Capacity || !Finite(e.Need.CurLevel) || e.Need.CurLevel < 0f || e.Need.CurLevel > 2f*e.Capacity) return false;
            revision=e.Version;return true;
        }
        internal static bool PaymentReady(Pawn pawn, out Revision revision)
        {
            revision=null;
            return pawn == null || !states.TryGetValue(pawn,out _) || TryGetRevision(pawn,out revision);
        }
        internal static bool Current(Pawn pawn, Revision revision)
            => PaymentReady(pawn,out var current) && ReferenceEquals(current,revision);
    }
}
#endif
