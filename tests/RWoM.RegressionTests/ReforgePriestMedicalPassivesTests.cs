using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

// Actual future-owner fixture, earned ledger ranks, native quality, native tend
// iterator/wait and recipe-work callback. Raw stat bases use the existing fixed
// base worker. Headless room lookup and room statistic caches are supplied;
// Room.Map/PsychologicallyOutdoors/GetStat execute natively. This is not room
// generation, colony scheduling, rendering, useful-work provenance or clinical XP.
internal static class ReforgePriestMedicalPassivesTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>T(t).GetMethod(m,F)!.Invoke(null,a);
    static void Set(object o,string n,object? value)=>FleshStatTests.Set(o,n,value!);
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    const string StableHookOwner="priest.medical.native.stable";
    static object? stableHarmony;
    // Install before native consumers are JIT-compiled. Worlds scope data only;
    // removing/reinstalling native method hooks per case creates a late-patch window.
    internal static void Initialize()
    {
        if(stableHarmony!=null)return;
        var names=new[]{"PriestRehabilitationPatch","PriestQuietMinistryPatch","PriestMedicalCacheBypassPatch"};
        var types=names.Select(n=>typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n)).ToArray();
        if(types.All(t=>t==null))return; // Older DLLs retain ordinary per-case missing-feature RED.
        if(types.Any(t=>t==null))throw new InvalidOperationException("Incomplete medical native hook types: "+string.Join(", ",names.Where((_,i)=>types[i]==null)));
        var ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;var harmony=Activator.CreateInstance(ht,StableHookOwner)!;
        try{
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePriestMedicalPassivesTests).GetMethod(nameof(RoomLookup),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[typeof(RegionGrid).GetMethod("GetValidRegionAt")!,hm,null,null,null]);
            foreach(var type in types){var processor=ht.GetMethod("CreateClassProcessor")!.Invoke(harmony,[type])!;processor.GetType().GetMethod("Patch")!.Invoke(processor,null);}
            stableHarmony=harmony;
        }catch{
            // Roll back only this incomplete registration, preserving unrelated owners.
            ht.GetMethod("UnpatchAll")!.Invoke(harmony,[StableHookOwner]);throw;
        }
    }
    static void Near(float e,float a,string why){Check.Equal(true,float.IsFinite(a),why+" finite");FleshStatTests.Near(e,a,why);}
    [MethodImpl(MethodImplOptions.NoInlining)] static float Quality(Pawn d,Pawn p,float potency=.3f,float cap=.7f)=>TendUtility.CalculateBaseTendQuality(d,p,potency,cap);
    [MethodImpl(MethodImplOptions.NoInlining)] static float QualityDef(Pawn d,Pawn p,ThingDef? medicine)=>TendUtility.CalculateBaseTendQuality(d,p,medicine);
    [MethodImpl(MethodImplOptions.NoInlining)] static float Speed(Pawn d,StatDef s,int cache=10000)=>d.GetStatValue(s,true,cache);
    static void Run(RuntimeFixture f,Action<World> body,bool future=true,bool enroll=true)
    {
        T("PriestMedicalPassives");
        Action<ReforgeGameplayFixture.World> action=n=>{
            using var native=new ReforgePriestPaidCoreTests.World(n);
            if(enroll){Call("ProductionCareers","OfferStartingCareer",n.Pawn);Check.Equal(true,(bool)Call("ProductionCareers","Initialize",n.Pawn)!,"actual native Priest enrollment");native.Earn();}
            using var w=new World(native);body(w);
        };
        typeof(ReforgePriestOwnerResourceTests).GetMethod("Run",F)!.Invoke(null,[f,action,future]);
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePriestDefenses.Medical.EarnedQualityOnceAndDelegation",f=>Run(f,w=>{
            w.Need();Near(.3f,Quality(w.Pawn,w.Patient),"rank0 base");w.Rank("Passive2",5);
            Near(.33f,Quality(w.Pawn,w.Patient),"earned rank5 relative native quality");
            Near(.33f,QualityDef(w.Pawn,w.Patient,null),"delegating medicine overload applies exactly once");
            Near(.7f,Quality(w.Pawn,w.Patient,3,.7f),"native medicine cap retained");
            Near(0,Quality(w.Pawn,w.Patient,.3f,0),"zero medicine cap");
            Near(100,w.Need().Severity,"quality calculations never heal");Near(1,w.Native.Mana.CurLevel,"passives do not spend mana");
        }));
        yield return new("ReforgePriestDefenses.Medical.SelfAndBedNativeInputs",f=>Run(f,w=>{
            w.Need(w.Pawn);w.Rank("Passive2",5);Near(.231f,Quality(w.Pawn,w.Pawn),"native .7 self penalty retained");
            w.Bed(w.Pawn);Near(.308f,Quality(w.Pawn,w.Pawn),"bed offset before self penalty and relative bonus");
            w.Need();w.Bed(w.Patient);Near(.44f,Quality(w.Pawn,w.Patient),"native bed offset retained");
        }));
        foreach(string reason in new[]{"noNeed","untendable","dead","stranger","disabled","class","foreign"})
            yield return new("ReforgePriestDefenses.Medical.QualityRefusal."+reason,f=>Run(f,w=>{
                var h=w.Need();w.Rank("Passive2",5);
                if(reason=="noNeed")w.Patient.health.hediffSet.hediffs.Remove(h);
                if(reason=="untendable")h.def.tendable=false;
                if(reason=="dead")Set(w.Patient.health,"healthState",PawnHealthState.Dead);
                if(reason=="stranger")Set(w.Patient,"factionInt",null);
                if(reason=="disabled")w.DisableDoctor();
                if(reason=="class"){w.Pawn.story.traits.allTraits.Clear();Call("ProductionCareers","IdentityChanged",w.Pawn);}
                if(reason=="foreign"){var b=w.Native.Archive.GetType().GetField("binding",F)!.GetValue(w.Native.Archive)!;Set(b,"providerVersion","foreign");}
                Near(.3f,Quality(w.Pawn,w.Patient),"unsupported current context receives native quality");
            }));
        yield return new("ReforgePriestDefenses.Medical.UnclaimedAndClassic",f=>Run(f,w=>{
            w.Need();Near(.3f,Quality(w.Pawn,w.Patient),"unclaimed native quality");w.Tend();Near(1,Speed(w.Pawn,w.TendSpeed),"unclaimed native speed");
        },future:false,enroll:false));
        yield return new("ReforgePriestDefenses.Medical.NonfiniteQualityRefusal",f=>Run(f,w=>{
            w.Need();w.Rank("Passive2",5);
            foreach(var pair in new[]{(float.NaN,.7f),(float.PositiveInfinity,.7f),(.3f,float.NaN),(.3f,float.PositiveInfinity),(.3f,-1f)}){
                object?[] a=[w.Pawn,w.Patient,pair.Item1,pair.Item2,.3f];
                Near(.3f,(float)Call("PriestMedicalPassives","Rehabilitation",a)!,"unknown nonfinite native input no bonus");
            }
            Check.Equal(true,float.IsNaN((float)Call("PriestMedicalPassives","Rehabilitation",w.Pawn,w.Patient,.3f,.7f,float.NaN)!),"unknown native result preserved");
        }));
        yield return new("ReforgePriestDefenses.Medical.NativeRandomnessAfterBaseBonus",f=>Run(f,w=>{
            var h=(HediffWithComps)w.Need();w.Rank("Passive2",5);var comp=h.TryGetComp<HediffComp_TendDuration>();
            float random;Rand.PushState(7631);try{random=Rand.Range(-.25f,.25f);}finally{Rand.PopState();}
            Rand.PushState(7631);try{comp.CompTended(Quality(w.Pawn,w.Patient),.7f,1);}finally{Rand.PopState();}
            Near(UnityEngine.Mathf.Clamp(.33f+random,0,.7f),comp.tendQuality,"native randomness remains downstream of one base bonus");
            Near(100,h.Severity,"native tending quality is not restored HP");
        }));
        yield return new("ReforgePriestDefenses.Medical.CurrentCleanRoomAndNoCachedGrant",f=>Run(f,w=>{
            w.Need();w.Tend();Near(1,Speed(w.Pawn,w.TendSpeed),"rank0 speed");w.Rank("Passive3",5);
            Near(1.1f,Speed(w.Pawn,w.TendSpeed),"clean indoor rank5 native speed");
            w.Clean(-.01f);Near(1,Speed(w.Pawn,w.TendSpeed),"same cached worker output loses bonus immediately in dirt");
            w.Clean(0);Near(1.1f,w.TendSpeed.Worker.GetValue(StatRequest.For(w.Pawn)),"direct stat info query shares one dynamic output hook");
            w.Outdoors(true);Near(1,Speed(w.Pawn,w.TendSpeed),"psychologically outdoors");w.Outdoors(false);
            foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity}){w.Clean(bad);Near(1,Speed(w.Pawn,w.TendSpeed),"unknown cleanliness");}
            w.Clean(0);w.HasRoom=false;Near(1,Speed(w.Pawn,w.TendSpeed),"missing room");w.HasRoom=true;
            w.OtherRoom();Near(1,Speed(w.Pawn,w.TendSpeed),"changed dirty room takes effect in same tick");w.Clean(0);Near(1.1f,Speed(w.Pawn,w.TendSpeed),"new clean room current");
            Near(1,Speed(w.Pawn,w.Global),"no global work bonus");Near(1,Speed(w.Pawn,w.OperationSpeed),"no operation stat bonus during tending");
            w.ClearJob();Near(1,Speed(w.Pawn,w.TendSpeed),"no lingering bonus after job");
        }));
        yield return new("ReforgePriestDefenses.Medical.NativeTendWaitSnapshot",f=>Run(f,w=>{
            w.Need();w.Rank("Passive3",5);var d=w.Tend();
            var toils=((IEnumerable<Toil>)typeof(JobDriver_TendPatient).GetMethod("MakeNewToils",F)!.Invoke(d,null)!).ToArray();
            var wait=toils.Single(x=>x.activeSkill!=null&&x.activeSkill()==SkillDefOf.Medicine);
            Check.Equal(545,wait.defaultDuration,"native 600/1.1 wait captured exactly once");
            w.Clean(-1);Check.Equal(545,wait.defaultDuration,"existing wait remains historical native snapshot");Near(1,Speed(w.Pawn,w.TendSpeed),"subsequent read uses dirt");
            var next=((IEnumerable<Toil>)typeof(JobDriver_TendPatient).GetMethod("MakeNewToils",F)!.Invoke(d,null)!).ToArray();
            Check.Equal(600,next.Single(x=>x.activeSkill!=null&&x.activeSkill()==SkillDefOf.Medicine).defaultDuration,"next native wait current context");
        }));
        yield return new("ReforgePriestDefenses.Medical.CachedOwnerAndRankLoss",f=>{Run(f,w=>{
            w.Need();w.Tend();w.Rank("Passive3",5);Near(1.1f,Speed(w.Pawn,w.TendSpeed),"prime long native cache");
            w.Native.Ledger.GetType().GetMethod("ActivateFamily")!.Invoke(w.Native.Ledger,["InnerFire"]);
            Near(1,Speed(w.Pawn,w.TendSpeed),"active family loss cannot retain cached grant");
            w.Pawn.story.traits.allTraits.Clear();Call("ProductionCareers","IdentityChanged",w.Pawn);Near(1,Speed(w.Pawn,w.TendSpeed),"current class loss remains native");
        });Run(f,w=>{
            w.Need();w.Tend();w.Rank("Passive3",5);Near(1.1f,Speed(w.Pawn,w.TendSpeed),"prime cache before archive removal");
            var xml=new XmlDocument();xml.LoadXml("<pawn/>");var old=Scribe.loader.curXmlParent;
            try{Scribe.loader.curXmlParent=xml.DocumentElement;Scribe.mode=LoadSaveMode.LoadingVars;Call("PawnCareerRepository","Expose",w.Pawn);}
            finally{Scribe.mode=LoadSaveMode.Inactive;Scribe.loader.curXmlParent=old;}
            Check.Equal<object?>(null,Call("PawnCareerRepository","TryGet",w.Pawn),"actual absent archive load");
            Near(1,Speed(w.Pawn,w.TendSpeed),"weak prior-eligibility tracking prevents boosted cache after archive removal");
        });});
        yield return new("ReforgePriestDefenses.Medical.NativeSurgeryConsumerAndCurrentContext",f=>Run(f,w=>{
            w.Rank("Passive3",5);var d=w.Surgery();var toil=Toils_Recipe.DoRecipeWork();toil.actor=w.Pawn;d.workLeft=1000;
            toil.tickIntervalAction(10);Near(989,d.workLeft,"actual native recipe interval consumes1.1 speed");
            w.Clean(-1);toil.tickIntervalAction(10);Near(979,d.workLeft,"next native surgery interval uses current dirty room");
            w.Clean(0);Near(1.1f,Speed(w.Pawn,w.OperationSpeed),"clean operation speed");Near(1,Speed(w.Pawn,w.TendSpeed),"no tend stat while surgery");
            w.Pawn.CurJob.bill.recipe.workSpeedStat=w.Global;Near(1,Speed(w.Pawn,w.OperationSpeed),"nonmedical recipe stat fails closed");
        }));
        foreach(string reason in new[]{"ended","wrongDriver","wrongJob","disabled","class","foreignRecipe","wrongTarget"})
            yield return new("ReforgePriestDefenses.Medical.WorkContextRefusal."+reason,f=>Run(f,w=>{
                w.Need();w.Rank("Passive3",5);var d=w.Surgery();
                if(reason=="ended")d.ended=true;
                if(reason=="wrongDriver")Set(w.Pawn.jobs,"curDriver",new JobDriver_Wait{pawn=w.Pawn,job=w.Pawn.CurJob});
                if(reason=="wrongJob")d.job=new Job{def=JobDefOf.Wait};
                if(reason=="disabled")w.DisableDoctor();
                if(reason=="class"){w.Pawn.story.traits.allTraits.Clear();Call("ProductionCareers","IdentityChanged",w.Pawn);}
                if(reason=="foreignRecipe")w.Pawn.CurJob.bill.recipe.modContentPack=null;
                if(reason=="wrongTarget")w.Pawn.CurJob.targetA=new LocalTargetInfo(w.Pawn.Position);
                Near(1,Speed(w.Pawn,w.OperationSpeed),"unsupported actual medical work context");
            }));
        yield return new("ReforgePriestDefenses.Medical.StableNativeHookLifecycle",f=>{
            Run(f,w=>{w.Need();w.Rank("Passive2",5);Near(.33f,Quality(w.Pawn,w.Patient),"first real scoped native output");});
            Check.Equal(true,active==null,"first world clears its exact active scope");
            AssertStableHooks(); // Semantic RED: existing per-world disposal removes all four hooks.
            typeof(ReforgePriestMedicalPassivesTests).GetMethod("Initialize",F)?.Invoke(null,null);
            AssertStableHooks(); // A later Initialize call is idempotent, not another registration.
            Run(f,w=>{w.Need();w.Tend();w.Rank("Passive3",5);Near(1.1f,Speed(w.Pawn,w.TendSpeed),"second actual scoped native output");});
            Check.Equal(true,active==null,"second world clears its exact active scope");AssertStableHooks();
        });
    }

    static void AssertStableHooks()
    {
        var ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        foreach(var row in new[]{
            (Target:(MethodBase)typeof(TendUtility).GetMethod("CalculateBaseTendQuality",[typeof(Pawn),typeof(Pawn),typeof(float),typeof(float)])!,Kind:"Postfixes",Callback:T("PriestRehabilitationPatch").GetMethod("Postfix",F)!),
            (Target:(MethodBase)typeof(StatWorker).GetMethod("GetValue",[typeof(StatRequest),typeof(bool)])!,Kind:"Postfixes",Callback:T("PriestQuietMinistryPatch").GetMethod("Postfix",F)!),
            (Target:(MethodBase)typeof(StatWorker).GetMethod("GetValue",[typeof(Thing),typeof(bool),typeof(int)])!,Kind:"Prefixes",Callback:T("PriestMedicalCacheBypassPatch").GetMethod("Prefix",F)!),
            (Target:(MethodBase)typeof(RegionGrid).GetMethod("GetValidRegionAt")!,Kind:"Prefixes",Callback:typeof(ReforgePriestMedicalPassivesTests).GetMethod(nameof(RoomLookup),F)!)}){
            var info=ht.GetMethod("GetPatchInfo")!.Invoke(null,[row.Target]);
            var patches=info==null?Array.Empty<object>():((System.Collections.IEnumerable)info.GetType().GetField(row.Kind)!.GetValue(info)!).Cast<object>().ToArray();
            Check.Equal(1,patches.Count(p=>(MethodInfo)p.GetType().GetProperty("PatchMethod")!.GetValue(p)! == row.Callback),"one exact native callback remains registered after scoped world disposal: "+row.Callback.DeclaringType!.Name+"."+row.Callback.Name);
        }
    }

    static World? active;
    static bool RoomLookup(RegionGrid __instance,IntVec3 c,ref Region? __result)
    {if(active==null||__instance!=active.Native.Map.regionGrid)return true;__result=active.HasRoom&&c==active.Pawn.Position?active.Region:null;return false;}
    sealed class World:IDisposable
    {
        internal readonly ReforgePriestPaidCoreTests.World Native;
        internal Pawn Pawn=>Native.Pawn;internal Pawn Patient=>Native.Patient;
        internal readonly StatDef TendSpeed,OperationSpeed,Global;
        readonly StatDef quality,offset,oldTend,oldQuality,oldOffset;readonly StatDef[] oldStats;
        readonly RoomStatDef[] oldRoomStats;readonly RecipeDef[] oldRecipes;readonly RoomStatDef cleanliness,oldCleanliness;
        readonly WorkTypeDef oldDoctor;readonly SkillDef oldMedicine;readonly JobDef oldTendJob,oldBillJob,oldLayJob;
        readonly SoundDef oldTendSound;
        internal Region Region;Room room=null!;internal bool HasRoom=true;bool disposed;
        internal World(ReforgePriestPaidCoreTests.World native)
        {
            if(stableHarmony==null)throw new InvalidOperationException("Initialize medical native hooks at process startup before constructing a medical world.");
            if(active!=null)throw new InvalidOperationException("Overlapping medical fixture worlds are unsupported.");
            // Accept each exact native type warning at its initialization boundary;
            // never reorder or clear unrelated runtime diagnostics.
            foreach(var type in new[]{typeof(RoomStatDefOf),typeof(WorkTypeDefOf),typeof(SkillDefOf),typeof(SoundDefOf)}){
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
                if(diagnostics.Any(p=>p.StartsWith("Tried to use an uninitialized DefOf of type "+type.Name+".")))RuntimeLog.AcceptHeadlessDefOfInitialization(type.Name);
            }
            Native=native;oldStats=DefDatabase<StatDef>.AllDefsListForReading.ToArray();oldRoomStats=DefDatabase<RoomStatDef>.AllDefsListForReading.ToArray();oldRecipes=DefDatabase<RecipeDef>.AllDefsListForReading.ToArray();
            oldTend=StatDefOf.MedicalTendSpeed;oldQuality=StatDefOf.MedicalTendQuality;oldOffset=StatDefOf.MedicalTendQualityOffset;oldCleanliness=RoomStatDefOf.Cleanliness;
            oldDoctor=WorkTypeDefOf.Doctor;oldMedicine=SkillDefOf.Medicine;oldTendJob=JobDefOf.TendPatient;oldBillJob=JobDefOf.DoBill;oldLayJob=JobDefOf.LayDown;
            oldTendSound=SoundDefOf.Interact_Tend;
            try{
            var core=ThingDefOf.Human.modContentPack;
            WorkTypeDefOf.Doctor=new WorkTypeDef{defName="Doctor",workTags=WorkTags.Caring,modContentPack=core};
            SkillDefOf.Medicine=new SkillDef{defName="Medicine",modContentPack=core};
            JobDefOf.TendPatient=new JobDef{defName="TendPatient",driverClass=typeof(JobDriver_TendPatient),modContentPack=core};
            JobDefOf.DoBill=new JobDef{defName="DoBill",driverClass=typeof(JobDriver_DoBill),modContentPack=core};
            JobDefOf.LayDown=new JobDef{defName="LayDown",driverClass=typeof(JobDriver_LayDown),modContentPack=core};
            SoundDefOf.Interact_Tend=new SoundDef{defName="Interact_Tend",sustain=true,modContentPack=core};
            StatDef Add(string name,float value){var s=FleshStatTests.Stat(name,value);s.modContentPack=core;return s;}
            TendSpeed=Add("MedicalTendSpeed",1);OperationSpeed=Add("MedicalOperationSpeed",1);Global=Add("WorkSpeedGlobal",1);quality=Add("MedicalTendQuality",1);offset=Add("MedicalTendQualityOffset",.1f);
            DefDatabase<StatDef>.Clear();foreach(var s in oldStats.Where(x=>!new[]{"MedicalTendSpeed","MedicalOperationSpeed","WorkSpeedGlobal","MedicalTendQuality","MedicalTendQualityOffset"}.Contains(x.defName)))DefDatabase<StatDef>.Add(s);
            foreach(var s in new[]{TendSpeed,OperationSpeed,Global,quality,offset})DefDatabase<StatDef>.Add(s);
            StatDefOf.MedicalTendSpeed=TendSpeed;StatDefOf.MedicalTendQuality=quality;StatDefOf.MedicalTendQualityOffset=offset;
            DefDatabase<RoomStatDef>.Clear();cleanliness=new RoomStatDef{defName="Cleanliness",modContentPack=core};DefDatabase<RoomStatDef>.Add(cleanliness);RoomStatDefOf.Cleanliness=cleanliness;
            Native.Map.regionGrid=new RegionGrid(Native.Map);Region=Blank<Region>();Region.mapIndex=(sbyte)Native.Map.Index;Region.type=RegionType.Normal;Region.valid=true;
            OtherRoom();Clean(0);active=this;
            }catch{RestoreInputs();throw;}
        }
        internal Hediff Need(Pawn? p=null){p??=Patient;var found=p.health.hediffSet.hediffs.FirstOrDefault(x=>x.def.defName=="MedicalNeed");if(found!=null)return found;
            var h=new HediffWithComps{pawn=p,loadID=801,def=new HediffDef{defName="MedicalNeed",tendable=true,maxSeverity=1000}};h.comps=[new HediffComp_TendDuration{parent=h,props=new HediffCompProperties_TendDuration()}];h.Severity=100;p.health.hediffSet.hediffs.Add(h);return h;}
        internal void Rank(string line,int n)=>Native.Rank(line,n);
        internal void Bed(Pawn p){var bed=new Building_Bed{def=new ThingDef{defName="MedicalBed",building=new BuildingProperties{bed_humanlike=true},size=new(1,1)}};Set(bed,"positionInt",p.Position);Set(bed,"mapIndexOrState",(sbyte)0);Native.Map.thingGrid.Register(bed);if(!Native.Map.thingGrid.ThingsListAt(p.Position).Contains(p))Native.Map.thingGrid.Register(p);p.jobs??=new Pawn_JobTracker(p);p.jobs.posture=PawnPosture.LayingInBed;Set(p.jobs,"curJob",new Job{def=JobDefOf.LayDown,targetA=bed});}
        internal void OtherRoom(){room=(Room)Activator.CreateInstance(typeof(Room),true)!;var district=District.MakeNew(Native.Map);Set(district,"roomInt",room);Set(Region,"districtInt",district);district.Regions.Add(Region);((List<District>)typeof(Room).GetField("districts",F)!.GetValue(room)!).Add(district);Set(room,"cachedOpenRoofCount",0);Set(room,"statsAndRoleDirty",false);Clean(-1);}
        internal void Clean(float x){var stats=new DefMap<RoomStatDef,float>();stats[cleanliness]=x;Set(room,"stats",stats);Set(room,"statsAndRoleDirty",false);}
        internal void Outdoors(bool yes)=>Set(room,"cachedOpenRoofCount",yes?300:0);
        internal void DisableDoctor(){Set(Pawn,"cachedDisabledWorkTypes",new List<WorkTypeDef>{WorkTypeDefOf.Doctor});}
        internal void ClearJob(){Set(Pawn.jobs,"curJob",null);Set(Pawn.jobs,"curDriver",null);}
        internal JobDriver_TendPatient Tend(){var job=new Job{def=JobDefOf.TendPatient,targetA=Patient,playerForced=true};var d=new JobDriver_TendPatient{pawn=Pawn,job=job};Set(Pawn.jobs,"curJob",job);Set(Pawn.jobs,"curDriver",d);return d;}
        internal JobDriver_DoBill Surgery(){var recipe=new RecipeDef{defName="MedicalTestSurgery",modContentPack=ThingDefOf.Human.modContentPack,workerClass=typeof(Recipe_RemoveBodyPart),workSpeedStat=OperationSpeed,workSkill=SkillDefOf.Medicine,fixedIngredientFilter=new ThingFilter(),defaultIngredientFilter=new ThingFilter()};
            DefDatabase<RecipeDef>.Add(recipe);var bill=new Bill_Medical(recipe,null);var job=new Job{def=JobDefOf.DoBill,targetA=Patient,bill=bill};var d=new JobDriver_DoBill{pawn=Pawn,job=job};Set(Pawn.jobs,"curJob",job);Set(Pawn.jobs,"curDriver",d);return d;}
        void RestoreInputs(){StatDefOf.MedicalTendSpeed=oldTend;StatDefOf.MedicalTendQuality=oldQuality;StatDefOf.MedicalTendQualityOffset=oldOffset;RoomStatDefOf.Cleanliness=oldCleanliness;WorkTypeDefOf.Doctor=oldDoctor;SkillDefOf.Medicine=oldMedicine;JobDefOf.TendPatient=oldTendJob;JobDefOf.DoBill=oldBillJob;JobDefOf.LayDown=oldLayJob;SoundDefOf.Interact_Tend=oldTendSound;DefDatabase<StatDef>.Clear();foreach(var s in oldStats)DefDatabase<StatDef>.Add(s);DefDatabase<RoomStatDef>.Clear();foreach(var s in oldRoomStats)DefDatabase<RoomStatDef>.Add(s);DefDatabase<RecipeDef>.Clear();foreach(var s in oldRecipes)DefDatabase<RecipeDef>.Add(s);}
        public void Dispose(){if(disposed)return;disposed=true;if(ReferenceEquals(active,this))active=null;RestoreInputs();}
    }
}
