using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
namespace TorannMagic
{
    [HarmonyPatch(typeof(MapParent),nameof(MapParent.Abandon))]
    internal static class TowerAbandonGuard
    {
        private static bool Prefix(MapParent __instance)
        {
            var exterior=__instance.Map;
            if(exterior==null)return true;
            bool occupied=Find.Maps.Any(m=>m.Parent is PocketMapParent p && p.sourceMap==exterior
                && (p.mapGenerator?.defName=="TM_MageTowerLiving"||p.mapGenerator?.defName=="TM_MageTowerLibrary"||p.mapGenerator?.defName=="TM_MageTowerService")
                && m.mapPawns.AllPawnsSpawned.Any(pawn=>pawn.Faction==Faction.OfPlayer||pawn.IsPrisonerOfColony));
            if(!occupied)return true;
            Messages.Message("TM_TowerEvacuate".Translate(),MessageTypeDefOf.RejectInput,false);
            return false;
        }
    }
}
