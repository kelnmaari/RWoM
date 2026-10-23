#if RW17
using System.Linq;
using Verse;
namespace TorannMagic.Reforge
{
    // Supplied by a trusted current-runtime caller. This is never serialized or inferred from a binding.
    internal sealed class FireballCastEvidence
    {
        readonly CareerRegistry registry;
        readonly string mode;
        readonly CareerSelector[] selectors;
        internal FireballCastEvidence(CareerRegistry registry, string mode, CareerSelector[] selectors)
        { this.registry = registry; this.mode = mode; this.selectors = selectors?.ToArray(); }
        internal bool Resolve(Pawn pawn, PawnCareerArchive archive, out int core, out int passive)
        {
            core = passive = 0;
            if (pawn == null || archive == null || !archive.IsValid || archive.OriginalPawnId != pawn.GetUniqueLoadID()) return false;
            var authority = CareerAuthority.Resolve(archive, registry, mode, selectors);
            var family = archive.Ledger.GetFamily("InnerFire");
            if (authority.Owner != CareerOwner.Reforge || authority.Reason != CareerAuthorityReason.Ready
                || authority.FamilyId != "InnerFire" || archive.Ledger.ActiveFamilyId != "InnerFire"
                || family?.Build == null || !family.HasCoreAccess("Core2")) return false;
            core = family.Build.Rank("Core2"); passive = family.Build.Rank("Passive2");
            return core >= 0 && core <= 3 && passive >= 0 && passive <= 5;
        }
    }
}
#endif
