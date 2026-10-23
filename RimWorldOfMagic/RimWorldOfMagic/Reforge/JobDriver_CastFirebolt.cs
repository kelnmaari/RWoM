#if RW17
using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    public sealed class JobDriver_CastFirebolt : JobDriver
    {
        long generation;
        bool invalid, dispatchLatched;
        bool initialCheck = true;
        FireboltCastEvidence evidence;
        internal long Generation => generation;
        internal FireboltCastEvidence Evidence => evidence;
        internal bool DispatchLatched => dispatchLatched;
        internal void LatchDispatch() { dispatchLatched = true; }
        internal bool Bind(long key, FireboltCastEvidence trusted)
        {
            initialCheck = false;
            if (invalid || dispatchLatched || trusted == null || (generation != 0 && generation != key)) return false;
            generation = key; evidence = trusted;
            if (PaidFireboltCast.Validate(this, false)) return true;
            evidence = null; PaidFireboltCast.Cancel(this); return false;
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            var pending = PawnCareerRepository.TryGet(pawn)?.FireboltPreparation;
            if (pending == null || !pending.Owns(pawn, job, pending.Generation) || pending.Status != FireboltPreparationStatus.Preparing) return false;
            generation = pending.Generation;
            return true;
        }
        bool Continue() => PreparedCastLifecycle.Continue(Adapter);
        internal bool TimingValid(FireboltPreparationState pending)
        {
            return !ended && !invalid && !dispatchLatched && PreparationTiming.Valid(FireboltHitDescriptor.Now, pending.StartTick, 60, CurToilIndex, ticksLeftThisToil);
        }
        float Progress() => PreparedCastLifecycle.Progress(Adapter);
        protected override IEnumerable<Toil> MakeNewToils() => PreparedCastLifecycle.MakeToils(Adapter);
        void Complete() => PreparedCastLifecycle.Complete(Adapter);

        CastAdapter adapter;
        CastAdapter Adapter => adapter ?? (adapter = new CastAdapter(this));
        internal sealed class CastAdapter : PreparedCastLifecycle.IAdapter<FireboltPreparationState>
        {
            readonly JobDriver_CastFirebolt owner;
            internal CastAdapter(JobDriver_CastFirebolt owner) { this.owner = owner; }
            public JobDriver Driver => owner;
            public int Duration => 60;
            public string GateName => "ReforgeFireboltElapsedGate";
            public bool Invalid => owner.invalid;
            public bool DispatchLatched => owner.dispatchLatched;
            public bool InitialCheck { get => owner.initialCheck; set => owner.initialCheck = value; }
            public bool HasEvidence => owner.evidence != null;
            public FireboltPreparationState Pending => PawnCareerRepository.TryGet(owner.pawn)?.FireboltPreparation;
            public int StartTick(FireboltPreparationState pending) => pending.StartTick;
            public bool Validate(bool handoff) => PaidFireboltCast.Validate(owner, handoff);
            public void Cancel() => PaidFireboltCast.Cancel(owner);
            public bool Dispatch() => PaidFireboltCast.Complete(owner);
            public void End(JobCondition condition) => owner.EndJobWith(condition);
        }
        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                evidence = null; initialCheck = false;
                if (!PreparationTiming.NativeDelayShape(Scribe.loader.curXmlParent)) invalid = true;
            }
            base.ExposeData();
            ReforgeScalar.Look(ref generation, "reforgeFireboltGeneration", -1L, ref invalid);
            ReforgeScalar.Flag(ref invalid, "reforgeFireboltInvalid");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                var nodes = Scribe.loader.curXmlParent.SelectNodes("reforgeFireboltDispatched");
                if (nodes.Count != 1 || nodes[0].Attributes?["IsNull"] != null || nodes[0].ChildNodes.Count != 1
                    || nodes[0].FirstChild.NodeType != System.Xml.XmlNodeType.Text || !bool.TryParse(nodes[0].InnerText, out dispatchLatched)) invalid = true;
            }
            else Scribe_Values.Look(ref dispatchLatched, "reforgeFireboltDispatched", false, true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && generation <= 0) invalid = true;
        }
    }
}
#endif
