#if RW17
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;

namespace TorannMagic.Reforge
{
    // Explicit trusted runtime evidence only; saved career identity cannot create it.
    internal static class AshReader
    {
        private sealed class Evidence
        {
            internal readonly PawnCareerArchive Archive;
            private readonly CareerRegistry registry;
            private readonly string mode;
            private readonly CareerSelector[] selectors;

            internal Evidence(PawnCareerArchive archive, CareerRegistry registry, string mode, CareerSelector[] selectors)
            {
                Archive = archive;
                this.registry = registry;
                this.mode = mode;
                this.selectors = selectors?.ToArray();
            }

            internal bool Resolve(Pawn pawn, out int rank)
            {
                rank = 0;
                if (pawn.thingIDNumber <= 0 || pawn.Dead || pawn.Destroyed || !pawn.Spawned || pawn.Map == null || pawn.Downed || !pawn.IsColonist
                    || Archive == null || !ReferenceEquals(Archive, PawnCareerRepository.TryGet(pawn)) || !Archive.IsValid
                    || Archive.OriginalPawnId != pawn.GetUniqueLoadID() || Archive.Ledger.ActiveFamilyId != "InnerFire") return false;
                var authority = CareerAuthority.Resolve(Archive, registry, mode, selectors);
                if (authority.Owner != CareerOwner.Reforge || authority.Reason != CareerAuthorityReason.Ready || authority.FamilyId != "InnerFire") return false;
                rank = Archive.Ledger.GetFamily("InnerFire").Build.Rank("Passive3");
                return rank >= 0 && rank <= 5;
            }
        }

        private static readonly ConditionalWeakTable<Pawn, Evidence> states = new ConditionalWeakTable<Pawn, Evidence>();

        internal static bool TryBind(Pawn pawn, PawnCareerArchive archive, CareerRegistry registry, string mode, CareerSelector[] selectors)
        {
            if (pawn == null) return false;
            Forget(pawn);
            var evidence = new Evidence(archive, registry, mode, selectors);
            if (!evidence.Resolve(pawn, out _)) return false;
            states.Add(pawn, evidence);
            return true;
        }

        internal static bool TryGetRank(Pawn pawn, out int rank)
        {
            rank = 0;
            if (pawn == null || !states.TryGetValue(pawn, out var evidence)) return false;
            if (evidence.Resolve(pawn, out rank)) return true;
            // Observed authority/owner loss is sticky until a new trusted bind.
            Forget(pawn);
            rank = 0;
            return false;
        }

        internal static void Forget(Pawn pawn) { if (pawn != null) states.Remove(pawn); }

        internal static float AdjustGas(float gas, int rank) => gas == .7f && rank >= 1 && rank <= 5
            ? .7f + .3f * (.04f * rank) : gas;
    }
}
#endif
