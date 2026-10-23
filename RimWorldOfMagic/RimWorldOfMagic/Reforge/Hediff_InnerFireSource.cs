#if RW17
using System;
using HarmonyLib;
using Verse;
namespace TorannMagic.Reforge
{
    public sealed class Hediff_InnerFireSource : Hediff
    {
        InnerFireSourceState state;
        internal void Bind(InnerFireSourceState value) { if (state != null || value == null) throw new InvalidOperationException("Source already bound"); state = value; }
        internal bool Rebind(InnerFireSourceState value) { if (state != null && state != value) return false; state = value; return value.Source == this && pawn != null; }
        internal bool Exact(InnerFireSourceState value) => state == value;
        public override void PreRemoved() { InnerFireUpkeep.Removing(this); base.PreRemoved(); }
        public override void TickInterval(int delta) { InnerFireUpkeep.Check(pawn); InnerFireAura.Tick(this); base.TickInterval(delta); }
        public override void ExposeData() { if (Scribe.mode == LoadSaveMode.LoadingVars) state = null; base.ExposeData(); }
    }
    [HarmonyPatch(typeof(Pawn_HealthTracker),nameof(Pawn_HealthTracker.RemoveHediff))]
    internal static class InnerFireSourceRemovalPatch
    {
        sealed class RemovalState
        {
            internal InnerFireUpkeep.RemovalScope Source;
            internal InnerFireAuraNativeScope.RemovalScope Recipient;
        }
        [HarmonyPriority(Priority.First)]
        static void Prefix(Pawn ___pawn, Hediff hediff, out RemovalState __state)
        {
            __state = null;
            if (hediff is Hediff_InnerFireRecipient recipient)
            {
                __state = new RemovalState { Recipient = InnerFireAuraNativeScope.EnterRemoval(recipient) };
                InnerFireAura.Removing(recipient);
            }
            var source = InnerFireUpkeep.EnterRemoval(___pawn,hediff);
            if (source != null) { if (__state == null) __state = new RemovalState(); __state.Source = source; }
        }
        static Exception Finalizer(Exception __exception, RemovalState __state)
        {
            try { InnerFireUpkeep.EndRemoval(__state?.Source); }
            finally { InnerFireAuraNativeScope.EndRemoval(__state?.Recipient); }
            return __exception;
        }
    }
    // Real pawn transitions retire incoming membership before callbacks, then revoke
    // this pawn's source. Ordinary source Off is not recipient eligibility loss.
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.DeSpawn))]
    internal static class InnerFireSourceDespawnPatch { static void Prefix(Pawn __instance) { InnerFireAura.RecipientLost(__instance); InnerFireUpkeep.Off(__instance); } }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.Destroy))]
    internal static class InnerFireSourceDestroyPatch { static void Prefix(Pawn __instance) { InnerFireAura.RecipientLost(__instance); InnerFireUpkeep.Off(__instance); } }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.Kill))]
    internal static class InnerFireSourceKillPatch { static void Prefix(Pawn __instance) { InnerFireAura.RecipientLost(__instance); InnerFireUpkeep.Off(__instance); } }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.SetFaction))]
    internal static class InnerFireSourceFactionPatch { static void Prefix(Pawn __instance) { InnerFireAura.RecipientLost(__instance); InnerFireUpkeep.Off(__instance); } }
    [HarmonyPatch(typeof(Pawn_HealthTracker),"MakeDowned")]
    internal static class InnerFireSourceDownPatch { static void Prefix(Pawn ___pawn) { InnerFireAura.RecipientLost(___pawn); InnerFireUpkeep.Off(___pawn); } }
}
#endif
