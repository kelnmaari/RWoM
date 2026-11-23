using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    public sealed class WeatherMageCompatibility : DefModExtension
    {
        public bool canDisperse;
        public bool canShortenFallout;
    }

    internal static class WeatherMageRules
    {
        private const int MinimumFalloutTicks = 15000;
        private static readonly HashSet<string> Dispersible = new HashSet<string>(StringComparer.Ordinal)
        {
            "Fog", "Rain", "DryThunderstorm", "RainyThunderstorm", "FoggyRain", "SnowHard", "SnowGentle"
        };

        internal static bool CanDisperse(WeatherDef weather, bool forced)
            => !forced && weather != null && weather.defName != "Clear" && weather.defName != "Underground"
                && (Dispersible.Contains(weather.defName) || weather.GetModExtension<WeatherMageCompatibility>()?.canDisperse == true);

        internal static int FalloutRemainingAfter(int remaining)
            => Math.Min(remaining, Math.Max(MinimumFalloutTicks, remaining / 2));

        internal static bool TryDisperse(Map map)
        {
            var weather = map?.weatherManager;
            if (weather == null || !CanDisperse(weather.curWeather, map.weatherDecider?.ForcedWeather != null)) return false;
            weather.TransitionTo(WeatherDefOf.Clear);
            return true;
        }

        private static GameCondition LocalFallout(Map map)
        {
            // Conditions inherited from the world manager apply to other maps as well.
            // Do not remove external condition makers or shorten their timers.
            var local = map?.GameConditionManager.ActiveConditions;
            return local?.Where(current => !current.Permanent && current.conditionCauser == null
                && (current.def == GameConditionDefOf.ToxicFallout
                    || current.def.GetModExtension<WeatherMageCompatibility>()?.canShortenFallout == true))
                .OrderByDescending(current => current.TicksLeft).FirstOrDefault();
        }

        internal static bool CanShortenLocalFallout(Map map)
            => LocalFallout(map)?.TicksLeft > MinimumFalloutTicks;

        internal static bool TryShortenLocalFallout(Map map)
        {
            var condition = LocalFallout(map);
            if (condition == null || condition.TicksLeft <= MinimumFalloutTicks) return false;
            condition.TicksLeft = FalloutRemainingAfter(condition.TicksLeft);
            return true;
        }
    }
}
