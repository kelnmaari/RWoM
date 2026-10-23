#if RW17
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    // The pilot appraises permanent transferable capability, never current cast readiness.
    internal static class FireMageAppraisal
    {
        internal sealed class View
        {
            internal readonly int PurchasedPoints;
            internal readonly bool Ultimate;
            internal readonly double MasteryPercent;
            internal readonly float Premium;
            internal View(int points, bool ultimate, double mastery)
            {
                PurchasedPoints = points; Ultimate = ultimate; MasteryPercent = mastery;
                Premium = (float)(150d + 30d * points + (ultimate ? 600d : 0d) + 200d * mastery / 30d);
            }
        }
        internal static View Inspect(Pawn pawn)
        {
            var archive = pawn == null ? null : PawnCareerRepository.TryGet(pawn);
            if (archive == null || !archive.IsValid || !FireMageGameplay.IsProductionBinding(archive)
                || archive.CareerOrigin == null || !archive.CareerOrigin.Matches(archive) || !archive.CareerOrigin.PlayerTransferAuthorized
                || archive.ManaProfile == null || !archive.ManaProfile.Matches(archive.Binding)
                || !FireMageGameplay.EffectOwnerCurrent(pawn, archive)) return null;
            var family = archive.Ledger.GetFamily("InnerFire");
            // Registry/loaded-contract ownership includes the native adapter. No unspent or archived ranks,
            // provisional NPC authorizations, foreign prototypes or temporary borrowed skills are priced.
            return new View(family.Build.SpentPoints, family.Build.Rank("Ultimate") == 1,
                archive.Ledger.MasteryPercent("InnerFire", true, false));
        }
        internal static void PermanentChanged(Pawn pawn)
        {
            if (pawn != null) StatDefOf.MarketValue?.Worker.ClearCacheForThing(pawn);
            // The ordinary native wealth recount consumes MarketValue; no additional threat multiplier.
        }
    }
    [HarmonyPatch(typeof(StatWorker_MarketValue), nameof(StatWorker_MarketValue.GetValueUnfinalized))]
    internal static class FireMageMarketValuePatch
    {
        static void Postfix(StatRequest req, StatDef ___stat, ref float __result)
        {
            if (___stat != StatDefOf.MarketValue || !(req.Thing is Pawn pawn)) return;
            var view = FireMageAppraisal.Inspect(pawn);
            if (view != null) __result += view.Premium;
        }
    }
    [HarmonyPatch(typeof(StatWorker_MarketValue), nameof(StatWorker_MarketValue.GetExplanationUnfinalized))]
    internal static class FireMageMarketValueExplanationPatch
    {
        static void Postfix(StatRequest req, StatDef ___stat, ref string __result)
        {
            if (___stat != StatDefOf.MarketValue || !(req.Thing is Pawn pawn)) return;
            var view = FireMageAppraisal.Inspect(pawn);
            if (view != null) __result += "\n" + "TM_ReforgePermanentClassValue".Translate() + ": +" + view.Premium.ToString("0.##");
        }
    }
}
#endif
