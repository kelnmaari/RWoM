using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static partial class ReforgePaidFireclawTests
{
    static List<Toil> Toils(JobDriver d)=>(List<Toil>)typeof(JobDriver).GetField("toils",Instance)!.GetValue(d)!;
    static void Strip(JobDriver d){foreach(var t in Toils(d)){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}}
    static void Advance(World w,int through,int from=101){for(int tick=from;tick<=through;tick++)w.Tick(tick);}
    static Projectile Release(World w,bool claw=true,long generation=1,long sequence=1,int start=100)
    {
        Set(Find.TickManager,"ticksGameInt",start);Check.Equal(true,claw?w.BeginClaw(generation,sequence):w.Shared.Begin(generation,sequence),"begin selected shared alternative");
        Strip(w.Driver);Advance(w,start+(claw?60:90),start+1);
        Check.Equal("Completed",Get(w.Receipt!,"Status")!.ToString(),"actual native release "+Get(w.Receipt!,"FaultDiagnostic"));
        return (Projectile)Get(w.Pending!,"Candidate")!;
    }
    static void Rank(World w,int rank)
    {
        var family=w.Native.Base.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Native.Base.Ledger,["InnerFire"])!;
        var build=Get(family,"Build")!;var counters=(IEnumerable)build.GetType().GetField("ranks",Instance)!.GetValue(build)!;
        foreach(var counter in counters)if((string)counter.GetType().GetField("id",Instance)!.GetValue(counter)! == "Core2")Set(counter,"units",(long)rank);
    }
    static IEnumerable<TestCase> PreparationCases()
    {
        yield return new("ReforgePaidFireclaw.NativeDelay60.AdmissionTick",f=>Run(f,w=>ReforgePreparedCastContractTests.NativeDelay(w,true,new(60,159,160,.98333335f,.5f,56,1360,"no early debit at elapsed59","visible progress never completes at elapsed59","paid at elapsed60","1200 ticks from paid launch",ProjectileHitFlags.None))));
        foreach(string reason in ReforgePreparedCastContractTests.CancellationReasons)yield return new("ReforgePaidFireclaw.Cancel."+reason,f=>Run(f,w=>ReforgePreparedCastContractTests.Cancel(w,reason)));
        foreach(int rank in new[]{0,1,2,3})yield return new("ReforgePaidFireclaw.PurchasedRank."+rank,f=>Run(f,w=>{Check.Equal(rank==3,w.Begin(),"purchased Core2 exactly3 required");Check.Equal(1f,w.Mana.CurLevel,"admission unpaid");},rank));
        yield return new("ReforgePaidFireclaw.RankLostDuringPreparation",f=>Run(f,w=>{Check.Equal(true,w.Begin(),"begin");Strip(w.Driver);w.Tick(101);Rank(w,2);w.Tick(102);Check.Equal("Canceled",Get(w.Pending!,"Status")!.ToString(),"mastery required throughout unpaid wait");Check.Equal(1f,w.Mana.CurLevel,"rank loss free");}));
        foreach(bool clawFirst in new[]{false,true})yield return new("ReforgePaidFireclaw.SharedPeer."+clawFirst,f=>Run(f,w=>{
            Check.Equal(true,clawFirst?w.Begin():w.Shared.Begin(),"first preparation");var pending=w.Pending;var old=w.Driver;Strip(old);
            Check.Equal(false,clawFirst?w.Shared.Begin(2):w.BeginClaw(2),"second alternative cannot retire live peer");Check.Same(pending!,w.Pending!,"peer retained");
            w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);Check.Equal(true,clawFirst?w.Shared.Begin(2):w.BeginClaw(2),"next generation after unpaid cancel");Strip(w.Driver);
            old.Cleanup(JobCondition.InterruptForced);Toils(old)[1].initAction();Check.Equal("Preparing",Get(w.Pending!,"Status")!.ToString(),"old cleanup cannot cancel peer");Check.Equal(1L,(long)Get(w.Pending!,"PaidSequence")!,"unpaid generation distinct from paid sequence");
        }));
        foreach(bool clawFirst in new[]{false,true})yield return new("ReforgePaidFireclaw.SharedOrphan."+clawFirst,f=>Run(f,w=>{
            Check.Equal(true,clawFirst?w.Begin():w.Shared.Begin(),"first");Set(w.Pawn.jobs,"curJob",null!);Set(w.Pawn.jobs,"curDriver",null!);
            Check.Equal(true,clawFirst?w.Shared.Begin(2):w.BeginClaw(2),"actual orphan retired in either direction");Check.Equal(2L,(long)Get(w.Pending!,"Generation")!,"new generation");
        }));
        foreach(string category in new[]{"friendly","downed","moving","building","location"})yield return new("ReforgePaidFireclaw.Target."+category,f=>Run(f,w=>{
            LocalTargetInfo selected=w.Target;
            if(category=="friendly")Set(w.Target,"factionInt",w.Pawn.Faction);
            if(category=="downed")Set(w.Target.health,"healthState",PawnHealthState.Down);
            if(category=="location")selected=new LocalTargetInfo(new IntVec3(12,0,5));
            if(category=="building"){var def=(ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));def.defName="PaidClawBuilding";def.size=new(1,1);def.category=ThingCategory.Building;var b=new Building{def=def,thingIDNumber=1800};Set(b,"positionInt",w.Target.Position);Set(b,"mapIndexOrState",(sbyte)0);selected=b;}
            Check.Equal(true,w.BeginClaw(target:selected),"same exact category admitted");Strip(w.Driver);
            Advance(w,125);if(category=="moving")Set(w.Target,"positionInt",new IntVec3(10,0,5));Advance(w,160,126);
            Check.Equal("Completed",Get(w.Receipt!,"Status")!.ToString(),"eligible current target captured");
            Check.Equal(selected.HasThing,Created.Single().intendedTarget.HasThing,"target tag retained");Check.Equal(selected.Cell,Created.Single().intendedTarget.Cell,"current cell retained");
        }));
        foreach(bool sameThing in new[]{false,true})yield return new("ReforgePaidFireclaw.RejectSameCell."+sameThing,f=>Run(f,w=>{if(sameThing)Set(w.Target,"positionInt",w.Pawn.Position);Check.Equal(false,w.BeginClaw(target:sameThing?new LocalTargetInfo(w.Target):new LocalTargetInfo(w.Pawn.Position)),"all zero-length selections refused");Check.Equal<object?>(null,w.Pending,"no unpaid capability");}));
        foreach(string roof in new[]{"admission","preparation","completion"})yield return new("ReforgePaidFireclaw.ThickRoof."+roof,f=>Run(f,w=>{
            if(roof=="admission"){w.Roof(true);Check.Equal(false,w.Begin(),"thick destination refused");}
            else{Check.Equal(true,w.Begin(),"begin open");Strip(w.Driver);Advance(w,roof=="completion"?159:101);w.Roof(true);w.Tick(roof=="completion"?160:102);Check.Equal("Canceled",Get(w.Pending!,"Status")!.ToString(),"unpaid roof change cancels");}
            Check.Equal(1f,w.Mana.CurLevel,"roof refused before payment");Check.Equal(0,Created.Count,"no carrier");
        }));
        yield return new("ReforgePaidFireclaw.ThinAndSourceRoofAllowed",f=>Run(f,w=>{w.Roof(false);var grid=(RoofDef[])typeof(RoofGrid).GetField("roofGrid",Instance)!.GetValue(w.Native.Map.roofGrid)!;grid[w.Native.Map.cellIndices.CellToIndex(w.Pawn.Position)]=new RoofDef{isThickRoof=true};Release(w);Check.Equal(56,Created.Single().DamageAmount,"no source roof prohibition");}));
        foreach(bool accepted in new[]{false,true})yield return new("ReforgePaidFireclaw.Range40."+accepted,f=>Run(f,w=>{
            var map=w.Native.Map;map.info.Size=new IntVec3(80,1,80);map.cellIndices=new CellIndices(map);map.thingGrid=new ThingGrid(map);map.edificeGrid=new EdificeGrid(map);map.roofGrid=new RoofGrid(map);map.thingGrid.Register(w.Pawn);Set(w.Target,"positionInt",new IntVec3(accepted?45:46,0,5));map.thingGrid.Register(w.Target);
            Check.Equal(accepted,w.Begin(),"center distance40 inclusive");if(accepted){Strip(w.Driver);w.Tick(101);Set(w.Target,"positionInt",new IntVec3(46,0,5));w.Tick(102);Check.Equal("Canceled",Get(w.Pending!,"Status")!.ToString(),"moving beyond40 cancels");}
        }));
        foreach(bool claw in new[]{false,true})foreach(bool accepted in new[]{false,true})yield return new($"ReforgePaidFireclaw.Overflow.{claw}.{accepted}",f=>Run(f,w=>{Set(Find.TickManager,"ticksGameInt",int.MaxValue-(claw?1260:1290)+(accepted?0:1));Check.Equal(accepted,claw?w.Begin():w.Shared.Begin(),"exact kind-specific overflow bound");}));
        yield return new("ReforgePaidFireclaw.JobDefinitionAndLabels",f=>Run(f,w=>{var def=DefDatabase<JobDef>.GetNamed("TM_ReforgeFireclaw");Check.Equal(T("JobDriver_CastFireball"),def.driverClass,"same exact driver");Check.Equal(false,def.suspendable,"no suspended partial cast");Check.Equal(0,def.ConfigErrors().Count(),"native Def valid");foreach(string language in new[]{"English","Russian","Ukrainian","ChineseSimplified","Spanish","Portuguese","PortugueseBrazilian"}){var doc=new XmlDocument();doc.Load(Path.Combine(f.Repository,"Languages",language,"DefInjected/JobDef/TM_ReforgeFireclaw.xml"));Check.Equal(false,string.IsNullOrWhiteSpace(doc.SelectSingleNode("LanguageData/TM_ReforgeFireclaw.reportString")!.InnerText),"visible label "+language);}}));
    }
}
