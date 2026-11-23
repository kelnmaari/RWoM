using RimWorld;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic
{
    internal static class RoyaltyResourceRecovery
    {
        private const float MeditationBonus = .25f;
        private const float AnimaManaBonus = .10f;
        private const int AnimaRadiusSquared = 8 * 8;

        internal static bool IsMeditating(Pawn pawn)
            => ModsConfig.RoyaltyActive && pawn?.Spawned == true && pawn.CurJobDef == JobDefOf.Meditate
                && pawn.psychicEntropy?.IsCurrentlyMeditating == true;

        internal static bool CanEtherealSpiritMeditate(Pawn pawn)
            => ModsConfig.RoyaltyActive && SpiritRebirthFormPolicy.IsSpawnedEthereal(pawn);

        internal static float Gain(Pawn owner, float amount, bool mana = false)
        {
            if (amount <= 0f || !ModsConfig.RoyaltyActive) return amount;
            Pawn body = owner;
            if (owner?.Spawned != true && SpiritRebirthState.TryGet(owner, out var state) && state.HasValidHost(owner))
                body = state.Host;
            float bonus = IsMeditating(body) ? MeditationBonus : 0f;
            if (mana && IsNearAnimaTree(body)) bonus += AnimaManaBonus;
            return amount * (1f + bonus);
        }

        internal static float EtherealLoss(Pawn pawn, float amount)
            => amount < 0f && IsMeditating(pawn) ? amount * (1f - MeditationBonus) : amount;

        private static bool IsNearAnimaTree(Pawn pawn)
        {
            if (pawn?.Spawned != true || ThingDefOf.Plant_TreeAnima == null) return false;
            foreach (var tree in pawn.Map.listerThings.ThingsOfDef(ThingDefOf.Plant_TreeAnima))
                if (tree.Spawned && !tree.Destroyed && (tree.Position - pawn.Position).LengthHorizontalSquared <= AnimaRadiusSquared)
                    return true;
            return false;
        }
    }
}
