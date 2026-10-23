using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static partial class ReforgeCombatContributionTests
{
    static void Actual(float value)=>typeof(ReforgeFireboltTests).GetField("Actual",F)!.SetValue(null,value);
    static MapComponent Provenance(ReforgeInnerFireSourceTests.World w)=>((List<MapComponent>)typeof(Map).GetField("components",F)!.GetValue(w.Pawn.Map)!).Single(p=>p.GetType()==T("FireMageCombatMap"));
    static object? Capture(ReforgeInnerFireSourceTests.World w,Pawn target,string id="Thing_Claim1")=>Static("FireMageCombat","Capture",w.Pawn,target,"Firebolt",id,0);
    static long Damage(ReforgeInnerFireSourceTests.World w,Pawn target,string id,float actual)
    {
        using var token=(IDisposable?)Capture(w,target,id);if(token==null)return 0;
        Actual(actual);var result=target.TakeDamage(new DamageInfo(w.W.W.Def.projectile.damageDef,100,instigator:w.Pawn));return (long)Call(token,"Complete",result)!;
    }
    public sealed class CombatEnvelope:IExposable
    {
        readonly ReforgeInnerFireSourceTests.World w;
        public CombatEnvelope(ReforgeInnerFireSourceTests.World world){w=world;}
        public void ExposeData(){Static("PawnCareerRepository","Expose",w.Pawn);Scribe.EnterNode("combatMap");try{Provenance(w).ExposeData();}finally{Scribe.ExitNode();}Scribe.EnterNode("bolt");try{w.W.W.Bolt.ExposeData();}finally{Scribe.ExitNode();}}
    }
    static ILoadReferenceable[] CombatReferences(ReforgeInnerFireSourceTests.World w)=>new ILoadReferenceable[]{w.Pawn.Map,w.Pawn.Faction,w.W.Target.Faction,w.W.Target}.Concat(w.Pawn.Map.mapPawns.AllPawnsSpawned).Distinct().ToArray();
    static string CombatSave(RuntimeFixture f,ReforgeInnerFireSourceTests.World w)
    {
        var e=new CombatEnvelope(w);string path=Path.Combine(f.WorkingDirectory,"combat-save.xml");
        try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",w);foreach(var x in CombatReferences(w))Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(x,x.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);
    }
    static void CombatLoad(RuntimeFixture f,ReforgeInnerFireSourceTests.World w,string xml)
    {
        string path=Path.Combine(f.WorkingDirectory,"combat-load.xml");File.WriteAllText(path,xml);CombatEnvelope? e=null;
        try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",w);var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var x in CombatReferences(w))dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[x]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
    }
    sealed class UnsupportedCycle:StorytellerComp_OnOffCycle{}
    static IEnumerable<TestCase> MoreNativeCases()
    {
        foreach(bool beacon in new[]{false,true})yield return new("ReforgeCombatContribution.NativeUnsupportedOrigin."+beacon,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w);using var native=new NativeRaid(w);native.Beacon=beacon;
            if(!beacon){var old=native.Storyteller.storytellerComps[0];native.Storyteller.storytellerComps[0]=new UnsupportedCycle{props=old.props};}
            var target=native.Fire(44*60000+1000);Check.Equal<object?>(null,Capture(w,target),"unsupported actual native comp or player-created raid beacon cannot establish provenance");
            long before=Xp(w);Actual(7);w.W.W.Stamp();w.W.W.Impact(target);Check.Equal(before,Xp(w),"actual owned result on unsupported generated actor stays zero");
        }));
        yield return new("ReforgeCombatContribution.ReinforcementsAndClosedCleanup",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            var state=Setup(w);using var native=new NativeRaid(w);int start=44*60000+1000;var first=native.Fire(start);
            string episode=(string)T("FireMageCombatMember").GetField("Episode",F)!.GetValue(Call(Provenance(w),"Find",first))!;
            Check.Equal(500L,Damage(w,first,"Thing_First",1),"first actual final result");
            var second=native.Fire(start+18000,102);Check.Equal(episode,(string)T("FireMageCombatMember").GetField("Episode",F)!.GetValue(Call(Provenance(w),"Find",second))!,"within18000 active reinforcement shares episode");
            Set(first.health,"healthState",PawnHealthState.Down);Set(second.health,"healthState",PawnHealthState.Down);Set(Find.TickManager,"ticksGameInt",start+18001);
            Call(Provenance(w),"CloseInactive");Call(state,"RetireClosed");Check.Equal(0,((System.Collections.ICollection)state.GetType().GetField("packets",F)!.GetValue(state)!).Count,"closed claims are discarded, avoiding lifetime exhaustion");
            Set(first.health,"healthState",PawnHealthState.Mobile);Check.Equal<object?>(null,Capture(w,first),"recovered closed original cannot become a new encounter");
            var third=native.Fire(start+19000,103);Check.Equal(false,episode==(string)T("FireMageCombatMember").GetField("Episode",F)!.GetValue(Call(Provenance(w),"Find",third))!,"new native raid gets a fresh monotonic episode");Check.Equal(500L,Damage(w,third,"Thing_Next",1),"future closed encounters can still progress");
        }));
        foreach(string exclusion in new[]{"assessmentCaster","assessmentVictim","downed","friendly","returnedFaction","captured"})yield return new("ReforgeCombatContribution.NativePrehitExclusion."+exclusion,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Pawn? excluded=null;Setup(w,p=>ReferenceEquals(p,excluded));using var native=new NativeRaid(w);var target=native.Fire(44*60000+1000);long before=Xp(w);
            if(exclusion=="assessmentCaster")excluded=w.Pawn;if(exclusion=="assessmentVictim")excluded=target;
            if(exclusion=="downed")Set(target.health,"healthState",PawnHealthState.Down);
            if(exclusion=="friendly")target.SetFactionDirect(w.Pawn.Faction);
            if(exclusion=="returnedFaction"){target.SetFactionDirect(w.Pawn.Faction);target.SetFactionDirect(w.W.Target.Faction);}
            if(exclusion=="captured"){Set(target.guest,"hostFactionInt",w.Pawn.Faction);target.guest.guestStatusInt=GuestStatus.Prisoner;}
            Actual(7);w.W.W.Stamp();w.W.W.Impact(target);Check.Equal(before,Xp(w),"actual damage cannot create XP from excluded prehit actor");
        }));
        yield return new("ReforgeCombatContribution.PositiveFinalAndPrehitLethal",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w);using var native=new NativeRaid(w);var target=native.Fire(44*60000+1000);long before=Xp(w);
            Check.Equal(0L,Damage(w,target,"Thing_Zero",0),"zero final result");Check.Equal(0L,Damage(w,target,"Thing_NaN",float.NaN),"nonfinite final result");
            typeof(ReforgeFireboltTests).GetField("Callback",F)!.SetValue(null,(Action<Thing,DamageInfo>)((_,_)=>Set(target.health,"healthState",PawnHealthState.Down)));
            Actual(7);w.W.W.Stamp();w.W.W.Impact(target);Check.Equal(before+3500,Xp(w),"standing prehit target earns actual legitimate downing result");
        }));
        yield return new("ReforgeCombatContribution.SavedNativeRosterAndConsumedPacket",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w);using var native=new NativeRaid(w);Set(w.Pawn.Faction,"loadID",201);Set(w.W.Target.Faction,"loadID",202);var target=native.Fire(44*60000+1000);Actual(7);w.W.W.Stamp();w.W.W.Impact(target);long before=Xp(w);
            string xml=CombatSave(f,w);CombatLoad(f,w,xml);Check.Equal(false,(bool)Get(Provenance(w),"Ready"),"load does not infer campaign authorization");
            Check.Equal(true,(bool)Static("FireMageCombatMap","Enable",w.Pawn.Map)!,"explicit reconstructed campaign policy");var state=Get(w.Archive,"CombatContribution");Check.Equal(true,(bool)Static("FireMageCombat","Bind",w.Pawn,state,w.W.W.Registry,"Reforge",w.W.W.Selectors,(Func<Pawn,bool>)(_=>false))!,"bind exact loaded archive state");
            w.W.W.Impact(target);Check.Equal(before,Xp(w),"actual consumed owned projectile cannot replay after load");Check.Equal(500L,Damage(w,target,"Thing_AfterLoad",1),"next native result uses saved authentic roster and remaining budget");
        }));
    }
}
