using System.Reflection;
using System.Xml;
using TorannMagic;
using RimWorld;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeNpcTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string n,string method,params object?[] args)=>T(n).GetMethod(method,F)!.Invoke(null,args);
    static object? Act(object state,string method,params object?[] args)=>state.GetType().GetMethod(method,F)!.Invoke(state,args);
    static object State(ReforgeGameplayFixture.World w)
    {
        _=T("FireMageNpcState");
        Find.FactionManager.AllFactionsListForReading.Add(w.Pawn.Faction);
        Find.FactionManager.AllFactionsListForReading.Add(w.Target.Faction);
        FleshStatTests.Set(Find.FactionManager,"ofPlayer",w.Pawn.Faction);
        Check.Equal(true,w.Enroll(),"native fixture enrollment");
        // Test-authored NPC identity only: production must instead enter through prepaid generation.
        var origin=Call("FireMageOrigin","CreateNpc",w.Archive,"npc-test-request");
        FleshStatTests.Set(w.Archive,"careerOrigin",origin!);
        var state=Call("FireMageNpcState","Create",w.Pawn,w.Archive,"npc-test-request")!;
        Act(w.Archive,"AttachNpcState",state);
        return state;
    }
    static object Load(RuntimeFixture f,object value,Action<XmlDocument>? change=null)
    {
        string path=Path.Combine(f.WorkingDirectory,"npc-state.xml");
        try{Scribe.saver.InitSaving(path,"npc");((IExposable)value).ExposeData();Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        if(change!=null){var xml=new XmlDocument();xml.Load(path);change(xml);xml.Save(path);}
        var copy=Activator.CreateInstance(T("FireMageNpcState"))!;
        try{Scribe.loader.InitLoading(path);((IExposable)copy).ExposeData();Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        return copy;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeNpc.NativeAutocastPreparationAndPayment",f=>ReforgeGameplayFixture.Run(f,w=>{
            var s=State(w);
            var player=w.Pawn.Faction;var enemy=w.Target.Faction;
            FleshStatTests.Set(w.Pawn.def.race,"fleshType",new FleshTypeDef { isOrganic=true });
            w.Target.def=w.Pawn.def;
            w.Pawn.kindDef=new PawnKindDef { defName="NpcTestCaster", race=w.Pawn.def };
            w.Target.kindDef=new PawnKindDef { defName="NpcTestTarget", race=w.Target.def };
            FleshStatTests.Set(w.Pawn,"factionInt",enemy);FleshStatTests.Set(w.Target,"factionInt",player);
            ((IList<Pawn>)w.Pawn.Map.mapPawns.AllPawnsSpawned).Add(w.Pawn);
            ((IList<Pawn>)w.Pawn.Map.mapPawns.AllPawnsSpawned).Add(w.Target);
            w.Mana.CurLevel=1f;
            FleshStatTests.Set(Find.TickManager,"ticksGameInt",1000);
            Check.Equal(true,(bool)Call("FireMageNpc","Eligible",w.Pawn)!,"actual hostile NPC eligibility");
            Check.Equal(true,(bool)Call("FireMageNpc","TargetValid",w.Pawn,w.Target)!,"native visible standing target");
            Call("FireMageNpc","Tick",w.Pawn);
            Check.Equal(w.Target.GetUniqueLoadID(),(string)s.GetType().GetProperty("TargetId",F)!.GetValue(s)!,"actual acquisition");
            Check.Equal(false,w.Pawn.CurJob?.def.defName=="TM_ReforgeFirebolt","no instant cast on acquisition");
            FleshStatTests.Set(Find.TickManager,"ticksGameInt",1119);Call("FireMageNpc","Tick",w.Pawn);
            Check.Equal(false,w.Pawn.CurJob?.def.defName=="TM_ReforgeFirebolt","minimum acquisition delay");
            FleshStatTests.Set(Find.TickManager,"ticksGameInt",1180);Call("FireMageNpc","Tick",w.Pawn);
            Check.Equal("TM_ReforgeFirebolt",w.Pawn.CurJob?.def.defName,"native owned preparation job");
            Check.Equal(1f,w.Mana.CurLevel,"preparation has not paid early");
            var projectile=w.FinishBolt();
            Check.Equal(true,projectile.Spawned,"actual paid projectile dispatched");
            Check.Equal(true,Math.Abs(w.Mana.CurLevel-.85f)<.0001f,"same15percent native price");
            var receipt=w.Archive.GetType().GetProperty("FireboltCast",F)!.GetValue(w.Archive)!;
            Check.Equal(Find.TickManager.TicksGame+240,(int)receipt.GetType().GetProperty("CooldownUntil",F)!.GetValue(receipt)!,"same240tick native cooldown");
            var family=w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger,["InnerFire"])!;
            Check.Equal(1,(int)family.GetType().GetProperty("Level")!.GetValue(family)!,"autocast never mints a background level");
            int cooldown=(int)receipt.GetType().GetProperty("CooldownUntil",F)!.GetValue(receipt)!;
            FleshStatTests.Set(w.Pawn,"factionInt",player);
            w.Pawn.Map.events=new(w.Pawn.Map);
            w.Pawn.Map.attackTargetsCache=new Verse.AI.AttackTargetsCache(w.Pawn.Map);
            w.Pawn.Map.attackTargetsCache.Notify_ThingSpawned(w.Pawn);
            w.Pawn.Map.attackTargetsCache.Notify_ThingSpawned(w.Target);
            Check.Equal(true,(bool)Call("FireMageNpc","Transfer",w.Pawn)!,"explicit safe transfer after combat");
            Check.Equal(false,(bool)Call("FireMageNpc","EnemyOnly",w.Pawn)!,"player progression now authorized");
            Check.Equal(true,Math.Abs(w.Mana.CurLevel-.85f)<.0001f,"transfer preserves spent mana");
            Check.Equal(cooldown,(int)receipt.GetType().GetProperty("CooldownUntil",F)!.GetValue(receipt)!,"transfer preserves cooldown");
            Check.Equal(1,(int)family.GetType().GetProperty("Level")!.GetValue(family)!,"transfer preserves earned level");
            Check.Equal(false,(bool)Call("FireMageNpc","Transfer",w.Pawn)!,"transfer cannot repeat");
        }));
        yield return new("ReforgeNpc.NativeReserveAndCapturedCommands",f=>ReforgeGameplayFixture.Run(f,w=>{
            _=State(w);
            w.Mana.CurLevel=.34f;
            object?[] request=[w.Pawn,"InnerFire.Firebolt",null];
            Check.Equal(false,(bool)Call("NativeManaPayment","TryPrepareFor",request)!,"owned NPC leaves20percent after15percent price");
            w.Mana.CurLevel=.4f;
            Check.Equal(true,(bool)Call("NativeManaPayment","TryPrepareFor",request)!,"ordinary native payment admitted with reserve");
            Check.Equal(true,(bool)Act(request[2]!,"TryDebit")!,"same actual native debit as player");
            Check.Equal(true,Math.Abs(w.Mana.CurLevel-.25f)<.0001f,"no enemy discount or separate mana pool");
            object?[] command=[w.Pawn,"Core1",null];
            Check.Equal(false,(bool)Call("FireMageCommands","CanUse",command)!,"player faction alone cannot use captured profile");
            Check.Equal(false,(bool)Call("FireMageGameplay","Purchase",w.Pawn,"ResourceDiscipline")!,"captured profile cannot buy ranks before explicit transfer");
            w.Pawn.drafter=new Pawn_DraftController(w.Pawn);
            FleshStatTests.Set(w.Pawn.drafter,"draftedInt",true);
            Check.Equal(false,(bool)Call("FireMageNpc","Transfer",w.Pawn)!,"combat-ready drafted pawn cannot silently transfer");
            Check.Equal(true,(bool)Call("FireMageNpc","EnemyOnly",w.Pawn)!,"failed transfer preserves NPC provenance");
            Check.Equal(true,Math.Abs(w.Mana.CurLevel-.25f)<.0001f,"failed transfer never refills mana");
        }));
        yield return new("ReforgeNpc.CadenceAndAcquisition",f=>ReforgeGameplayFixture.Run(f,w=>{
            var s=State(w);
            Check.Equal(true,(bool)Act(s,"DecisionDue",1000)!,"first decision");
            Check.Equal(true,(bool)Act(s,"Acquire",w.Target,1000)!,"actual target acquisition");
            Check.Equal(false,(bool)Act(s,"DecisionDue",1000)!,"same tick no duplicate decision");
            Check.Equal(false,(bool)Act(s,"Ready",w.Target,1119)!,"at least120ticks acquisition");
            Check.Equal(true,(bool)Act(s,"Ready",w.Target,1120)!,"target acquired before decision cadence");
            Check.Equal(false,(bool)Act(s,"DecisionDue",1179)!,"180tick decision interval");
            Check.Equal(true,(bool)Act(s,"DecisionDue",1180)!,"next decision");
            Check.Equal(false,(bool)Act(s,"DecisionDue",1000)!,"no rollback repeat");
            Check.Equal(false,(bool)Act(s,"Ready",w.Target,1601)!,"stale acquisition expires");
        }));
        yield return new("ReforgeNpc.SavedIdentityAndDeadlines",f=>ReforgeGameplayFixture.Run(f,w=>{
            var s=State(w);Act(s,"DecisionDue",1000);Act(s,"Acquire",w.Target,1000);
            var copy=Load(f,s);
            Check.Equal(true,(bool)Act(copy,"Matches",w.Pawn,w.Archive)!,"saved actual pawn/request identity");
            Check.Equal(false,(bool)Act(copy,"DecisionDue",1179)!,"load does not reset decision");
            Check.Equal(true,(bool)Act(copy,"Ready",w.Target,1180)!,"saved acquisition retained");
            var bad=Load(f,s,xml=>xml.SelectSingleNode("//requestId")!.InnerText="other-request");
            Check.Equal(false,(bool)Act(bad,"Matches",w.Pawn,w.Archive)!,"foreign request denied");
            var deadline=Load(f,s,xml=>xml.SelectSingleNode("//expiresAt")!.InnerText="999999");
            Check.Equal(false,(bool)Act(deadline,"Matches",w.Pawn,w.Archive)!,"corrupt deadline denied");
        }));
    }
}
