using System.Runtime.CompilerServices;
using Verse;

namespace TorannMagic.ClassProgression
{
    public static class ProgressionCommands
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void BuyAttribute(Pawn owner,InfiniteAttribute attribute,long expectedRank)
        {
            if(InfiniteProgression.Inspect(owner)?.Points(attribute)==expectedRank)
                InfiniteProgression.TrySpend(owner,attribute);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void BuySkill(Pawn owner,string ability,int line,int expectedRank)
            => FiniteSkillTrees.TryBuy(owner,ability,line,expectedRank);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void RequestRespec(Pawn owner) => InfiniteProgression.TryStartRespec(owner);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void CancelRespec(Pawn owner,long expectedDueTick)
        {
            if(expectedDueTick>=0 && InfiniteProgression.Inspect(owner)?.RespecDueTick==expectedDueTick)
                InfiniteProgression.CancelRespec(owner);
        }
    }
}
