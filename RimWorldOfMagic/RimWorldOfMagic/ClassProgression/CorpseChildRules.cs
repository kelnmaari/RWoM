using System;
using System.Linq;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class CorpseChildRules
    {
        internal const int MaxFoundationRank = 10;
        private const int DonorLevelForMaximumChance = 30;

        internal static (bool hasResource, bool hasClass, int level) Donor(Pawn pawn, bool magic)
        {
            var domain = magic ? DisciplineDomain.Magic : DisciplineDomain.Might;
            var role = magic ? Vocation.Mage : Vocation.Warrior;
            var magicComp = pawn.GetCompAbilityUserMagic();
            var mightComp = pawn.GetCompAbilityUserMight();
            var traits = pawn.story?.traits;
            var gift = magic ? TorannMagicDefOf.TM_Gifted : TorannMagicDefOf.PhysicalProdigy;
            bool gifted = gift != null && traits?.HasTrait(gift) == true;
            bool hasClass;
            bool hasResource;
            if (ClassIdentity.TryGetState(pawn, out var state))
            {
                hasClass = state.Disciplines.Any(path => (path.Domain & domain) != 0);
                hasResource = hasClass || (state.Vocation & role) != 0 || gifted;
            }
            else
            {
                bool trained = magic ? magicComp?.IsMagicUser == true : mightComp?.IsMightUser == true;
                hasClass = trained && ClassEnrollment.HasChosenClass(pawn);
                hasResource = trained || gifted;
            }
            int level = magic ? magicComp?.ExistingMagicData?.MagicUserLevel ?? 0
                : mightComp?.ExistingMightData?.MightUserLevel ?? 0;
            return (hasResource, hasClass, hasResource ? level : 0);
        }

        internal static (int xp, int picks, double activeChance, double passiveChance) Calculate(
            bool hasResource, bool hasClass, int donorLevel, int foundationRank)
        {
            if (!hasResource && !hasClass) return (20, 0, 0, 0);
            double levelProgress = Math.Min(Math.Max(donorLevel, 0), DonorLevelForMaximumChance)
                / (double)DonorLevelForMaximumChance;
            int rank = Math.Min(Math.Max(foundationRank, 0), MaxFoundationRank);
            double activeChance = .25 + .35 * levelProgress + .025 * rank;
            return hasClass ? (240, 1, activeChance, activeChance / 2) : (80, 1, activeChance, 0);
        }
    }
}
