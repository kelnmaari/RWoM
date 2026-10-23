#if RW17
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    [HarmonyPatch(typeof(Game), nameof(Game.InitNewGame))]
    internal static class FireMageNewGamePatch
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix(Game __instance)
        {
            CampaignBoundary.BeginNewGame(__instance);
            var data = __instance.InitData;
            if (data?.startingAndOptionalPawns == null || data.startingPawnCount < 0) return;
            foreach (var p in data.startingAndOptionalPawns.Take(data.startingPawnCount)) ProductionCareers.OfferStartingCareer(p);
        }
    }
    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    internal static class FireMageFinalizeGamePatch
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix()
        {
            // Native references/maps have resolved; this runs before the first need/job tick.
            foreach(var map in Current.Game.Maps.ToArray())FireMageGameplay.ConfigureMap(map);
            foreach (var p in PawnsFinder.AllMapsWorldAndTemporary_Alive.ToArray()) ProductionCareers.Initialize(p);
        }
    }
    [HarmonyPatch(typeof(Map),nameof(Map.FinalizeInit))]
    internal static class FireMageMapInitializedPatch
    {
        static void Postfix(Map __instance)=>FireMageGameplay.ConfigureMap(__instance);
    }
    [HarmonyPatch(typeof(CompAbilityUserMagic), nameof(CompAbilityUserMagic.PostInitializeTick))]
    internal static class FireMageNativeInitializedPatch
    {
        static void Postfix(CompAbilityUserMagic __instance) => ProductionCareers.Initialize(__instance.Pawn);
    }
    [HarmonyPatch(typeof(CompAbilityUserMagic), nameof(CompAbilityUserMagic.CompTick))]
    internal static class FireMagePendingInitializationPatch
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix(CompAbilityUserMagic __instance)
        {
            ProductionCareers.InitializePending(__instance.Pawn);
            PriestGameplay.Tick(__instance.Pawn);
        }
    }
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.GainTrait))]
    internal static class FireMageTraitGainPatch
    {
        static void Prefix(Pawn ___pawn, Trait trait, out bool __state)
        {
            __state = Current.ProgramState == ProgramState.Playing && Scribe.mode == LoadSaveMode.Inactive && ___pawn != null
                && !PawnGenerator.IsBeingGenerated(___pawn) && (trait?.def?.defName == "InnerFire" || trait?.def?.defName == "Priest")
                && trait.def.modContentPack?.PackageId?.ToLowerInvariant() == FireMageGameplay.PackageId && trait.Degree == 0
                && ProductionCareers.Selectors(___pawn).Length == 0 && PawnCareerRepository.TryGet(___pawn) == null;
        }
        static void Postfix(Pawn ___pawn, bool __state)
        {
            ProductionCareers.IdentityChanged(___pawn);
            if (__state) ProductionCareers.OfferNewPlayerCareer(___pawn);
        }
    }
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.RemoveTrait))]
    internal static class FireMageTraitLossPatch
    {
        static void Postfix(Pawn ___pawn) => ProductionCareers.IdentityChanged(___pawn);
    }
    [HarmonyPatch(typeof(Trait), nameof(Trait.OffsetOfStat))]
    internal static class FireMageClassicTraitOffsetPatch
    {
        static bool Prefix(Trait __instance, ref float __result)
        {
            if (!ProductionCareers.SuppressClassStats(__instance)) return true;
            __result = 0f; return false;
        }
    }
    [HarmonyPatch(typeof(Trait), nameof(Trait.MultiplierOfStat))]
    internal static class FireMageClassicTraitFactorPatch
    {
        static bool Prefix(Trait __instance, ref float __result)
        {
            if (!ProductionCareers.SuppressClassStats(__instance)) return true;
            __result = 1f; return false;
        }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    internal static class FireMageOwnedGizmosPatch
    {
        static void Postfix(Pawn __instance, ref System.Collections.Generic.IEnumerable<Gizmo> __result)
        {
            if (__result == null || __instance?.Faction != Faction.OfPlayer || !__instance.Spawned) return;
            __result = __result.Concat(FireMageCommands.For(__instance));
        }
    }
}
#endif
