#if RW17
using System.Linq;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class InnerFireSourceEvidence
    {
        readonly CareerRegistry registry;
        readonly string mode;
        readonly CareerSelector[] selectors;
        internal InnerFireSourceEvidence(CareerRegistry r, string m, CareerSelector[] s) { registry = r; mode = m; selectors = s?.ToArray(); }
        internal bool Resolve(Pawn p, PawnCareerArchive a)
        {
            if (p == null || a == null || !a.IsValid || a.OriginalPawnId != p.GetUniqueLoadID()) return false;
            var result = CareerAuthority.Resolve(a, registry, mode, selectors);
            return result.Owner == CareerOwner.Reforge && result.Reason == CareerAuthorityReason.Ready && result.FamilyId == "InnerFire"
                && a.Ledger.ActiveFamilyId == "InnerFire" && a.Ledger.GetFamily("InnerFire")?.HasCoreAccess("Core3") == true;
        }
    }
}
#endif
