using System;
using RimWorld;
using Verse;
using Verse.AI.Group;
namespace TorannMagic
{
    public sealed class GenStep_MageTowerFloor : GenStep
    {
        public bool library;
        public bool service;
        public override int SeedPart=>741533;
        public override void Generate(Map map,GenStepParams parms)
        {
            var center=map.Center;
            var marble=DefDatabase<ThingDef>.GetNamed("BlocksMarble");
            var tile=DefDatabase<TerrainDef>.GetNamed("TileMarble");
            var accent=DefDatabase<TerrainDef>.GetNamed("TileSlate");
            var outside=DefDatabase<TerrainDef>.GetNamed("TM_TowerVoid");
            foreach(var cell in map.AllCells){
                var d=cell.DistanceTo(center);
                map.terrainGrid.SetTerrain(cell,d>23?outside:(d>19||Math.Abs(cell.x-center.x)<=2?accent:tile));
                if(d<=23){map.roofGrid.SetRoof(cell,RoofDefOf.RoofConstructed);map.areaManager.Home[cell]=true;}
                if(d>21&&d<=23)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall,marble),cell,map);
            }
            Thing Place(string name,int x,int z,ThingDef stuff=null,Rot4? rotation=null)
            {
                var def=DefDatabase<ThingDef>.GetNamed(name);
                var thing=ThingMaker.MakeThing(def,stuff??(def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null));
                thing.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal,ArtGenerationContext.Outsider);
                if(thing.def.CanHaveFaction)thing.SetFaction(Faction.OfPlayer);
                GenSpawn.Spawn(thing,center+new IntVec3(x,0,z),map,rotation??Rot4.North);
                if(thing is Building_Bed bed)bed.SetFaction(Faction.OfPlayer);
                return thing;
            }
            void Wall(int x,int z,bool door=false)=>Place(door?"Door":"Wall",x,z,door?ThingDefOf.WoodLog:marble);
            void Stock(string name,int count,int x,int z){
                var def=DefDatabase<ThingDef>.GetNamed(name);
                while(count>0){
                    var item=ThingMaker.MakeThing(def,def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null);
                    item.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal,ArtGenerationContext.Outsider);
                    item.stackCount=Math.Min(count,def.stackLimit);count-=item.stackCount;
                    if(!GenPlace.TryPlaceThing(item,center+new IntVec3(x,0,z),map,ThingPlaceMode.Near))throw new InvalidOperationException("Unable to place tower provisions: "+name);
                    item.SetForbidden(false,false);
                }
            }
            Place("TM_MageTowerExit",0,-17);
            foreach(var x in new[]{-17,-5,5,17})foreach(var z in new[]{-10,10})Place("TM_TowerLamp",x,z);
            if(service){
                // An entrance lobby allows preparation and retreat before entering the guarded rooms.
                foreach(var light in new[]{new IntVec3(-12,0,-1),new IntVec3(12,0,0),new IntVec3(-4,0,12),new IntVec3(4,0,1),new IntVec3(0,0,16)})Place("TM_TowerLamp",light.x,light.z);
                for(int x=-18;x<=18;x++)Wall(x,-9,x==0);
                for(int z=-8;z<=15;z++){Wall(-6,z,z==-3||z==8);Wall(6,z,z==-3||z==8);}
                for(int x=7;x<=19;x++)Wall(x,3,x==12);
                Place("FueledStove",-15,9);Place("FueledStove",-11,9);
                Place("Shelf",-15,13,ThingDefOf.WoodLog);Place("Shelf",-10,13,ThingDefOf.WoodLog);
                Stock("RawMagicyte",10,-15,13);Stock("MedicineHerbal",5,-10,13);
                Place("TableButcher",-14,2,ThingDefOf.WoodLog);Place("Table2x2c",-11,-5,ThingDefOf.WoodLog);
                Place("Shelf",-17,-4,ThingDefOf.WoodLog);Stock("WoodLog",75,-17,-4);
                Place("Shelf",-17,-7,ThingDefOf.WoodLog);Stock("WoodLog",75,-17,-7);
                foreach(int z in new[]{-4,3,10}){
                    var table=Place("Table2x2c",0,z,ThingDefOf.WoodLog);if(z==3)table.HitPoints=table.MaxHitPoints/2;
                    foreach(int x in new[]{-2,2})Place("DiningChair",x,z,ThingDefOf.WoodLog,x<0?Rot4.East:Rot4.West);
                    Place("DiningChair",0,z-2,ThingDefOf.WoodLog);Place("DiningChair",0,z+2,ThingDefOf.WoodLog,Rot4.South);
                    Stock("MealFine",3,0,z);Stock("Chocolate",5,1,z);
                }
                foreach(int x in new[]{10,15})foreach(int z in new[]{7,11})Place("Shelf",x,z,ThingDefOf.WoodLog);
                Stock("MealSurvivalPack",40,10,7);Stock("Pemmican",80,15,7);Stock("Chocolate",30,10,11);Stock("MedicineHerbal",10,15,11);
                Place("Table2x2c",12,-5,ThingDefOf.WoodLog);Place("Stool",10,-5,ThingDefOf.WoodLog);
                Place("TM_TowerKitchenLedger",12,-3);
                Place("Shelf",16,-6,ThingDefOf.WoodLog);Stock("RawMagicyte",15,16,-6);
                foreach(int x in new[]{-16,-10,10,16})foreach(int z in new[]{-6,0,6}){
                    Place((x+z)%4==0?"Filth_Ash":"Filth_Dirt",x,z);
                }
                foreach(int x in new[]{-3,3})foreach(int z in new[]{0,7,13})Place("Filth_RubbleBuilding",x,z);
                var kind=DefDatabase<PawnKindDef>.GetNamed("TM_TowerServitorKind");
                foreach(var offset in new[]{new IntVec3(-12,0,5),new IntVec3(12,0,9)}){
                    var guard=PawnGenerator.GeneratePawn(kind,Faction.OfMechanoids);
                    GenSpawn.Spawn(guard,center+offset,map);
                    LordMaker.MakeNewLord(Faction.OfMechanoids,new LordJob_DefendPoint(center+offset),map,new[]{guard});
                }
                map.fogGrid.ClearAllFog();return;
            }
            if(!library){
                for(int z=-12;z<=12;z++){Wall(-6,z);Wall(-14,z,z==-8||z==0||z==8);Wall(-11,z,z==-8||z==0||z==8);}
                foreach(int z in new[]{-12,-4,4,12})for(int x=-21;x<-6;x++)if(x*x+z*z<=21*21 && x!=-13 && x!=-12)Wall(x,z);
                for(int z=-11;z<=4;z++)Wall(7,z,z==-3);
                for(int x=8;x<=21;x++){if(x*x+121<=21*21)Wall(x,-11);if(x*x+16<=21*21)Wall(x,4);}
                for(int i=0;i<3;i++){Place("Bed",-17,-10+i*8,ThingDefOf.WoodLog);Place("EndTable",-15,-10+i*8,ThingDefOf.WoodLog);Place("TM_TowerLamp",-15,-7+i*8);Place("TM_TowerLamp",-7,-7+i*8);}
                Place("Shelf",-9,9,ThingDefOf.WoodLog);
                Place("FueledStove",13,-8);Place("TableButcher",13,1,ThingDefOf.WoodLog);
                Place("Table2x2c",0,-4,ThingDefOf.WoodLog);
                Place("DiningChair",-2,-4,ThingDefOf.WoodLog,Rot4.East);Place("DiningChair",2,-4,ThingDefOf.WoodLog,Rot4.West);Place("DiningChair",0,-6,ThingDefOf.WoodLog);
                Place("SimpleResearchBench",0,7,ThingDefOf.WoodLog);Place("Stool",0,5,ThingDefOf.WoodLog);
                Place("Shelf",11,8,ThingDefOf.WoodLog);Place("Shelf",15,8,ThingDefOf.WoodLog);
                Place("HorseshoesPin",12,13);
                Place("TM_MageTowerLibraryStair",0,16);
                Stock("MealSurvivalPack",45,10,8);Stock("MedicineHerbal",15,14,8);Stock("WoodLog",75,10,10);Stock("Steel",75,14,10);
                Stock("WoodLog",75,10,11);Stock("WoodLog",75,11,11);
                Stock("Bow_Short",1,10,12);Stock("Bow_Short",1,11,12);Stock("MeleeWeapon_Knife",1,14,12);
            }else{
                // Side wings, collapsed stacks and an archive alcove give exploration visible landmarks.
                for(int z=-11;z<=10;z++){if(z!=-5&&z!=4){Wall(-6,z);Wall(6,z);}}
                for(int x=-5;x<=5;x++)Wall(x,10,x==0);
                foreach(int x in new[]{-16,-11,11,16})foreach(int z in new[]{-9,-3,3,8}){
                    var shelf=Place("Bookcase",x,z,ThingDefOf.WoodLog);
                    if((x+z)%3==0)shelf.HitPoints=Math.Max(1,shelf.MaxHitPoints/3);
                }
                foreach(int x in new[]{-16,-11,11,16})foreach(int z in new[]{-9,3})Place("Novel",x,z);
                foreach(int x in new[]{-4,4}){Place("Table2x2c",x,-8,ThingDefOf.WoodLog);Place("DiningChair",x,-10,ThingDefOf.WoodLog);Place("DiningChair",x,-6,ThingDefOf.WoodLog,Rot4.South);}
                Place("SimpleResearchBench",11,13,ThingDefOf.WoodLog);Place("Stool",11,11,ThingDefOf.WoodLog);
                Place("TM_TowerBurntCatalogue",-16,12);Place("TM_TowerScatteredNotes",-11,-13);Place("TM_TowerDeskClue",15,12);
                Place("Shelf",-3,13,ThingDefOf.WoodLog);Place("Shelf",3,13,ThingDefOf.WoodLog);
                var archive=(Building_TowerArchive)Place("TM_TowerArchive",0,16);
                foreach(var name in new[]{"BookOfArcanist","TM_DefenderStaff","SpellOf_Blink"}){
                    var def=DefDatabase<ThingDef>.GetNamed(name);
                    var item=ThingMaker.MakeThing(def,def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null);
                    item.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Poor,ArtGenerationContext.Outsider);
                    if(item.def.useHitPoints)item.HitPoints=Math.Max(1,(int)(item.MaxHitPoints*.55f));
                    if(!archive.GetDirectlyHeldThings().TryAdd(item))throw new InvalidOperationException("Tower archive rejected loot");
                }
                Place("Shelf",-11,14,ThingDefOf.WoodLog);Stock("SpellOf_Heal",1,-11,14);Stock("RawMagicyte",25,-10,14);
                Place("Shelf",15,-13,ThingDefOf.WoodLog);Stock("TM_DiscipleRobe",1,15,-13);Stock("Apparel_BasicShirt",1,16,-13);
                foreach(int x in new[]{-18,-14,-10,10,14,18})foreach(int z in new[]{-12,-6,0,6}){
                    if((x+z)%4==0)Place("Filth_RubbleBuilding",x,z);else Place("Filth_Ash",x,z);
                }
                foreach(var pos in new[]{new IntVec3(-17,0,5),new IntVec3(-10,0,-5),new IntVec3(17,0,0),new IntVec3(10,0,6)})Place("ChunkSlagSteel",pos.x,pos.z);
            }
            map.fogGrid.ClearAllFog();
        }
    }
}
