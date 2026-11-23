using System;
using Verse;

namespace TorannMagic.Compatibility
{
    public static class NativeSoldierFire
    {
        internal static Func<Verb, ThingWithComps, LocalTargetInfo, int, float, bool?> Fire { get; private set; }
        internal static Func<ThingWithComps, string> BlockReason { get; private set; }

        public static void Register(Func<Verb, ThingWithComps, LocalTargetInfo, int, float, bool?> fire,
            Func<ThingWithComps, string> blockReason)
        {
            Fire = fire;
            BlockReason = blockReason;
        }
    }
}
