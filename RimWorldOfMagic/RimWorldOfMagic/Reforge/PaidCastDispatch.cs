#if RW17
using System.Collections.Generic;
using Verse;
namespace TorannMagic.Reforge
{
    // Native callbacks dispatch synchronously. A pawn may pay only one cast at a time.
    // This transient guard does not own cooldowns and is never saved.
    internal static class PaidCastDispatch
    {
        private static readonly HashSet<Pawn> Active = new HashSet<Pawn>();
        internal static bool TryEnter(Pawn pawn) => pawn != null && Active.Add(pawn);
        internal static void Exit(Pawn pawn) => Active.Remove(pawn);
    }
}
#endif
