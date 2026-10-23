#if RW17
using HarmonyLib;
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;

namespace TorannMagic.Reforge
{
    // Native AddDirect performs merge callbacks before insertion. Classic takeover
    // retires ownership before those callbacks without touching the health list.
    [HarmonyPatch(typeof(HediffSet),nameof(HediffSet.AddDirect))]
    internal static class InnerFireAuraClassicPatch
    {
        static void Prefix(Pawn ___pawn, Hediff hediff, out Pawn __state)
        { __state = InnerFireAuraNativeScope.Enter(___pawn,hediff); if (__state != null && InnerFireAura.Classic(hediff)) InnerFireAura.RecipientLost(___pawn); }
        static Exception Finalizer(Exception __exception, Pawn __state)
        { InnerFireAuraNativeScope.Exit(__state); return __exception; }
    }
    [HarmonyPatch(typeof(Pawn_HealthTracker),nameof(Pawn_HealthTracker.HealthTickInterval))]
    internal static class InnerFireAuraHealthScopePatch
    {
        static void Prefix(Pawn ___pawn, out Pawn __state) { __state = InnerFireAuraNativeScope.Enter(___pawn); }
        static Exception Finalizer(Exception __exception, Pawn __state) { InnerFireAuraNativeScope.Exit(__state); return __exception; }
    }
    internal static class InnerFireAuraNativeScope
    {
        sealed class Depth { internal int Value; }
        internal abstract class RemovalScope { }
        sealed class RemovalScopeData : RemovalScope
        {
            internal readonly Depth Depth;
            internal bool Released;
            internal RemovalScopeData(Depth value) { Depth = value; }
        }
        static readonly ConditionalWeakTable<Pawn,Depth> depths = new ConditionalWeakTable<Pawn,Depth>();
        static readonly ConditionalWeakTable<Hediff_InnerFireRecipient,Depth> removals = new ConditionalWeakTable<Hediff_InnerFireRecipient,Depth>();
        internal static bool Busy(Pawn p) => p != null && depths.TryGetValue(p,out var d) && d.Value != 0;
        internal static bool RemovalBusy(Hediff_InnerFireRecipient h) => h != null && removals.TryGetValue(h,out var d) && d.Value != 0;
        internal static RemovalScope EnterRemoval(Hediff_InnerFireRecipient h)
        {
            var depth = removals.GetValue(h,_ => new Depth());
            var scope = new RemovalScopeData(depth);
            checked { depth.Value++; }
            return scope;
        }
        internal static void EndRemoval(RemovalScope value)
        {
            if (!(value is RemovalScopeData scope) || scope.Released) return;
            scope.Released = true;
            scope.Depth.Value--;
            // Never drain cleanup here: a refused removal must wait for a later boundary.
        }
        internal static Pawn Enter(Pawn p, Hediff incoming = null)
        {
            if (p == null) return null;
            // Entirely Classic pawns pay one nonallocating type scan, without depth
            // records or exit LINQ/arrays. Incoming pending candidates still enter.
            bool owned = incoming is Hediff_InnerFireRecipient || Busy(p)
                || PawnCareerRepository.TryGet(p)?.InnerFireAuraHistory?.Members.Count > 0;
            if (!owned && p.health?.hediffSet != null)
                foreach (var h in p.health.hediffSet.hediffs) if (h is Hediff_InnerFireRecipient) { owned = true; break; }
            if (!owned) return null;
            checked { depths.GetValue(p,_ => new Depth()).Value++; }
            return p;
        }
        internal static void Exit(Pawn p)
        {
            if (p == null || !depths.TryGetValue(p,out var d) || d.Value == 0) return;
            if (--d.Value != 0) return;
            try
            {
                var sources = p.health?.hediffSet?.hediffs.OfType<Hediff_InnerFireRecipient>().Select(h => h.Descriptor?.Source)
                    .Where(source => source != null).Distinct().ToArray();
                if (sources != null) foreach (var source in sources) InnerFireAura.Cleanup(source);
                InnerFireAura.Cleanup(p);
            }
            catch { /* Retired memberships stay inert; never hide a primary native exception. */ }
        }
    }
}
#endif
