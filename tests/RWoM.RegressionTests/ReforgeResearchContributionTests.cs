using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;

internal static class ReforgeResearchContributionTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(object value,string method,params object?[] args)=>value.GetType().GetMethod(method,F)!.Invoke(value,args);
    static object? Static(string type,string method,params object?[] args)=>T(type).GetMethod(method,F)!.Invoke(null,args);
    static object State(ReforgeFireboltTests.World w)
    {
        var state=Static("FireMageResearchState","Create",w.Caster,w.Archive)!;
        Call(w.Archive,"AttachResearchContribution",state);return state;
    }
    static long Work(object s,object ledger,bool support,int start,int end,string project="research:test")=>(long)Call(s,"Contribute",ledger,support,start+44*60000,end+44*60000,project)!;
    static long Xp(ReforgeFireboltTests.World w)=> (long)Call(w.Ledger,"GetFamily","InnerFire")!.GetType().GetProperty("LifetimeUnits")!.GetValue(Call(w.Ledger,"GetFamily","InnerFire"))!;
    static object Reload(RuntimeFixture f,object state)
    {
        string path=Path.Combine(f.WorkingDirectory,"research-state.xml");
        try {Scribe.saver.InitSaving(path,"state");((IExposable)state).ExposeData();Scribe.saver.FinalizeSaving();}
        finally {Scribe.ForceStop();}
        object loaded=Activator.CreateInstance(T("FireMageResearchState"),true)!;
        try {Scribe.loader.InitLoading(path);((IExposable)loaded).ExposeData();Scribe.loader.FinalizeLoading();}
        finally {Scribe.ForceStop();}
        return loaded;
    }
    static void Set(object o,string n,object? value)=>FleshStatTests.Set(o,n,value!);
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static bool QuietRecords()=>false;
    static bool QuietSkill()=>false;
    static void QuietCompletion(ref bool doCompletionDialog,ref Pawn? researcher) {doCompletionDialog=false;researcher=null;}
    static bool NoCall;
    static InvalidOperationException? NativeFault;
    static void Amount(ref float amount) {if(NativeFault!=null)throw NativeFault;if(NoCall)amount=0;}
    sealed class NativeScope : IDisposable
    {
        readonly FleshStatTests.ProductionPatches production=new();
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id="research.native."+Guid.NewGuid();
        readonly StatDef speed=StatDefOf.ResearchSpeed,factor=StatDefOf.ResearchSpeedFactor;
        readonly WorkTypeDef work=WorkTypeDefOf.Research;
        readonly JobDef job=JobDefOf.Research;
        internal readonly ResearchManager Manager=new();
        internal readonly ResearchProjectDef Project;
        internal readonly Building_ResearchBench Bench;
        internal readonly Toil Work;
        internal readonly JobDriver_Research Driver;
        internal NativeScope(Pawn pawn)
        {
            RuntimeHelpers.RunClassConstructor(typeof(SkillDefOf).TypeHandle);
            RuntimeHelpers.RunClassConstructor(typeof(EffecterDefOf).TypeHandle);
            RuntimeHelpers.RunClassConstructor(typeof(RecordDefOf).TypeHandle);
            var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            var initialized=new[]{"WorkTypeDefOf","SkillDefOf","EffecterDefOf","RecordDefOf"}.Where(n=>diagnostics.Any(p=>p.StartsWith("Tried to use an uninitialized DefOf of type "+n+"."))).ToArray();
            if(initialized.Length>0)RuntimeLog.AcceptHeadlessDefOfInitialization(initialized);
            NoCall=false;
            harmony=Activator.CreateInstance(ht,id)!;
            production.Add(T("FireMageResearchToilsPatch"));production.Add(T("FireMageResearchManagerPatch"));
            Patch(typeof(Pawn_RecordsTracker).GetMethod("AddTo")!,nameof(QuietRecords));
            Patch(typeof(Pawn_SkillTracker).GetMethod("Learn")!,nameof(QuietSkill));
            Patch(typeof(ResearchManager).GetMethod("FinishProject")!,nameof(QuietCompletion));
            Patch(typeof(ResearchManager).GetMethod("ResearchPerformed")!,nameof(Amount));
            StatDefOf.ResearchSpeed=FleshStatTests.Stat("ResearchTestSpeed",1);
            StatDefOf.ResearchSpeedFactor=FleshStatTests.Stat("ResearchTestBenchFactor",1);
            WorkTypeDefOf.Research=new WorkTypeDef {defName="Research",workTags=WorkTags.Intellectual};
            JobDefOf.Research=new JobDef {defName="Research",driverClass=typeof(JobDriver_Research)};
            pawn.def.race.intelligence=Intelligence.Humanlike;
            pawn.Faction.def.isPlayer=true;pawn.Faction.def.techLevel=TechLevel.Neolithic;
            Find.FactionManager.AllFactionsListForReading.Add(pawn.Faction);
            Set(Find.FactionManager,"ofPlayer",pawn.Faction);
            pawn.story??=new Pawn_StoryTracker(pawn);pawn.story.traits??=new TraitSet(pawn);
            pawn.playerSettings=Blank<Pawn_PlayerSettings>();Set(pawn.playerSettings,"pawn",pawn);
            Set(pawn.playerSettings,"allowedAreas",new Dictionary<Map,Area>());
            pawn.carryTracker=new Pawn_CarryTracker(pawn);
            pawn.Map.lordManager=Blank<Verse.AI.Group.LordManager>();pawn.Map.lordManager.lords=[];
            pawn.records=Blank<Pawn_RecordsTracker>();pawn.skills=Blank<Pawn_SkillTracker>();
            pawn.needs??=Blank<Pawn_NeedsTracker>();Set(pawn.needs,"pawn",pawn);Set(pawn.needs,"needs",new List<Need>());
            var storyteller=Blank<Storyteller>();storyteller.difficulty=new Difficulty {researchSpeedFactor=1};
            Set(Current.Game,"storyteller",storyteller);Set(Current.Game,"researchManager",Manager);
            Set(Current.Game,"signalManager",new SignalManager());
            Set(Current.Game,"questManager",new QuestManager());
            var def=Blank<ThingDef>();def.defName="VerifiedBench";def.category=ThingCategory.Building;def.size=new(1,1);def.comps=[];def.building=new BuildingProperties();def.hasInteractionCell=true;def.interactionCellOffset=IntVec3.West;
            Bench=new Building_ResearchBench {def=def,thingIDNumber=500};
            Set(Bench,"mapIndexOrState",(sbyte)0);Set(Bench,"positionInt",pawn.Position+IntVec3.East);
            pawn.Map.thingGrid.Register(Bench);
            Project=new ResearchProjectDef {defName="VerifiedResearch",label="Research",baseCost=100000,techLevel=TechLevel.Neolithic,requiredResearchBuilding=def};
            Manager.SetCurrentProject(Project);
            var nativeJob=new Job {def=JobDefOf.Research,targetA=Bench};
            pawn.jobs??=new Pawn_JobTracker(pawn);Driver=new JobDriver_Research {pawn=pawn,job=nativeJob};
            Set(pawn.jobs,"curJob",nativeJob);Set(pawn.jobs,"curDriver",Driver);
            var toils=((IEnumerable<Toil>)typeof(JobDriver_Research).GetMethod("MakeNewToils",F)!.Invoke(Driver,null)!).ToList();
            Set(Driver,"toils",toils);Set(Driver,"curToilIndex",1);
            Work=toils.Single(t=>t.tickIntervalAction!=null);
            Work.actor=pawn;
        }
        void Patch(MethodBase target,string prefix)
        {
            var method=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeResearchContributionTests).GetMethod(prefix,F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[target,method,null,null,null]);
        }
        internal void Tick(int now,int delta){Set(Find.TickManager,"ticksGameInt",now);Work.tickIntervalAction(delta);}
        public void Dispose()
        {
            production.Dispose();ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);NoCall=false;NativeFault=null;
            StatDefOf.ResearchSpeed=speed;StatDefOf.ResearchSpeedFactor=factor;WorkTypeDefOf.Research=work;JobDefOf.Research=job;DebugSettings.fastResearch=false;
        }
    }
    static bool Bind(ReforgeFireboltTests.World w,object state)=>(bool)Static("FireMageResearch","Bind",w.Caster,state,w.Registry,"Reforge",w.Selectors)!;
    static object ArchiveReload(RuntimeFixture f,object archive,Action<XmlDocument>? edit=null)
    {
        string path=Path.Combine(f.WorkingDirectory,"research-archive.xml");
        try{Scribe.saver.InitSaving(path,"archive");((IExposable)archive).ExposeData();Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        if(edit!=null){var xml=new XmlDocument();xml.Load(path);edit(xml);xml.Save(path);}
        object loaded=Activator.CreateInstance(T("PawnCareerArchive"))!;
        try{Scribe.loader.InitLoading(path);((IExposable)loaded).ExposeData();Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        return loaded;
    }
    public static IEnumerable<TestCase> Cases()
    {
        // Removing the witnessed-work implementation fails this case before any direct state tests.
        yield return new("ReforgeResearchContribution.NativeBoundary",f=> {
            Check.NotNull(T("FireMageResearch").GetMethod("Wrap",F),"actual native callback wrapper");
            Check.NotNull(T("FireMageResearchToilsPatch"),"only native research toil adapter");
            Check.NotNull(T("FireMageResearchManagerPatch"),"accepted original-project result adapter");
        });
        yield return new("ReforgeResearchContribution.FallbackBatchDedupAndDailyCap",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);long before=Xp(w);
            Check.Equal(0L,Work(s,w.Ledger,false,100,349),"249 accepted ticks remain fractional observed evidence");
            Check.Equal(5000L,Work(s,w.Ledger,false,349,350),"250 actual ticks give five XP");
            Check.Equal(0L,Work(s,w.Ledger,false,100,350),"whole interval replay gives zero");
            Check.Equal(5000L,Work(s,w.Ledger,false,225,600),"partial overlap adds only 250 distinct ticks");
            Check.Equal(290000L,Work(s,w.Ledger,false,600,60000),"existing fallback budget caps the day at 300 XP");
            Check.Equal(before+300000L,Xp(w),"no separate XP bank");
        }));
        yield return new("ReforgeResearchContribution.OriginalDaysAndSavedRemainder",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);long before=Xp(w);
            Work(s,w.Ledger,false,59900,60000);
            s=Reload(f,s);
            Check.Equal(2000L,Work(s,w.Ledger,false,59900,60100),"old day remainder settles only 100 old ticks");
            Check.Equal(5000L,Work(s,w.Ledger,false,60100,60250),"new day earns only 250 new ticks");
            Check.Equal(before+7000L,Xp(w),"day split preserves actual portions");
            s=Reload(f,s);Check.Equal(0L,Work(s,w.Ledger,false,59900,60250),"reload does not reset consumed intervals");
        }));
        yield return new("ReforgeResearchContribution.SupportDistinctIntervalsAndTrials",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);long before=Xp(w);
            Check.Equal(10000L,Work(s,w.Ledger,true,100,350),"primary support rate");
            Check.Equal(0L,Work(s,w.Ledger,true,100,350,"research:second"),"second recipient cannot multiply source interval");
            Check.Equal(10000L,Work(s,w.Ledger,true,225,600,"research:third"),"partial overlap counts new source ticks only");
            Check.Equal(before+20000L,Xp(w),"two distinct 250 tick source portions");
            for(int day=1;day<=30;day++) {
                Work(s,w.Ledger,true,day*60000,day*60000+2500);
                if(day==9||day==19) s=Reload(f,s);
                var family=Call(w.Ledger,"GetFamily","InnerFire")!;
                var build=family.GetType().GetProperty("Build")!.GetValue(family)!;
                var trials=(IEnumerable<string>)build.GetType().GetProperty("TrialReceipts")!.GetValue(build)!;
                Check.Equal(day/10,trials.Count(),"ten additional qualified days per trial");
            }
            s=Reload(f,s);Check.Equal(0L,Work(s,w.Ledger,true,30*60000,30*60000+2500),"qualified saved day cannot spend twice");
        }));
        yield return new("ReforgeResearchContribution.FallbackDaysNeverSupportTrials",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);
            for(int day=1;day<=12;day++) Work(s,w.Ledger,false,day*60000,day*60000+5000);
            var family=Call(w.Ledger,"GetFamily","InnerFire")!;
            Check.Equal(true,(long)family.GetType().GetProperty("QualifiedDays")!.GetValue(family)!>=12,"real fallback service still contributes");
            var build=family.GetType().GetProperty("Build")!.GetValue(family)!;
            Check.Equal(0,((IEnumerable<string>)build.GetType().GetProperty("TrialReceipts")!.GetValue(build)!).Count(),"unrelated family days never satisfy support trial");
        }));
        yield return new("ReforgeResearchContribution.SupportUnequalBatchUnionSurvivesSave",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);long before=Xp(w);
            Check.Equal(10000L,Work(s,w.Ledger,true,100,350),"first recipient observed 250 ticks");
            s=Reload(f,s);
            Check.Equal(0L,Work(s,w.Ledger,true,50,350,"research:second"),"second batch adds 50 earlier unseen ticks, held for batching");
            Check.Equal(10000L,Work(s,w.Ledger,true,350,550,"research:second"),"200 later ticks settle exactly 250 distinct new ticks");
            Check.Equal(before+20000L,Xp(w),"saved exact union includes earlier unseen time once");
        }));
        yield return new("ReforgeResearchContribution.LaterLedgerDayCannotMoveOldRemainder",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);long before=Xp(w);Work(s,w.Ledger,false,59900,60000);
            var receipt=Activator.CreateInstance(T("ContributionReceipt"),["unrelated-day",44*60000L+60010,"InnerFire","Work",1000L,"other",0L])!;
            Check.Equal(1000L,(long)Call(w.Ledger,"Credit",receipt,44*60000L+60010)!,"other real source advances ledger day");
            Check.Equal(5000L,Work(s,w.Ledger,false,60000,60250),"only 250 new-day ticks can earn; old-day remainder cannot move");
            Check.Equal(before+6000L,Xp(w),"no queued yesterday award in today's budget");
        }));
        yield return new("ReforgeResearchContribution.ActualArchiveResumeAndCommittedMissing",f=>ReforgeFireboltTests.Run(w=>{
            var legacy=ArchiveReload(f,w.Archive);
            Check.Equal(true,(bool)legacy.GetType().GetProperty("IsValid")!.GetValue(legacy)!,"legacy absent optional slot remains valid");
            var s=State(w);Work(s,w.Ledger,false,100,349);
            var loaded=ArchiveReload(f,w.Archive);
            Check.Equal(true,(bool)loaded.GetType().GetProperty("IsValid")!.GetValue(loaded)!,"one actual archive contains saved observed evidence");
            var saved=loaded.GetType().GetProperty("ResearchContribution",F)!.GetValue(loaded)!;
            var ledger=loaded.GetType().GetProperty("Ledger")!.GetValue(loaded)!;
            Check.Equal(5000L,Work(saved,ledger,false,349,350),"pending 249 actual ticks resume from exact archive state");
            Check.Equal(0L,Work(saved,ledger,false,100,350),"saved committed interval cannot replay");
            var missing=ArchiveReload(f,w.Archive,xml=>{var n=xml.SelectSingleNode("/archive/researchContribution")!;n.ParentNode!.RemoveChild(n);});
            Check.Equal(false,(bool)missing.GetType().GetProperty("IsValid")!.GetValue(missing)!,"committed missing state cannot become fresh history");
        }));
        yield return new("ReforgeResearchContribution.SavedFutureSupportDayRejected",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);Work(s,w.Ledger,true,100,350);
            var loaded=ArchiveReload(f,w.Archive,xml=>xml.SelectSingleNode("/archive/researchContribution/supportDay")!.InnerText="45");
            Check.Equal(false,(bool)loaded.GetType().GetProperty("IsValid")!.GetValue(loaded)!,"support day cannot lie beyond last observed work");
        }));
        yield return new("ReforgeResearchContribution.NaturalTrialKeepsAllocatedDaysSpent",f=>ReforgeFireboltTests.Run(w=>{
            var s=State(w);
            for(int day=1;day<=15;day++) Work(s,w.Ledger,true,day*60000,day*60000+2500);
            Check.Equal(true,(bool)Call(w.Ledger,"RecordTrial","InnerFire","InnerFire.tree.v1","InnerFire.protect-allies")!,"independently earned natural trial");
            s=Reload(f,s);
            for(int day=16;day<=24;day++) Work(s,w.Ledger,true,day*60000,day*60000+2500);
            var family=Call(w.Ledger,"GetFamily","InnerFire")!;var build=family.GetType().GetProperty("Build")!.GetValue(family)!;
            Check.Equal(2,((IEnumerable<string>)build.GetType().GetProperty("TrialReceipts")!.GetValue(build)!).Count(),"five already allocated days cannot be reassigned");
            Work(s,w.Ledger,true,25*60000,25*60000+2500);
            Check.Equal(3,((IEnumerable<string>)build.GetType().GetProperty("TrialReceipts")!.GetValue(build)!).Count(),"ten new days complete remaining replacement");
        }));
        yield return new("ReforgeResearchContribution.NativeAcceptedWorkAndNoManagerOnlyXp",f=>ReforgeFireboltTests.Run(w=>{
            using var native=new NativeScope(w.Caster);var state=State(w);long before=Xp(w);
            Set(Find.TickManager,"ticksGameInt",44*60000);Check.Equal(true,Bind(w,state),"exact Ready learner binding");
            Check.Equal(false,Bind(w,state),"binding cannot re-enter");
            var replacement=Static("FireMageResearchState","Create",w.Caster,w.Archive)!;
            Check.Equal(false,Bind(w,replacement),"binding cannot replace evidence");
            native.Manager.ResearchPerformed(100,w.Caster);native.Manager.ResearchPerformed(100,null!);
            Check.Equal(before,Xp(w),"bulk and manager-only calls never mint time");
            native.Tick(44*60000+249,250);
            Check.Equal(true,native.Manager.GetProgress(native.Project)>0,"real native manager accepted unfinished research");
            Check.Equal(before+5000L,Xp(w),"native observed callback delta gives exactly five XP");
            native.Tick(44*60000+249,250);Check.Equal(before+5000L,Xp(w),"repeated native callback cannot replay time");
            Static("FireMageResearch","Unbind",w.Caster);native.Tick(44*60000+499,250);
            Check.Equal(before+5000L,Xp(w),"no trusted binding means no XP");
            Check.Equal(false,Bind(w,replacement),"Unbind cannot authorize replacing the committed archive state");
            Check.Equal(true,Bind(w,state),"exact committed state can rebind");
        }));
        foreach(string reason in new[]{"zero","debug","wrong-job","walk","wait","downed","authority"})
            yield return new("ReforgeResearchContribution.NativeRejected."+reason,f=>ReforgeFireboltTests.Run(w=>{
                using var native=new NativeScope(w.Caster);var state=State(w);long before=Xp(w);
                Set(Find.TickManager,"ticksGameInt",44*60000);Check.Equal(true,Bind(w,state),"bind");
                if(reason=="zero")NoCall=true;
                if(reason=="debug")DebugSettings.fastResearch=true;
                if(reason=="wrong-job")native.Driver.job.def=new JobDef {defName="ResearchLookingMagic"};
                if(reason=="walk")Set(native.Driver,"curToilIndex",0);
                if(reason=="wait")Set(native.Driver,"curToilIndex",2);
                if(reason=="downed")Set(w.Caster.health,"healthState",PawnHealthState.Down);
                if(reason=="authority")Call(w.Ledger,"ActivateFamily","Priest");
                native.Tick(44*60000+249,250);Check.Equal(before,Xp(w),"unaccepted or ineligible native work gives zero");
            }));
        yield return new("ReforgeResearchContribution.NativeCompletionOriginalProjectAndNoOvershoot",f=>ReforgeFireboltTests.Run(w=>{
            using var native=new NativeScope(w.Caster);var state=State(w);long before=Xp(w);
            Set(Find.TickManager,"ticksGameInt",44*60000);Check.Equal(true,Bind(w,state),"bind");
            native.Project.baseCost=.1f;native.Tick(44*60000+249,250);
            Check.Equal(null,native.Manager.GetProject(),"native completion clears selected project");
            Check.Equal(before,Xp(w),"unknown consumed fraction of completion batch gives no time");
        }));
        yield return new("ReforgeResearchContribution.NativeExceptionPreservedAndWitnessUnwound",f=>ReforgeFireboltTests.Run(w=>{
            using var native=new NativeScope(w.Caster);var state=State(w);long before=Xp(w);
            Set(Find.TickManager,"ticksGameInt",44*60000);Check.Equal(true,Bind(w,state),"bind");
            var fault=new InvalidOperationException("actual-native-callback-fault");NativeFault=fault;
            try{native.Tick(44*60000+249,250);throw new Exception("expected native exception");}
            catch(InvalidOperationException actual){Check.Same(fault,actual,"original native exception object survives");}
            Check.Equal(before,Xp(w),"failed native callback cannot settle work");
            NativeFault=null;native.Tick(44*60000+249,250);
            Check.Equal(before+5000L,Xp(w),"unwound witness permits one later accepted actual callback");
        }));
        yield return new("ReforgeResearchContribution.NativeOwnedAuraSupportsOrdinaryRecipientOnce",f=>{
            Action<ReforgeInnerFireSourceTests.World> body=source=>{
                var recipient=(Pawn)typeof(ReforgeInnerFireAuraTests).GetMethod("Ally",F)!.Invoke(null,[source,3,7,5])!;
                int start=44*60000;Set(Find.TickManager,"ticksGameInt",start);
                Check.Equal(true,source.Begin(),"real paid source begins");
                foreach(var t in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(source.Driver)!) {t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}
                for(int n=1;n<=300;n++)source.Tick(start+n);
                Check.Equal(true,source.Installed,"real finalized native source upkeep");
                typeof(ReforgeInnerFireAuraTests).GetMethod("Tick",F)!.Invoke(null,[source,start+300]);
                var effect=recipient.health.hediffSet.hediffs.Single(h=>h.def.defName=="TM_ReforgeInnerFireRecipientV1");
                Check.Equal(true,(bool)Static("InnerFireAura","Active",effect)!,"actual finalized owned membership");
                Check.Equal(null,Static("PawnCareerRepository","TryGet",recipient),"recipient is ordinary, with no Fire Mage binding");
                var state=Static("FireMageResearchState","Create",source.Pawn,source.Archive)!;
                Call(source.Archive,"AttachResearchContribution",state);
                Check.Equal(true,(bool)Static("FireMageResearch","Bind",source.Pawn,state,source.W.W.Registry,"Reforge",source.W.W.Selectors)!,"bound source authority");
                long before=Xp(source.W.W);
                using var native=new NativeScope(recipient);
                native.Tick(start+549,250);Check.Equal(before+10000L,Xp(source.W.W),"accepted recipient research gives source primary support");
                native.Tick(start+549,250);Check.Equal(before+10000L,Xp(source.W.W),"same observed interval cannot multiply source award");
                source.Off();native.Tick(start+799,250);Check.Equal(before+10000L,Xp(source.W.W),"revoked actual membership gives no support");
            };
            typeof(ReforgeInnerFireAuraTests).GetMethod("Run",F)!.Invoke(null,[f,body]);
        });
    }
}
