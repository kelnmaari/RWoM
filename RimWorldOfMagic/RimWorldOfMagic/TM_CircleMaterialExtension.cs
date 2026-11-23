using Verse;

namespace TorannMagic
{
    // Optional material semantics, supplied by an integration's Def patch.
    // No change to the material itself or to a saved building's Stuff.
    public sealed class TM_CircleMaterialExtension : DefModExtension
    {
        public bool jadeSpellSuccess;

        public static bool HasJadeSpellBonus(ThingDef material) => material != null &&
            (material == ThingDef.Named("Jade") || material.GetModExtension<TM_CircleMaterialExtension>()?.jadeSpellSuccess == true);
    }
}
