#if RW17
using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    public sealed class JobDriver_CastFireball : JobDriver
    {
        long generation;
        bool invalid, dispatchLatched;
        bool initialCheck = true;
        FireballCastEvidence evidence;
        internal long Generation => generation;
        internal FireballCastEvidence Evidence => evidence;
        internal bool DispatchLatched => dispatchLatched;
        internal void LatchDispatch() { dispatchLatched = true; }
        internal bool Bind(long key, FireballCastEvidence trusted)
        {
            initialCheck = false;
            if (invalid || dispatchLatched || trusted == null || (generation != 0 && generation != key)) return false;
            generation = key; evidence = trusted;
            if (PaidFireballCast.Validate(this, false)) return true;
            evidence = null; PaidFireballCast.Cancel(this); return false;
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            var pending = PawnCareerRepository.TryGet(pawn)?.FireballPreparation;
            if (pending == null || !pending.Owns(pawn, job, pending.Generation) || pending.Status != FireballPreparationStatus.Preparing) return false;
            generation = pending.Generation;
            return true;
        }
        bool Continue() => PreparedCastLifecycle.Continue(Adapter);
        internal bool TimingValid(FireballPreparationState pending)
        {
            return pending != null && pending.Duration > 0 && !ended && !invalid && !dispatchLatched && PreparationTiming.Valid(FireboltHitDescriptor.Now, pending.StartTick, pending.Duration, CurToilIndex, ticksLeftThisToil);
        }
        float Progress() => PreparedCastLifecycle.Progress(Adapter);
        protected override IEnumerable<Toil> MakeNewToils() => PreparedCastLifecycle.MakeToils(Adapter);
        void Complete() => PreparedCastLifecycle.Complete(Adapter);

        CastAdapter adapter;
        CastAdapter Adapter => adapter ?? (adapter = new CastAdapter(this));
        internal sealed class CastAdapter : PreparedCastLifecycle.IAdapter<FireballPreparationState>
        {
            readonly JobDriver_CastFireball owner;
            internal CastAdapter(JobDriver_CastFireball owner) { this.owner = owner; }
            public JobDriver Driver => owner;
            public int Duration => Pending?.Duration ?? 0;
            public string GateName => Pending?.Kind == FireballCastKind.Fireball ? "ReforgeFireballElapsedGate"
                : Pending?.Kind == FireballCastKind.Fireclaw ? "ReforgeFireclawElapsedGate" : null;
            public bool Invalid => owner.invalid;
            public bool DispatchLatched => owner.dispatchLatched;
            public bool InitialCheck { get => owner.initialCheck; set => owner.initialCheck = value; }
            public bool HasEvidence => owner.evidence != null;
            public FireballPreparationState Pending => PawnCareerRepository.TryGet(owner.pawn)?.FireballPreparation;
            public int StartTick(FireballPreparationState pending) => pending.StartTick;
            public bool Validate(bool handoff) => PaidFireballCast.Validate(owner, handoff);
            public void Cancel() => PaidFireballCast.Cancel(owner);
            public bool Dispatch() => PaidFireballCast.Complete(owner);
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
            ReforgeScalar.Look(ref generation, "reforgeFireballGeneration", -1L, ref invalid);
            ReforgeScalar.Flag(ref invalid, "reforgeFireballInvalid");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                var nodes = Scribe.loader.curXmlParent.SelectNodes("reforgeFireballDispatched");
                if (nodes.Count != 1 || nodes[0].Attributes?["IsNull"] != null || nodes[0].ChildNodes.Count != 1
                    || nodes[0].FirstChild.NodeType != System.Xml.XmlNodeType.Text || !bool.TryParse(nodes[0].InnerText, out dispatchLatched)) invalid = true;
            }
            else Scribe_Values.Look(ref dispatchLatched, "reforgeFireballDispatched", false, true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && generation <= 0) invalid = true;
        }
    }
}
#endif
