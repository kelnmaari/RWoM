using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;

internal static class ReforgeInnerFireSourceTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type T(string n) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + n), n);
    static object? Call(string t, string m, params object?[] a) => T(t).GetMethod(m, F)!.Invoke(null, a);
    static object? Get(object o, string n) => o.GetType().GetProperty(n, F)!.GetValue(o);
    static void Set(object o, string n, object v) => FleshStatTests.Set(o,n,v);
    static X Blank<X>() => (X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static Action? BeforeProjection, BeforeAssignment, AfterAssignment, AtCompletion, OnSetup, OnDisplay, OnRemove, OnPayment, BeforeCandidate, BeforeDebit, AfterDebit, BeforeRemove;
    static int NativePasses;
    static void Projecting() { NativePasses++; BeforeProjection?.Invoke(); }
    static void Assigned() => AfterAssignment?.Invoke();
    static void Assigning() => BeforeAssignment?.Invoke();
    static void Completing() => AtCompletion?.Invoke();
    static void Added(Hediff __instance) { if (__instance.def.defName == "TM_ReforgeInnerFireSourceV1") OnSetup?.Invoke(); else if (__instance.def.defName.StartsWith("TM_HediffEnchantment_")) OnDisplay?.Invoke(); }
    static void Removed(Hediff __instance) { if (__instance.def.defName == "TM_ReforgeInnerFireSourceV1") OnRemove?.Invoke(); }
    static void Removing(Hediff __instance) { if (__instance.def.defName == "TM_ReforgeInnerFireSourceV1") BeforeRemove?.Invoke(); }
    static bool Quiet() => false;
    const string HealthOwner="innerfire.source.health.stable";
    static object? healthHarmony;
    static Type HealthHarmonyType => Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
    static MethodBase HealthBoundary => typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange",F)!;
    internal static HealthScope? ActiveHealthScope { get; private set; }
    static long healthEntries;
    static bool HealthQuiet(Pawn_HealthTracker __instance,DamageInfo? dinfo,Hediff hediff)
    {
        if(ActiveHealthScope==null)return true;
        healthEntries++;ActiveHealthScope.Entries.Add((__instance,hediff,dinfo));return false;
    }
    internal static void Initialize()
    {
        if(healthHarmony!=null)return;
        var ht=HealthHarmonyType;var h=Activator.CreateInstance(ht,HealthOwner)!;
        try {
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeInnerFireSourceTests).GetMethod(nameof(HealthQuiet),F)!)!;
            ht.GetMethod("Patch")!.Invoke(h,[HealthBoundary,hm,null,null,null]);healthHarmony=h;
        } catch {
            try { ht.GetMethod("UnpatchAll")!.Invoke(h,[HealthOwner]); }
            catch(Exception cleanup) { try { Console.Error.WriteLine("Source-health registration rollback failed: "+cleanup); } catch { } }
            throw;
        }
    }
    internal sealed class HealthScope : IDisposable
    {
        bool disposed;
        internal readonly List<(Pawn_HealthTracker Tracker,Hediff Hediff,DamageInfo? Damage)> Entries=[];
        internal HealthScope()
        {
            if(ActiveHealthScope!=null)throw new InvalidOperationException("Nested source-health fixture scopes are unsupported.");
            if(healthHarmony==null)throw new InvalidOperationException("Initialize source-health fixture before use.");
            ActiveHealthScope=this;
        }
        internal int Count(Pawn_HealthTracker tracker,Hediff hediff) => Entries.Count(e=>ReferenceEquals(e.Tracker,tracker)&&ReferenceEquals(e.Hediff,hediff));
        public void Dispose() { if(disposed)return;disposed=true;if(ReferenceEquals(ActiveHealthScope,this))ActiveHealthScope=null; }
    }
    static object[] HealthPatches(string kind)
    {
        var info=HealthHarmonyType.GetMethod("GetPatchInfo")!.Invoke(null,[HealthBoundary]);
        return info==null?[]:((System.Collections.IEnumerable)info.GetType().GetField(kind)!.GetValue(info)!).Cast<object>().ToArray();
    }
    static string HealthPatchOwner(object p)=>(string)p.GetType().GetField("owner")!.GetValue(p)!;
    static MethodInfo HealthPatchMethod(object p)=>(MethodInfo)p.GetType().GetProperty("PatchMethod")!.GetValue(p)!;
    static void DiagnoseHealth(HealthScope scope,Exception primary,World world)
    {
        // Diagnostics run before the exact token and caller hooks unwind. They never replace the primary exception.
        try {
            Console.Error.WriteLine($"SOURCE HEALTH FAILURE active={ReferenceEquals(ActiveHealthScope,scope)}; actual guarded entries={scope.Entries.Count}; primary={primary}");
            foreach(var group in scope.Entries.GroupBy(e=>(e.Tracker,e.Hediff)))
                Console.Error.WriteLine($"SOURCE HEALTH ENTRIES tracker={RuntimeHelpers.GetHashCode(group.Key.Tracker)}; hediff={RuntimeHelpers.GetHashCode(group.Key.Hediff)}; def={group.Key.Hediff?.def?.defName}; count={group.Count()}; damage={string.Join(",",group.Select(e=>e.Damage?.ToString()??"null"))}");
            foreach(var kind in new[]{"Prefixes","Postfixes","Transpilers","Finalizers"}) {
                var patches=HealthPatches(kind);var array=Array.CreateInstance(HealthHarmonyType.Assembly.GetType("HarmonyLib.Patch")!,patches.Length);
                for(int i=0;i<patches.Length;i++)array.SetValue(patches[i],i);
                var ordered=(IEnumerable<MethodInfo>)HealthHarmonyType.Assembly.GetType("HarmonyLib.PatchProcessor")!.GetMethod("GetSortedPatchMethods",[typeof(MethodBase),array.GetType()])!.Invoke(null,[HealthBoundary,array])!;
                foreach(var method in ordered)Console.Error.WriteLine($"SOURCE HEALTH PATCH {kind}: {method.DeclaringType!.FullName}.{method.Name}; owners={string.Join(",",patches.Where(p=>HealthPatchMethod(p)==method).Select(HealthPatchOwner))}");
            }
        } catch(Exception diagnostic) { try { Console.Error.WriteLine("Source-health diagnostics failed: "+diagnostic); } catch { } }
        // Optional live-world context must never prevent recorded entries or ordered owner evidence.
        try {
            if(world.State is { } state && Get(state,"Source") is Hediff source)
                Console.Error.WriteLine($"SOURCE HEALTH SOURCE tracker={RuntimeHelpers.GetHashCode(world.Pawn.health)}; hediff={RuntimeHelpers.GetHashCode(source)}; def={source.def?.defName}; exact-entry delta={scope.Count(world.Pawn.health,source)}; attached={world.Pawn.health.hediffSet.hediffs.Contains(source)}");
            if(world.Pawn.Map?.mapPawns is { } mapPawns)
                foreach(var pawn in mapPawns.AllPawnsSpawned)
                    foreach(var recipient in pawn.health.hediffSet.hediffs.Where(h=>h.def?.defName=="TM_ReforgeInnerFireRecipientV1"))
                        Console.Error.WriteLine($"SOURCE HEALTH RECIPIENT tracker={RuntimeHelpers.GetHashCode(pawn.health)}; hediff={RuntimeHelpers.GetHashCode(recipient)}; exact-entry delta={scope.Count(pawn.health,recipient)}; attached=True");
        } catch(Exception diagnostic) { try { Console.Error.WriteLine("Source-health optional world context failed: "+diagnostic); } catch { } }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void KeepNative() { }
    static bool True(ref bool __result) { __result = true; return false; }
    static bool False(ref bool __result) { __result = false; return false; }
    public sealed class FixturePsychicWorker : StatWorker { public override float GetValueUnfinalized(StatRequest req, bool applyPostProcess = true) => stat.defaultBaseValue; }
    static void Recover(Exception exception) => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception).Throw();
    static void Paying() => OnPayment?.Invoke();
    static void Candidate() => BeforeCandidate?.Invoke();
    static void Debiting() => BeforeDebit?.Invoke();
    static void Debited(bool __result) { if (__result) AfterDebit?.Invoke(); }
    sealed class Hooks : IDisposable
    {
        readonly FleshStatTests.ProductionPatches removal = new();
        readonly Type ht = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object h;
        readonly string id = "innerfire.source." + Guid.NewGuid();
        public Hooks()
        {
            h = Activator.CreateInstance(ht,id)!;
            if (typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.InnerFireSourceRemovalPatch") is { } removalPatch) removal.Add(removalPatch);
            Patch(typeof(HediffSet).GetMethod("DirtyCache")!,nameof(Quiet)); // graphics/capacity notifications unavailable headless
            // Refresh these caller detours too: tiered native callers can otherwise retain an inlined DirtyCache body across test scopes.
            Patch(typeof(HediffSet).GetMethod("AddDirect")!,nameof(KeepNative));
            Patch(typeof(Pawn_HealthTracker).GetMethod("AddHediff",[typeof(Hediff),typeof(BodyPartRecord),typeof(DamageInfo?),typeof(DamageWorker.DamageResult)])!,nameof(KeepNative));
            Patch(typeof(Pawn_HealthTracker).GetMethod("RemoveHediff")!,nameof(KeepNative));
            Patch(typeof(JobUtility).GetMethod("TryStartErrorRecoverJob")!,nameof(Recover));
            Patch(T("NativeManaPayment").GetMethod("TryPrepareFor",F)!,nameof(Paying));
            Patch(T("NativeManaPayment").GetMethod("TryDebit",F)!,nameof(Debiting));
            Patch(T("NativeManaPayment").GetMethod("TryDebit",F)!,nameof(Debited),true);
            Patch(typeof(Hediff).GetMethod("PostAdd")!,nameof(Added),true);
            Patch(typeof(Hediff).GetMethod("PostRemoved")!,nameof(Removed),true);
            Patch(typeof(Hediff).GetMethod("PreRemoved")!,nameof(Removing));
            Patch(typeof(CompAbilityUserMagic).GetProperty("IsMagicUser")!.GetMethod!,nameof(True));
            Patch(typeof(TM_Calc).GetMethod("IsCrossClass")!,nameof(False));
            if (typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.InnerFireUpkeep") is { } t) {
                Patch(t.GetMethod("Project",F)!,nameof(Projecting));
                Patch(t.GetMethod("PreparePair",F)!,nameof(Assigning));
                Patch(t.GetMethod("CommitPair",F)!,nameof(Assigned),true);
                Patch(t.GetMethod("Complete",F)!,nameof(Completing));
                Patch(t.GetMethod("CandidateReady",F)!,nameof(Candidate));
            }
        }
        void Patch(MethodBase m,string n,bool after=false) { var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeInnerFireSourceTests).GetMethod(n,F)!);ht.GetMethod("Patch")!.Invoke(h,[m,after?null:hm,after?hm:null,null,null]); }
        public void Dispose() { removal.Dispose(); ht.GetMethod("UnpatchAll")!.Invoke(h,[id]); BeforeProjection=BeforeAssignment=AfterAssignment=AtCompletion=OnSetup=OnDisplay=OnRemove=OnPayment=BeforeCandidate=BeforeDebit=AfterDebit=BeforeRemove=null; }
    }
    public sealed class World
    {
        public readonly ReforgePaidFireboltTests.World W;
        public Pawn Pawn => W.Pawn;
        public Need_Mana Mana => W.Mana;
        public CompAbilityUserMagic Comp => Pawn.GetComp<CompAbilityUserMagic>();
        public object Archive => W.Archive;
        public object? State => Get(Archive,"InnerFireSource");
        public JobDriver Driver => Pawn.jobs.curDriver;
        public readonly TorannMagic.TMDefs.DefModExtension_TraitEnchantments Inputs = new();
        public World(ReforgeFireboltTests.World w, RuntimeFixture f, bool reuseDefinitions = false)
        {
            W=new(w,f);
            Pawn.def.race.intelligence=Intelligence.Humanlike;
            Set(Pawn,"factionInt",new Faction { def = new FactionDef { defName="InnerFirePlayer",isPlayer=true } });
            Set(Pawn.Faction,"relations",new List<FactionRelation>{new(){other=W.Target.Faction,kind=FactionRelationKind.Hostile}});
            Set(W.Target.Faction,"relations",new List<FactionRelation>{new(){other=Pawn.Faction,kind=FactionRelationKind.Hostile}});
            Pawn.story=new Pawn_StoryTracker(Pawn); Pawn.story.traits=new TraitSet(Pawn);
            Pawn.apparel=new Pawn_ApparelTracker(Pawn);
            var trait=new TraitDef { defName="SourceInputs",degreeDatas=[new TraitDegreeData()],modExtensions=[Inputs] };
            Pawn.story.traits.allTraits.Add(new Trait(trait));
            _ = Comp.MagicData.MagicPowersCustom;
            Set(Comp.MagicData,"allMagicPowersList",new List<MagicPower> { new MagicPower { TMabilityDefs=[] } });
            Set(Comp.MagicData,"allMagicPowersWithSkillsList",new List<MagicPower> { new MagicPower { TMabilityDefs=[] } });
            if (reuseDefinitions) return;
            foreach(var name in new[]{"maxEnergy","energyRegen","coolDown","xpGain","energyCost","dmgResistance","dmgBonus","arcalleumCooldown","arcaneSpectre","phantomShift"})
                DefDatabase<HediffDef>.Add(new HediffDef { defName="TM_HediffEnchantment_"+name,hediffClass=typeof(Hediff),initialSeverity=.5f,maxSeverity=1 });
            foreach(var kind in new[]{"Job","Hediff"}) {
                var xml=new XmlDocument();xml.Load(Path.Combine(f.Repository,kind=="Job"?"v1.7/Defs/JobDefs/TM_ReforgeInnerFire.xml":"v1.7/Defs/HediffDefs/Hediffs_Reforge_InnerFireSource.xml"));
                if(kind=="Job")DefDatabase<JobDef>.Add(DirectXmlToObject.ObjectFromXml<JobDef>(xml.SelectSingleNode("Defs/JobDef")!,false));
                else DefDatabase<HediffDef>.Add(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.SelectSingleNode("Defs/HediffDef")!,false));
            }
            var fireball=new XmlDocument();fireball.Load(Path.Combine(f.Repository,"v1.7/Defs/JobDefs/TM_ReforgeFireball.xml"));DefDatabase<JobDef>.Add(DirectXmlToObject.ObjectFromXml<JobDef>(fireball.SelectSingleNode("Defs/JobDef")!,false));
            var damage=new DamageDef{defName="TM_ReforgeFireballDamage",workerClass=T("DamageWorker_Fireball"),isExplosive=true};DefDatabase<DamageDef>.Add(damage);
            var projectile=Blank<ThingDef>();projectile.defName="TM_ReforgeFireballProjectile";projectile.thingClass=T("Projectile_Fireball");projectile.category=ThingCategory.Projectile;projectile.size=new(1,1);projectile.comps=[];projectile.projectile=new(){damageDef=damage,speed=20};DefDatabase<ThingDef>.Add(projectile);
        }
        public bool Begin(long g=1) => (bool)Call("InnerFireSourceCast","Begin",Pawn,g,W.W.Registry,"Reforge",W.W.Selectors)!;
        public void Off() => Call("InnerFireSourceCast","Off",Pawn);
        public bool Installed => (bool)Call("InnerFireUpkeep","Installed",Pawn)!;
        public void Tick(int n) { Set(Find.TickManager,"ticksGameInt",n);Driver?.DriverTick(); }
        public void Prepare()
        {
            Check.Equal(true,Begin(),"trusted begin");
            foreach(var toil in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(Driver)!) { toil.preTickActions?.Clear();toil.preTickIntervalActions?.Clear(); }
            for(int n=101;n<=399;n++)Tick(n);
        }
        public void Activate() { Prepare(); Tick(400);Check.Equal(true,Installed,"normally completed native upkeep"); }
    }
    internal static void Run(RuntimeFixture f,Action<World> action)
    {
        using var healthScope=new HealthScope();
        var psychic=StatDefOf.PsychicSensitivity; StatDefOf.PsychicSensitivity=new StatDef { defName="FixturePsychic", defaultBaseValue=1f, minValue=0f, maxValue=10f, workerClass=typeof(FixturePsychicWorker) };
        var hediffs=DefDatabase<HediffDef>.AllDefsListForReading.ToArray();var jobs=DefDatabase<JobDef>.AllDefsListForReading.ToArray();var needs=DefDatabase<NeedDef>.AllDefsListForReading.ToArray();
        try { ReforgeFireboltTests.Run(w => {
            using var jobHooks=(IDisposable)Activator.CreateInstance(typeof(ReforgePaidFireboltTests).GetNestedType("Hooks",F)!,true)!;
            using var hooks=new Hooks();NativePasses=0;
            var world=new World(w,f);
            try { action(world); } catch(Exception primary) { DiagnoseHealth(healthScope,primary,world);throw; }
        }); }
        finally { StatDefOf.PsychicSensitivity=psychic; DefDatabase<HediffDef>.Clear();foreach(var d in hediffs)DefDatabase<HediffDef>.Add(d);DefDatabase<JobDef>.Clear();foreach(var d in jobs)DefDatabase<JobDef>.Add(d);DefDatabase<NeedDef>.Clear();foreach(var d in needs)DefDatabase<NeedDef>.Add(d); }
    }
    public sealed class Envelope : IExposable
    {
        readonly World w;
        Job? job; JobDriver? driver; Hediff? source;
        public Envelope(World world) { w=world;job=w.Pawn.CurJob;driver=w.Driver;source=w.State==null?null:(Hediff?)Get(w.State,"Source"); }
        public void ExposeData()
        {
            Call("PawnCareerRepository","Expose",w.Pawn);
            Scribe_Deep.Look(ref job,"job");Scribe_Deep.Look(ref driver,"driver");Scribe_Deep.Look(ref source,"source");
            if(Scribe.mode==LoadSaveMode.LoadingVars) {
                Set(w.Pawn.jobs,"curJob",job!);Set(w.Pawn.jobs,"curDriver",driver!);if(driver!=null){driver.pawn=w.Pawn;driver.job=job!;}
                w.Pawn.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName=="TM_ReforgeInnerFireSourceV1");if(source!=null){source.pawn=w.Pawn;w.Pawn.health.hediffSet.hediffs.Add(source);}
            }
        }
        public Hediff? Source => source;
    }
    static string Save(RuntimeFixture f,World w)
    {
        string p=Path.Combine(f.WorkingDirectory,"source-save.xml");var e=new Envelope(w);
        try {Scribe.saver.InitSaving(p,"root");Scribe_Deep.Look(ref e,"data",w);foreach(var x in new ILoadReferenceable[]{w.Pawn,w.W.W.W.Map})Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(x,x.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}
        finally{Scribe.ForceStop();}return File.ReadAllText(p);
    }
    static void Load(RuntimeFixture f,World w,string xml,bool provisional=false)
    {
        string p=Path.Combine(f.WorkingDirectory,"source-load.xml");File.WriteAllText(p,xml);Envelope? e=null;int now=Find.TickManager.TicksGame;
        try {
            Scribe.loader.InitLoading(p);if(provisional)Set(Find.TickManager,"ticksGameInt",0);Scribe_Deep.Look(ref e,"data",w);
            Check.Equal(false,w.Installed,"LoadingVars cannot trust unresolved reference evidence");
            var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;
            foreach(var x in new ILoadReferenceable?[]{w.Pawn,w.W.W.W.Map})if(x!=null)dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[x]);
            Set(Find.TickManager,"ticksGameInt",now);Scribe.loader.FinalizeLoading();
            if(w.Driver!=null)foreach(var toil in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(w.Driver)!) {toil.preTickActions?.Clear();toil.preTickIntervalActions?.Clear();}
        }finally{Scribe.ForceStop();}
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeInnerFireSource.DefinitionContract", f => {
            var defs = Directory.EnumerateFiles(Path.Combine(f.Repository,"v1.7/Defs/JobDefs"),"*.xml").SelectMany(p => {var d = new XmlDocument();d.Load(p);return d.SelectNodes("Defs/JobDef")!.Cast<XmlNode>();});
            var node = defs.SingleOrDefault(n => n["defName"]?.InnerText == "TM_ReforgeInnerFire");
            Check.NotNull(node,"native self preparation job is registered");
            var def = DirectXmlToObject.ObjectFromXml<JobDef>(node!,false);
            Check.Same(T("JobDriver_CastInnerFire"),def.driverClass,"concrete source driver");
            Check.Equal(false,def.suspendable,"interruption is terminal");
            foreach(string lang in new[]{"English","Russian","Ukrainian","ChineseSimplified","Spanish","Portuguese","PortugueseBrazilian"}) {
                var xml=new XmlDocument();xml.Load(Path.Combine(f.Repository,"Languages",lang,"DefInjected/HediffDef/TM_ReforgeInnerFire.xml"));
                Check.Equal(false,string.IsNullOrWhiteSpace(xml.SelectSingleNode("LanguageData/TM_ReforgeInnerFireSourceV1.description")!.InnerText),"localized source cost/state");
                xml.Load(Path.Combine(f.Repository,"Languages",lang,"DefInjected/JobDef/TM_ReforgeInnerFire.xml"));Check.Equal(false,string.IsNullOrWhiteSpace(xml.SelectSingleNode("LanguageData/TM_ReforgeInnerFire.reportString")!.InnerText),"localized preparation");
            }
        });
        foreach(bool admission in new[]{false,true}) yield return new("ReforgeInnerFireSource.Native300."+admission,f=>Run(f,w=>{
            Check.Equal(true,w.Begin(),"begin");var d=w.Driver;
            foreach(var toil in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(d)!) { toil.preTickActions?.Clear();toil.preTickIntervalActions?.Clear(); }
            for(int n=admission?100:101;n<=399;n++)w.Tick(n);
            Check.Equal(false,w.Installed,"no early stamp");Check.Equal(1f,w.Comp.maxMP,"no early capacity deduction");Check.Equal(0,NativePasses,"no preparation recomputation");
            w.Tick(400);Check.Equal(true,w.Installed,"elapsed300 activates");Check.Equal(.6f,w.Comp.maxMP,"native capacity");Check.Equal(.7f,w.Comp.mpRegenRate,"native regeneration");Check.Equal(1f,w.Mana.CurLevel,"never debit amount");Check.Equal(1,NativePasses,"one pass");Check.Equal(1000,(int)Get(w.State!,"CooldownUntil")!,"600 after acceptance");
            w.Off();Check.Equal(1f,w.Comp.maxMP,"release capacity");Check.Equal(1f,w.Comp.mpRegenRate,"release regeneration");Check.Equal(1f,w.Mana.CurLevel,"off never refunds");Check.Equal(false,w.Begin(2),"cooldown retained");Set(Find.TickManager,"ticksGameInt",1000);Check.Equal(true,w.Begin(2),"exact cooldown boundary");
        }));
        foreach(var input in new[]{(0f,0f,.6f,.7f),(1f,1f,1.6f,1.7f),(4f,0f,4.6f,.7f),(4.2f,0f,4.7999997f,.7f),(4.5f,0f,5f,.7f)})
            yield return new("ReforgeInnerFireSource.Raw."+input.Item1+"."+input.Item2,f=>Run(f,w=>{
                w.Inputs.maxMP=input.Item1;w.Inputs.mpRegenRate=input.Item2;w.Activate();Check.Equal(input.Item3,w.Comp.maxMP,"raw projection uses native association");Check.Equal(input.Item4,w.Comp.mpRegenRate,"raw regen");
                for(int n=0;n<3;n++)w.Comp.ResolveEnchantments();Check.Equal(input.Item3,w.Comp.maxMP,"refresh never accumulates");Check.Equal(4,NativePasses,"one native pass per refresh");w.Off();Check.Equal(Math.Min(5f,1f+input.Item1),w.Comp.maxMP,"captured clamp baseline");Check.Equal(1f+input.Item2,w.Comp.mpRegenRate,"captured regen baseline");
            }));
        foreach(string fault in new[]{"before","beforeAssignment","after","display","completion"}) foreach(bool old in new[]{false,true})
            yield return new("ReforgeInnerFireSource.Fault."+fault+"."+old,f=>Run(f,w=>{
                if(old)w.Activate();else w.Prepare();
                Action failure=()=>throw new InvalidOperationException("original-native-fault");
                if(fault=="before")BeforeProjection=failure;if(fault=="beforeAssignment")BeforeAssignment=failure;if(fault=="after")AfterAssignment=failure;if(fault=="display"){w.Pawn.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName.StartsWith("TM_HediffEnchantment_"));OnDisplay=failure;}if(fault=="completion")AtCompletion=failure;
                try { if(old)w.Comp.ResolveEnchantments();else w.Tick(400);throw new Exception("fault expected"); } catch(Exception e) when(e.Message=="original-native-fault") { }
                Check.Equal(false,w.Installed,"fault cannot stamp");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"generation permanently retired");Check.Equal(1f,w.Comp.maxMP,"release owned capacity");Check.Equal(1f,w.Comp.mpRegenRate,"release owned regen");Check.Equal(1f,w.Mana.CurLevel,"never rollback native amount");
            }));
        foreach(string moment in new[]{"before","after","display"}) yield return new("ReforgeInnerFireSource.Reentry."+moment,f=>Run(f,w=>{
            w.Activate();bool nested=false;Action callback=()=>{if(nested)return;nested=true;Check.Equal(false,w.Installed,"callbacks see no stamp");w.Comp.ResolveEnchantments();Check.Equal(false,w.Begin(2),"new generation blocked until unwind");};
            if(moment=="before")BeforeProjection=callback;if(moment=="after")AfterAssignment=callback;if(moment=="display"){w.Pawn.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName.StartsWith("TM_HediffEnchantment_"));OnDisplay=callback;}
            w.Comp.ResolveEnchantments();Check.Equal(false,w.Installed,"nested pass poisons ancestor");Check.Equal(1f,w.Comp.maxMP,"nested native zero-owned value retained");Check.Equal(1f,w.Comp.mpRegenRate,"nested zero-owned regeneration");Check.Equal(3,NativePasses,"nested work executes once");
        }));
        foreach(string reason in new[]{"zero","overcharge","negative","nan","infinity","lowCapacity","noRegen","young","floatBoundary"})
            yield return new("ReforgeInnerFireSource.Budget."+reason,f=>Run(f,w=>{
                switch(reason) {
                    case "zero": w.Mana.CurLevel=0;break;
                    case "overcharge": w.Mana.CurLevel=1.3f;break;
                    case "negative":Set(w.Mana,"curLevelInt",-.1f);break;
                    case "nan":Set(w.Mana,"curLevelInt",float.NaN);break;
                    case "infinity":Set(w.Mana,"curLevelInt",float.PositiveInfinity);break;
                    case "lowCapacity":w.Inputs.maxMP=-.7f;w.Mana.CurLevel=0;break;
                    case "noRegen":w.Inputs.mpRegenRate=-.7f;break;
                    case "young":Set(w.Pawn.ageTracker,"ageBiologicalTicksInt",1L*3600000);break;
                    case "floatBoundary":w.Mana.CurLevel=1.2000002f;break;
                }
                float amount=w.Mana.CurLevel;w.Prepare();w.Tick(400);
                Check.Equal(reason=="zero",w.Installed,"pure budget admission");Check.Equal(amount,w.Mana.CurLevel,"amount never written even on refusal");
                if(reason!="zero") {Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"failed generation terminal");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")!,"fault has no cooldown");}
            }));
        foreach(string reason in new[]{"move","down","dead","despawn","stun","posture","need","comp","authority","off"})
            yield return new("ReforgeInnerFireSource.Cancel."+reason,f=>Run(f,w=>{
                w.Prepare();
                switch(reason) {
                    case "move":Set(w.Pawn,"positionInt",new IntVec3(6,0,6));break;
                    case "down":Set(w.Pawn.health,"healthState",PawnHealthState.Down);break;
                    case "dead":Set(w.Pawn.health,"healthState",PawnHealthState.Dead);break;
                    case "despawn":Set(w.Pawn,"mapIndexOrState",(sbyte)-1);break;
                    case "stun":Set(w.Pawn.stances.stunner,"stunTicksLeft",5);break;
                    case "posture":Set(w.Pawn.jobs,"posture",PawnPosture.LayingOnGroundNormal);break;
                    case "need":w.Pawn.needs.AllNeeds.Clear();break;
                    case "comp":Set(w.Pawn,"comps",new List<ThingComp>());break;
                    case "authority":w.Archive.GetType().GetMethod("Reject",F)!.Invoke(w.Archive,null);break;
                    case "off":w.Off();break;
                }
                w.Tick(400);Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"interruption retires");Check.Equal(0,NativePasses,"unpaid interruption cannot resolve");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")!,"unpaid interruption no cooldown");
            }));
        yield return new("ReforgeInnerFireSource.ActiveSleepingAndLoss",f=>Run(f,w=>{
            w.Activate();Set(w.Pawn.jobs,"posture",PawnPosture.LayingOnGroundNormal);w.Comp.ResolveEnchantments();Check.Equal(true,w.Installed,"sleep is supported while active");
            var old=w.Comp;Set(w.Pawn,"comps",new List<ThingComp>{new CompAbilityUserMagic{parent=w.Pawn,maxMP=3,mpRegenRate=4}});
            Check.Equal(false,w.Installed,"replacement comp immediately denies stamp");((Hediff)Get(w.State!,"Source")!).TickInterval(1);Check.Equal(1f,old.maxMP,"retained old-comp lease released");Check.Equal(3f,w.Comp.maxMP,"old lease never transfers");
        }));
        foreach(string moment in new[]{"setup","after","display","completion","cleanup"}) yield return new("ReforgeInnerFireSource.Guard."+moment,f=>Run(f,w=>{
            w.Prepare();int probes=0;
            Action probe=()=>{probes++;Check.Equal(false,w.W.Begin(),"same-pawn Firebolt begin excluded");Check.Equal(false,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"borrower/cleanup cannot release guard");};
            if(moment=="setup")OnSetup=probe;if(moment=="after")AfterAssignment=probe;if(moment=="display")OnDisplay=probe;if(moment=="completion")AtCompletion=probe;
            if(moment=="cleanup"){OnRemove=probe;AfterAssignment=()=>throw new InvalidOperationException("guardfault");}
            try{w.Tick(400);}catch(Exception e)when(e.Message=="guardfault"){}
            Check.Equal(true,probes>0,"callback reached");Check.Equal(1f,w.Mana.CurLevel,"refused paid callback cannot debit");Check.Equal(true,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"real holder exits after safety");Call("PaidCastDispatch","Exit",w.Pawn);
        }));
        yield return new("ReforgeInnerFireSource.ConflictPreservesOtherGuard",f=>Run(f,w=>{
            w.Activate();Check.Equal(true,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"independent paid scope owns guard");
            try{w.Comp.ResolveEnchantments();Check.Equal(false,w.Installed,"conflict permanently revokes");Check.Equal(1f,w.Comp.maxMP,"one zero-owned native pass");Check.Equal(false,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"conflicting refresh never Exit");w.Off();Check.Equal(false,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"off cannot Exit another holder");}
            finally{Call("PaidCastDispatch","Exit",w.Pawn);}
            Check.Equal(true,w.W.Begin(),"subsequent unrelated legitimate cast accepted");
        }));
        yield return new("ReforgeInnerFireSource.UnarmedSetupAndOneUse",f=>Run(f,w=>{
            OnSetup=()=>{w.Comp.ResolveEnchantments();Check.Equal(1f,w.Comp.maxMP,"setup cannot borrow or contribute");Check.Equal(false,w.Installed,"setup cannot publish");};
            w.Activate();Check.Equal(2,NativePasses,"one setup callback and one designated native pass");
            w.Off();Check.Equal(false,w.Installed,"spent arm cannot revive retired state");
        }));
        yield return new("ReforgeInnerFireSource.ForeignWritesPreserved",f=>Run(f,w=>{
            w.Prepare();AfterAssignment=()=>{w.Comp.maxMP=2.25f;w.Mana.CurLevel=.25f;};w.Tick(400);
            Check.Equal(false,w.Installed,"foreign max prevents stamp");Check.Equal(2.25f,w.Comp.maxMP,"foreign field not overwritten");Check.Equal(1f,w.Comp.mpRegenRate,"matching independent field released");Check.Equal(.25f,w.Mana.CurLevel,"intentional foreign mana change never refunded");
        }));
        yield return new("ReforgeInnerFireSource.LoadMissingRuntimeCancels",f=>Run(f,w=>{
            w.Activate();Call("InnerFireUpkeep","Forget",w.Pawn);Check.Equal(false,w.Installed,"saved values cannot manufacture a stamp");
            ((Hediff)Get(w.State!,"Source")!).TickInterval(1);Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"unavailable trusted bootstrap cancels on next lifecycle observation");Check.Equal(.6f,w.Comp.maxMP,"no guessed postload refund");
        }));
        yield return new("ReforgeInnerFireSource.StaleCompletionCannotOffActive",f=>Run(f,w=>{
            w.Prepare();var old=w.Driver;w.Tick(400);Check.Equal(true,w.Installed,"active initially");
            Check.Equal(false,(bool)Call("InnerFireSourceCast","Complete",old)!,"stale job refused");Check.Equal(true,w.Installed,"stale completion cannot revoke accepted generation");
        }));
        yield return new("ReforgeInnerFireSource.StaleRebindCannotOffActive",f=>Run(f,w=>{
            w.Activate();Check.Equal(false,(bool)Call("InnerFireSourceCast","RebindActive",w.Pawn,2L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"stale rebind refused");Check.Equal(true,w.Installed,"rebind must address exact generation");
        }));
        yield return new("ReforgeInnerFireSource.ScribeActiveRebind",f=>Run(f,w=>{
            Check.Equal(false,Save(f,w).Contains("innerFireSource"),"old absent slot remains absent");w.Activate();var xml=Save(f,w);Load(f,w,xml,true);
            Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"real crossrefs validated at PostLoadInit");Check.Equal(false,w.Installed,"loaded saved coefficient grants nothing");Check.Equal(.6f,w.Comp.maxMP,"load never guessed refund");
            Check.Equal(true,(bool)Call("InnerFireSourceCast","RebindActive",w.Pawn,1L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"explicit trusted native recomputation");
            Check.Equal(true,w.Installed,"one real recomputation restores evidence");Check.Equal(1000,(int)Get(w.State!,"CooldownUntil")!,"rebind preserves cooldown");Check.Equal(.6f,w.Comp.maxMP,"no repeated deduction");w.Off();Check.Equal(1f,w.Comp.maxMP,"new lease releases");
            Load(f,w,Save(f,w));Check.Equal(true,(bool)Get(w.Archive,"IsValid")!,"terminal state survives removed source");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"no revival");
        }));
        foreach(bool rebind in new[]{false,true})yield return new("ReforgeInnerFireSource.ScribePreparing."+rebind,f=>Run(f,w=>{
            Check.Equal(true,w.Begin(),"begin");w.Tick(101);Load(f,w,Save(f,w));
            if(rebind)Check.Equal(true,(bool)Call("InnerFireSourceCast","Rebind",w.Driver,1L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"trusted preparation rebind");
            for(int n=102;n<=400;n++)w.Tick(n);Check.Equal(rebind,w.Installed,"load without current evidence cancels unpaid");
        }));
        foreach(string bad in new[]{"missing","duplicate","null","nested","generationOverflow","schema","unknown","phase","clock","reference","class","marker","fieldAttribute","position","cooldown"})
            yield return new("ReforgeInnerFireSource.ScribeCorrupt."+bad,f=>Run(f,w=>{
                w.Activate();var d=new XmlDocument();d.LoadXml(Save(f,w));var node=d.SelectSingleNode("/root/data/TM_ReforgeCareer/innerFireSource")!;
                switch(bad) {
                    case "missing":node.ParentNode!.RemoveChild(node);break;
                    case "duplicate":node.ParentNode!.AppendChild(node.CloneNode(true));break;
                    case "null":node.RemoveAll();((XmlElement)node).SetAttribute("IsNull","True");break;
                    case "nested":node["generation"]!.InnerXml="<v>1</v>";break;
                    case "generationOverflow":node["generation"]!.InnerText="9223372036854775808";break;
                    case "schema":node["schema"]!.InnerText="99";break;
                    case "unknown":node.AppendChild(d.CreateElement("mana"));break;
                    case "phase":node["phase"]!.InnerText="9";break;
                    case "clock":node["startTick"]!.InnerText="2147483647";break;
                    case "reference":node["caster"]!.InnerText="null";break;
                    case "class":((XmlElement)node).SetAttribute("Class","Verse.Thing");break;
                    case "marker":node.ParentNode!["innerFireSourceCommitted"]!.InnerText="False";break;
                    case "fieldAttribute":((XmlElement)node["generation"]!).SetAttribute("foreign","True");break;
                    case "position":node["position"]!.InnerText="invalid";break;
                    case "cooldown":node["cooldownUntil"]!.InnerText="0";break;
                }
                Load(f,w,d.OuterXml);Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"malformed committed slot is permanent");Check.Equal(false,w.Begin(2),"cannot repair via new generation");Load(f,w,Save(f,w));Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"invalidity survives resave");
            }));
        foreach(string paid in new[]{"Firebreak","EmberWrit","Firebolt","Fireball"})yield return new("ReforgeInnerFireSource.ActualPaidCallback."+paid,f=>Run(f,w=>{
            w.Prepare();OnDisplay=()=>{
                var r=w.W.W.Registry;var s=w.W.W.Selectors;
                if(paid=="Firebreak")Check.Equal("Refused",Call("PaidFirebreakCast","TryExecute",w.Pawn,1L,new[]{w.Pawn.Position},r,"Reforge",s)!.ToString(),"no provisional-price cast");
                if(paid=="EmberWrit")Check.Equal("Refused",Call("PaidEmberWritCast","TryExecute",w.Pawn,1L,new[]{w.W.Target},r,"Reforge",s)!.ToString(),"no provisional-price cast");
                if(paid=="Firebolt")Check.Equal(false,w.W.Begin(),"no nested projectile preparation");
                if(paid=="Fireball")Check.Equal(false,(bool)Call("PaidFireballCast","Begin",w.Pawn,new LocalTargetInfo(w.W.Target),1L,1L,r,"Reforge",s)!,"no nested projectile preparation");
            };
            w.Tick(400);Check.Equal(true,w.Installed,"source accepted after refused callback");Check.Equal(1f,w.Mana.CurLevel,"no provisional debit");Check.Equal(null,Get(w.Archive,"FirebreakCast"),"no paid receipt");Check.Equal(null,Get(w.Archive,"EmberWritCast"),"no paid receipt");
        }));
        foreach(string paid in new[]{"Firebreak","EmberWrit","Firebolt","Fireball"})yield return new("ReforgeInnerFireSource.InversePaidCallback."+paid,f=>Run(f,w=>{
            w.Activate();
            foreach(string line in new[]{"ActiveA","ActiveB"})Check.Equal(true,(bool)w.W.W.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.W.W.Ledger,["InnerFire",line,false])!,"actual paid rank");
            bool called=false;OnPayment=()=>{if(called)return;called=true;w.Comp.ResolveEnchantments();Check.Equal(false,w.Installed,"conflict retires source");Check.Equal(false,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"source never exits paid caller's guard");};
            var r=w.W.W.Registry;var s=w.W.W.Selectors;
            if(paid=="Firebreak")Check.Equal("Success",Call("PaidFirebreakCast","TryExecute",w.Pawn,1L,new[]{w.Pawn.Position},r,"Reforge",s)!.ToString(),"actual paid coordinator");
            if(paid=="EmberWrit")Check.Equal("Success",Call("PaidEmberWritCast","TryExecute",w.Pawn,1L,new[]{w.W.Target},r,"Reforge",s)!.ToString(),"actual paid coordinator");
            if(paid=="Firebolt")Check.Equal(true,w.W.Begin(),"actual paid begin");
            if(paid=="Fireball")Check.Equal(true,(bool)Call("PaidFireballCast","Begin",w.Pawn,new LocalTargetInfo(w.W.Target),1L,1L,r,"Reforge",s)!,"actual paid begin");
            Check.Equal(true,called,"payment preparation callback reached");Check.Equal(2,NativePasses,"one zero-owned native conflict pass");Check.Equal(1f,w.Comp.maxMP,"source released before ordinary paid price");Check.Equal(paid=="Firebreak"?.8f:paid=="EmberWrit"?.75f:1f,w.Mana.CurLevel,"original paid semantics preserved");
        }));
        yield return new("ReforgeInnerFireSource.NestedEqualValueSupersedesLease",f=>Run(f,w=>{
            w.Activate();bool nested=false;AfterAssignment=()=>{if(nested)return;nested=true;w.Inputs.maxMP=-.4f;w.Inputs.mpRegenRate=-.3f;w.Comp.ResolveEnchantments();};
            w.Comp.ResolveEnchantments();Check.Equal(false,w.Installed,"reentry terminal");Check.Equal(.6f,w.Comp.maxMP,"new zero-owned numeric match is not old provenance");Check.Equal(.7f,w.Comp.mpRegenRate,"no rollback over nested revision");w.Off();Check.Equal(.6f,w.Comp.maxMP,"old lease cannot revive after equal native write");
        }));
        foreach(bool caught in new[]{false,true})yield return new("ReforgeInnerFireSource.NestedThrow."+caught,f=>Run(f,w=>{
            w.Activate();bool nested=false;AfterAssignment=()=>{if(nested)throw new InvalidOperationException("nested-native-fault");nested=true;if(caught){try{w.Comp.ResolveEnchantments();}catch(InvalidOperationException e)when(e.Message=="nested-native-fault") {}}else w.Comp.ResolveEnchantments();};
            try{w.Comp.ResolveEnchantments();Check.Equal(true,caught,"only caught nested fault returns");}catch(InvalidOperationException e)when(e.Message=="nested-native-fault"){Check.Equal(false,caught,"original fault preserved");}
            Check.Equal(false,w.Installed,"caught nested failure still poisons ancestor");Check.Equal(1f,w.Comp.maxMP,"nested zero-owned pair retained");
        }));
        yield return new("ReforgeInnerFireSource.SourceRemovalBeforeCallback",f=>Run(f,w=>{
            w.Activate();OnRemove=()=>{Check.Equal(false,w.Installed,"revoke before PostRemoved callbacks");Check.Equal(1f,w.Comp.maxMP,"release before callback");};
            w.Pawn.health.RemoveHediff((Hediff)Get(w.State!,"Source")!);Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"removed source terminal");w.Comp.ResolveEnchantments();Check.Equal(false,w.Installed,"cannot revive removed source");
        }));
        foreach(string transition in new[]{"Despawn","Destroy","Kill","Faction","Down"})yield return new("ReforgeInnerFireSource.LifecycleBoundary."+transition,f=>Run(f,w=>{
            w.Activate();using var patches=new FleshStatTests.ProductionPatches();patches.Add(T("InnerFireSource"+transition+"Patch"));
            var method=transition=="Down"?typeof(Pawn_HealthTracker).GetMethod("MakeDowned",F)!:typeof(Pawn).GetMethod(transition=="Despawn"?"DeSpawn":transition=="Faction"?"SetFaction":transition,F)!;
            using var skip=new TransitionBoundary(method);var args=method.GetParameters().Select(p=>p.HasDefaultValue?p.DefaultValue:p.ParameterType.IsValueType?Activator.CreateInstance(p.ParameterType):null).ToArray();method.Invoke(transition=="Down"?w.Pawn.health:w.Pawn,args);
            Check.Equal(false,w.Installed,"actual transition adapter eagerly revokes before native body");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"permanent lifecycle loss");Check.Equal(1f,w.Comp.maxMP,"retained exact comp released");
        }));
        yield return new("ReforgeInnerFireSource.NativeCantripsOnlyReducesClassic",f=>Run(f,w=>{
            var recall=TorannMagicDefOf.TM_Recall;
            try {TorannMagicDefOf.TM_Recall=Blank<TMAbilityDef>();TorannMagicDefOf.TM_Recall.defName="FixtureRecall";TorannMagicDefOf.TM_Recall.upkeepEnergyCost=.2f;TorannMagicDefOf.TM_Recall.upkeepRegenCost=.1f;Set(w.Comp,"recallSet",true);w.Comp.MagicData.MagicPowerSkill_Cantrips.Single(x=>x.label=="TM_Cantrips_eff").level=3;w.Mana.CurLevel=0;
                w.Activate();FleshStatTests.Near(.418f,w.Comp.maxMP,"Classic .182 then fixed .4 upkeep");FleshStatTests.Near(.609f,w.Comp.mpRegenRate,"Classic .091 then fixed .3 upkeep");w.Off();FleshStatTests.Near(.818f,w.Comp.maxMP,"release to this native baseline");FleshStatTests.Near(.909f,w.Comp.mpRegenRate,"release without reverse float addition");}
            finally{TorannMagicDefOf.TM_Recall=recall;}
        }));
        foreach(float raw in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})yield return new("ReforgeInnerFireSource.NonfiniteRaw."+raw,f=>Run(f,w=>{
            w.Inputs.maxMP=raw;w.Prepare();w.Tick(400);Check.Equal(false,w.Installed,"invalid raw cannot authorize owned upkeep");Check.Equal(1f,w.Mana.CurLevel,"invalid raw never changes mana");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")! ,"failed projection no cooldown");
        }));
        yield return new("ReforgeInnerFireSource.NativeAgeAdditionPreserved",f=>Run(f,w=>{
            Set(w.Pawn.ageTracker,"ageBiologicalTicksInt",(long)(12.5*3600000));w.Inputs.maxMP=-.65f;w.Mana.CurLevel=0;w.Activate();Check.Equal(0f,w.Comp.maxMP,"native lower clamp preserved");Check.Equal(true,w.Mana.MaxLevel>0,"native age12-13 addition preserved");
        }));
        yield return new("ReforgeInnerFireSource.ScribeInterruptedSetupRetires",f=>Run(f,w=>{
            string? snapshot=null;OnSetup=()=>snapshot=Save(f,w);w.Activate();OnSetup=null;Load(f,w,snapshot!);
            Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"unfinished activation stack cannot resume");var source=(Hediff)Get(w.State!,"Source")!;source.TickInterval(1);Check.Equal(false,w.Pawn.health.hediffSet.hediffs.Contains(source),"retired loaded source cleaned outside resolver enumeration");Check.Equal(false,w.Installed,"no loaded intent or lease");
        }));
        foreach(string paid in new[]{"Firebolt","Fireball"})yield return new("ReforgeInnerFireSource.RefusedProjectileCompleteCancels."+paid,f=>Run(f,w=>{
            w.Activate();bool begin=paid=="Firebolt"?w.W.Begin():(bool)Call("PaidFireballCast","Begin",w.Pawn,new LocalTargetInfo(w.W.Target),1L,1L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!;Check.Equal(true,begin,"real prepared projectile job");
            var driver=w.Driver;int probes=0;w.Pawn.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName.StartsWith("TM_HediffEnchantment_"));
            OnDisplay=()=>{probes++;Check.Equal(false,(bool)Call("Paid"+paid+"Cast","Complete",driver)!,"provisional owned refresh excludes complete");Check.Equal("Canceled",Get(Get(w.Archive,paid+"Preparation")!,"Status")!.ToString(),"documented refusal cancellation preserved");};
            w.Comp.ResolveEnchantments();Check.Equal(true,probes>0,"display callback reached");Check.Equal(true,w.Installed,"ordinary active refresh accepts after callback cancellation");Check.Equal(1f,w.Mana.CurLevel,"refused completion has no debit");Check.Equal(null,Get(w.Archive,paid+"Cast"),"no paid receipt");
        }));
        yield return new("ReforgeInnerFireSource.FinalJobRevalidation",f=>Run(f,w=>{
            w.Prepare();bool changed=false;OnDisplay=()=>{if(changed)return;changed=true;Set(w.Pawn.jobs,"curJob",JobMaker.MakeJob(w.Pawn.CurJob.def,w.Pawn));};
            var driver=w.Driver;Set(Find.TickManager,"ticksGameInt",400);Set(driver,"curToilIndex",1);driver.ticksLeftThisToil=0;Check.Equal(false,(bool)Call("InnerFireSourceCast","Complete",driver)!,"coordinator final context rejected");
            Check.Equal(true,changed,"display callback changes preparation context");Check.Equal(false,w.Installed,"completed native stamp alone cannot accept source");Check.Equal(1f,w.Comp.maxMP,"coordinator refusal releases provisional lease");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")!,"no cooldown after rejected final context");
        }));
        yield return new("ReforgeInnerFireSource.ReentryBeforeAssignmentSelectsZero",f=>Run(f,w=>{
            w.Activate();bool nested=false;BeforeAssignment=()=>{if(nested)return;nested=true;w.Comp.ResolveEnchantments();};AfterAssignment=()=>Check.Equal(1f,w.Comp.maxMP,"poisoned ancestor pending write selects zero-owned branch");
            w.Comp.ResolveEnchantments();Check.Equal(false,w.Installed,"no ancestor publication");Check.Equal(3,NativePasses,"native nested body retained");
        }));
        yield return new("ReforgeInnerFireSource.ScribeActiveFutureAcceptanceRefused",f=>Run(f,w=>{
            w.Activate();var xml=Save(f,w);Set(Find.TickManager,"ticksGameInt",200);Load(f,w,xml);Check.Equal(false,(bool)Get(w.Archive,"IsValid")!,"active acceptance cannot be in the future at final load clock");
        }));
        yield return new("ReforgeInnerFireSource.DesignatedBorrowCannotBeReused",f=>Run(f,w=>{
            w.Prepare();BeforeCandidate=()=>w.Comp.ResolveEnchantments();w.Tick(400);Check.Equal(false,w.Installed,"second unsolicited pending pass has no activation token");Check.Equal(2,NativePasses,"both real native calls execute once");Check.Equal(1f,w.Comp.maxMP,"second zero-owned write supersedes provisional lease");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")!,"no acceptance from reused borrow");
        }));
        yield return new("ReforgeInnerFireSource.DeeperReentry",f=>Run(f,w=>{
            w.Activate();int entries=0;AfterAssignment=()=>{entries++;if(entries<3)w.Comp.ResolveEnchantments();};w.Comp.ResolveEnchantments();Check.Equal(3,entries,"native recursive bodies all run");Check.Equal(4,NativePasses,"one initial and three recursive passes");Check.Equal(false,w.Installed,"all ancestors remain poisoned");Check.Equal(1f,w.Comp.maxMP,"no stale ancestor lease");
        }));
        yield return new("ReforgeInnerFireSource.OtherCompAndPawnIndependent",f=>Run(f,w=>{
            w.Activate();var other=w.W.W.W.Pawn(7,w.Pawn.Faction,new(9,0,9));other.story=new Pawn_StoryTracker(other);other.story.traits=new TraitSet(other);other.apparel=new Pawn_ApparelTracker(other);
            var comp=new CompAbilityUserMagic{parent=other};Set(comp,"magicData",new MagicData());Set(other,"comps",new List<ThingComp>{comp});bool entered=false;
            AfterAssignment=()=>{if(entered)return;entered=true;Check.Equal(true,(bool)Call("PaidCastDispatch","TryEnter",other)!,"other pawn guard independent");try{comp.ResolveEnchantments();}finally{Call("PaidCastDispatch","Exit",other);}};
            w.Comp.ResolveEnchantments();Check.Equal(true,w.Installed,"different comp recursion cannot poison source");Check.Equal(3,NativePasses,"other comp native body executes");Check.Equal(1f,comp.maxMP,"ordinary comp unchanged");
        }));
        foreach(bool direct in new[]{false,true}) yield return new("ReforgeInnerFireSource.RevocationRefusesBeginUntilUnwind."+direct,f=>Run(f,w=>{
            w.Activate();Set(Find.TickManager,"ticksGameInt",1000);bool called=false,admitted=false;
            OnRemove=()=>{called=true;admitted=w.Begin(2);};
            if(direct)w.Pawn.health.RemoveHediff((Hediff)Get(w.State!,"Source")!);else w.Off();
            OnRemove=null;Check.Equal(true,called,"actual PostRemoved callback reached after cooldown");Check.Equal(false,admitted,"new source refused throughout revocation/removal callbacks");Check.Equal(true,w.Begin(2),"normal new source admitted after actual removal unwind");
        }));
        foreach(string moment in new[]{"setup","display"})yield return new("ReforgeInnerFireSource.ForeignSourceDefCallback."+moment,f=>Run(f,w=>{
            w.Prepare();var foreign=new HediffDef{defName="ForeignSourceDef",hediffClass=T("Hediff_InnerFireSource"),initialSeverity=1,maxSeverity=1};DefDatabase<HediffDef>.Add(foreign);
            Action change=()=>((Hediff)Get(w.State!,"Source")!).def=foreign;if(moment=="setup")OnSetup=change;else OnDisplay=change;
            w.Tick(400);Check.Equal(false,w.Installed,"actual attached source must retain exact registered inert Def");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"foreign source generation retired");Check.Equal(1f,w.Comp.maxMP,"owned lease released");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")!,"no accepted cooldown");Check.Equal(true,foreign.stages==null||foreign.stages.Count==0,"foreign Def left unchanged");
        }));
        foreach(string change in new[]{"foreign","stages","enchantment"})yield return new("ReforgeInnerFireSource.SourceDefLoadRebind."+change,f=>Run(f,w=>{
            w.Activate();var source=(Hediff)Get(w.State!,"Source")!;
            if(change=="foreign"){var foreign=new HediffDef{defName="ForeignLoadedSourceDef",hediffClass=T("Hediff_InnerFireSource"),initialSeverity=1,maxSeverity=1};DefDatabase<HediffDef>.Add(foreign);source.def=foreign;}
            if(change=="stages")source.def.stages=[new HediffStage{restFallFactor=.5f}];
            if(change=="enchantment")source.def.modExtensions=[new TorannMagic.TMDefs.DefModExtension_HediffEnchantments{stages=[]}];
            Load(f,w,Save(f,w));Check.Equal(false,(bool)Call("InnerFireSourceCast","RebindActive",w.Pawn,1L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"trusted bootstrap rejects changed actual/registered source contract");Check.Equal(false,w.Installed,"no loaded authority from invalid source Def");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"no revival");Check.Equal(.6f,w.Comp.maxMP,"no guessed refund without loaded lease");
        }));
        foreach(string paid in new[]{"Firebolt","Fireball"})foreach(bool after in new[]{false,true})yield return new("ReforgeInnerFireSource.ActualCompleteOffDebit."+paid+"."+after,f=>Run(f,w=>{
            using var ballHooks=paid=="Fireball"?(IDisposable)Activator.CreateInstance(typeof(ReforgePaidFireballTests).GetNestedType("Hooks",F)!,true)!:null;
            w.Activate();Check.Equal(true,paid=="Firebolt"?w.W.Begin():(bool)Call("PaidFireballCast","Begin",w.Pawn,new LocalTargetInfo(w.W.Target),1L,1L,w.W.W.Registry,"Reforge",w.W.W.Selectors)!,"actual paid preparation");
            var driver=w.Driver;int completion=paid=="Firebolt"?460:490;Set(Find.TickManager,"ticksGameInt",completion);Set(driver,"curToilIndex",1);driver.ticksLeftThisToil=0;bool called=false;
            Action callback=()=>{called=true;if(after)w.Comp.ResolveEnchantments();w.Off();Check.Equal(false,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"source refresh/off cannot exit Complete owner");Check.Equal(false,w.W.Begin(),"second paid Begin remains excluded until original Complete exits");};
            if(after)AfterDebit=callback;else BeforeDebit=callback;
            Check.Equal(after,(bool)Call("Paid"+paid+"Cast","Complete",driver)!,"before-debit exact mismatch refuses; post-debit native launch succeeds");
            Check.Equal(true,called,"actual TryDebit callback reached inside Complete");Check.Equal(false,w.Installed,"source retired immediately");Check.Equal(1f,w.Comp.maxMP,"owned upkeep released");FleshStatTests.Near(after?(paid=="Firebolt"?.91f:.7f):1f,w.Mana.CurLevel,"spent native amount preserved; no repricing or refund");
            var receipt=Get(w.Archive,paid+"Cast")!;Check.Equal(after?"Completed":"Faulted",Get(receipt,"Status")!.ToString(),"original paid receipt semantics");Check.Equal(paid=="Firebolt"?700:1690,(int)Get(receipt,"CooldownUntil")!,"original paid cooldown retained");Check.Equal(1000,(int)Get(w.State!,"CooldownUntil")!,"off preserves source cooldown");
            w.Off();FleshStatTests.Near(after?(paid=="Firebolt"?.91f:.7f):1f,w.Mana.CurLevel,"repeated off cannot refund debit");Check.Equal(true,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"real owner exits after Complete");Call("PaidCastDispatch","Exit",w.Pawn);
        }));
        foreach(bool replacement in new[]{false,true})yield return new("ReforgeInnerFireSource.FinalNeedMutation."+replacement,f=>Run(f,w=>{
            w.Prepare();Need_Mana? changed=null;bool called=false;OnDisplay=()=>{if(called)return;called=true;if(replacement){changed=Blank<Need_Mana>();Set(changed,"pawn",w.Pawn);changed.def=w.Mana.def;Set(changed,"curLevelInt",.25f);w.Pawn.needs.AllNeeds.Clear();w.Pawn.needs.AllNeeds.Add(changed);}else Set(w.Mana,"curLevelInt",1.3f);};
            w.Tick(400);Check.Equal(true,called,"native display callback reached");Check.Equal(false,w.Installed,"final Need identity/insolvency prevents acceptance");Check.Equal("Revoked",Get(w.State!,"Phase")!.ToString(),"no generation revival");Check.Equal(1f,w.Comp.maxMP,"candidate lease released");Check.Equal(0,(int)Get(w.State!,"CooldownUntil")!,"no acceptance cooldown");Check.Equal(replacement?1f:1.3f,w.Mana.CurLevel,"old/foreign amount never rolled back");if(changed!=null)Check.Equal(.25f,changed.CurLevel,"replacement Need's foreign amount preserved");
        }));
        yield return new("ReforgeInnerFireSource.PrimaryFailureSurvivesCleanupThrow",f=>Run(f,w=>{
            w.Prepare();AfterAssignment=()=>throw new InvalidOperationException("primary-native-failure");OnRemove=()=>throw new InvalidOperationException("secondary-cleanup-failure");
            try{w.Tick(400);throw new Exception("native failure expected");}catch(InvalidOperationException e)when(e.Message=="primary-native-failure"){}
            AfterAssignment=OnRemove=null;Check.Equal(false,w.Installed,"cleanup cannot restore source");Check.Equal(1f,w.Comp.maxMP,"release precedes throwing cleanup");Check.Equal(1f,w.Mana.CurLevel,"failure never writes mana");Check.Equal(false,(bool)Call("InnerFireUpkeep","Busy",w.Pawn)!,"removal/activation exclusion released after primary exception unwinds");Check.Equal(true,(bool)Call("PaidCastDispatch","TryEnter",w.Pawn)!,"original source operation releases its paid guard after cleanup throw");Call("PaidCastDispatch","Exit",w.Pawn);
        }));
        yield return new("ReforgeInnerFireSource.OffDuringPreRemovalIsIdempotent",f=>Run(f,w=>{
            w.Activate();int removed=0;bool entered=false;BeforeRemove=()=>{if(entered)return;entered=true;w.Off();};OnRemove=()=>removed++;w.Off();Check.Equal(1,removed,"nested Off must not structurally remove the same source twice");Check.Equal(false,w.Installed,"source remains retired");Check.Equal(1f,w.Comp.maxMP,"release remains idempotent");
        }));
        yield return new("ReforgeInnerFireSource.HealthGuardRegistration",f=>{
            var control=new HealthControl();control.Inactive();Initialize();Initialize();AssertHealthRegistered();
        });
        yield return new("ReforgeInnerFireSource.HealthGuardConstructorFailure",f=>{
            var control=new HealthControl();var psychic=StatDefOf.PsychicSensitivity;
            ReforgeFireboltTests.Run(_=>{
                try { Run(f,_=>throw new Exception("nested Firebolt construction should fail first"));throw new Exception("expected construction rejection"); }
                catch(InvalidOperationException failure) when(failure.Message=="Nested Firebolt fixture scopes are unsupported.") { }
                Check.Equal(null,ActiveHealthScope,"later fixture construction failure releases source-health scope");
                Check.Same(psychic,StatDefOf.PsychicSensitivity,"construction failure restores shared psychic definition");control.Inactive();
            });
            AssertHealthRegistered();control.Inactive();
        });
        foreach(bool absentMap in new[]{false,true}) yield return new("ReforgeInnerFireSource.HealthGuardDiagnostics."+(absentMap?"AbsentMap":"NoMapPawns"),f=>{
            var primary=new InvalidOperationException("intentional-source-diagnostics-"+(absentMap?"absent-map":"no-map-pawns"));
            var stderr=Console.Error;using var capture=new StringWriter();Exception? caught=null;string entries="";int total=0;
            var control=new HealthControl();
            try {
                Console.SetError(capture);
                try { Run(f,w=>{
                    Check.NotNull(w.Pawn.Map,"ordinary source starts on its fixture map");Check.Equal(null,w.Pawn.Map.mapPawns,"ordinary Source.Run has no mapPawns");
                    w.Activate();var source=(Hediff)Get(w.State!,"Source")!;w.Off();
                    var scope=Check.NotNull(ActiveHealthScope,"real source scope still active before body fault");
                    Check.Equal(2,scope.Count(w.Pawn.health,source),"record real native source Add/Remove entries before diagnostic fault");
                    entries=$"SOURCE HEALTH ENTRIES tracker={RuntimeHelpers.GetHashCode(w.Pawn.health)}; hediff={RuntimeHelpers.GetHashCode(source)}; def={source.def.defName}; count=2; damage=null,null";total=scope.Entries.Count;
                    if(absentMap) { Set(w.Pawn,"mapIndexOrState",(sbyte)-1);Check.Equal(null,w.Pawn.Map,"body fault has no current map"); }
                    throw primary;
                }); } catch(Exception failure) when(ReferenceEquals(failure,primary)) { caught=failure; }
            } finally {
                Console.SetError(stderr);File.WriteAllText(Path.Combine(f.WorkingDirectory,"source-health-diagnostics.stderr.log"),capture.ToString());
            }
            Check.Same(primary,caught,"missing optional world context preserves exact primary exception");
            Check.Equal(null,ActiveHealthScope,"diagnostic failure path restores inactive health scope");
            var output=capture.ToString();
            Check.Equal(true,output.Contains($"SOURCE HEALTH FAILURE active=True; actual guarded entries={total}; primary={primary.GetType().FullName}: {primary.Message}"),"real active-scope diagnostic retains primary and entry total");
            Check.Equal(true,output.Contains(entries),"real diagnostic retains exact recorded tracker/Hediff entries despite missing world context");
            Check.Equal(true,output.Contains("SOURCE HEALTH PATCH Prefixes: RWoM.RegressionTests.ReforgeInnerFireSourceTests.HealthQuiet; owners="+HealthOwner),"real diagnostic retains ordered stable owner/prefix evidence despite missing world context");
            Check.Equal(false,output.Contains("Source-health diagnostics failed:"),"missing optional map context is tolerated");
            Check.Equal(false,output.Contains("Source-health optional world context failed:"),"absent map/mapPawns does not cause an optional-context exception");
            Check.Equal(true,output.IndexOf(entries,StringComparison.Ordinal)<output.IndexOf("SOURCE HEALTH SOURCE",StringComparison.Ordinal)&&output.IndexOf("SOURCE HEALTH PATCH Prefixes",StringComparison.Ordinal)<output.IndexOf("SOURCE HEALTH SOURCE",StringComparison.Ordinal),"mandatory entry/owner evidence precedes optional live-source context");
            control.Inactive();AssertHealthRegistered();RuntimeLog.AssertClean();
        });
    }
    // CurStage is the first safe native-entry boundary in this dedicated minimal tracker.
    // Throwing here proves native entry, not a complete health evaluation.
    internal sealed class HealthControl
    {
        sealed class Sentinel : Hediff
        {
            internal readonly Exception Fault = new InvalidOperationException("source-health-native-CurStage-control");
            internal int Entries;
            public override HediffStage CurStage { get { Entries++; throw Fault; } }
        }
        readonly Pawn pawn = Blank<Pawn>();
        readonly Sentinel sentinel = new() { def = new HediffDef { defName="SourceHealthNativeControl",blocksSleeping=false } };
        internal HealthControl() { pawn.def=Blank<ThingDef>();pawn.def.race=new RaceProperties();pawn.health=new Pawn_HealthTracker(pawn);sentinel.pawn=pawn; }
        internal void Inactive()
        {
            int before=sentinel.Entries;long guardedBefore=healthEntries;Exception? caught=null;
            try { pawn.health.CheckForStateChange(null,sentinel); }
            catch(Exception failure) when(ReferenceEquals(failure,sentinel.Fault)) { caught=failure; }
            Check.Same(sentinel.Fault,caught,"inactive native CurStage throws the exact sentinel exception");
            Check.Equal(before+1,sentinel.Entries,"inactive native CurStage entered once");
            Check.Equal(guardedBefore,healthEntries,"inactive guard has no entry-counter effect");
        }
        internal void Active()
        {
            var scope=Check.NotNull(ActiveHealthScope,"source-health scope active");int before=sentinel.Entries;int entries=scope.Count(pawn.health,sentinel);
            pawn.health.CheckForStateChange(null,sentinel);
            Check.Equal(before,sentinel.Entries,"active same native control never enters CurStage");
            Check.Equal(entries+1,scope.Count(pawn.health,sentinel),"active control enters exact guarded tracker/hediff once");
        }
    }
    internal static void AssertHealthRegistered()
    {
        var prefixes=HealthPatches("Prefixes");var owned=prefixes.Where(p=>HealthPatchOwner(p)==HealthOwner).ToArray();
        Check.Equal(1,owned.Length,"one early stable source-health prefix");
        Check.Equal(nameof(HealthQuiet),HealthPatchMethod(owned.Single()).Name,"dedicated guarded prefix");
        Check.Equal(false,prefixes.Any(p=>HealthPatchOwner(p).StartsWith("innerfire.source.")&&HealthPatchOwner(p)!=HealthOwner),"per-case source owner no longer patches health boundary");
    }
    internal static void ObserveSourceHealth(Action setup,Action before,Action after) { OnSetup=setup;BeforeRemove=before;OnRemove=after; }
    internal static void AssertNestedHealthRejected(RuntimeFixture f)
    {
        var outer=Check.NotNull(ActiveHealthScope,"outer token");var psychic=StatDefOf.PsychicSensitivity;
        var hediffs=DefDatabase<HediffDef>.AllDefsListForReading.ToArray();var jobs=DefDatabase<JobDef>.AllDefsListForReading.ToArray();var needs=DefDatabase<NeedDef>.AllDefsListForReading.ToArray();
        var callbacks=new[]{BeforeProjection,BeforeAssignment,AfterAssignment,AtCompletion,OnSetup,OnDisplay,OnRemove,OnPayment,BeforeCandidate,BeforeDebit,AfterDebit,BeforeRemove};var passes=NativePasses;
        try { Run(f,_=>throw new Exception("nested body must not run"));throw new Exception("expected nested source rejection"); }
        catch(InvalidOperationException failure) when(failure.Message=="Nested source-health fixture scopes are unsupported.") { }
        Check.Same(outer,ActiveHealthScope,"nested rejection preserves exact outer token");Check.Same(psychic,StatDefOf.PsychicSensitivity,"reject before psychic reset");
        Check.Equal(true,hediffs.SequenceEqual(DefDatabase<HediffDef>.AllDefsListForReading),"reject before hediff reset");Check.Equal(true,jobs.SequenceEqual(DefDatabase<JobDef>.AllDefsListForReading),"reject before job reset");Check.Equal(true,needs.SequenceEqual(DefDatabase<NeedDef>.AllDefsListForReading),"reject before need reset");
        Check.Equal(true,callbacks.SequenceEqual(new[]{BeforeProjection,BeforeAssignment,AfterAssignment,AtCompletion,OnSetup,OnDisplay,OnRemove,OnPayment,BeforeCandidate,BeforeDebit,AfterDebit,BeforeRemove}),"reject before callback reset");Check.Equal(passes,NativePasses,"reject before native counter reset");
    }
    static int foreignHealthEntries;
    static void ForeignHealth() { foreignHealthEntries++; }
    internal sealed class HealthObserver : IDisposable
    {
        readonly string id="source.health.foreign."+Guid.NewGuid();readonly object harmony;
        internal int Entries=>foreignHealthEntries;
        internal HealthObserver()
        {
            var ht=HealthHarmonyType;harmony=Activator.CreateInstance(ht,id)!;
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeInnerFireSourceTests).GetMethod(nameof(ForeignHealth),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[HealthBoundary,hm,null,null,null]);
        }
        internal void AssertPresent() => Check.Equal(1,HealthPatches("Prefixes").Count(p=>HealthPatchOwner(p)==id),"foreign observer survives source fixture disposal");
        public void Dispose() => HealthHarmonyType.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);
    }
    // Native lifecycle bodies need world/render/lord systems outside this fixture. Only their adapter boundary is exercised.
    sealed class TransitionBoundary : IDisposable
    {
        readonly object h;readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;readonly string id="source.lifecycle."+Guid.NewGuid();
        public TransitionBoundary(MethodInfo m){h=Activator.CreateInstance(ht,id)!;var patch=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeInnerFireSourceTests).GetMethod(nameof(Quiet),F)!)!;patch.GetType().GetField("priority")!.SetValue(patch,0);ht.GetMethod("Patch")!.Invoke(h,[m,patch,null,null,null]);}
        public void Dispose()=>ht.GetMethod("UnpatchAll")!.Invoke(h,[id]);
    }
}
