using UnityEngine;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class InfiniteAttributeEffects
    {
        internal static float ResourceCost(Pawn owner, bool magic, float cost, float baseCost, float nativeFloor)
        {
            if (cost <= 0f) return cost;
            double discount = InfiniteProgression.Bonus(owner,magic ? InfiniteAttribute.Frugality : InfiniteAttribute.Endurance)
                + InfiniteProgression.Bonus(owner,InfiniteAttribute.Coordination);
            return discount <= 0 ? cost : Mathf.Max((float)(cost * (1 - discount)), Mathf.Max(baseCost * .1f,nativeFloor));
        }

        internal static float Regeneration(Pawn owner, bool magic, float net)
        {
            if (net <= 0f) return net;
            double increase = InfiniteProgression.Bonus(owner,magic ? InfiniteAttribute.ManaRecovery : InfiniteAttribute.SecondWind)
                + InfiniteProgression.Bonus(owner,InfiniteAttribute.Balance) + ClassLineages.Recovery(owner, magic);
            return (float)(net * (1 + increase));
        }
    }
}
