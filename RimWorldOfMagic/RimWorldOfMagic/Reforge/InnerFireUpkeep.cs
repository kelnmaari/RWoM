#if RW17
using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
namespace TorannMagic.Reforge
{
    // Unsaved exact-comp evidence. A write lease can release; only full native completion creates a stamp.
    internal static class InnerFireUpkeep
    {
        internal abstract class Runtime { }
        internal abstract class Frame { }
        internal abstract class Lease { }
        internal abstract class Activation { internal abstract bool Arm(); }
        internal abstract class RemovalScope { }
        private sealed class Transition
        {
            internal int Depth;
            internal Hediff Removing;
        }
        private sealed class RemovalScopeData : RemovalScope
        {
            internal readonly Transition Transition;
            internal bool Released;
            internal bool TracksRemoval;
            internal Hediff PreviousRemoval;
            internal RemovalScopeData(Transition transition) { Transition = transition; }
        }
        static readonly ConditionalWeakTable<CompAbilityUserMagic, RuntimeData> records = new ConditionalWeakTable<CompAbilityUserMagic, RuntimeData>();
        static readonly ConditionalWeakTable<Pawn, RuntimeData> owners = new ConditionalWeakTable<Pawn, RuntimeData>();
        static readonly ConditionalWeakTable<Pawn, Transition> transitions = new ConditionalWeakTable<Pawn, Transition>();
        private sealed class RuntimeData : Runtime
        {
            internal readonly CompAbilityUserMagic Comp;
            internal readonly Pawn Pawn;
            internal int Depth;
            internal long Attempt, Revision;
            internal bool Poison;
            internal InnerFireSourceState State;
            internal InnerFireSourceEvidence Evidence;
            internal Need_Mana Need;
            internal LeaseData Lease;
            internal StampData Stamp;
            internal ActivationData Activation;
            internal RuntimeData(CompAbilityUserMagic c) { Comp = c; Pawn = c.Pawn; }
        }
        private sealed class FrameData : Frame
        {
            internal readonly RuntimeData R;
            internal readonly long Attempt;
            internal readonly bool Acquired;
            internal readonly InnerFireSourceState State;
            internal Projection Projection;
            internal bool Owned;
            internal FrameData(RuntimeData r, bool acquired) { R = r; Attempt = r.Attempt; Acquired = acquired; State = r.State; }
        }
        // Never exposed to an entry caller. Setup cannot borrow; Arm authorizes one depth-zero entry only.
        private sealed class ActivationData : Activation
        {
            readonly RuntimeData r;
            bool armed, consumed;
            internal ActivationData(RuntimeData value) { r = value; }
            internal override bool Arm() { if (armed || consumed || r.Depth != 0 || r.Poison || (r.State?.Phase != InnerFireSourcePhase.Pending && r.State?.Phase != InnerFireSourcePhase.Active)) return false; armed = true; return true; }
            internal bool Borrow(RuntimeData value) { if (value != r || !armed || consumed || r.Depth != 1) return false; armed = false; consumed = true; return true; }
        }
        private sealed class Projection
        {
            internal readonly float WithoutM, WithoutR, WithM, WithR;
            internal readonly bool Finite;
            internal Projection(float m, float r, float u, float v)
            {
                float noM = 1f + (m - u), noR = 1f + (r - v);
                float yesM = 1f + (m - (u + .4f)), yesR = 1f + (r - (v + .3f));
                WithoutM = Mathf.Clamp(noM,0f,5f); WithoutR = noR; WithM = Mathf.Clamp(yesM,0f,5f); WithR = yesR;
                Finite = IsFinite(m) && IsFinite(r) && IsFinite(u) && IsFinite(v) && IsFinite(noM) && IsFinite(noR) && IsFinite(yesM) && IsFinite(yesR);
            }
        }
        private sealed class LeaseData : Lease
        {
            internal readonly long Revision;
            internal readonly InnerFireSourceState State;
            internal readonly Projection Pair;
            internal LeaseData(long revision, InnerFireSourceState state, Projection pair) { Revision = revision; State = state; Pair = pair; }
        }
        private sealed class StampData
        {
            internal readonly LeaseData Lease;
            internal readonly Need_Mana Need;
            internal readonly InnerFireSourceEvidence Evidence;
            internal readonly Hediff_InnerFireSource Source;
            internal readonly long Attempt;
            internal StampData(RuntimeData r, long attempt) { Lease = r.Lease; Need = r.Need; Evidence = r.Evidence; Source = r.State.Source; Attempt = attempt; }
        }
        static RuntimeData Record(CompAbilityUserMagic c) => records.GetValue(c, key => new RuntimeData(key));
        internal static bool Busy(Pawn pawn)
        {
            if (pawn == null) return false;
            if (transitions.TryGetValue(pawn,out var transition) && transition.Depth != 0) return true;
            if (owners.TryGetValue(pawn,out var owned) && (owned.Depth != 0 || owned.Activation != null)) return true;
            var comp = InnerFireSourceCast.Comp(pawn);
            return comp != null && records.TryGetValue(comp,out var current) && (current.Depth != 0 || current.Activation != null);
        }
        static RemovalScope EnterTransition(Pawn pawn)
        {
            var transition = transitions.GetValue(pawn,key => new Transition());
            var scope = new RemovalScopeData(transition);
            checked { transition.Depth++; }
            return scope;
        }
        internal static RemovalScope EnterRemoval(Pawn pawn, Hediff hediff)
        {
            if (pawn == null || !(hediff is Hediff_InnerFireSource)) return null;
            if (PawnCareerRepository.TryGet(pawn)?.InnerFireSource?.Source == hediff
                || owners.TryGetValue(pawn,out var runtime) && runtime.State?.Source == hediff)
            {
                var scope = (RemovalScopeData)EnterTransition(pawn);
                scope.TracksRemoval = true;
                scope.PreviousRemoval = scope.Transition.Removing;
                scope.Transition.Removing = hediff;
                return scope;
            }
            return null;
        }
        internal static void EndRemoval(RemovalScope value)
        {
            if (!(value is RemovalScopeData scope) || scope.Released) return;
            scope.Released = true;
            if (scope.TracksRemoval) scope.Transition.Removing = scope.PreviousRemoval;
            scope.Transition.Depth--;
        }
        static bool CurrentlyRemoving(Pawn pawn, Hediff source)
            => transitions.TryGetValue(pawn,out var transition) && transition.Removing == source;
        internal static void Forget(Pawn p)
        {
            if (owners.TryGetValue(p,out var r)) { r.Stamp = null; r.Lease = null; r.Evidence = null; r.Activation = null; records.Remove(r.Comp); owners.Remove(p); }
            InnerFireAura.Invalidate(p);
        }
        internal static Runtime Bind(CompAbilityUserMagic c, InnerFireSourceState s, InnerFireSourceEvidence e, Need_Mana n)
        {
            if (owners.TryGetValue(c.Pawn,out var old) && old.Comp != c) Revoke(old);
            var r = Record(c); if (r.Depth != 0 || r.Activation != null) return null;
            r.State = s; r.Evidence = e; r.Need = n; r.Poison = false; r.Stamp = null;
            owners.Remove(c.Pawn); owners.Add(c.Pawn,r); return r;
        }
        internal static Activation StartActivation(Runtime value)
        { var r = (RuntimeData)value; if (r.Activation != null || r.Depth != 0) return null; return r.Activation = new ActivationData(r); }
        internal static void EndActivation(Runtime value) { var r = (RuntimeData)value; r.Activation = null; }
        internal static bool ArmRebind(Runtime value) { var r = (RuntimeData)value; var a = StartActivation(r); return a != null && a.Arm(); }
        internal static bool Current(Runtime value)
        { var r = (RuntimeData)value;
            var a = PawnCareerRepository.TryGet(r.Pawn);
            return !r.Poison && r.State != null && (r.State.Phase == InnerFireSourcePhase.Active || r.State.Phase == InnerFireSourcePhase.Pending)
                && a != null && a.InnerFireSource == r.State && r.State.Matches(a.Binding) && r.State.Owns(r.Pawn)
                && FireboltHitDescriptor.Now >= r.State.StartTick + 300
                && InnerFireSourceCast.Supported(r.Pawn) && r.Pawn.Map == r.State.Map
                && InnerFireSourceCast.Comp(r.Pawn) == r.Comp && r.Pawn.needs.TryGetNeed<Need_Mana>() == r.Need
                && r.Evidence != null && r.Evidence.Resolve(r.Pawn,a) && r.State.Source != null && r.State.Source.pawn == r.Pawn
                && r.Pawn.health.hediffSet.hediffs.Contains(r.State.Source) && r.State.Source.Exact(r.State)
                && InnerFireSourceCast.ExactSourceDef(r.State.Source);
        }
        static bool Budget(RuntimeData r, Projection p)
        {
            if (p == null || !p.Finite || !IsFinite(p.WithM) || !IsFinite(p.WithR) || p.WithR <= 0f || r.Need == null || r.Pawn.ageTracker == null) return false;
            if (!ResourceDiscipline.BudgetAmount(r.Comp,p.WithM,out float amount)) return false;
            float nominal = p.WithM;
            if (r.Pawn.ageTracker.AgeBiologicalYears < 13) nominal -= (12f - r.Pawn.ageTracker.AgeBiologicalYearsFloat) / 12f;
            return IsFinite(amount) && amount >= 0f && IsFinite(nominal) && nominal > 0f && amount <= 2f * p.WithM;
        }
        internal static bool Installed(Pawn p)
        {
            if (p == null || !owners.TryGetValue(p,out var r)) return false;
            var stamp = r.Stamp;
            return r.Depth == 0 && r.State?.Phase == InnerFireSourcePhase.Active && stamp != null && Current(r)
                && stamp.Lease == r.Lease && stamp.Need == r.Need && stamp.Evidence == r.Evidence && stamp.Source == r.State.Source
                && stamp.Attempt == r.Attempt && Exact(r) && Budget(r,stamp.Lease.Pair);
        }
        internal static bool CandidateReady(Runtime value) { var r = (RuntimeData)value; return r.Depth == 0 && r.Stamp != null && r.Stamp.Lease == r.Lease
            && r.Stamp.Need == r.Need && r.Stamp.Evidence == r.Evidence && r.Stamp.Source == r.State.Source
            && r.Stamp.Attempt == r.Attempt && Current(r) && Exact(r) && Budget(r,r.Stamp.Lease.Pair); }
        static bool Exact(RuntimeData r) => r.Lease != null && r.Lease.Revision == r.Revision && r.Lease.State == r.State
            && IsFinite(r.Comp.maxMP) && IsFinite(r.Comp.mpRegenRate) && r.Comp.maxMP == r.Lease.Pair.WithM && r.Comp.mpRegenRate == r.Lease.Pair.WithR;
        internal static Frame Enter(CompAbilityUserMagic c)
        {
            var r = Record(c);
            r.Depth++;
            if (r.Depth != 1) { r.Poison = true; Revoke(r); return new FrameData(r,false); }
            r.Stamp = null;
            InnerFireAura.Invalidate(r.Pawn);
            if (r.Attempt == long.MaxValue) { r.Poison = true; Revoke(r); }
            else { r.Attempt++; r.Poison = false; }
            bool acquired = false;
            bool pending = r.State?.Phase == InnerFireSourcePhase.Pending;
            bool active = r.State?.Phase == InnerFireSourcePhase.Active || r.Lease != null;
            if ((pending || active) && r.Activation != null)
            {
                if (!r.Activation.Borrow(r)) { /* Unarmed setup is an ordinary zero-owned pass. */ }
                else if (!Current(r)) Revoke(r);
                else return new FrameData(r,false) { Owned = true };
            }
            if (active)
            {
                acquired = PaidCastDispatch.TryEnter(r.Pawn);
                if (!acquired || !Current(r)) Revoke(r);
            }
            return new FrameData(r,acquired) { Owned = active && acquired && Current(r) };
        }
        internal static void Project(Frame frame, float m, float r, ref float u, ref float v)
        { var f = (FrameData)frame;
            f.Projection = new Projection(m,r,u,v);
            ResourceDiscipline.Prepare(f.R.Comp,f.Owned ? f.Projection.WithM : f.Projection.WithoutM);
            if (!f.Owned) return;
            if (f.R.Depth != 1 || f.R.Revision == long.MaxValue || f.R.Poison || f.State != f.R.State || !Current(f.R) || !Budget(f.R,f.Projection))
            { f.Owned = false; Revoke(f.R); return; }
        }
        // Metadata is prepared before the adjacent native plain-field writes. CommitPair itself only assigns provenance.
        internal static Lease PreparePair(Frame frame, ref float u, ref float v)
        { var f = (FrameData)frame;
            var r = f.R;
            if (r.Revision == long.MaxValue) { f.Owned = false; Revoke(r); return null; }
            if (f.Owned && (r.Depth != 1 || r.Poison || f.State != r.State || !Current(r) || !Budget(r,f.Projection)))
            { f.Owned = false; Revoke(r); }
            long next = r.Revision + 1;
            if (!f.Owned) return null;
            var lease = new LeaseData(next,f.State,f.Projection);
            u += .4f; v += .3f;
            return lease;
        }
        internal static void CommitPair(Frame frame, Lease candidate)
        { var f = (FrameData)frame; var lease = (LeaseData)candidate; var r = f.R; if (r.Revision < long.MaxValue) r.Revision++; r.Lease = lease; }
        internal static void Complete(Frame frame)
        { var f = (FrameData)frame;
            if (!f.Owned) return;
            var r = f.R;
            if (r.Depth != 1 || f.Attempt != r.Attempt || f.State != r.State || !Current(r) || !Exact(r) || !Budget(r,f.Projection))
            { Revoke(r); return; }
            r.Stamp = new StampData(r,f.Attempt);
        }
        internal static void Fail(Frame frame) { var f = (FrameData)frame; if (f.R.State != null || f.R.Lease != null) Revoke(f.R); }
        internal static void Exit(Frame frame)
        { var f = (FrameData)frame;
            var r = f.R;
            try { r.Depth--; if (r.Depth == 0) { InnerFireAura.Invalidate(r.Pawn); if (r.State?.Phase == InnerFireSourcePhase.Revoked) Cleanup(r); } }
            finally { if (f.Acquired) PaidCastDispatch.Exit(r.Pawn); }
        }
        static void Release(RuntimeData r)
        {
            var lease = r.Lease; r.Lease = null;
            if (lease == null || lease.Revision != r.Revision) return;
            if (IsFinite(r.Comp.maxMP) && r.Comp.maxMP == lease.Pair.WithM
                && CrownCast.BeforeCapacityChange(r.Pawn,r.Need,r.Comp,lease.Pair.WithoutM,2f*lease.Pair.WithoutM)) r.Comp.maxMP = lease.Pair.WithoutM;
            if (IsFinite(r.Comp.mpRegenRate) && r.Comp.mpRegenRate == lease.Pair.WithR) r.Comp.mpRegenRate = lease.Pair.WithoutR;
        }
        private static void Revoke(RuntimeData r)
        { r.State?.Revoke(); r.Stamp = null; r.Poison = true; InnerFireAura.Retire(r.Pawn); Release(r); }
        internal static void Abort(Runtime value)
        { var r = (RuntimeData)value; Revoke(r); if (r.Depth == 0) Cleanup(r); }
        internal static void Off(Pawn p)
        {
            if (p == null) return;
            var state = PawnCareerRepository.TryGet(p)?.InnerFireSource;
            bool hasRuntime = owners.TryGetValue(p,out var runtime);
            if (state == null && !hasRuntime) return;
            var scope = EnterTransition(p);
            try
            {
                state?.Revoke();
                InnerFireAura.Retire(p);
                if (hasRuntime)
                {
                    Revoke(runtime);
                    if (runtime.Depth == 0) Cleanup(runtime);
                }
                else
                {
                    InnerFireAura.Cleanup(p);
                    try
                    {
                        if (state?.Source != null && !CurrentlyRemoving(p,state.Source)
                            && p.health?.hediffSet?.hediffs.Contains(state.Source) == true)
                            p.health.RemoveHediff(state.Source);
                    }
                    catch { /* Revocation remains final even when optional removal fails. */ }
                }
            }
            finally { EndRemoval(scope); }
        }
        internal static void Removing(Hediff_InnerFireSource h)
        {
            var s = PawnCareerRepository.TryGet(h.pawn)?.InnerFireSource;
            if (s?.Source == h) { s.Revoke(); InnerFireAura.Retire(h.pawn); }
            if (owners.TryGetValue(h.pawn,out var r) && r.State?.Source == h) Revoke(r);
        }
        internal static void Check(Pawn p)
        {
            if (owners.TryGetValue(p,out var r))
            { if (r.State?.Phase == InnerFireSourcePhase.Revoked || r.State?.Phase == InnerFireSourcePhase.Active && !Current(r)) Off(p); }
            else
            { var phase = PawnCareerRepository.TryGet(p)?.InnerFireSource?.Phase; if (phase == InnerFireSourcePhase.Active || phase == InnerFireSourcePhase.Revoked) Off(p); }
        }
        static void Cleanup(RuntimeData r)
        {
            InnerFireAura.Cleanup(r.Pawn);
            var source = r.State?.Source;
            if (source == null || CurrentlyRemoving(r.Pawn,source)) return;
            try { if (r.Pawn.health?.hediffSet?.hediffs.Contains(source) == true) r.Pawn.health.RemoveHediff(source); }
            catch { /* Safety already revoked/released. Cleanup must preserve any primary native exception. */ }
        }
        static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    }
}
#endif
