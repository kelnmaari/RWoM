using RimWorld;
using Verse;

namespace TorannMagic
{
    public static class ManaAllergy
    {
        public const string TraitDefName = "TM_ManaAllergyTD";
        public const string GeneDefName = "TM_ManaAllergyGene";

        public static bool HasManaAllergy(Pawn pawn)
        {
            if (pawn == null) return false;
            var traits = pawn.story?.traits?.allTraits;
            if (traits != null)
            {
                for (int i = 0; i < traits.Count; i++)
                {
                    var t = traits[i];
                    if (t != null && !t.Suppressed && t.def?.defName == TraitDefName)
                    {
                        return true;
                    }
                }
            }

            if (ModsConfig.BiotechActive && pawn.genes != null)
            {
                var genes = pawn.genes.GenesListForReading;
                if (genes != null)
                {
                    for (int i = 0; i < genes.Count; i++)
                    {
                        var g = genes[i];
                        if (g != null && g.Active && g.def?.defName == GeneDefName)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
