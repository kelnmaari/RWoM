using System.Runtime.CompilerServices;
using Verse;

namespace TorannMagic.Compatibility
{
    public static class OptionalCompatibility
    {
        // Compatibility facade identifiers are not proof of support: Integrations
        // supplies their policies only when the corresponding provider is active.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool IsEnabled(string feature) => false;
        // Sharing is a recipe policy, not permission to bypass worker requirements.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool SharesUnfinishedWork(RecipeDef recipe) => false;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void NotifyLegacyBirth(Pawn pawn) { }
    }
}
