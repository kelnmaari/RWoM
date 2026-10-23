#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class FireclawChildRecord:IExposable
    {
        internal int Ordinal,BirthTick,Terminal;
        internal IntVec3 Cell;
        internal string ChildId;
        internal Explosion_Fireclaw Child;
        public FireclawChildRecord(){}
        internal static void Validate(XmlNode n)
        {
            FireclawWire.Shape(n,"ordinal","birthTick","terminal","cell","childId","child");
            foreach(string name in new[]{"ordinal","birthTick","terminal"})FireboltHitDescriptor.Integer(n,name);
            foreach(string name in new[]{"cell","childId","child"})FireboltHitDescriptor.Text(n,name);
            FireclawWire.Cell(FireboltHitDescriptor.Text(n,"cell"));
        }
        public void ExposeData()
        {
            Scribe_Values.Look(ref Ordinal,"ordinal",0,true);Scribe_Values.Look(ref BirthTick,"birthTick",0,true);Scribe_Values.Look(ref Terminal,"terminal",0,true);
            Scribe_Values.Look(ref Cell,"cell",IntVec3.Invalid,true);Scribe_Values.Look(ref ChildId,"childId",null,true);
            Scribe_References.Look(ref Child,"child");
        }
    }
    // Sole cast budget and lifetime owner. Children are independent map Things.
    public sealed class FireclawController:Thing
    {
        private FireclawBinding binding;
        private int schema=1,invalid=1,interrupted,impactTick,nextDue,lastTick=-1,branches;
        private IntVec3 impact;
        private string castId;
        private List<IntVec3> central=new List<IntVec3>(),left=new List<IntVec3>(),right=new List<IntVec3>(),cells=new List<IntVec3>();
        private int centralCursor,leftCursor,rightCursor,centralStop,leftStop,rightStop;
        private List<string> pawnClaims=new List<string>(),objectClaims=new List<string>();
        private List<FireclawChildRecord> children=new List<FireclawChildRecord>();
        private bool ready=true,cleanupAttempted;
        private int depth;
        internal Pawn Caster=>binding?.Caster;
        internal int Passive=>binding?.Passive??0;
        internal int Nominal=>binding?.Nominal??0;
        internal bool Dispatching=>depth!=0;
        internal string CastId=>castId;
        internal void Enter(){depth++;}
        internal void Exit(){depth--;if(depth==0)FinishOrCleanup();}
        internal void Revoke(){invalid=1;}
        internal static void Emit(FireclawBinding source,Map map,IntVec3 actualImpact)
        {
            var routes=FireclawRoute.Build(source.Source,actualImpact,map.Size.x,map.Size.z);
            if(routes[0].Count==0)return;
            FireclawController candidate=null;bool success=false;
            try
            {
                var def=DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawController");
                if(def?.thingClass!=typeof(FireclawController))return;
                candidate=ThingMaker.MakeThing(def) as FireclawController;if(candidate==null)return;
                candidate.binding=source;candidate.castId=candidate.GetUniqueLoadID();candidate.impact=actualImpact;
                candidate.impactTick=FireboltHitDescriptor.Now;candidate.nextDue=checked(candidate.impactTick+2);
                candidate.central=routes[0];candidate.left=routes[1];candidate.right=routes[2];candidate.invalid=0;
                candidate.Enter();
                var result=GenSpawn.Spawn(candidate,source.Source,map);
                success=result==candidate&&candidate.Valid();
            }
            finally
            {
                if(candidate!=null)
                {
                    if(!success)candidate.Revoke();
                    if(candidate.depth>0)candidate.Exit();else candidate.FinishOrCleanup();
                }
            }
        }
        private List<IntVec3>[] Routes=>new[]{central,left,right};
        private int[] Cursors=>new[]{centralCursor,leftCursor,rightCursor};
        private int[] Stops=>new[]{centralStop,leftStop,rightStop};
        private void SetHead(int head,int cursor,int stop)
        {
            if(head==0){centralCursor=cursor;centralStop=stop;}
            else if(head==1){leftCursor=cursor;leftStop=stop;}
            else{rightCursor=cursor;rightStop=stop;}
        }
        private bool Shape()
        {
            if(schema!=1||invalid!=0||interrupted!=0||binding==null||!FireclawWire.Id(castId)||castId!=GetUniqueLoadID()
                ||impactTick<binding.LaunchTick||impactTick>FireboltHitDescriptor.Now||nextDue<impactTick+2L||lastTick< -1
                ||lastTick>FireboltHitDescriptor.Now||lastTick>=nextDue||(branches!=0&&branches!=1)
                ||!Spawned||Destroyed||def!=DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawController")||def.thingClass!=typeof(FireclawController)
                ||Position!=binding.Source||!impact.InBounds(Map)||impact.y!=0||!binding.OwnerMatches(Map))return false;
            var expected=FireclawRoute.Build(binding.Source,impact,Map.Size.x,Map.Size.z);var routes=Routes;var cursors=Cursors;var stops=Stops;
            if(expected[0].Count==0)return false;
            if(lastTick==-1?nextDue!=impactTick+2L||centralCursor!=0||centralStop!=0||cells?.Count!=0
                :lastTick<impactTick+2L||nextDue!=lastTick+2L)return false;
            for(int i=0;i<3;i++)
                if(routes[i]==null||!routes[i].SequenceEqual(expected[i])||cursors[i]<0||cursors[i]>routes[i].Count||(stops[i]!=0&&stops[i]!=1))return false;
            int branch=Math.Max(1,central.Count/3);
            if(branches==1&&(central.Count<2||centralCursor<branch))return false;
            if(branches==0&&(leftCursor!=0||rightCursor!=0||leftStop!=0||rightStop!=0
                ||(central.Count>=2&&(centralCursor>branch||(depth==0&&centralCursor==branch&&centralStop==0)))))return false;
            if(cells==null||cells.Count>120||cells.Distinct().Count()!=cells.Count||cells.Contains(binding.Source)
                ||children==null||children.Count!=cells.Count||pawnClaims==null||objectClaims==null||pawnClaims.Count>6||objectClaims.Count>32
                ||pawnClaims.Any(id=>!FireclawWire.Id(id))||objectClaims.Any(id=>!FireclawWire.Id(id))
                ||pawnClaims.Concat(objectClaims).Distinct().Count()!=pawnClaims.Count+objectClaims.Count)return false;
            var reached=new HashSet<IntVec3>();for(int h=0;h<3;h++)foreach(var c in routes[h].Take(cursors[h]))reached.Add(c);
            if(!reached.SetEquals(cells))return false;
            var ids=new HashSet<string>();
            for(int i=0;i<children.Count;i++)
            {
                var r=children[i];
                if(r==null||r.Ordinal!=i||r.Cell!=cells[i]||!FireclawWire.Id(r.ChildId)||!ids.Add(r.ChildId)
                    ||r.BirthTick<impactTick+2L||r.BirthTick>lastTick||(i>0&&r.BirthTick<children[i-1].BirthTick)||(r.Terminal!=0&&r.Terminal!=1))return false;
                if(r.Terminal==0&&(r.Child==null||!r.Child.RecordMatches(this,r,depth==0)))return false;
                if(r.Terminal==1&&r.Child!=null&&(r.Child.GetUniqueLoadID()!=r.ChildId||!r.Child.Terminal))return false;
            }
            return true;
        }
        internal bool Valid()
        {
            bool valid=ready&&Shape();if(!valid)Revoke();return valid;
        }
        internal bool HasChild(Explosion_Fireclaw child,bool started)
        {
            if(!Valid()||child==null)return false;
            int ordinal=child.Ordinal;return ordinal>=0&&ordinal<children.Count&&children[ordinal].Terminal==0
                &&children[ordinal].Child==child&&child.RecordMatches(this,children[ordinal],started);
        }
        internal bool Claim(Thing victim)
        {
            if(!Valid()||victim==null||victim.thingIDNumber<=0){Revoke();return false;}
            string id=victim.GetUniqueLoadID();if(!FireclawWire.Id(id)){Revoke();return false;}
            if(pawnClaims.Contains(id)||objectClaims.Contains(id))return false;
            var claims=victim is Pawn?pawnClaims:objectClaims;int cap=victim is Pawn?6:32;
            if(claims.Count>=cap)return false;
            claims.Add(id);return true;
        }
        internal bool HasClaim(string id)=>pawnClaims!=null&&objectClaims!=null&&(pawnClaims.Contains(id)||objectClaims.Contains(id));
        private bool Blocked(IntVec3 cell)
        {
            if(!cell.InBounds(Map))throw new InvalidOperationException("Invalid Fireclaw transition");
            var terrain=cell.GetTerrain(Map);var edifice=cell.GetEdifice(Map);
            if(terrain==null)throw new InvalidOperationException("Fireclaw obstruction terrain missing");
            return terrain.passability==Traversability.Impassable||!cell.Walkable(Map)
                ||(edifice is Building_Door door?!door.Open:edifice!=null&&edifice.def.Fillage==FillCategory.Full);
        }
        protected override void Tick()
        {
            if(depth!=0)return;
            if(!Valid()){FinishOrCleanup();return;}
            int now=FireboltHitDescriptor.Now;if(now==lastTick||now<nextDue){FinishOrCleanup();return;}
            if(now>int.MaxValue-2){Revoke();FinishOrCleanup();return;}
            lastTick=now;nextDue=now+2;Enter();
            try
            {
                var routes=Routes;var cursors=Cursors;var stops=Stops;
                var advance=new bool[3];var blocked=new bool[3];var corner=new bool[3];
                // Every head's world decision precedes the first creation callback.
                for(int h=0;h<3;h++)
                {
                    if((h!=0&&branches==0)||stops[h]!=0||cursors[h]>=routes[h].Count)continue;
                    advance[h]=true;var dest=routes[h][cursors[h]];
                    var from=cursors[h]>0?routes[h][cursors[h]-1]:h==0?binding.Source:central[Math.Max(1,central.Count/3)-1];
                    if(dest.x!=from.x&&dest.z!=from.z)
                        corner[h]=Blocked(new IntVec3(dest.x,0,from.z))|Blocked(new IntVec3(from.x,0,dest.z));
                    if(!corner[h])blocked[h]=Blocked(dest);
                }
                for(int h=0;h<3;h++)
                {
                    if(!advance[h])continue;
                    if(corner[h]){SetHead(h,cursors[h],1);continue;}
                    var cell=routes[h][cursors[h]];SetHead(h,cursors[h]+1,blocked[h]?1:0);
                    if(invalid!=0||!binding.OwnerMatches(Map)){Revoke();break;}
                    if(!cells.Contains(cell))EmitChild(cell,now);
                    if(!Valid())break;
                    if(h==0&&!blocked[h]&&central.Count>=2&&centralCursor==Math.Max(1,central.Count/3))branches=1;
                }
            }
            catch{Revoke();throw;}
            finally{Exit();}
        }
        private void EmitChild(IntVec3 cell,int now)
        {
            if(cells.Count>=120){Revoke();return;}
            cells.Add(cell); // Never relinquished after any failed callback.
            Explosion_Fireclaw candidate=null;
            var record=new FireclawChildRecord{Ordinal=children.Count,Cell=cell,BirthTick=now};children.Add(record);
            try
            {
                var def=DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawExplosion");
                if(def?.thingClass!=typeof(Explosion_Fireclaw))throw new InvalidOperationException("Missing owned Fireclaw explosion");
                candidate=ThingMaker.MakeThing(def) as Explosion_Fireclaw;
                if(candidate==null)throw new InvalidOperationException("Invalid owned Fireclaw candidate");
                record.Child=candidate;record.ChildId=candidate.GetUniqueLoadID();candidate.Stamp(this,record);
                var spawned=GenSpawn.Spawn(candidate,cell,Map);
                // During creation this sole exact record is unstarted. Other records remain validated.
                if(spawned!=candidate||!candidate.RecordMatches(this,record,false)||!binding.OwnerMatches(Map))throw new InvalidOperationException("Fireclaw spawn ownership changed");
                candidate.StartExplosion(null,null);
                if(!candidate.Valid())Revoke();
            }
            catch{Revoke();throw;}
        }
        internal void ChildTerminal(Explosion_Fireclaw child)
        {
            int i=child.Ordinal;
            if(children!=null&&i>=0&&i<children.Count&&children[i].Child==child&&children[i].ChildId==child.GetUniqueLoadID())children[i].Terminal=1;
            else Revoke();
        }
        private bool RoutesDone=>(centralStop==1||centralCursor==central.Count)
            &&(branches==0||(leftStop==1||leftCursor==left.Count)&&(rightStop==1||rightCursor==right.Count));
        private void FinishOrCleanup()
        {
            if(depth!=0)return;
            if(invalid==0&&RoutesDone&&children.All(r=>r.Terminal==1))Revoke();
            if(invalid==0||cleanupAttempted)return;
            cleanupAttempted=true;
            foreach(var record in children??new List<FireclawChildRecord>())record?.Child?.CleanupRevoked();
            try{if(!Destroyed)Destroy();}catch{}
        }
        public override void Destroy(DestroyMode mode=DestroyMode.Vanish)
        {
            Revoke();if(depth!=0)return;
            if(!cleanupAttempted){FinishOrCleanup();return;}
            base.Destroy(mode);
        }
        public override void DeSpawn(DestroyMode mode=DestroyMode.Vanish)
        {
            Revoke();if(depth!=0)return;
            if(!cleanupAttempted){FinishOrCleanup();return;}
            base.DeSpawn(mode);
        }
        private static readonly string[] WireFields={"schema","invalid","interrupted","binding","castId","impact","impactTick","nextDue","lastTick","branches",
            "central","left","right","centralCursor","leftCursor","rightCursor","centralStop","leftStop","rightStop","cells","pawnClaims","objectClaims","children"};
        public override void ExposeData()
        {
            base.ExposeData();const string node="TM_ReforgeFireclawController";
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                ready=false;binding=null;depth=0;cleanupAttempted=false;
                try
                {
                    var n=FireclawWire.One(Scribe.loader.curXmlParent,node);FireclawWire.Shape(n,WireFields);
                    FireclawWire.Cell(FireboltHitDescriptor.Text(n,"impact"));
                    FireclawBinding.Validate(FireclawWire.One(n,"binding"));
                    foreach(string name in new[]{"schema","invalid","interrupted","impactTick","nextDue","lastTick","branches","centralCursor","leftCursor","rightCursor","centralStop","leftStop","rightStop"})FireboltHitDescriptor.Integer(n,name);
                    foreach(string name in new[]{"central","left","right"})FireclawWire.Values(n,name,40);
                    FireclawWire.Values(n,"cells",120);FireclawWire.Values(n,"pawnClaims",6,true);FireclawWire.Values(n,"objectClaims",32,true);
                    var records=FireclawWire.One(n,"children");if(records.ChildNodes.Count>120)throw new FormatException();
                    foreach(XmlNode item in records.ChildNodes){if(item.Name!="li")throw new FormatException();FireclawChildRecord.Validate(item);}
                }
                catch(FormatException){Revoke();return;}
            }
            if(Scribe.EnterNode(node))
            {
                Scribe_Values.Look(ref schema,"schema",0,true);Scribe_Values.Look(ref invalid,"invalid",1,true);
                int marker=Dispatching?1:interrupted;Scribe_Values.Look(ref marker,"interrupted",0,true);if(Scribe.mode==LoadSaveMode.LoadingVars)interrupted=marker;
                Scribe_Deep.Look(ref binding,"binding");Scribe_Values.Look(ref castId,"castId",null,true);Scribe_Values.Look(ref impact,"impact",IntVec3.Invalid,true);
                Scribe_Values.Look(ref impactTick,"impactTick",0,true);Scribe_Values.Look(ref nextDue,"nextDue",0,true);Scribe_Values.Look(ref lastTick,"lastTick",-1,true);Scribe_Values.Look(ref branches,"branches",0,true);
                Scribe_Collections.Look(ref central,"central",LookMode.Value);Scribe_Collections.Look(ref left,"left",LookMode.Value);Scribe_Collections.Look(ref right,"right",LookMode.Value);
                Scribe_Values.Look(ref centralCursor,"centralCursor",0,true);Scribe_Values.Look(ref leftCursor,"leftCursor",0,true);Scribe_Values.Look(ref rightCursor,"rightCursor",0,true);
                Scribe_Values.Look(ref centralStop,"centralStop",0,true);Scribe_Values.Look(ref leftStop,"leftStop",0,true);Scribe_Values.Look(ref rightStop,"rightStop",0,true);
                Scribe_Collections.Look(ref cells,"cells",LookMode.Value);Scribe_Collections.Look(ref pawnClaims,"pawnClaims",LookMode.Value);Scribe_Collections.Look(ref objectClaims,"objectClaims",LookMode.Value);
                Scribe_Collections.Look(ref children,"children",LookMode.Deep);Scribe.ExitNode();
            }
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                ready=true;
                // Cross-reference resolution precedes normal map spawning. Validate
                // both identities now; the first runtime entry validates all world
                // fields/canonical routes after every Thing has completed loading.
                if(schema!=1||interrupted!=0||binding==null||children==null||children.Count>120)Revoke();
                else foreach(var record in children)
                    if(record==null||(record.Terminal==0&&(record.Child==null||!record.Child.LoadedReferenceMatches(this,record))))Revoke();
            }
        }
    }
}
#endif
