using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
namespace TorannMagic
{
    public sealed class ScenPart_AcademyStart : ScenPart
    {
        private bool completed;
        public override void ExposeData(){base.ExposeData();Scribe_Values.Look(ref completed,"academyStartCompleted");}
        public override void PostGameStart()
        {
            if(completed)return;
            var init=Find.GameInitData;var crew=init?.startingAndOptionalPawns?.Take(init.startingPawnCount).ToList();
            if(crew==null||crew.Count==0||crew.Any(p=>!p.Spawned||p.Dead))throw new InvalidOperationException("Academy requires the selected starting colonists.");
            var map=crew[0].Map;foreach(var pawn in crew)pawn.DeSpawn();
            AcademyGenerator.Generate(map,map.Center);
            foreach(var pawn in crew)GenSpawn.Spawn(pawn,CellFinder.StandableCellNear(map.Center+new IntVec3(0,0,-28),map,3),map);
            completed=true;Current.Game.CurrentMap=map;CameraJumper.TryJump(crew[0]);
        }
    }
    public static class AcademyGenerator
    {
        public static IntVec3 Polar(IntVec3 center,double sector,double radius)=>center+new IntVec3((int)Math.Round(Math.Cos(sector*Math.PI/12)*radius),0,(int)Math.Round(Math.Sin(sector*Math.PI/12)*radius));
        private static void ClearSite(Map map, IReadOnlyCollection<IntVec3> cells, IntVec3 relocationOrigin)
        {
            var site = new HashSet<IntVec3>(cells);
            foreach (var cell in site)
                map.roofGrid.SetRoof(cell, null);

            // Read the occupancy grid so a large object whose anchor is outside the site is still found.
            var occupants = site.SelectMany(cell => cell.GetThingList(map)).Distinct().ToList();
            var displaced = occupants.OfType<Pawn>().ToList();
            if (displaced.Count > 0)
            {
                var destinations = map.AllCells.Where(cell => !site.Contains(cell) && cell.Standable(map) && cell.GetFirstPawn(map) == null)
                    .OrderBy(cell => cell.DistanceToSquared(relocationOrigin)).Take(displaced.Count).ToList();
                if (destinations.Count != displaced.Count)
                    throw new InvalidOperationException("No space outside the Academy site for displaced pawns.");
                for (int i = 0; i < displaced.Count; i++)
                {
                    displaced[i].DeSpawn();
                    GenSpawn.Spawn(displaced[i], destinations[i], map);
                }
            }

            foreach (var thing in occupants)
            {
                if (!thing.Spawned || thing is Pawn) continue;
                // Use the engine's scoped destruction override for indestructible map obstacles.
                bool previous = Thing.allowDestroyNonDestroyable;
                try
                {
                    Thing.allowDestroyNonDestroyable = true;
                    thing.Destroy(DestroyMode.Vanish);
                }
                finally
                {
                    Thing.allowDestroyNonDestroyable = previous;
                }
            }
        }

        private static void SetSiteTerrain(Map map, IntVec3 cell, TerrainDef terrain)
        {
            var grid = map.terrainGrid;
            grid.RemoveTempTerrain(cell, preventDestroyEffects: true);
            if (grid.FoundationAt(cell) != null) grid.RemoveFoundation(cell, doLeavings: false);
            // Replace the subsoil too, so removing a floor never exposes the old water or void.
            grid.SetTerrain(cell, TerrainDefOf.Soil);
            if (terrain != TerrainDefOf.Soil) grid.SetTerrain(cell, terrain);
        }

        private static List<IntVec3> EnsureOutdoorExit(Map map, IntVec3 center)
        {
            var entrance = center + new IntVec3(0, 0, -28);
            if (map.reachability.CanReachMapEdge(entrance, TraverseParms.For(TraverseMode.NoPassClosedDoors)))
                return new List<IntVec3>();

            // A solid mountain outside the circular footprint can enclose the south gate.
            var passage = CellRect.FromLimits(center.x - 1, 0, center.x + 1, center.z - 49).Cells.ToList();
            ClearSite(map, passage, center + new IntVec3(4, 0, -52));
            var slate = DefDatabase<TerrainDef>.GetNamed("TileSlate");
            foreach (var cell in passage) SetSiteTerrain(map, cell, slate);
            return passage;
        }

        public static void Generate(Map map,IntVec3 center)
        {
            if(map.Size.x<115||map.Size.z<115)throw new InvalidOperationException("Academy requires a map at least 115 cells wide.");
            var marble=DefDatabase<ThingDef>.GetNamed("BlocksMarble");
            var wallDef=DefDatabase<ThingDef>.GetNamed("TM_AcademyWardWall");
            var site = CellRect.CenteredOn(center, 52).Cells.Where(cell => cell.DistanceToSquared(center) <= 52 * 52).ToList();
            ClearSite(map, site, center + new IntVec3(55, 0, 0));
            // Plan openings before spawning indestructible ward walls.
            var openings=new HashSet<IntVec3>();
            void Opening(double sector,double radius,bool tangent=false){
                var c=Polar(center,sector,radius);double a=sector*Math.PI/12+(tangent?Math.PI/2:0);
                var axis=Math.Abs(Math.Cos(a))>=Math.Abs(Math.Sin(a))?new IntVec3(1,0,0):new IntVec3(0,0,1);
                for(int j=-2;j<=2;j++)openings.Add(c+axis*j);
            }
            foreach(double b in new[]{3.5,7.5,11.5,15.5,20.5})Opening(b,27.5,true);
            foreach(int s in new[]{0,6,12,18})Opening(s,23.5);
            for(int s=0;s<24;s++){if(s==18)continue;Opening(s,31.5);if(new[]{5,7,17,19,20,21,22}.Contains(s))Opening(s,39.5);}
            for(int z=-50;z<=-25;z++)for(int x=-2;x<=2;x++)openings.Add(center+new IntVec3(x,0,z));
            foreach(var c in CellRect.CenteredOn(center,50).Cells){
                int x=c.x-center.x,z=c.z-center.z;double r=AcademyLayout.Distance(x,z);if(r>49){if(openings.Contains(c))SetSiteTerrain(map,c,TerrainDefOf.Soil);continue;}
                bool garden=r<23;
                var terrain=DefDatabase<TerrainDef>.GetNamed(garden?(Math.Abs(x)<=1||Math.Abs(z)<=1?"TileSlate":"Soil"):(r<31?"TileSlate":"TileMarble"));
                SetSiteTerrain(map,c,terrain);
                if(AcademyLayout.Wall(x,z)&&!openings.Contains(c))GenSpawn.Spawn(ThingMaker.MakeThing(wallDef,marble),c,map);
            }
            Thing Place(string name,IntVec3 desired,ThingDef stuff=null)
            {
                var def=DefDatabase<ThingDef>.GetNamed(name);
                var target=GenRadial.RadialCellsAround(desired,4,true).FirstOrDefault(c=>c.InBounds(map)&&AcademyLayout.Sector(c.x-center.x,c.z-center.z)==AcademyLayout.Sector(desired.x-center.x,desired.z-center.z)&&GenAdj.OccupiedRect(c,Rot4.North,def.size).All(q=>q.InBounds(map)&&q.Standable(map)&&q.GetEdifice(map)==null&&q.GetFirstPawn(map)==null),IntVec3.Invalid);
                if(!target.IsValid)throw new InvalidOperationException("No academy placement for "+name+" at "+desired);
                var t=ThingMaker.MakeThing(def,stuff??(def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null));
                t.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal,ArtGenerationContext.Outsider);
                if(t.def.CanHaveFaction)t.SetFaction(Faction.OfPlayer);
                return GenSpawn.Spawn(t,target,map);
            }
            void Stock(string name,int count,IntVec3 c){var def=DefDatabase<ThingDef>.GetNamed(name);while(count>0){var t=ThingMaker.MakeThing(def,def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null);t.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal,ArtGenerationContext.Outsider);t.stackCount=Math.Min(count,def.stackLimit);count-=t.stackCount;if(!GenPlace.TryPlaceThing(t,c,map,ThingPlaceMode.Near))throw new InvalidOperationException("Academy stock could not be placed");t.SetForbidden(false,false);}}
            void Door(double s,double radius,bool unlocked,string key,bool tangent=false)
            {
                var c=Polar(center,s,radius);double a=s*Math.PI/12+(tangent?Math.PI/2:0);var axis=Math.Abs(Math.Cos(a))>=Math.Abs(Math.Sin(a))?new IntVec3(1,0,0):new IntVec3(0,0,1);
                if(c.GetEdifice(map)!=null)throw new InvalidOperationException("Academy doorway obstructed at "+c);
                var d=unlocked?ThingMaker.MakeThing(ThingDefOf.Door,ThingDefOf.WoodLog):ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("TM_AcademySeal"),marble);
                d.SetFaction(Faction.OfPlayer);if(d is Building_AcademySeal seal)seal.roomKey=key;
                GenSpawn.Spawn(d,c,map,axis.x!=0?Rot4.East:Rot4.North);
            }
            foreach(double boundary in new[]{3.5,7.5,11.5,15.5,20.5})Door(boundary,27.5,false,"TM_AcademyGallery",true);
            foreach(int s in new[]{0,6,12,18})Door(s,23.5,false,"TM_AcademyGarden");
            for(int s=0;s<24;s++){
                if(s==18)continue;
                Door(s,31.5,AcademyLayout.Safe(s),"TM_AcademyRoom"+s);
                if(new[]{5,7,17,19,20,21,22}.Contains(s))Door(s,39.5,AcademyLayout.Safe(s),"TM_AcademyRoom"+s);
                Place("TM_TowerLamp",Polar(center,s,28));Place("TM_TowerLamp",Polar(center,s,36));Place("TM_TowerLamp",Polar(center,s,44));
            }
            var outdoorExit = EnsureOutdoorExit(map, center);
            for(int s=0;s<24;s++){
                if(s==18)continue;
                var inner=Polar(center,s,35.5);var outer=Polar(center,s,43);
                if(new[]{5,7,17,19,20,21,22}.Contains(s)){
                    Place("Bed",inner,ThingDefOf.WoodLog);Place("EndTable",inner+new IntVec3(2,0,0),ThingDefOf.WoodLog);
                    Place("Bed",outer,ThingDefOf.WoodLog);Place("Dresser",outer+new IntVec3(2,0,1),ThingDefOf.WoodLog);
                }else if(s==8||s==9){
                    ((Building_Bed)Place("Bed",inner,ThingDefOf.WoodLog)).Medical=true;((Building_Bed)Place("Bed",outer,ThingDefOf.WoodLog)).Medical=true;Place("Shelf",Polar(center,s,39),ThingDefOf.WoodLog);Stock("MedicineHerbal",s==8?25:15,Polar(center,s,39));
                }else if(s==3||s==4){
                    foreach(int r in new[]{35,39,43}){Place("Bookcase",Polar(center,s,r),ThingDefOf.WoodLog);Stock("Novel",1,Polar(center,s,r));}
                    Stock(s==3?"BookOfArcanist":"SpellOf_Heal",1,outer+new IntVec3(2,0,0));
                }else if(s==0||s==15){
                    foreach(int r in new[]{35,39,43})Place("Shelf",Polar(center,s,r),ThingDefOf.WoodLog);
                    Stock("Steel",100,inner);Stock("RawMagicyte",25,Polar(center,s,39));Stock("TM_DiscipleRobe",1,outer);Stock("WoodLog",150,outer+new IntVec3(2,0,0));
                }else if(s==16){
                    Place("FueledStove",outer);Place("TableButcher",outer+new IntVec3(0,0,3),ThingDefOf.WoodLog);Place("Table2x2c",inner,ThingDefOf.WoodLog);Place("Stool",inner+new IntVec3(2,0,0),ThingDefOf.WoodLog);
                    Place("Shelf",Polar(center,s,40),ThingDefOf.WoodLog);Stock("MealSurvivalPack",60,Polar(center,s,40));Stock("WoodLog",150,outer+new IntVec3(2,0,0));
                }else if(s==2){
                    Place("Campfire",inner);Place("Bedroll",outer,ThingDefOf.Cloth);Place("Bedroll",outer+new IntVec3(2,0,0),ThingDefOf.Cloth);Stock("Pemmican",80,outer+new IntVec3(0,0,3));Stock("Silver",120,outer+new IntVec3(2,0,3));
                }else if(s==10||s==11){
                    Place("SimpleResearchBench",inner,ThingDefOf.WoodLog);Place("Table2x2c",outer,ThingDefOf.WoodLog);Place("Filth_Blood",outer+new IntVec3(2,0,0));
                }else{
                    Place("SimpleResearchBench",outer,ThingDefOf.WoodLog);Place("Table2x2c",inner,ThingDefOf.WoodLog);Place("Stool",inner+new IntVec3(2,0,0),ThingDefOf.WoodLog);Place("Stool",outer+new IntVec3(2,0,0),ThingDefOf.WoodLog);
                }
                if(!AcademyLayout.Safe(s)){Place("Filth_RubbleBuilding",Polar(center,s,37));Place("Filth_Dirt",Polar(center,s,45));}
            }
            // The open garden is deliberately not pre-zoned: local seasons and normal cultivation rules apply.
            foreach(var c in CellRect.CenteredOn(center,21).Cells){
                int x=c.x-center.x,z=c.z-center.z;if(x*x+z*z>21*21||Math.Abs(x)<=2||Math.Abs(z)<=2)continue;
                string plant=null;
                if((x*7+z*11)%17==0)plant=x>0&&z>0?((x+z)%2==0?"TM_Plant_Paracyte":"TM_Plant_Pomanasyrrium"):x<0&&z>0?"Plant_Healroot":x<0?"Plant_Potato":"Plant_TreeOak";
                else if((x*3+z*5)%13==0)plant="Plant_Grass";
                if(plant!=null){var p=(Plant)GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(plant)),c,map);p.Growth=Rand.Range(.4f,.95f);}
            }
            foreach(int s in new[]{3,9,15,21}){Place("Shelf",Polar(center,s,20),ThingDefOf.WoodLog);Stock(s==9?"MedicineHerbal":"RawMagicyte",12,Polar(center,s,20));}
            Scenarios.Academy.AcademyInhabitants.Spawn(map,center);
            foreach(var c in CellRect.CenteredOn(center,49).Cells)if(AcademyLayout.Roofed(c.x-center.x,c.z-center.z))map.roofGrid.SetRoof(c,RoofDefOf.RoofConstructed);
            // Re-fog built interiors; opening native doors reveals connected rooms progressively.
            map.fogGrid.Refog(CellRect.CenteredOn(center,49));
            foreach (var cell in outdoorExit) map.fogGrid.Unfog(cell);
            foreach(var c in CellRect.CenteredOn(center,50).Cells){var dx=c.x-center.x;var dz=c.z-center.z;var r=AcademyLayout.Distance(dx,dz);if(r>49||r>=25&&AcademyLayout.Safe(AcademyLayout.Sector(dx,dz))){map.fogGrid.Unfog(c);if(r<47)map.areaManager.Home[c]=true;}}
            Building_AcademySeal.RevealVisibleThresholds(map);
        }
    }
}
