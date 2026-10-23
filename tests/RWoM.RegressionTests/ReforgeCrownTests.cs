using System.Reflection;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;

internal static class ReforgeCrownTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>T(t).GetMethod(m,F)!.Invoke(null,a);
    static object Get(object o,string n)=>o.GetType().GetProperty(n,F)!.GetValue(o)!;
    static void Set(object o,string n,object v)=>FleshStatTests.Set(o,n,v);
    static object Build(ReforgeInnerFireSourceTests.World w)=>Get(Get(w.Archive,"Ledger").GetType().GetMethod("GetFamily")!.Invoke(Get(w.Archive,"Ledger"),["InnerFire"])!,"Build");
    static void Setup(ReforgeInnerFireSourceTests.World w,RuntimeFixture f)
    {
        var map=w.Pawn.Map;map.fogGrid=new FogGrid(map);map.roofGrid=new RoofGrid(map);map.mapPawns??=new MapPawns(map);
        if(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.DamageWorker_Crown") is { } crownWorker)
            DefDatabase<DamageDef>.Add(new DamageDef {defName="TM_ReforgeCrownDamage",workerClass=crownWorker});
        map.weatherManager=(WeatherManager)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WeatherManager));
        map.weatherManager.map=map;map.weatherManager.curWeather=map.weatherManager.lastWeather=new WeatherDef {defName="CrownDry",rainRate=0f};
        // Explicit fixture purchases and receipts exercise the existing ledger gate; no gameplay receipt is fabricated by Crown.
        var ledger=Get(w.Archive,"Ledger");
        foreach(var pair in new[]{("Core1",3),("Core2",3),("Core3",3),("ActiveA",3),("DoctrineA",3),("Passive1",5)})
            while((int)Build(w).GetType().GetMethod("Rank")!.Invoke(Build(w),[pair.Item1])!<pair.Item2)
                Check.Equal(true,(bool)ledger.GetType().GetMethod("PurchaseRank")!.Invoke(ledger,["InnerFire",pair.Item1,false])!,"fixture earned prerequisite "+pair.Item1);
        var profile=Call("ReforgeProfile","ForFamily","InnerFire")!;
        foreach(string trial in (IEnumerable<string>)Get(profile,"TrialIds"))ledger.GetType().GetMethod("RecordTrial")!.Invoke(ledger,["InnerFire","InnerFire.tree.v1",trial]);
        Check.Equal(true,(bool)ledger.GetType().GetMethod("PurchaseRank")!.Invoke(ledger,["InnerFire","Ultimate",true])!,"fixture earned ultimate");
        string path=Path.Combine(f.Repository,"v1.7/Defs/JobDefs/TM_ReforgeCrown.xml");
        if(File.Exists(path)){var x=new XmlDocument();x.Load(path);DefDatabase<JobDef>.Add(DirectXmlToObject.ObjectFromXml<JobDef>(x.SelectSingleNode("Defs/JobDef")!,false));}
        Check.Equal(true,(bool)Call("ResourceDiscipline","TryBind",w.Pawn,w.Archive,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"trusted native profile");w.Comp.ResolveEnchantments();
    }
    static bool Begin(ReforgeInnerFireSourceTests.World w,long generation=1)
    {
        return (bool)Call("CrownCast","Begin",w.Pawn,new IntVec3(10,0,10),0,generation,w.W.W.Registry,"Reforge",w.W.W.Selectors)!;
    }
    static object State(ReforgeInnerFireSourceTests.World w)=>Get(w.Archive,"Crown");
    static void Strip(JobDriver d){foreach(var t in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(d)!){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}}
    static List<(Thing Target,DamageInfo Info)> Hits=>(List<(Thing,DamageInfo)>)typeof(ReforgeFireboltTests).GetField("Hits",F)!.GetValue(null)!;
    static Pawn Enemy(ReforgeInnerFireSourceTests.World w,int id,int x,int z)
    {
        var p=w.W.W.W.Pawn(id,w.W.Target.Faction,new(x,0,z));p.guest=new Pawn_GuestTracker(p);
        ((IList<Pawn>)w.Pawn.Map.mapPawns.AllPawnsSpawned).Add(p);return p;
    }
    static void Activate(ReforgeInnerFireSourceTests.World w)
    {Check.Equal(true,Begin(w),"begin");Strip(w.Driver);for(int n=Find.TickManager.TicksGame+1;n<=((int)Get(State(w),"StartTick"))+300;n++)w.Tick(n);Check.Equal("Active",Get(State(w),"Phase").ToString(),"activated");}
    public sealed class Envelope:IExposable
    {
        readonly ReforgeInnerFireSourceTests.World world;Job? job;JobDriver? driver;Hediff? source;
        public Envelope(ReforgeInnerFireSourceTests.World w){world=w;job=w.Pawn.CurJob;driver=w.Driver;source=w.State==null?null:(Hediff?)Get(w.State,"Source");}
        public void ExposeData()
        {
            Call("PawnCareerRepository","Expose",world.Pawn);world.Mana.ExposeData();
            Scribe_Deep.Look(ref job,"job");Scribe_Deep.Look(ref driver,"driver");Scribe_Deep.Look(ref source,"source");
            if(Scribe.mode==LoadSaveMode.LoadingVars){Set(world.Pawn.jobs,"curJob",job!);Set(world.Pawn.jobs,"curDriver",driver!);if(driver!=null){driver.pawn=world.Pawn;driver.job=job!;}world.Pawn.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName=="TM_ReforgeInnerFireSourceV1");if(source!=null){source.pawn=world.Pawn;world.Pawn.health.hediffSet.hediffs.Add(source);}}
        }
    }
    static ILoadReferenceable[] References(ReforgeInnerFireSourceTests.World w)=>new ILoadReferenceable[]{w.Pawn,w.Pawn.Map}.Concat(w.Pawn.Map.mapPawns.AllPawnsSpawned).Distinct().ToArray();
    static string Save(RuntimeFixture f,ReforgeInnerFireSourceTests.World w)
    {
        var e=new Envelope(w);string path=Path.Combine(f.WorkingDirectory,"crown-save.xml");
        try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",w);foreach(var v in References(w))Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(v,v.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);
    }
    static void Load(RuntimeFixture f,ReforgeInnerFireSourceTests.World w,string xml)
    {
        Envelope? e=null;string path=Path.Combine(f.WorkingDirectory,"crown-load.xml");File.WriteAllText(path,xml);int now=Find.TickManager.TicksGame;
        try{Scribe.loader.InitLoading(path);Set(Find.TickManager,"ticksGameInt",0);Scribe_Deep.Look(ref e,"data",w);var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var v in References(w))dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[v]);Set(Find.TickManager,"ticksGameInt",now);Scribe.loader.FinalizeLoading();if(w.Driver!=null)Strip(w.Driver);}finally{Scribe.ForceStop();}
    }
    static bool Rebind(ReforgeInnerFireSourceTests.World w)
    {
        Check.Equal(true,(bool)Call("ResourceDiscipline","TryRebind",w.Pawn,w.Archive,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"trusted resource reconstruction");
        if(w.State!=null && Get(w.State,"Phase").ToString()=="Active")Check.Equal(true,(bool)Call("InnerFireSourceCast","RebindActive",w.Pawn,(long)Get(w.State,"Generation"),w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"trusted aura reconstruction");else w.Comp.ResolveEnchantments();
        return (bool)Call("CrownCast","Rebind",w.Driver,(long)Get(State(w),"Generation"),w.W.W.Registry,"Reforge",w.W.W.Selectors)!;
    }
    sealed class CrownFire:Fire
    {
        internal Action? AtDestroy;
        public override void Destroy(DestroyMode mode=DestroyMode.Vanish){AtDestroy?.Invoke();base.Destroy(mode);}
        public override void DeSpawn(DestroyMode mode=DestroyMode.Vanish){Map.thingGrid.Deregister(this);Set(this,"mapIndexOrState",(sbyte)-1);}
    }
    static CrownFire Fire(ReforgeInnerFireSourceTests.World w,IntVec3 cell)
    {
        var map=w.Pawn.Map;map.reservationManager??=new ReservationManager(map);map.physicalInteractionReservationManager??=new PhysicalInteractionReservationManager();
        if(map.designationManager==null){map.designationManager=(DesignationManager)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DesignationManager));Set(map.designationManager,"thingDesignations",new Dictionary<Thing,List<Designation>>());}
        var def=(ThingDef)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));def.defName="CrownFixtureFire";def.destroyable=true;def.size=new(1,1);
        var fire=new CrownFire{def=def};Set(fire,"mapIndexOrState",(sbyte)0);Set(fire,"positionInt",cell);map.thingGrid.Register(fire);return fire;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeCrown.NativeHoldAndCancel",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);w.Mana.CurLevel=.7f;Check.Equal(true,Begin(w),"native Crown begin");Strip(w.Driver);
            Check.Equal(.7f,w.Mana.CurLevel,"hold does not debit native amount");
            object?[] a=[w.Pawn,"InnerFire.Firebolt",null];Check.Equal(false,(bool)Call("NativeManaPayment","TryPrepareFor",a)!,"owned casts see unavailable held .60");
            w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Check.Equal(.7f-.06f,w.Mana.CurLevel,"frozen native fee exactly once");Check.Equal("Canceled",Get(State(w),"Phase").ToString(),"canceled state");
            Check.Equal(6100,(int)Get(State(w),"CooldownUntil"),"6000 fizzle from interruption");
            Call("CrownCast","Cancel",w.Pawn);Check.Equal(.7f-.06f,w.Mana.CurLevel,"repeated cancellation inert");
        }));
        foreach(string reduction in new[]{"setter","direct"})yield return new("ReforgeCrown.NativeReduction."+reduction,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);w.Mana.CurLevel=.7f;Check.Equal(true,Begin(w),"begin");Strip(w.Driver);
            if(reduction=="setter")w.Mana.CurLevel=.55f;else w.Mana.UseMagicPower(.15f);
            Check.Equal(reduction=="direct"?.7f-.06f-.15f:.7f-.06f-(.7f-.55f),w.Mana.CurLevel,"fee followed by original requested reduction");
            Check.Equal("Canceled",Get(State(w),"Phase").ToString(),"crossing drain retires hold");
        }));
        foreach(string change in new[]{"same","rank","auraOff"})yield return new("ReforgeCrown.Capacity."+change,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);if(change=="auraOff")w.Activate();w.Mana.CurLevel=w.Mana.MaxLevel;float before=w.Mana.CurLevel,fee=.06f*w.Mana.MaxLevel;
            Check.Equal(true,Begin(w),"begin");Strip(w.Driver);
            if(change=="rank")Check.Equal(true,(bool)Get(w.Archive,"Ledger").GetType().GetMethod("PurchaseRank")!.Invoke(Get(w.Archive,"Ledger"),["InnerFire","ResourceDiscipline",false])!,"rank purchase");
            if(change=="auraOff")w.Off();else w.Comp.ResolveEnchantments();
            Check.Equal(change=="same"?"Preparing":"Canceled",Get(State(w),"Phase").ToString(),"only actual capacity transition cancels");
            Check.Equal(change=="same"?before:before-fee,w.Mana.CurLevel,"settles old frozen fee before new capacity");
        }));
        yield return new("ReforgeCrown.Native300AndActive1200",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);w.Mana.CurLevel=1.8f;Check.Equal(true,Begin(w),"begin");Strip(w.Driver);
            for(int n=101;n<400;n++)w.Tick(n);Check.Equal(1.8f,w.Mana.CurLevel,"no early payment");Check.Equal("Preparing",Get(State(w),"Phase").ToString(),"300 tick preparation");
            w.Tick(400);Check.Equal(1.8f-.6f,w.Mana.CurLevel,"one frozen nominal debit");Check.Equal("Active",Get(State(w),"Phase").ToString(),"active effect");Check.Equal(120400,(int)Get(State(w),"CooldownUntil"),"full cooldown from completion");
            w.Tick(1599);Check.Equal("Active",Get(State(w),"Phase").ToString(),"half open active duration");w.Tick(1600);Check.Equal("Ended",Get(State(w),"Phase").ToString(),"1200 ticks active");
            Check.Equal(1.8f-.6f,w.Mana.CurLevel,"no second payment or cancellation fee");
        }));
        foreach(bool aura in new[]{false,true})yield return new("ReforgeCrown.SavedHold."+aura,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);if(aura)w.Activate();w.Mana.CurLevel=aura?1.1f:1.8f;float before=w.Mana.CurLevel,n=w.Mana.MaxLevel;int start=Find.TickManager.TicksGame;
            Check.Equal(true,Begin(w),"begin");Strip(w.Driver);for(int tick=start+1;tick<=start+73;tick++)w.Tick(tick);
            int left=w.Driver.ticksLeftThisToil;string xml=Save(f,w);Load(f,w,xml);w.Comp.maxMP=1f;
            Check.Equal(false,(bool)Call("CrownCast","AllowNeedTick",w.Pawn)!,"unresolved hold freezes native interval");
            Check.Equal(true,Rebind(w),"one coordinated resource/aura/hold rebind");Check.Equal(n,w.Mana.MaxLevel,"final rebuilt nominal");Check.Equal(left,w.Driver.ticksLeftThisToil,"actual native delay saved");
            Check.Equal(true,Rebind(w),"repeat trusted rebind is inert");Check.Equal(before,w.Mana.CurLevel,"load and repeat rebind neither charge nor refill");
            for(int tick=start+74;tick<=start+300;tick++)w.Tick(tick);Check.Equal(before-.6f*n,w.Mana.CurLevel,"one full frozen payment after restored preparation");
        }));
        yield return new("ReforgeCrown.CohortRainAndFuturePulses",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);
            var cohort=Enumerable.Range(0,7).Select(i=>Enemy(w,50+i,i<4?12:13,8+i%4)).ToArray();Activate(w);
            Check.Equal(6,Hits.Count,"bounded six at commit");var chosen=Hits.Select(h=>h.Target).ToArray();Check.Equal(6,chosen.Distinct().Count(),"fixed unique recipients");Check.Equal(true,Hits.All(h=>h.Info.Amount==12f),"dry nominal packets");
            Set(cohort[0],"positionInt",new IntVec3(10,0,10));w.Pawn.Map.weatherManager.curWeather=w.Pawn.Map.weatherManager.lastWeather=new WeatherDef{rainRate=.5f};
            w.Tick(760);Check.Equal(11,Hits.Count,"corridor entry skips without backfill");Check.Equal(true,Hits.Skip(6).All(h=>h.Info.Amount==6f && chosen.Contains(h.Target)),"new rain snapshot with frozen cohort");
            Set(cohort[0],"positionInt",new IntVec3(12,0,8));w.Tick(1120);Check.Equal(17,Hits.Count,"return permits future scheduled packet only");
            w.Tick(1480);Check.Equal(17,Hits.Count,"no fourth packet");Check.Equal(6,Hits.Select(h=>h.Target).Distinct().Count(),"seventh hostile never backfills");
        }));
        yield return new("ReforgeCrown.SaveBetweenPulses",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Enemy(w,50,12,10);Activate(w);w.Tick(500);
            string xml=Save(f,w);int count=Hits.Count;float amount=w.Mana.CurLevel;Load(f,w,xml);Check.Equal(true,Rebind(w),"trusted active effect rebind");Check.Equal(amount,w.Mana.CurLevel,"no repeated full payment");
            w.Tick(501);Check.Equal(count,Hits.Count,"committed pulse never replays");w.Tick(760);Check.Equal(count+1,Hits.Count,"next saved cursor dispatches once");
        }));
        foreach(bool npc in new[]{false,true})yield return new("ReforgeCrown.NativeRecoverySuppression."+npc,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);foreach(var name in new[]{"TM_SyrriumSenseHD","TM_PomanaSenseHD"})if(DefDatabase<HediffDef>.GetNamedSilentFail(name)==null)DefDatabase<HediffDef>.Add(new HediffDef{defName=name,hediffClass=typeof(Hediff)});
            Set(w.Mana,"threshPercents",new List<float>());w.Pawn.Map.gameConditionManager=new GameConditionManager(w.Pawn.Map);Set(w.Mana,"lastParacyteCheck",int.MaxValue);
            var previous=TorannMagic.ModOptions.Settings.Instance;try{_=new TorannMagic.ModOptions.Settings();Activate(w);if(npc)w.Pawn.Faction.def.isPlayer=false;
                w.Mana.CurLevel=.2f;float regen=w.Comp.mpRegenRate;w.Mana.NeedInterval();Check.Equal(.2f,w.Mana.CurLevel,"real native interval has no positive recovery");Check.Equal(regen,w.Comp.mpRegenRate,"no regeneration lease write");
                if(!npc){w.Comp.mpRegenRate=-1f;w.Mana.NeedInterval();Check.Equal(.2f-.0012f,w.Mana.CurLevel,"actual negative native recovery/drain remains active");w.Comp.mpRegenRate=regen;}
                w.Mana.CurLevel=1.2f;w.Mana.NeedInterval();Check.Equal(npc?1f:1.2f-.005f,w.Mana.CurLevel,"native NPC capacity convergence/player overcharge decay retained");
                Call("CrownCast","Cancel",w.Pawn);w.Mana.CurLevel=.2f;w.Mana.NeedInterval();Check.Equal(true,w.Mana.CurLevel>.2f,"native recovery resumes after effect ends");
            }finally{TorannMagic.ModOptions.Settings.Instance=previous;}
        }));
        yield return new("ReforgeCrown.CapacityDecreaseSettlesBeforeScaling",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);var rank=typeof(ReforgeResourceDisciplineTests).GetMethod("Rank",F)!;rank.Invoke(null,[w,5]);w.Comp.ResolveEnchantments();w.Mana.CurLevel=1.8f;
            Check.Equal(true,Begin(w),"begin at rank5");Strip(w.Driver);rank.Invoke(null,[w,0]);w.Comp.ResolveEnchantments();
            Check.Equal((1.8f-.06f*1.1f)/1.1f,w.Mana.CurLevel,"frozen fee deducted before conservative new amount capture");Check.Equal("Canceled",Get(State(w),"Phase").ToString(),"rank change cancels without requiring in-resolve revision");
        }));
        foreach(string reason in new[]{"stun","dead","down","move","job","withdraw","need"})yield return new("ReforgeCrown.Interruption."+reason,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Check.Equal(true,Begin(w),"begin");var old=w.Driver;Strip(old);
            switch(reason){case "stun":Set(w.Pawn.stances.stunner,"stunTicksLeft",20);break;case "dead":Set(w.Pawn.health,"healthState",PawnHealthState.Dead);break;case "down":Set(w.Pawn.health,"healthState",PawnHealthState.Down);break;case "move":Set(w.Pawn,"positionInt",new IntVec3(5,0,6));break;case "job":w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);break;case "withdraw":Call("CrownCast","Withdraw",w.Pawn);break;case "need":w.Pawn.needs.AllNeeds.Clear();break;}
            w.Tick(101);old.Cleanup(JobCondition.InterruptForced);Check.Equal(reason=="need"?1f:1f-.06f,w.Mana.CurLevel,"one fee only while exact old native identity remains");
            Check.Equal(reason=="need"?"Faulted":"Canceled",Get(State(w),"Phase").ToString(),"interruption state");
        }));
        yield return new("ReforgeCrown.StaleJobCannotCancelReplacement",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Check.Equal(true,Begin(w),"first");var old=w.Driver;Strip(old);w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);w.Tick(6100);Check.Equal(true,Begin(w,2),"new generation");Strip(w.Driver);
            old.Cleanup(JobCondition.InterruptForced);Check.Equal("Preparing",Get(State(w),"Phase").ToString(),"old job callback cannot settle replacement hold");Check.Equal(1f-.06f,w.Mana.CurLevel,"no second fee");
        }));
        foreach(string callback in new[]{"damage","fire"})yield return new("ReforgeCrown.CallbackSaveNeverReplays."+callback,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Enemy(w,50,12,10);string? xml=null;
            if(callback=="damage")typeof(ReforgeFireboltTests).GetField("Callback",F)!.SetValue(null,(Action<Thing,DamageInfo>)((_,_)=>xml??=Save(f,w)));
            else Fire(w,new IntVec3(10,0,10)).AtDestroy=()=>xml??=Save(f,w);
            Activate(w);Check.NotNull(xml,"actual callback saved");float paid=w.Mana.CurLevel;int count=Hits.Count;
            Load(f,w,xml!);Check.Equal("Faulted",Get(State(w),"Phase").ToString(),"saved callback stack loads inert");
            Check.Equal(false,Rebind(w),"no callback recovery permission");w.Tick(760);Check.Equal(paid,w.Mana.CurLevel,"accepted cost retained without second debit");Check.Equal(count,Hits.Count,"no damage replay");
        }));
        yield return new("ReforgeCrown.ClockJumpSkipsMissedPackets",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Enemy(w,50,12,10);Activate(w);w.Tick(900);Check.Equal(1,Hits.Count,"missed second pulse is never delivered late");w.Tick(1120);Check.Equal(2,Hits.Count,"future third pulse still scheduled");
        }));
        yield return new("ReforgeCrown.CorridorFireAndOwnerEnd",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);var center=new IntVec3(10,0,10);var ground=Fire(w,center);var attached=Fire(w,new IntVec3(13,0,10));var outside=Fire(w,new IntVec3(12,0,10));
            var parent=new ThingWithComps{def=ground.def};Set(parent,"comps",new List<ThingComp>{new CompAttachBase{parent=parent}});Set(parent,"mapIndexOrState",(sbyte)0);Set(parent,"positionInt",center);w.Pawn.Map.thingGrid.Register(parent);attached.AttachTo(parent);
            Check.Equal(true,Begin(w),"begin");Strip(w.Driver);for(int tick=101;tick<400;tick++)w.Tick(tick);Check.Equal(false,ground.Destroyed,"preparation has no fire effect");
            w.Tick(400);Check.Equal(true,ground.Destroyed,"native ground teardown");Check.Equal(true,attached.Destroyed,"moved attached fire uses current parent position");Check.Equal(false,outside.Destroyed,"outside strip preserved");
            using var patches=new FleshStatTests.ProductionPatches();patches.Add(T("FirebreakStartFirePatch"));patches.Add(T("FirebreakAttachFirePatch"));
            Check.Equal(false,FireUtility.TryStartFireIn(center,w.Pawn.Map,1f,null),"actual ignition prevented in active corridor");FireUtility.TryAttachFire(parent,1f,null);
            Check.Equal(false,parent.HasAttachment(ground.def),"native attachment guard");float paid=w.Mana.CurLevel;Set(w.Pawn,"positionInt",new IntVec3(5,0,6));w.Tick(401);
            Check.Equal("Ended",Get(State(w),"Phase").ToString(),"source movement ends effect");Check.Equal(false,(bool)Call("FirebreakProtection","IsProtected",w.Pawn.Map,center,401)!,"fire protection ends immediately");Check.Equal(paid,w.Mana.CurLevel,"no cancellation fee after full commitment");
        }));
        yield return new("ReforgeCrown.NativeDamageGuardAndFlameFallback",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);using var patches=new FleshStatTests.ProductionPatches();patches.Add(T("CrownDamageInvocationPatch"));patches.Add(T("FireDefenseHediffQueryPatch"));
            var oldFlame=DamageDefOf.Flame;DamageDefOf.Flame=new DamageDef{defName="Flame"};try {
            var target=Enemy(w,50,12,10);var def=DefDatabase<DamageDef>.GetNamed("TM_ReforgeCrownDamage");
            target.TakeDamage(new DamageInfo(def,99f,0f,-1f,w.Pawn));Check.Equal(0,Hits.Count,"unowned/copy packet denied before native fixture damage");
            var defense=new HediffDef{defName="CrownFlameResistance",stages=[new HediffStage{damageFactors=[new DamageFactor{damageDef=DamageDefOf.Flame,factor=.25f}]}]};target.health.hediffSet.hediffs.Add(new Hediff{def=defense,pawn=target});
            Check.Equal(true,(bool)Call("FireDefenseFactors","IsOwned",def)!,"registered Crown defense identity");
            Check.Equal(.25f,(float)Call("FireDefenseFactors","ForSource",defense.stages[0].damageFactors,def)!,"shared exact Flame fallback calculation");
            Check.Equal(.25f,(float)typeof(HediffSet).GetMethod("FactorForDamage")!.Invoke(target.health.hediffSet,[new DamageInfo(def,12f)])!,"actual native defense query uses Flame fallback");Activate(w);Check.Equal(1,Hits.Count,"owned invocation reaches actual TakeDamage boundary");
            }finally{DamageDefOf.Flame=oldFlame;}
        }));
        yield return new("ReforgeCrown.UnboundSavedPreparationCancelsOnce",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Check.Equal(true,Begin(w),"begin");Strip(w.Driver);string xml=Save(f,w);Load(f,w,xml);
            Check.Equal(true,(bool)Call("ResourceDiscipline","TryRebind",w.Pawn,w.Archive,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"trusted resource only");w.Comp.ResolveEnchantments();
            w.Tick(101);Check.Equal("Canceled",Get(State(w),"Phase").ToString(),"unrebound driver settles its valid saved hold");Check.Equal(1f-.06f,w.Mana.CurLevel,"single saved cancellation fee");
            Call("CrownCast","CancelLoaded",w.Pawn);Check.Equal(1f-.06f,w.Mana.CurLevel,"saved terminal cannot replay fee");
        }));
        foreach(string bad in new[]{"finite","shape"})yield return new("ReforgeCrown.InvalidSavedSlot."+bad,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);Check.Equal(true,Begin(w),"begin");Strip(w.Driver);var x=new XmlDocument();x.LoadXml(Save(f,w));var node=x.SelectSingleNode("/root/data/TM_ReforgeCareer/crown")!;
            if(bad=="finite")node.SelectSingleNode("cost")!.InnerText="NaN";else node.AppendChild(node.SelectSingleNode("nominal")!.CloneNode(true));
            Load(f,w,x.OuterXml);Check.Equal(false,(bool)Get(w.Archive,"IsValid"),"invalid Crown payload cannot acquire defaults");Check.Equal(1f,w.Mana.CurLevel,"corrupt slot cannot guess a debit");
            Load(f,w,Save(f,w));Check.Equal(false,(bool)Get(w.Archive,"IsValid"),"invalidity remains after resave");
        }));
        yield return new("ReforgeCrown.ImmutableViewAndGeometry",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);object?[] args=[w.Pawn,new IntVec3(10,0,10),0,w.W.W.Registry,"Reforge",w.W.W.Selectors,null];Check.Equal(true,(bool)Call("CrownCast","CanBegin",args)!,"current targeting admission query");
            var circle=(IntVec3[])Call("CrownCast","Preview",w.Pawn.Map,new IntVec3(10,0,10),0,false)!;var strip=(IntVec3[])Call("CrownCast","Preview",w.Pawn.Map,new IntVec3(10,0,10),0,true)!;
            Check.Equal(81,circle.Length,"radius5 lattice disk");Check.Equal(29,strip.Length,"three columns intersected with disk");Check.Equal(true,strip.All(c=>Math.Abs(c.x-10)<=1 && circle.Contains(c)),"exact cardinal corridor");
            circle[0]=IntVec3.Invalid;Check.Equal(false,((IntVec3[])Call("CrownCast","Preview",w.Pawn.Map,new IntVec3(10,0,10),0,false)!).Contains(IntVec3.Invalid),"preview caller cannot mutate stored geometry");
            w.Mana.CurLevel=.7f;Check.Equal(true,Begin(w),"begin");Strip(w.Driver);var view=Call("CrownCast","Inspect",w.Pawn)!;
            Check.Equal(true,view.GetType().GetFields(F).All(field=>field.IsInitOnly),"view consists of immutable scalar snapshots");Check.Equal(.6f,(float)view.GetType().GetField("Held",F)!.GetValue(view)!,"frozen held diagnostic");
            w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);Check.Equal(.6f,(float)view.GetType().GetField("Held",F)!.GetValue(view)!,"old view stays immutable after settlement");
        }));
        yield return new("ReforgeCrown.ExactAffordabilityAndPaymentHoldRevision",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);w.Mana.CurLevel=MathF.BitDecrement(.6f);Check.Equal(false,Begin(w),"one native float below nominal cost refuses");w.Mana.CurLevel=.7f;
            object?[] args=[w.Pawn,"InnerFire.Firebolt",null];Check.Equal(true,(bool)Call("NativeManaPayment","TryPrepareFor",args)!,"ordinary native prepare before hold");var before=args[2]!;
            Check.Equal(true,Begin(w),"new hold at unchanged native amount");Strip(w.Driver);Check.Equal(false,(bool)before.GetType().GetMethod("TryDebit",F)!.Invoke(before,null)!,"hold revision invalidates earlier native payment");
            w.Mana.CurLevel=2f;Check.Equal(2f,w.Mana.CurLevel,"gain cap applies to total native amount without adding hold");
            w.Mana.CurLevel=.6f; // Exact equality retains a solvent hold.
            for(int tick=101;tick<=400;tick++)w.Tick(tick);Check.Equal(0f,w.Mana.CurLevel,"exact nominal affordability commits to zero once");
        }));
        yield return new("ReforgeCrown.CapacitySaturationRetainsHold",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w,f);w.Inputs.maxMP=4.5f;w.Comp.ResolveEnchantments();w.Mana.CurLevel=8f;Check.Equal(true,Begin(w),"saturated frame begin");Strip(w.Driver);
            Check.Equal(true,(bool)Get(w.Archive,"Ledger").GetType().GetMethod("PurchaseRank")!.Invoke(Get(w.Archive,"Ledger"),["InnerFire","ResourceDiscipline",false])!,"rank changes opaque resource revision");w.Comp.ResolveEnchantments();w.Tick(101);
            Check.Equal("Preparing",Get(State(w),"Phase").ToString(),"same effective N/S keeps hold despite trusted new rank revision");Check.Equal(8f,w.Mana.CurLevel,"no fee for capacity neutral refresh");
        }));
    }
}
