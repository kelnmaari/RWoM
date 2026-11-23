using AbilityUser;
using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class WeatherMageProgression
    {
        internal const string Id = "rwom.weather";
        internal const string ClearSkies = "TM_WeatherClearSkies";
        internal const string FertileRain = "TM_WeatherFertileRain";
        internal const string WarmFront = "TM_WeatherWarmFront";
        internal const string CoolFront = "TM_WeatherCoolFront";
        internal const string DisperseFallout = "TM_WeatherDisperseFallout";
        internal const string Aurora = "TM_WeatherAurora";
        internal static readonly string[] AbilityIds = { ClearSkies, FertileRain, WarmFront, CoolFront, DisperseFallout, Aurora };

        internal static void RecordSuccess(DisciplineProgress path, string spell)
        {
            if (path?.ClassId != Id || path.Domain != DisciplineDomain.Magic) return;
            if (path.Stage != InitiationStage.Foundation && path.Stage != InitiationStage.Adept) return;
            bool foundation = path.Stage == InitiationStage.Foundation;
            string first = foundation ? ClearSkies : WarmFront;
            string second = foundation ? FertileRain : CoolFront;
            if (spell != first && spell != second) return;
            path.RecordCompletedTrial(spell);
            if (path.CompletedTrials.Contains(first) && path.CompletedTrials.Contains(second))
                path.RecordCompletedTrial(Id + (foundation ? ".foundation" : ".mastery"));
        }

        internal static DisciplineProgress PathFor(Pawn caster, PawnAbility ability)
        {
            var owner = SpiritRebirthCasting.SkillOwner(caster, ability);
            if (!ClassIdentity.TryGetState(owner, out var state)) return null;
            var path = state.Find(Id);
            int index = System.Array.IndexOf(AbilityIds, ability?.Def?.defName);
            if (path == null || path.Domain != DisciplineDomain.Magic || index < 0
                || path.Stage < (InitiationStage)(index / 2 + (int)InitiationStage.Foundation)
                || owner.GetCompAbilityUserMagic()?.ExistingMagicData?.magicPowerWeather?.Any(p =>
                    p.learned && p.TMabilityDefs.Contains(ability.Def)) != true) return null;
            return path;
        }

        internal static bool IsWeatherSpell(string id) => System.Array.IndexOf(AbilityIds, id) >= 0;

        internal static bool AllowsCast(Pawn caster, PawnAbility ability)
        {
            var id = ability?.Def?.defName;
            return !IsWeatherSpell(id) || (caster != null && PathFor(caster, ability) != null
                && ability.Pawn.GetCompAbilityUserMagic()?.Mana != null && WeatherMageEffects.CanApply(caster.Map, id));
        }
    }

    public sealed class Verb_WeatherMage : Verb_SpiritTargetable
    {
        protected override bool TryCastShot()
        {
            var path = WeatherMageProgression.PathFor(CasterPawn, Ability);
            if (path == null || !(Ability is MagicAbility magic) || !magic.CanCastPowerCheck(AbilityContext.Player, out _)
                || !WeatherMageEffects.TryApply(CasterPawn.Map, Ability.Def.defName)) return false;
            magic.PayForAttempt(CasterPawn);
            WeatherMageProgression.RecordSuccess(path, Ability.Def.defName);
            return true;
        }
    }

    internal static class WeatherMageEffects
    {
        private const int Duration = 20000;
        private const string RainCondition = "TM_WeatherFertilityCondition";
        private const string WarmCondition = "TM_WeatherWarmCondition";
        private const string CoolCondition = "TM_WeatherCoolCondition";
        internal static WeatherDef Rain => DefDatabase<WeatherDef>.GetNamedSilentFail("Rain");
        private static GameConditionDef Condition(string id) => DefDatabase<GameConditionDef>.GetNamedSilentFail(id);

        internal static bool CanApply(Map map, string spell)
        {
            var weather = map?.weatherManager?.curWeather;
            if (weather == null || map.generatorDef?.isUnderground == true || weather.defName == "Underground"
                || map.Biome?.inVacuum == true || map.GameConditionManager == null)
                return false;
            switch (spell)
            {
                case WeatherMageProgression.ClearSkies:
                    return WeatherMageRules.CanDisperse(weather, HasExternalWeather(map, false));
                case WeatherMageProgression.FertileRain:
                    return Condition(RainCondition) != null && Rain is WeatherDef rain
                        && rain.temperatureRange.Includes(map.mapTemperature.OutdoorTemp)
                        && !HasExternalWeather(map, true);
                case WeatherMageProgression.WarmFront:
                case WeatherMageProgression.CoolFront:
                    return Condition(spell == WeatherMageProgression.WarmFront ? WarmCondition : CoolCondition) != null;
                case WeatherMageProgression.DisperseFallout:
                    return WeatherMageRules.CanShortenLocalFallout(map);
                case WeatherMageProgression.Aurora:
                    return Condition("Aurora") is GameConditionDef aurora && !map.GameConditionManager.ConditionIsActive(aurora)
                        && GenCelestial.CurCelestialSunGlow(map) <= 0.5f && !map.GameConditionManager.IsAlwaysDarkOutside;
                default:
                    return false;
            }
        }

        internal static bool HasExternalWeather(Map map, bool rain)
        {
            var conditions = new List<GameCondition>();
            map.GameConditionManager.GetAllGameConditionsAffectingMap(map, conditions);
            return conditions.Any(c => (!(c is GameCondition_WeatherFertility) && c.ForcedWeather() != null)
                || (rain && c.def.preventRain));
        }

        internal static bool TryApply(Map map, string spell)
        {
            if (!CanApply(map, spell)) return false;
            var manager = map.GameConditionManager;
            switch (spell)
            {
                case WeatherMageProgression.ClearSkies:
                    EndLocal<GameCondition_WeatherFertility>(manager);
                    map.weatherManager.TransitionTo(WeatherDefOf.Clear);
                    return true;
                case WeatherMageProgression.FertileRain:
                    EndLocal<GameCondition_WeatherFertility>(manager);
                    manager.RegisterCondition(GameConditionMaker.MakeCondition(Condition(RainCondition), Duration));
                    map.weatherDecider.DisableRainFor(0);
                    map.weatherManager.TransitionTo(Rain);
                    return true;
                case WeatherMageProgression.WarmFront:
                case WeatherMageProgression.CoolFront:
                    EndLocal<GameCondition_WeatherFront>(manager);
                    manager.RegisterCondition(GameConditionMaker.MakeCondition(
                        Condition(spell == WeatherMageProgression.WarmFront ? WarmCondition : CoolCondition), Duration));
                    return true;
                case WeatherMageProgression.DisperseFallout:
                    return WeatherMageRules.TryShortenLocalFallout(map);
                case WeatherMageProgression.Aurora:
                    manager.RegisterCondition(GameConditionMaker.MakeCondition(Condition("Aurora"), Duration));
                    return true;
                default:
                    return false;
            }
        }

        private static void EndLocal<T>(GameConditionManager manager) where T : GameCondition
        {
            for (int i = manager.ActiveConditions.Count - 1; i >= 0; i--)
                if (manager.ActiveConditions[i] is T condition) condition.End();
        }

        internal static bool FertilityApplies(Plant plant)
        {
            var def = Condition(RainCondition);
            var map = plant.Map;
            return def != null && map?.weatherManager?.curWeather is WeatherDef current && current == Rain
                && map.GameConditionManager.ConditionIsActive(def) && !plant.Position.Roofed(map);
        }
    }

    public sealed class GameCondition_WeatherFertility : GameCondition
    {
        public override WeatherDef ForcedWeather()
            => gameConditionManager?.ownerMap is Map map && !WeatherMageEffects.HasExternalWeather(map, true)
                ? WeatherMageEffects.Rain : null;
    }

    public sealed class GameCondition_WeatherFront : GameCondition
    {
        public override float TemperatureOffset() => def.defName == "TM_WeatherWarmCondition" ? 8f : -8f;
    }

    [HarmonyPatch(typeof(Plant), nameof(Plant.GrowthRate), MethodType.Getter)]
    internal static class FertileRainGrowthPatch
    {
        private static void Postfix(Plant __instance, ref float __result)
        {
            if (__result > 0f && WeatherMageEffects.FertilityApplies(__instance)) __result *= 1.2f;
        }
    }

    public sealed class CompUseEffect_WeatherBook : CompUseEffect
    {
        private bool Eligible(Pawn pawn)
        {
            if (WandererLessons.Accepts(pawn, parent)) return true;
            var profile = ClassIdentity.Profile(WeatherMageProgression.Id);
            if (profile == null) return false;
            if (parent.def == profile.foundationBook) return ClassInitiation.CanUseFoundation(pawn, parent, profile.profileId, out _);
            if (parent.def == profile.adeptBook) return ClassInitiation.CanUseAdept(pawn, parent, out _);
            return parent.def == profile.masterBook && ClassInitiation.CanUseMaster(pawn, parent, out _);
        }

        public override AcceptanceReport CanBeUsedBy(Pawn pawn)
            => Eligible(pawn) ? (AcceptanceReport)true : (AcceptanceReport)"TM_ProgressionBookUnavailable".Translate();

        public override void DoEffect(Pawn pawn)
        {
            if (!Eligible(pawn) || !ClassInitiation.CompleteBook(pawn, parent))
                Messages.Message("TM_ProgressionBookUnavailable".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
        }
    }
}
