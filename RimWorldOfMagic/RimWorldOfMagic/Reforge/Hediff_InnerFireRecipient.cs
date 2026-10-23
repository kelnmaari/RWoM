#if RW17
using Verse;

namespace TorannMagic.Reforge
{
    // Saved identity is necessary; only exact finalized source membership grants a stage.
    public sealed class Hediff_InnerFireRecipient : Hediff
    {
        private InnerFireRecipientDescriptor descriptor;
        public Hediff_InnerFireRecipient() { }
        internal InnerFireRecipientDescriptor Descriptor => descriptor;
        internal void Initialize(InnerFireRecipientDescriptor value)
        { if (descriptor != null || value == null) throw new System.InvalidOperationException("Recipient already initialized"); descriptor = value; }
        public override HediffStage CurStage => InnerFireAura.Active(this)
            ? InnerFireAuraStages.Create(descriptor.Core,descriptor.Passive) : InnerFireAuraStages.Neutral();
        public override void PreRemoved() { InnerFireAura.Removing(this); base.PreRemoved(); }
        public override void TickInterval(int delta) { InnerFireAura.Observe(this); base.TickInterval(delta); }
        // Native AddHediff merging retains the first effect's identity and deadline.
        // This is not an application/recipient selection API.
        public override bool TryMergeWith(Hediff other) => other is Hediff_InnerFireRecipient && other.def == def;
        public override void ExposeData()
        {
            base.ExposeData();
            InnerFireRecipientDescriptor.Expose(ref descriptor);
        }
    }
}
#endif
