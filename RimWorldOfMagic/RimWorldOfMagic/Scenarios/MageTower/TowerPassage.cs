using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
namespace TorannMagic
{
    internal static class TowerPassage
    {
        internal static Building_MageTowerStair Open(Thing anchor,string defName,IntVec3 preferred,string noSpaceKey)
        {
            if(!anchor.Spawned)return null;
            var map=anchor.Map;
            var existing=map.listerThings.AllThings.OfType<Building_MageTowerStair>().FirstOrDefault(s=>s.def.defName==defName);
            if(existing!=null)return existing;
            var def=DefDatabase<ThingDef>.GetNamed(defName);
            var cell=GenRadial.RadialCellsAround(preferred,20,true).FirstOrDefault(c=>GenAdj.OccupiedRect(c,Rot4.North,def.size).All(x=>x.InBounds(map)&&x.Standable(map)&&!x.Fogged(map)&&!x.GetThingList(map).Any(t=>t is Building||t is Pawn||t is Plant||t.def.category==ThingCategory.Item))&&map.reachability.CanReach(anchor.Position,c,PathEndMode.OnCell,TraverseParms.For(TraverseMode.PassDoors)),IntVec3.Invalid);
            if(!cell.IsValid){Messages.Message(noSpaceKey.Translate(),anchor,MessageTypeDefOf.RejectInput);return null;}
            var stair=(Building_MageTowerStair)ThingMaker.MakeThing(def);stair.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(stair,cell,map);return stair;
        }
    }
}
