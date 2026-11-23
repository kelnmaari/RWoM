using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace TorannMagic.ClassProgression
{
    internal static class FiniteConfusion
    {
        private sealed class Timing { internal int Rank, Remainder; }
        private static readonly ConditionalWeakTable<MentalState, Timing> Timings = new();
        internal static void Set(MentalState state, int rank)
        {
            if (state != null && rank > 0) Timings.GetOrCreateValue(state).Rank = rank;
        }

        [HarmonyPatch(typeof(MentalState), nameof(MentalState.MentalStateTick))]
        private static class Update
        {
            internal static void Prefix(MentalState __instance, int delta, ref int ___age)
            {
                if (!Timings.TryGetValue(__instance, out var timing) || !__instance.pawn.IsHashIntervalTick(30, delta)) return;
                int denominator = 20 - timing.Rank;
                timing.Remainder += 30 * timing.Rank;
                ___age += timing.Remainder / denominator;
                timing.Remainder %= denominator;
            }
        }
        [HarmonyPatch(typeof(MentalState), nameof(MentalState.ExposeData))]
        private static class Save
        {
            internal static void Postfix(MentalState __instance)
            {
                Timings.TryGetValue(__instance, out var timing);
                int rank = timing?.Rank ?? 0, remainder = timing?.Remainder ?? 0;
                Scribe_Values.Look(ref rank, "finiteConfusionRank");
                Scribe_Values.Look(ref remainder, "finiteConfusionRemainder");
                if (Scribe.mode == LoadSaveMode.LoadingVars && rank > 0 && rank <= 3)
                {
                    Set(__instance, rank);
                    Timings.GetOrCreateValue(__instance).Remainder = remainder;
                }
            }
        }
    }
}
