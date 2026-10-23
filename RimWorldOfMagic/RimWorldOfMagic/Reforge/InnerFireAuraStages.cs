#if RW17
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    // Authored values only. Selecting a stage supplies no runtime aura authority.
    // Every result (including its lists/modifiers) belongs to its caller.
    internal static class InnerFireAuraStages
    {
        internal static bool ValidRanks(int core, int passive) => core >= 0 && core <= 3 && passive >= 0 && passive <= 5;
        internal static HediffStage Neutral() => new HediffStage
        {
            restFallFactor = 1f, hungerRateFactor = 1f, naturalHealingFactor = -1f
        };
        internal static HediffStage Create(int core, int passive)
        {
            if (!ValidRanks(core, passive)) throw new ArgumentOutOfRangeException(nameof(core), "Inner Fire ranks must be core 0..3 and passive 0..5");
            float endurance = core == 0 ? .93f : core == 1 ? .86f : core == 2 ? .83f : .80f;
            float healing = core == 0 ? 1.125f : core == 1 ? 1.25f : core == 2 ? 1.28f : 1.30f;
            return new HediffStage
            {
                restFallFactor = endurance,
                hungerRateFactor = endurance,
                naturalHealingFactor = healing * (1f + .02f * passive),
                statOffsets = new List<StatModifier>
                {
                    new StatModifier { stat = StatDefOf.MentalBreakThreshold, value = core == 0 ? -.02f : core == 3 ? -.05f : -.04f },
                    new StatModifier { stat = StatDefOf.ComfyTemperatureMin, value = core == 0 ? -4f : core == 1 ? -8f : core == 2 ? -9f : -10f }
                }
            };
        }
    }
}
#endif
