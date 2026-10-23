using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;

internal static class ReforgeInnerFireAuraTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    const string Recipient = "TM_ReforgeInnerFireRecipientV1";
    static Type T(string n) => typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n)!;
    static object? Call(string t,string m,params object?[] a) => T(t).GetMethod(m,F)!.Invoke(null,a);
    static object? Get(object o,string n) => o.GetType().GetProperty(n,F)!.GetValue(o);
    static Action<Hediff>? OnAdd, OnMerge, OnRemove, OnPreRemove;
    static Action<Pawn>? OnDirty;
    static Exception? expectedFault;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ThrowFault(string message) { expectedFault=new InvalidOperationException(message);throw expectedFault; }
    static void Added(Hediff __instance) { if (__instance.def.defName==Recipient) OnAdd?.Invoke(__instance); }
    static void Merging(Hediff __instance,Hediff other) { if(other.def.defName==Recipient) OnMerge?.Invoke(__instance); }
    static void Removing(Hediff hediff) { if(hediff.def.defName==Recipient)OnRemove?.Invoke(hediff); }
    static void PreRemoving(Hediff __instance) => OnPreRemove?.Invoke(__instance);
    static void Dirtying(Pawn ___pawn) => OnDirty?.Invoke(___pawn);
    sealed class Hooks : IDisposable
    {
        readonly FleshStatTests.ProductionPatches production=new();
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object h; readonly string id="aura.tests."+Guid.NewGuid();
        internal Hooks()
        {
            h=Activator.CreateInstance(ht,id)!;
            production.Add(T("InnerFireAuraClassicPatch"));production.Add(T("InnerFireAuraHealthScopePatch"));
            Patch(typeof(Hediff).GetMethod("PostAdd")!,nameof(Added),true);
            Patch(T("Hediff_InnerFireRecipient").GetMethod("TryMergeWith")!,nameof(Merging));
            Patch(typeof(Pawn_HealthTracker).GetMethod("RemoveHediff")!,nameof(Removing));
            Patch(T("Hediff_InnerFireRecipient").GetMethod("PreRemoved")!,nameof(PreRemoving));
            Patch(typeof(HediffSet).GetMethod("DirtyCache")!,nameof(Dirtying),true);
        }
        void Patch(MethodBase m,string method,bool after=false)
        { var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeInnerFireAuraTests).GetMethod(method,F)!); ht.GetMethod("Patch")!.Invoke(h,[m,after?null:hm,after?hm:null,null,null]); }
        public void Dispose() { production.Dispose();ht.GetMethod("UnpatchAll")!.Invoke(h,[id]);OnAdd=OnMerge=OnRemove=OnPreRemove=null;OnDirty=null;expectedFault=null; }
    }
    static void Set(object o,string n,object v) => FleshStatTests.Set(o,n,v);
    static Hediff? Effect(Pawn p) => p.health.hediffSet.hediffs.SingleOrDefault(h=>h.def.defName==Recipient);
    static bool Owned(Hediff h,Pawn source) => h.def.defName==Recipient && ReferenceEquals(Get(Get(h,"Descriptor")!,"Source"),source);
    static void Tick(ReforgeInnerFireSourceTests.World w,int n)
    { Set(Find.TickManager,"ticksGameInt",n); ((Hediff)w.State!.GetType().GetProperty("Source",F)!.GetValue(w.State)!).TickInterval(1); }
    static Pawn Ally(ReforgeInnerFireSourceTests.World w,int id=3,int x=7,int z=5)
    {
        var map=w.Pawn.Map; map.mapPawns ??= new MapPawns(map);
        var p=w.W.W.W.Pawn(id,w.Pawn.Faction,new(x,0,z));
        p.def.race.intelligence=Intelligence.Humanlike;
        p.def.race.lifeStageAges=[new LifeStageAge { minAge=0,def=new LifeStageDef() }];
        Set(p.def.race,"fleshType",new FleshTypeDef { isOrganic=true });
        p.ageTracker=new Pawn_AgeTracker(p);Set(p.ageTracker,"cachedLifeStageIndex",0);Set(p,"comps",new List<ThingComp>());
        ((IList<Pawn>)map.mapPawns.AllPawnsSpawned).Add(p);return p;
    }
    static void Run(RuntimeFixture f,Action<ReforgeInnerFireSourceTests.World> body) => ReforgeInnerFireSourceTests.Run(f,w=>{
        var xml=new XmlDocument();xml.Load(Path.Combine(f.Repository,"v1.7/Defs/HediffDefs/Hediffs_Reforge_InnerFire.xml"));
        DefDatabase<HediffDef>.Add(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.SelectSingleNode("Defs/HediffDef")!,false));
        using var hooks=new Hooks();Current.Game.Scenario=new Scenario();body(w);
    });
    static void Purchase(ReforgeInnerFireSourceTests.World w,string line,int count)
    { for(int i=0;i<count;i++) Check.Equal(true,(bool)w.W.W.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.W.W.Ledger,["InnerFire",line,false])!,"purchase actual "+line); }
    static int Count(ReforgeInnerFireSourceTests.World w) => w.Pawn.Map.mapPawns.AllPawnsSpawned.Sum(p=>p.health.hediffSet.hediffs.Count(h=>h.def.defName==Recipient && h.CurStage.restFallFactor<1));
    sealed class Stats : IDisposable
    {
        readonly IDisposable scope=(IDisposable)Activator.CreateInstance(typeof(ReforgeInnerFireRecipientTests).GetNestedType("StatScope",F)!,true)!;
        internal Stats() { foreach(var stat in new[]{StatDefOf.MentalBreakThreshold,StatDefOf.ComfyTemperatureMin,StatDefOf.ComfyTemperatureMax})stat.Worker.SetCacheability(false); }
        public void Dispose()=>scope.Dispose();
    }
    static void NativeValues(Pawn p,float mental,float cold)
    {
        var b=new Verse.AI.MentalBreaker(p);
        FleshStatTests.Near(mental,b.BreakThresholdMinor,"actual cached native mental threshold");
        FleshStatTests.Near(mental*.5714286f,b.BreakThresholdMajor,"native major threshold");
        FleshStatTests.Near(mental/7,b.BreakThresholdExtreme,"native extreme threshold");
        FleshStatTests.Near(cold,p.ComfortableTemperatureRange().min,"actual native cached temperature");
        FleshStatTests.Near(cold,p.ComfortableTemperatureRange(new List<ThingStuffPair>()).min,"actual native apparel temperature overload");
        foreach(var stat in new[]{StatDefOf.MentalBreakThreshold,StatDefOf.ComfyTemperatureMin})
            Check.Equal(true,((System.Collections.IDictionary)typeof(StatWorker).GetField("temporaryStatCache",F)!.GetValue(stat.Worker)!).Contains(p),"native worker actually populated its pawn cache");
    }
    public sealed class Envelope : IExposable
    {
        readonly ReforgeInnerFireSourceTests.World w;
        Hediff? source;List<Hediff> members=[];
        public Envelope(ReforgeInnerFireSourceTests.World value)
        {w=value;source=(Hediff?)Get(w.State!,"Source");members=w.Pawn.Map.mapPawns.AllPawnsSpawned.SelectMany(p=>p.health.hediffSet.hediffs).Where(h=>Owned(h,w.Pawn)).ToList();}
        public void ExposeData()
        {
            Call("PawnCareerRepository","Expose",w.Pawn);Scribe_Deep.Look(ref source,"source");Scribe_Collections.Look(ref members,"effects",LookMode.Deep);
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                w.Pawn.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName=="TM_ReforgeInnerFireSourceV1");if(source!=null){source.pawn=w.Pawn;w.Pawn.health.hediffSet.hediffs.Add(source);}
                foreach(var p in w.Pawn.Map.mapPawns.AllPawnsSpawned)p.health.hediffSet.hediffs.RemoveAll(h=>Owned(h,w.Pawn));
                foreach(var h in members??[])
                {
                    var descriptor=h.GetType().GetField("descriptor",F)!.GetValue(h)!;
                    string? id=(string?)descriptor.GetType().GetField("recipientId",F)!.GetValue(descriptor);
                    // Emulate native HediffSet's containing-pawn assignment before crossrefs.
                    h.pawn=w.Pawn.Map.mapPawns.AllPawnsSpawned.SingleOrDefault(p=>p.GetUniqueLoadID()==id);
                    if(h.pawn!=null)h.pawn.health.hediffSet.hediffs.Add(h);
                }
            }
            // A normal health tracker supplies the containing pawn rather than a saved pawn field.
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
                foreach(var h in members??[])if(h.pawn!=null&&!h.pawn.health.hediffSet.hediffs.Contains(h))h.pawn.health.hediffSet.hediffs.Add(h);
        }
    }
    static string Save(RuntimeFixture f,ReforgeInnerFireSourceTests.World w)
    {
        var e=new Envelope(w);var path=Path.Combine(f.WorkingDirectory,"aura-save.xml");
        try {Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",w);
            foreach(var p in w.Pawn.Map.mapPawns.AllPawnsSpawned.Prepend(w.Pawn).Distinct())Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(p,p.GetUniqueLoadID());
            Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Pawn.Map,w.Pawn.Map.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}
        finally{Scribe.ForceStop();}return File.ReadAllText(path);
    }
    static void Load(RuntimeFixture f,ReforgeInnerFireSourceTests.World w,string xml)
    {
        var path=Path.Combine(f.WorkingDirectory,"aura-load.xml");File.WriteAllText(path,xml);Envelope? e=null;
        try {Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",w);Check.Equal(false,w.Installed,"load withdraws runtime proof");
            var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;
            foreach(var x in w.Pawn.Map.mapPawns.AllPawnsSpawned.Prepend(w.Pawn).Distinct().Cast<ILoadReferenceable>().Append(w.Pawn.Map))dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[x]);
            foreach(var h in w.Pawn.Map.mapPawns.AllPawnsSpawned.SelectMany(p=>p.health.hediffSet.hediffs)
                .Where(h=>h.def.defName==Recipient && Get(Get(h,"Descriptor")!,"Source") is Pawn owner && owner!=w.Pawn))
                dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[h]);
            Scribe.loader.FinalizeLoading();}
        finally{Scribe.ForceStop();}
    }
    static bool Rebind(ReforgeInnerFireSourceTests.World w) => (bool)Call("InnerFireSourceCast","RebindActive",w.Pawn,1L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!;
    static void ExpectAttemptDiagnostic(string diagnostic)
    {
        var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
        Check.Equal(1,problems.Count,"only the injected application diagnostic is expected");
        Check.Equal(true,problems[0].StartsWith("Inner Fire recipient attempt for Thing_EmberPawn1 at 400 failed: System.InvalidOperationException: "+diagnostic),"original exception type/message preserved with context");
        Check.Equal("Inner Fire recipient attempt for Thing_EmberPawn1 at 400 failed: "+expectedFault!.ToString(),problems[0],"the complete original Exception.ToString is reported unchanged");RuntimeLog.Clear();
    }
    static ReforgeInnerFireSourceTests.World Second(RuntimeFixture f,ReforgeInnerFireSourceTests.World first)
    {
        var game=Current.Game;var damage=DefDatabase<DamageDef>.AllDefsListForReading.ToArray();var things=DefDatabase<ThingDef>.AllDefsListForReading.ToArray();var jobs=DefDatabase<JobDef>.AllDefsListForReading.ToArray();
        ReforgeInnerFireSourceTests.World second;
        try { DefDatabase<ThingDef>.Clear();DefDatabase<JobDef>.Clear();second=new(new ReforgeFireboltTests.World(casterId:20),f,reuseDefinitions:true); }
        finally {Current.Game=game;DefDatabase<DamageDef>.Clear();foreach(var d in damage)DefDatabase<DamageDef>.Add(d);DefDatabase<ThingDef>.Clear();foreach(var d in things)DefDatabase<ThingDef>.Add(d);DefDatabase<JobDef>.Clear();foreach(var d in jobs)DefDatabase<JobDef>.Add(d);}
        Set(second.Pawn,"factionInt",first.Pawn.Faction);Set(second.Pawn,"positionInt",new IntVec3(5,0,6));return second;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeInnerFireAura.AcceptedNativeSourceGrantsFirstRecipient",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Check.Equal(null,Effect(p),"source acceptance itself has no recipient callback");
            Tick(w,400);var h=Check.NotNull(Effect(p),"first source tick applies one retained native recipient");
            FleshStatTests.Near(.93f,h.CurStage.restFallFactor,"real accepted source authorizes baseline stage");
            FleshStatTests.Near(.93f,p.health.hediffSet.RestFallFactor,"native rest consumes accepted stage");
            FleshStatTests.Near(.93f,p.health.hediffSet.GetHungerRateFactor(),"native hunger consumes real accepted stage");
        }));
        yield return new("ReforgeInnerFireAura.ScheduleCapAndMissedIntervals",f=>Run(f,w=>{
            for(int i=0;i<5;i++)Ally(w,3+i,7+i);w.Activate();Tick(w,400);Check.Equal(1,Count(w),"only one initial member");
            Tick(w,5199);Check.Equal(1,Count(w),"4799 cannot apply");Tick(w,5200);Check.Equal(2,Count(w),"4800 second member");
            Tick(w,10000);Check.Equal(3,Count(w),"third scheduled member");Tick(w,14800);Check.Equal(3,Count(w),"expired first pruned before cap");
            Tick(w,19600);Check.Equal(3,Count(w),"never four");
            Tick(w,50000);Check.Equal(1,Count(w),"skipped deadlines grant one only");Tick(w,50000);Check.Equal(1,Count(w),"same tick no repeat");
            Tick(w,54799);Check.Equal(1,Count(w),"next scheduled from actual attempt");Tick(w,54800);Check.Equal(2,Count(w),"no catchup");
        }));
        yield return new("ReforgeInnerFireAura.FullCapConsumesAttempt",f=>Run(f,w=>{
            Purchase(w,"Core3",2);var ps=Enumerable.Range(3,4).Select(i=>Ally(w,i,i+4)).ToArray();w.Activate();foreach(int n in new[]{400,5200,10000,14800})Tick(w,n);
            Check.Equal(3,Count(w),"full attempt consumed");ps[0].health.RemoveHediff(Effect(ps[0])!);Tick(w,14801);Check.Equal(2,Count(w),"no vacancy refill");
            Tick(w,19599);Check.Equal(2,Count(w),"no early refill");Tick(w,19600);Check.Equal(3,Count(w),"normal next attempt");
        }));
        yield return new("ReforgeInnerFireAura.NoCandidateConsumesAndBackwardsClockWaits",f=>Run(f,w=>{
            w.Pawn.Map.mapPawns=new MapPawns(w.Pawn.Map);w.Activate();Tick(w,500);var p=Ally(w);Tick(w,499);Tick(w,501);Tick(w,5299);Check.Equal(null,Effect(p),"empty attempt persists through backwards clock");
            Tick(w,5300);Check.NotNull(Effect(p),"next interval permits first actual membership");
        }));
        yield return new("ReforgeInnerFireAura.DeterministicDistanceThenIdentity",f=>Run(f,w=>{
            var farther=Ally(w,1_000,10);var later=Ally(w,40,7,6);var earlier=Ally(w,30,7,4);w.Activate();Tick(w,400);
            Check.NotNull(Effect(earlier),"stable identity breaks equal squared distance");Check.Equal(null,Effect(later),"later tie omitted");Check.Equal(null,Effect(farther),"farther omitted");
        }));
        foreach(int core in new[]{0,1,2,3}) foreach(int passive in new[]{0,1,2,3,4,5})
            yield return new($"ReforgeInnerFireAura.RealRanks.{core}.{passive}",f=>Run(f,w=>{
                Purchase(w,"Core3",core);Purchase(w,"Passive1",passive);var p=Ally(w);w.Activate();Tick(w,400);var h=Check.NotNull(Effect(p),"retained recipient");
                FleshStatTests.Near(new[]{.93f,.86f,.83f,.80f}[core],h.CurStage.restFallFactor,"actual career rank snapshot");
                FleshStatTests.Near(new[]{1.125f,1.25f,1.28f,1.30f}[core]*(1+.02f*passive),h.CurStage.naturalHealingFactor,"actual Hearthkeeper snapshot");
                int end=core<2?13400:33400;Set(Find.TickManager,"ticksGameInt",end-1);Check.Equal(true,h.CurStage.restFallFactor<1,"last tick active");
                Set(Find.TickManager,"ticksGameInt",end);Check.Equal(1f,h.CurStage.restFallFactor,"expiry pure immediate neutral");
            }));
        yield return new("ReforgeInnerFireAura.RanksDoNotRefreshAndNoXp",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Tick(w,400);var h=Effect(p)!;var before=w.W.W.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.W.W.Ledger,["InnerFire"])!;
            int xp=w.Comp.MagicData.MagicUserXP;Purchase(w,"Core3",3);Purchase(w,"Passive1",5);w.Comp.ResolveEnchantments();
            Check.Same(h,Effect(p),"refresh keeps exact membership");FleshStatTests.Near(.93f,h.CurStage.restFallFactor,"purchases do not change old snapshot");
            Set(Find.TickManager,"ticksGameInt",13400);Check.Equal(1f,h.CurStage.restFallFactor,"no refresh expiry extension");Check.Equal(xp,w.Comp.MagicData.MagicUserXP,"no Classic XP");
        }));
        foreach(string change in new[]{"off","loss","exception","rank","clock","recursive","advancedRecursive","classic"})
            yield return new("ReforgeInnerFireAura.NativePostAdd."+change,f=>Run(f,w=>{
                var p=Ally(w);Ally(w,4,8);w.Activate();Hediff? candidate=null;
                OnAdd=h=>{candidate=h;Check.Equal(1f,h.CurStage.restFallFactor,"native callback sees pending neutral");
                    Check.Equal(true,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"acceptance guard already unwound");Call("PaidCastDispatch","Exit",w.Pawn);
                    OnAdd=null;
                    switch(change) {
                        case "off":w.Off();break;
                        case "loss":Set(p.health,"healthState",PawnHealthState.Down);break;
                        case "exception":ThrowFault("original-aura-callback");break;
                        case "rank":Purchase(w,"Core3",1);break;
                        case "clock":Set(Find.TickManager,"ticksGameInt",401);break;
                        case "recursive":Tick(w,400);break;
                        case "advancedRecursive":Tick(w,10000);break;
                        case "classic":p.health.AddHediff(new Hediff{def=new HediffDef{defName="InnerFireHD"},pawn=p});break;
                    }
                };
                Tick(w,400);if(change=="exception")ExpectAttemptDiagnostic("original-aura-callback");
                if(change=="recursive")Check.Equal(true,candidate!.CurStage.restFallFactor<1,"one original candidate finalizes");
                else {Check.Equal(1f,candidate!.CurStage.restFallFactor,"failed candidate permanently neutral");Check.Equal(false,p.health.hediffSet.hediffs.Contains(candidate),"only retained candidate cleaned");}
                Check.Equal(change!="off",w.Installed,"recipient failure independent from source acceptance");
                if(change!="off") {Set(Find.TickManager,"ticksGameInt",5199);Tick(w,5199);Check.Equal(change=="recursive"?1:0,Count(w),"failure still consumes deadline");}
            }));
        foreach(string loss in new[]{"range","faction","map","dead","down","removed","replacement","classic"})
            yield return new("ReforgeInnerFireAura.RecipientPermanentLoss."+loss,f=>Run(f,w=>{
                var p=Ally(w);w.Activate();Tick(w,400);var h=Effect(p)!;var faction=p.Faction;var pos=p.Position;
                switch(loss) {
                    case "range":Set(p,"positionInt",new IntVec3(106,0,5));break;
                    case "faction":Set(p,"factionInt",w.W.Target.Faction);break;
                    case "map":Set(p,"mapIndexOrState",(sbyte)-1);break;
                    case "dead":Set(p.health,"healthState",PawnHealthState.Dead);break;
                    case "down":Set(p.health,"healthState",PawnHealthState.Down);break;
                    case "removed":p.health.RemoveHediff(h);break;
                    case "replacement":p.health.hediffSet.hediffs.Remove(h);p.health.hediffSet.hediffs.Add(new Hediff{pawn=p,def=h.def});break;
                    case "classic":p.health.AddHediff(new Hediff{pawn=p,def=new HediffDef{defName="InnerFireHD"}});break;
                }
                Check.Equal(1f,h.CurStage.restFallFactor,"live gate immediately neutral");h.TickInterval(1);
                Set(p,"positionInt",pos);Set(p,"factionInt",faction);Set(p,"mapIndexOrState",(sbyte)0);Set(p.health,"healthState",PawnHealthState.Mobile);
                p.health.hediffSet.hediffs.RemoveAll(x=>x.def.defName=="InnerFireHD");Check.Equal(1f,h.CurStage.restFallFactor,"observed loss never revives");
            }));
        yield return new("ReforgeInnerFireAura.OrdinarySleepingEligible",f=>Run(f,w=>{
            var p=Ally(w);p.jobs=new Verse.AI.Pawn_JobTracker(p);p.jobs.posture=PawnPosture.LayingOnGroundNormal;w.Activate();w.Pawn.jobs.posture=PawnPosture.LayingOnGroundNormal;Tick(w,400);
            FleshStatTests.Near(.93f,Effect(p)!.CurStage.restFallFactor,"sleeping source and recipient retain rest support");
        }));
        yield return new("ReforgeInnerFireAura.GenerationPreservesDeadline",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Tick(w,400);var old=Effect(p)!;w.Off();Set(Find.TickManager,"ticksGameInt",1000);Check.Equal(true,w.Begin(2),"new generation after cooldown");
            foreach(var toil in (List<Verse.AI.Toil>)typeof(Verse.AI.JobDriver).GetField("toils",F)!.GetValue(w.Driver)!) {toil.preTickActions?.Clear();toil.preTickIntervalActions?.Clear();}
            for(int n=1001;n<=1300;n++)w.Tick(n);Check.Equal(true,w.Installed,"second real activation accepted");Tick(w,1300);Check.Equal(null,Effect(p),"new source cannot reset first application");
            Check.Equal(1f,old.CurStage.restFallFactor,"old generation permanently retired");Tick(w,5200);Check.NotNull(Effect(p),"retained absolute deadline");
        }));
        yield return new("ReforgeInnerFireAura.DeadlineAndExpiryOverflowRefused",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Tick(w,int.MaxValue-12999);Check.Equal(null,Effect(p),"expiry overflow refuses without wrap");Tick(w,int.MaxValue);Check.Equal(null,Effect(p),"exhausted clock never grants free retries");
        }));
        foreach(string transition in new[]{"off","reentry","failure","refresh"})
            yield return new("ReforgeInnerFireAura.NativeConsumerCache."+transition,f=>Run(f,w=>{
                using var stats=new Stats();var p=Ally(w);w.Activate();Tick(w,400);var h=Effect(p)!;
                NativeValues(p,.33f,12);int callbacks=0;
                Action callback=()=>{callbacks++;NativeValues(p,.35f,16);Check.Equal(1f,h.CurStage.restFallFactor,"refresh callbacks see immediate neutral stage");
                    if(transition=="failure")throw new InvalidOperationException("native-aura-refresh-fault");
                    if(transition=="reentry"&&callbacks==1)w.Comp.ResolveEnchantments();};
                if(transition=="off")w.Off();else {
                    typeof(ReforgeInnerFireSourceTests).GetField("BeforeProjection",F)!.SetValue(null,callback);
                    try{w.Comp.ResolveEnchantments();}catch(InvalidOperationException e)when(e.Message=="native-aura-refresh-fault"){}
                }
                NativeValues(p,transition=="refresh"?.33f:.35f,transition=="refresh"?12:16);
                if(transition=="refresh")Check.Same(h,Effect(p),"ordinary refresh preserves exact membership");
                else Check.Equal(1f,h.CurStage.restFallFactor,"terminal transition stays neutral");
            }));
        yield return new("ReforgeInnerFireAura.PendingCallbacksCacheNeutralThenPublishActive",f=>Run(f,w=>{
            using var stats=new Stats();var p=Ally(w);w.Activate();OnAdd=h=>NativeValues(p,.35f,16);Tick(w,400);NativeValues(p,.33f,12);
        }));
        yield return new("ReforgeInnerFireAura.NativeNaturalAndTendedHealing",f=>Run(f,w=>{
            using var stats=new Stats();using var healing=(IDisposable)Activator.CreateInstance(typeof(ReforgeInnerFireRecipientTests).GetNestedType("HealingBoundary",F)!,true)!;
            Purchase(w,"Core3",3);Purchase(w,"Passive1",5);var p=Ally(w);w.Activate();Tick(w,400);
            p.needs=(Pawn_NeedsTracker)RuntimeHelpers.GetUninitializedObject(typeof(Pawn_NeedsTracker));Set(p.needs,"pawn",p);Set(p.needs,"needs",new List<Need>());
            var injury=new ReforgeInnerFireRecipientTests.FixtureInjury {pawn=p,def=new HediffDef{defName="InnerFireFixtureInjury"}};
            Set(injury,"severityInt",10f);var tend=new HediffComp_TendDuration{parent=injury,props=new HediffCompProperties_TendDuration(),tendQuality=.5f};Set(injury,"comps",new List<HediffComp>{tend});p.health.hediffSet.hediffs.Add(injury);
            p.health.HealthTickInterval(600);Check.Equal(2,injury.Heals.Count,"real natural and tending branches");FleshStatTests.Near(.2288f,injury.Heals[0],"actual accepted mastery factor1.43");FleshStatTests.Near(.16f,injury.Heals[1],"tending unchanged");
        }));
        yield return new("ReforgeInnerFireAura.CleanupFailureRetainsExactInertMemberUntilRetry",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Tick(w,400);var h=Effect(p)!;OnRemove=x=>{Check.Equal(1f,x.CurStage.restFallFactor,"retired before cleanup callback");throw new InvalidOperationException("remove-refused");};
            Set(p,"positionInt",new IntVec3(106,0,5));Tick(w,401);Check.Same(h,Effect(p),"failed native removal retains attached exact object");Check.Equal(1f,h.CurStage.restFallFactor,"retired attached object inert");
            OnRemove=null;Set(p,"positionInt",new IntVec3(7,0,5));Tick(w,402);Check.Equal(null,Effect(p),"bounded cleanup retry removes only retired object");Tick(w,5200);Check.NotNull(Effect(p),"old inert object cannot permanently block scheduled reapplication");
        }));
        yield return new("ReforgeInnerFireAura.ScribeRealReferencesRebindAndSchedule",f=>Run(f,w=>{
            var p=Ally(w);Ally(w,4,8);w.Activate();Tick(w,400);var original=Effect(p)!;var xml=Save(f,w);Load(f,w,xml);
            Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"real archive crossrefs valid");var loaded=Check.NotNull(Effect(p),"exact saved native member reconstructed");
            Check.Equal(original.GetUniqueLoadID(),loaded.GetUniqueLoadID(),"Hediff identity survives Scribe");Check.Equal(1f,loaded.CurStage.restFallFactor,"no-runtime load neutral");
            Check.Equal(true,Rebind(w),"actual trusted source rebind and native recomputation");FleshStatTests.Near(.93f,loaded.CurStage.restFallFactor,"matching saved member becomes eligible");
            Tick(w,5199);Check.Equal(1,Count(w),"load does not duplicate first application");Tick(w,5200);Check.Equal(2,Count(w),"saved absolute deadline retained");
        }));
        foreach(string bad in new[]{"missingHistory","duplicateHistory","nullHistory","unknownSchema","oldWithHistory","historyVersion","historyInvalid","historyUnknown","next","exhaustedDeadline","futureAttempt","attempted","duplicateMember","memberGeneration","memberIdentity","memberPhase","memberReference"})
            yield return new("ReforgeInnerFireAura.ScribeCorrupt."+bad,f=>Run(f,w=>{
                var p=Ally(w);w.Activate();Tick(w,400);var doc=XDocument.Parse(Save(f,w));var a=doc.Descendants("innerFireAuraHistory").Single().Parent!;
                var history=a.Element("innerFireAuraHistory")!;var member=history.Element("members")!.Element("li")!;
                switch(bad){
                    case "missingHistory":history.Remove();break;
                    case "duplicateHistory":a.Add(new XElement(history));break;
                    case "nullHistory":history.RemoveAll();history.SetAttributeValue("IsNull","True");break;
                    case "unknownSchema":a.Element("schema")!.Value="99";break;
                    case "oldWithHistory":a.Element("schema")!.Value="1";break;
                    case "historyVersion":history.Element("schema")!.Value="2";break;
                    case "historyInvalid":history.Element("invalid")!.Value="1";break;
                    case "historyUnknown":history.Add(new XElement("stamp","True"));break;
                    case "next":history.Element("next")!.Value="4799";break;
                    case "exhaustedDeadline":history.Element("next")!.Value=int.MaxValue.ToString();break;
                    case "futureAttempt":history.Element("next")!.Value="5201";break;
                    case "attempted":history.Element("attempted")!.Value="False";break;
                    case "duplicateMember":member.Parent!.Add(new XElement(member));break;
                    case "memberGeneration":member.Element("generation")!.Value="2";break;
                    case "memberIdentity":member.Element("recipientId")!.Value=w.Pawn.GetUniqueLoadID();break;
                    case "memberPhase":member.Element("phase")!.Value="4";break;
                    case "memberReference":member.Element("effect")!.Value=((Hediff)Get(w.State!,"Source")!).GetUniqueLoadID();break;
                }
                Load(f,w,doc.ToString());Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"malformed committed history invalid");Check.Equal(false,Rebind(w),"cannot infer benefits from saved coefficients");
                Load(f,w,Save(f,w));Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"invalidity persists through resave");
            }));
        yield return new("ReforgeInnerFireAura.ScribeLegacyMigration",f=>Run(f,w=>{
            Ally(w);w.Activate();var doc=XDocument.Parse(Save(f,w));var history=doc.Descendants("innerFireAuraHistory").Single();history.Parent!.Element("schema")!.Value="1";history.Remove();
            Load(f,w,doc.ToString());Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"valid pre-T schema1 migrates");Check.Equal(true,Rebind(w),"actual source bootstrap");Tick(w,400);Check.Equal(1,Count(w),"pre-T never applied permits first attempt");
            var saved=XDocument.Parse(Save(f,w));Check.Equal("2",saved.Descendants("innerFireAuraHistory").Single().Parent!.Element("schema")!.Value,"writes mandatory schema2");
        }));
        yield return new("ReforgeInnerFireAura.ScribeWithdrawsExistingNativeCaches",f=>Run(f,w=>{
            using var stats=new Stats();var p=Ally(w);w.Activate();Tick(w,400);NativeValues(p,.33f,12);Load(f,w,Save(f,w));NativeValues(p,.35f,16);
            Check.Equal(true,Rebind(w),"trusted source recomputes");NativeValues(p,.33f,12);
        }));
        yield return new("ReforgeInnerFireAura.ForgettingRuntimeWithdrawsNativeCaches",f=>Run(f,w=>{
            using var stats=new Stats();var p=Ally(w);w.Activate();Tick(w,400);NativeValues(p,.33f,12);Call("InnerFireUpkeep","Forget",w.Pawn);NativeValues(p,.35f,16);
        }));
        yield return new("ReforgeInnerFireAura.NativeMergeKeepsOtherAcceptedSource",f=>Run(f,w=>{
            var p=Ally(w);var second=Second(f,w);w.Activate();Tick(w,400);var winner=Effect(p)!;
            Set(Find.TickManager,"ticksGameInt",100);second.Activate();Check.Equal(true,w.Installed,"first accepted source still current");
            // The scheduler skips a valid winner. Native direct merge must also retain it.
            Tick(second,400);Check.Same(winner,Effect(p),"other source skips accepted recipient");
            var losing=HediffMaker.MakeHediff(winner.def,p);
            var descriptor=Call("InnerFireRecipientDescriptor","Create",second.Pawn,p,Get(second.Archive,"Binding"),1L,3,5,400)!;
            T("Hediff_InnerFireRecipient").GetMethod("Initialize",F)!.Invoke(losing,[descriptor]);int merges=0;
            OnMerge=existing=>{merges++;Check.Same(winner,existing,"native exact first retained object");FleshStatTests.Near(.93f,winner.CurStage.restFallFactor,"winner active during foreign merge");Check.Equal(1f,losing.CurStage.restFallFactor,"loser neutral");};
            p.health.AddHediff(losing);Check.Equal(1,merges,"actual native early merge callback");Check.Same(winner,Effect(p),"native merge never replaces winner");Check.Equal(false,p.health.hediffSet.hediffs.Contains(losing),"losing object never attached");
        }));
        yield return new("ReforgeInnerFireAura.NativeScheduledContenderNeverRemovesFirstCandidate",f=>Run(f,w=>{
            var p=Ally(w);var second=Second(f,w);w.Activate();Set(Find.TickManager,"ticksGameInt",100);second.Activate();Check.Equal(true,w.Installed&&second.Installed,"both independent native source activations valid");
            int merges=0;Hediff? first=null;OnMerge=h=>{merges++;Check.Same(first!,h,"first pending object retained during native merge");Check.Equal(1f,h.CurStage.restFallFactor,"pending first remains neutral");};
            OnAdd=h=>{first=h;OnAdd=null;Tick(second,400);Check.Same(h,Effect(p),"losing scheduled candidate never cleans winner");};
            Tick(w,400);Check.Equal(1,merges,"real competing scheduled AddHediff merged");Check.Same(first!,Effect(p),"first candidate retained");FleshStatTests.Near(.93f,first!.CurStage.restFallFactor,"only first finalizes after callbacks");
            w.Off();Tick(second,401);Check.Equal(null,Effect(p),"failed contender consumed its attempt");OnMerge=null;Tick(second,5200);Check.NotNull(Effect(p),"other source can win a later normal attempt");
        }));
        yield return new("ReforgeInnerFireAura.NativeDirtyCallbackSeesPendingAndCachesNeutral",f=>Run(f,w=>{
            using var stats=new Stats();var p=Ally(w);w.Activate();int calls=0;OnDirty=pawn=>{if(pawn==p){calls++;NativeValues(p,.35f,16);Check.Equal(1f,Effect(p)!.CurStage.restFallFactor,"pending through native dirty-cache callback");}};
            Tick(w,400);Check.Equal(1,calls,"native dirty boundary reached");NativeValues(p,.33f,12);
        }));
        foreach(string who in new[]{"source","recipient"})foreach(string transition in new[]{"Despawn","Destroy","Kill","Faction","Down"})
            yield return new($"ReforgeInnerFireAura.EagerLifecycle.{who}.{transition}",f=>Run(f,w=>{
                using var stats=new Stats();var p=Ally(w);w.Activate();Tick(w,400);var h=Effect(p)!;NativeValues(p,.33f,12);
                using var patches=new FleshStatTests.ProductionPatches();patches.Add(T("InnerFireSource"+transition+"Patch"));
                var method=transition=="Down"?typeof(Pawn_HealthTracker).GetMethod("MakeDowned",F)!:typeof(Pawn).GetMethod(transition=="Despawn"?"DeSpawn":transition=="Faction"?"SetFaction":transition,F)!;
                using var boundary=(IDisposable)Activator.CreateInstance(typeof(ReforgeInnerFireSourceTests).GetNestedType("TransitionBoundary",F)!,[method])!;
                var actor=who=="source"?w.Pawn:p;var args=method.GetParameters().Select(q=>q.HasDefaultValue?q.DefaultValue:q.ParameterType.IsValueType?Activator.CreateInstance(q.ParameterType):null).ToArray();
                method.Invoke(transition=="Down"?actor.health:actor,args);Check.Equal(1f,h.CurStage.restFallFactor,"native lifecycle prefix permanently retires before body");NativeValues(p,.35f,16);
                // The headless boundary leaves life/map fields unchanged: retirement alone prevents return.
                h.TickInterval(1);Check.Equal(1f,h.CurStage.restFallFactor,"unchanged fields cannot revive retired member");
            }));
        foreach(string bad in new[]{"dead","down","animal","faction","map","range","self","classic0","classic1","classic2","classic3"})
            yield return new("ReforgeInnerFireAura.SelectionExcludes."+bad,f=>Run(f,w=>{
                var p=bad=="self"?w.Pawn:Ally(w);w.Pawn.Map.mapPawns??=new MapPawns(w.Pawn.Map);if(bad=="self")((IList<Pawn>)w.Pawn.Map.mapPawns.AllPawnsSpawned).Add(p);
                if(bad=="dead")Set(p.health,"healthState",PawnHealthState.Dead);if(bad=="down")Set(p.health,"healthState",PawnHealthState.Down);if(bad=="animal")p.def.race.intelligence=Intelligence.Animal;
                if(bad=="faction")Set(p,"factionInt",w.W.Target.Faction);if(bad=="map")Set(p,"mapIndexOrState",(sbyte)-1);if(bad=="range")Set(p,"positionInt",new IntVec3(106,0,5));
                Hediff? classic=null;if(bad.StartsWith("classic")){classic=new Hediff{pawn=p,def=new HediffDef{defName=new[]{"InnerFireHD","InnerFire_IHD","InnerFire_IIHD","InnerFire_IIIHD"}[bad[^1]-'0']}};p.health.hediffSet.hediffs.Add(classic);}
                w.Activate();Tick(w,400);Check.Equal(null,Effect(p),"ineligible recipient omitted");if(classic!=null)Check.Equal(true,p.health.hediffSet.hediffs.Contains(classic),"Classic preserved exactly");
            }));
        yield return new("ReforgeInnerFireAura.Range100NoLineOfSightAndNonAnimal",f=>Run(f,w=>{
            var p=Ally(w,x:105);p.def.race.intelligence=Intelligence.ToolUser;w.W.W.W.Wall();w.Activate();Tick(w,400);Check.NotNull(Effect(p),"inclusive range100 non-animal ally receives through wall");
        }));
        foreach(string field in new[]{"schema","invalid","attempted","next","generation","phase","sourceId","recipientId","effectId","effect"})
        foreach(string shape in new[]{"missing","duplicate","null","nested","attribute"})
            yield return new($"ReforgeInnerFireAura.StrictScalar.{field}.{shape}",f=>Run(f,w=>{
                Ally(w);w.Activate();Tick(w,400);var doc=XDocument.Parse(Save(f,w));var history=doc.Descendants("innerFireAuraHistory").Single();
                var n=history.Element(field)??history.Element("members")!.Element("li")!.Element(field)!;
                switch(shape){case "missing":n.Remove();break;case "duplicate":n.Parent!.Add(new XElement(n));break;case "null":n.SetAttributeValue("IsNull","True");break;case "nested":n.ReplaceNodes(new XElement("v",n.Value));break;case "attribute":n.SetAttributeValue("Class","Bad.Type");break;}
                Load(f,w,doc.ToString());Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"strict committed history shape rejection");Load(f,w,Save(f,w));Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"shape invalidity survives resave");
            }));
        yield return new("ReforgeInnerFireAura.ScribePendingCannotFinalize",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();string? xml=null;OnAdd=h=>xml=Save(f,w);Tick(w,400);Load(f,w,xml!);Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"pending load retires locally");Check.Equal(true,Rebind(w),"real source bootstrap remains available");
            Check.Equal(1f,Effect(p)!.CurStage.restFallFactor,"pending never grants saved benefit");Tick(w,400);Check.Equal(null,Effect(p),"retired pending exact member cleaned without new application");Tick(w,5200);Check.NotNull(Effect(p),"normal later scheduled attempt");
        }));
        yield return new("ReforgeInnerFireAura.ScribeRemovedTerminalNoDuplicateOrGuessedRelease",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Tick(w,400);p.health.RemoveHediff(Effect(p)!);var xml=Save(f,w);Check.Equal(0,XDocument.Parse(xml).Descendants("innerFireAuraHistory").Single().Element("members")!.Elements().Count(),"removed terminal reference omitted without resetting deadline");
            Load(f,w,xml);Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"removed terminal member valid");Check.Equal(true,Rebind(w),"actual native source rebound");Tick(w,5199);Check.Equal(null,Effect(p),"removed save cannot recreate first attempt");
            Load(f,w,Save(f,w));w.Off();FleshStatTests.Near(.6f,w.Comp.maxMP,"loaded coefficient is no proof for a guessed release");
        }));
        yield return new("ReforgeInnerFireAura.NativeHealthLoopReportsRecipientFailureKeepsAcceptedSource",f=>Run(f,w=>{
            using var healing=(IDisposable)Activator.CreateInstance(typeof(ReforgeInnerFireRecipientTests).GetNestedType("HealingBoundary",F)!,true)!;
            var p=Ally(w);w.Activate();Set(w.Pawn.def.race,"fleshType",new FleshTypeDef{isOrganic=true});var source=(Hediff)Get(w.State!,"Source")!;OnAdd=h=>ThrowFault("native-health-aura-callback");
            w.Pawn.health.HealthTickInterval(1);ExpectAttemptDiagnostic("native-health-aura-callback");
            Check.Equal(true,w.Installed,"native health loop does not cancel accepted source for recipient failure");Check.Equal(true,w.Pawn.health.hediffSet.hediffs.Contains(source),"source remains attached");
            Check.Equal("Active",Get(w.State!,"Phase")!.ToString(),"source activation remains accepted");Check.Equal(1000,(int)Get(w.State!,"CooldownUntil")!,"accepted cooldown retained");Check.Equal(1f,w.Mana.CurLevel,"no refund or debit");
            OnAdd=null;Tick(w,5199);Check.Equal(null,Effect(p),"failure consumed application deadline");Tick(w,5200);Check.NotNull(Effect(p),"later normal attempt can succeed");
        }));
        foreach(bool consistent in new[]{false,true})
            yield return new("ReforgeInnerFireAura.ForeignRetiredRecordNeverDeletesWinner."+consistent,f=>Run(f,w=>{
                var p=Ally(w);var q=Ally(w,4,8);var second=Second(f,w);w.Activate();Tick(w,400);Set(Find.TickManager,"ticksGameInt",100);second.Activate();Tick(second,400);
                var winner=Check.NotNull(Effect(q),"other real source's accepted winner");Check.Equal(true,second.Installed,"foreign source installed before roundtrip");FleshStatTests.Near(.93f,winner.CurStage.restFallFactor,"foreign winner initially active");
                var doc=XDocument.Parse(Save(f,w));var member=doc.Descendants("innerFireAuraHistory").Single().Element("members")!.Element("li")!;
                member.Element("phase")!.Value="3";member.Element("recipientId")!.Value=q.GetUniqueLoadID();member.Element("effectId")!.Value=winner.GetUniqueLoadID();member.Element("effect")!.Value=winner.GetUniqueLoadID();
                if(consistent)member.Element("sourceId")!.Value=second.Pawn.GetUniqueLoadID();
                Load(f,w,doc.ToString());Check.Equal(true,second.Installed,"foreign runtime survives other's archive roundtrip");
                w.Off();Check.Equal(true,q.health.hediffSet.hediffs.Contains(winner),"untrusted retired cleanup must never remove another source's winner");FleshStatTests.Near(.93f,winner.CurStage.restFallFactor,"foreign winner keeps its accepted benefit");
                Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"foreign retired history persistently rejected");
            }));
        yield return new("ReforgeInnerFireAura.ClassicPawnNativeScopesAllocateNoOwnedState",f=>Run(f,w=>{
            var p=Ally(w);p.needs=(Pawn_NeedsTracker)RuntimeHelpers.GetUninitializedObject(typeof(Pawn_NeedsTracker));Set(p.needs,"pawn",p);Set(p.needs,"needs",new List<Need>());
            var table=T("InnerFireAuraNativeScope").GetField("depths",F)!.GetValue(null)!;
            bool Tracked(){object?[] args=[p,null];return (bool)table.GetType().GetMethod("TryGetValue")!.Invoke(table,args)!;}
            p.health.AddHediff(new Hediff{pawn=p,def=new HediffDef{defName="ClassicFixtureHealth"}});Check.Equal(false,Tracked(),"ordinary Classic AddDirect needs no owned depth allocation");
            using var healing=(IDisposable)Activator.CreateInstance(typeof(ReforgeInnerFireRecipientTests).GetNestedType("HealingBoundary",F)!,true)!;
            p.health.HealthTickInterval(1);Check.Equal(false,Tracked(),"ordinary Classic health interval needs no owned depth allocation");
        }));
        foreach(string origin in new[]{"External","Coordinator"})foreach(bool throws in new[]{false,true})
            yield return new($"ReforgeInnerFireAura.ExactRemovalExclusion.{origin}.{throws}",f=>Run(f,w=>{
                var p=Ally(w);var q=Ally(w,4,8);var r=Ally(w,5,9);var second=Second(f,w);
                var classic=new Hediff{pawn=r,def=new HediffDef{defName="InnerFireHD"}};r.health.AddHediff(classic);
                w.Activate();Tick(w,400);var h=Check.NotNull(Effect(p),"real first accepted member");Set(Find.TickManager,"ticksGameInt",100);second.Activate();Tick(second,400);
                var winner=Check.NotNull(Effect(q),"independently accepted competing member");Check.Equal(true,w.Installed&&second.Installed,"both real native sources current");
                int calls=0,depth=0,maxDepth=0;var primary=new InvalidOperationException("primary-recipient-removal");
                OnPreRemove=removing=>{
                    if(removing!=h)return;calls++;depth++;maxDepth=Math.Max(maxDepth,depth);
                    try {
                        if(depth>2)throw new InvalidOperationException("bounded-removal-recursion");
                        Check.Equal(1f,h.CurStage.restFallFactor,"recipient retired before native PreRemoved callback");
                        w.Off();w.Off();
                        if(throws)throw primary;
                    }finally{depth--;}
                };
                Exception? caught=null;
                try {if(origin=="External")p.health.RemoveHediff(h);else w.Off();}catch(Exception e){caught=e;}
                Check.Equal(1,calls,"only one exact native removal callback despite repeated source Off");Check.Equal(1,maxDepth,"coordinator never recursively removes in-progress exact recipient");
                if(origin=="External"&&throws)Check.Same(primary,caught,"external native removal preserves its primary exception object");else Check.Equal(null,caught,"optional coordinator cleanup never leaks its removal failure");
                Check.Equal(false,w.Installed,"source is permanently retired");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"source cannot revive during removal unwind");Check.Equal(1f,h.CurStage.restFallFactor,"retired recipient remains inert");
                Check.Equal(throws,p.health.hediffSet.hediffs.Contains(h),"throw retains exact attachment; success removes it");
                Check.Same(winner,Effect(q),"competing exact winner retained");FleshStatTests.Near(.93f,winner.CurStage.restFallFactor,"competing source benefit retained");Check.Equal(true,r.health.hediffSet.hediffs.Contains(classic),"Classic retained");
                OnPreRemove=null;w.Off();Check.Equal(false,p.health.hediffSet.hediffs.Contains(h),"later bounded retry succeeds after removal guard unwinds");Check.Equal(1,calls,"guard finalization never drains a refused callback");
                Set(Find.TickManager,"ticksGameInt",1000);Check.Equal(true,w.Begin(2),"normal later source generation");
                foreach(var toil in (List<Verse.AI.Toil>)typeof(Verse.AI.JobDriver).GetField("toils",F)!.GetValue(w.Driver)!) {toil.preTickActions?.Clear();toil.preTickIntervalActions?.Clear();}
                for(int n=1001;n<=1300;n++)w.Tick(n);Check.Equal(true,w.Installed,"new source activation independent of retired member");Tick(w,1300);Check.Equal(null,Effect(p),"off/removal/retry cannot reset application deadline");Check.Equal(1f,h.CurStage.restFallFactor,"old object never revives");
                Tick(w,5200);Check.NotNull(Effect(p),"normal retained scheduled deadline allows later application");Check.Same(winner,Effect(q),"later application does not replace competing winner");Check.Equal(true,r.health.hediffSet.hediffs.Contains(classic),"later application leaves Classic unchanged");
            }));
        foreach(string reason in new[]{"Toggle","CheckLoss","UpkeepFailure"})
            yield return new("ReforgeInnerFireAura.SourceRevocationPreservesIncoming."+reason,f=>Run(f,w=>{
                var p=Ally(w);var second=Second(f,w);w.Activate();Tick(w,400);var outgoing=Check.NotNull(Effect(p),"first source's outgoing member");
                ((IList<Pawn>)w.Pawn.Map.mapPawns.AllPawnsSpawned).Add(w.Pawn);
                Set(Find.TickManager,"ticksGameInt",100);second.Activate();Tick(second,400);
                var incoming=Check.NotNull(Effect(w.Pawn),"source pawn is a real accepted recipient of another source");var descriptor=Get(incoming,"Descriptor")!;
                var generation=Get(descriptor,"Generation");int expiry=(int)descriptor.GetType().GetField("expiry",F)!.GetValue(descriptor)!;
                Check.Equal(true,w.Installed&&second.Installed,"both independent native sources initially installed");FleshStatTests.Near(.93f,w.Pawn.health.hediffSet.RestFallFactor,"real incoming native rest benefit");FleshStatTests.Near(.93f,w.Pawn.health.hediffSet.GetHungerRateFactor(),"real incoming native hunger benefit");
                switch(reason){
                    case "Toggle":w.Off();break;
                    case "CheckLoss":w.Pawn.needs.AllNeeds.Clear();Call("InnerFireUpkeep","Check",w.Pawn);break;
                    case "UpkeepFailure":w.Inputs.mpRegenRate=-.7f;w.Comp.ResolveEnchantments();Call("InnerFireUpkeep","Check",w.Pawn);break;
                }
                Check.Equal(false,w.Installed,"only own source was revoked");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"own generation terminal");Check.Equal(1f,outgoing.CurStage.restFallFactor,"outgoing own member retired");
                Check.Equal(true,second.Installed,"other source remains independently installed");Check.Same(incoming,Effect(w.Pawn),"valid incoming exact instance retained");FleshStatTests.Near(.93f,incoming.CurStage.restFallFactor,"ordinary source revocation does not infer recipient loss");
                FleshStatTests.Near(.93f,w.Pawn.health.hediffSet.RestFallFactor,"native incoming rest benefit survives own source revocation");FleshStatTests.Near(.93f,w.Pawn.health.hediffSet.GetHungerRateFactor(),"native incoming hunger benefit survives own source revocation");
                Check.Equal(generation,Get(descriptor,"Generation"),"incoming source generation unchanged");Check.Equal(expiry,(int)descriptor.GetType().GetField("expiry",F)!.GetValue(descriptor)!,"incoming expiry unchanged");
            }));
        yield return new("ReforgeInnerFireAura.NoOwnSourceOffPreservesIncoming",f=>Run(f,w=>{
            var p=Ally(w);w.Activate();Tick(w,400);var incoming=Check.NotNull(Effect(p),"real accepted recipient");var descriptor=Get(incoming,"Descriptor")!;
            int expiry=(int)descriptor.GetType().GetField("expiry",F)!.GetValue(descriptor)!;var generation=Get(descriptor,"Generation");Check.Equal(null,Call("PawnCareerRepository","TryGet",p),"recipient has no own archive/source");
            Call("InnerFireSourceCast","Off",p);Call("InnerFireSourceCast","Off",p);
            Check.Equal(true,w.Installed,"maintaining source remains current");Check.Same(incoming,Effect(p),"Off with no own source leaves incoming attached");FleshStatTests.Near(.93f,incoming.CurStage.restFallFactor,"Off without own source is not recipient lifecycle loss");
            FleshStatTests.Near(.93f,p.health.hediffSet.RestFallFactor,"native rest preserved");FleshStatTests.Near(.93f,p.health.hediffSet.GetHungerRateFactor(),"native hunger preserved");
            Check.Equal(expiry,(int)descriptor.GetType().GetField("expiry",F)!.GetValue(descriptor)!,"no incoming duration refresh");Check.Equal(generation,Get(descriptor,"Generation"),"no incoming ownership change");Check.Equal(null,Call("PawnCareerRepository","TryGet",p),"Off creates no own career");
        }));
        yield return new("ReforgeInnerFireAura.HealthGuardLifetime",HealthGuardLifetime);
    }
    static Action<Hediff>? healthPostRemoved;
    static void HealthPostRemoved(Hediff __instance) => healthPostRemoved?.Invoke(__instance);
    sealed class HealthRemovalObserver : IDisposable
    {
        readonly string id="source.health.removal.control."+Guid.NewGuid();
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        internal HealthRemovalObserver()
        {
            harmony=Activator.CreateInstance(ht,id)!;
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeInnerFireAuraTests).GetMethod(nameof(HealthPostRemoved),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[typeof(Hediff).GetMethod("PostRemoved")!,null,hm,null,null]);
        }
        public void Dispose() { healthPostRemoved=null;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]); }
    }
    static void HealthGuardLifetime(RuntimeFixture f)
    {
        var control=new ReforgeInnerFireSourceTests.HealthControl();
        ReforgeInnerFireSourceTests.Initialize();ReforgeInnerFireSourceTests.Initialize();ReforgeInnerFireSourceTests.AssertHealthRegistered();control.Inactive();
        ReforgeInnerFireSourceTests.HealthScope? stale=null;
        var primary=new InvalidOperationException("intentional-source-health-lifetime-body-fault");
        using(var foreign=new ReforgeInnerFireSourceTests.HealthObserver()) {
            for(int iteration=0;iteration<2;iteration++) {
                int foreignBefore=foreign.Entries;Exception? caught=null;
                try { Run(f,w=>{
                    var scope=Check.NotNull(ReforgeInnerFireSourceTests.ActiveHealthScope,"exact source token held through Aura.Run");
                    stale?.Dispose();Check.Same(scope,ReforgeInnerFireSourceTests.ActiveHealthScope,"stale disposal cannot deactivate next scope");
                    ReforgeInnerFireSourceTests.AssertHealthRegistered();foreign.AssertPresent();control.Active();
                    var p=Ally(w);var events=new List<string>();int dirty=0;Hediff? source=null,recipient=null;
                    using var removed=new HealthRemovalObserver();
                    ReforgeInnerFireSourceTests.ObserveSourceHealth(()=>events.Add("source.add"),()=>events.Add("source.pre"),()=>events.Add("source.post"));
                    OnAdd=h=>{Check.Same(p,h.pawn,"native recipient PostAdd exact pawn");recipient=h;events.Add("recipient.add");Check.Equal(1f,h.CurStage.restFallFactor,"pending native recipient has neutral stage");};
                    OnPreRemove=h=>{if(ReferenceEquals(h,recipient)){events.Add("recipient.pre");Check.Equal(1f,h.CurStage.restFallFactor,"native PreRemoved observes retired recipient");}};
                    healthPostRemoved=h=>{if(ReferenceEquals(h,recipient))events.Add("recipient.post");};
                    OnDirty=pawn=>{if(ReferenceEquals(pawn,p))dirty++;};
                    ReforgeInnerFireSourceTests.AssertNestedHealthRejected(f);
                    w.Activate();source=(Hediff)Get(w.State!,"Source")!;
                    Check.Equal(1,scope.Count(w.Pawn.health,source),"real native source AddHediff health entry on exact tracker/hediff");
                    Tick(w,400);var accepted=Check.NotNull(Effect(p),"actual accepted native aura recipient");
                    Check.Same(accepted,recipient,"native PostAdd is the actually accepted recipient");Check.Equal(true,Owned(accepted,w.Pawn),"accepted exact source ownership");
                    Check.Equal(1,scope.Count(p.health,accepted),"real native recipient AddHediff health entry on exact tracker/hediff");
                    FleshStatTests.Near(.93f,accepted.CurStage.restFallFactor,"normal accepted recipient bonus");
                    Check.Equal(.6f,w.Comp.maxMP,"normal accepted capacity lease");Check.Equal(.7f,w.Comp.mpRegenRate,"normal accepted regeneration lease");Check.Equal(1f,w.Mana.CurLevel,"source/aura acceptance never debits mana amount");
                    Check.Equal(true,dirty>0,"aura DirtyCache postfix coexists with scoped graphics skip");
                    Check.Equal(1,events.Count(e=>e=="source.add"),"one actual source PostAdd");Check.Equal(1,events.Count(e=>e=="recipient.add"),"one actual recipient PostAdd");
                    int sourceBefore=scope.Count(w.Pawn.health,source),recipientBefore=scope.Count(p.health,accepted);
                    w.Off();
                    // Off can defer recipient structural cleanup; use its normal native removal path if still attached.
                    if(p.health.hediffSet.hediffs.Contains(accepted))p.health.RemoveHediff(accepted);
                    Check.Equal(false,w.Installed,"normal Off retires source");Check.Equal(false,w.Pawn.health.hediffSet.hediffs.Contains(source),"native source structurally removed");Check.Equal(false,p.health.hediffSet.hediffs.Contains(accepted),"native recipient structurally removed");
                    Check.Equal(sourceBefore+1,scope.Count(w.Pawn.health,source),"real native source RemoveHediff exact health entry");Check.Equal(recipientBefore+1,scope.Count(p.health,accepted),"real native recipient RemoveHediff exact health entry");
                    foreach(var kind in new[]{"source","recipient"}) {
                        Check.Equal(1,events.Count(e=>e==kind+".pre"),"one exact native "+kind+" PreRemoved");Check.Equal(1,events.Count(e=>e==kind+".post"),"one exact native "+kind+" PostRemoved");
                        Check.Equal(true,events.IndexOf(kind+".add")<events.IndexOf(kind+".pre")&&events.IndexOf(kind+".pre")<events.IndexOf(kind+".post"),"native "+kind+" callback order preserved");
                    }
                    Check.Equal(1f,accepted.CurStage.restFallFactor,"removed recipient inert");Check.Equal(1f,w.Comp.maxMP,"source lease released");Check.Equal(1f,w.Comp.mpRegenRate,"source regen released");Check.Equal(1f,w.Mana.CurLevel,"native cleanup never refunds mana");
                    control.Active();stale=scope;RuntimeLog.AssertClean();
                    if(iteration==0)throw primary;
                }); } catch(InvalidOperationException failure) when(ReferenceEquals(failure,primary)) { caught=failure; }
                if(iteration==0)Check.Same(primary,caught,"actual Aura/Source.Run body fault escapes unchanged");else Check.Equal(null,caught,"second independent source scope succeeds");
                Check.Equal(null,ReforgeInnerFireSourceTests.ActiveHealthScope,"scope/finally deactivates exact token");
                stale!.Dispose();stale.Dispose();foreign.AssertPresent();ReforgeInnerFireSourceTests.AssertHealthRegistered();
                control.Inactive();Check.Equal(true,foreign.Entries>foreignBefore,"foreign native boundary observer still dispatches across scope disposal");RuntimeLog.AssertClean();
            }
        }
        control.Inactive();ReforgeInnerFireSourceTests.AssertHealthRegistered();RuntimeLog.AssertClean();
    }
}
