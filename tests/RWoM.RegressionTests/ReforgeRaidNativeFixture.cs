using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using RimWorld.Planet;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static partial class ReforgeRaidGenerationTests
{
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static void Set(object o,string name,object? value)=>FleshStatTests.Set(o,name,value!);
    static object Get(object o,string name)=>o.GetType().GetProperty(name,F)!.GetValue(o)!;
    static object? Act(object o,string name,params object?[] args)=>o.GetType().GetMethod(name,F)!.Invoke(o,args);
    static bool Wealth(ref float __result){__result=500000f;return false;}
    static Action<Pawn>? onPermanent;
    static void Permanent(Pawn pawn)=>onPermanent?.Invoke(pawn);
    static bool xenotypeInitialized;
    sealed class Generation:IDisposable
    {
        internal readonly ReforgeCombatContributionTests.NativeRaid Native;
        internal readonly ReforgeGameplayFixture.World World;
        readonly FactionDef[] factions=DefDatabase<FactionDef>.AllDefsListForReading.ToArray();
        readonly DesignationDef[] designations=DefDatabase<DesignationDef>.AllDefsListForReading.ToArray();
        readonly object harmony;readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly string id="raid.native.inputs."+Guid.NewGuid();
        readonly HashSet<ushort> magicIndexes=(HashSet<ushort>)typeof(CompAbilityUserMagic).GetField("magicTraitIndexes",F)!.GetValue(null)!;
        readonly ushort[] oldMagicIndexes;readonly List<TorannMagic.TMDefs.TM_CustomClass> oldClasses=TM_ClassUtility.CustomClasses;
        internal readonly object Saved;
        internal bool Foreign;internal readonly List<Pawn> Bodies=[];
        internal Generation(ReforgeGameplayFixture.World w)
        {
            World=w;Check.Equal(true,w.Enroll(),"actual player campaign bootstrap");
            Set(Find.TickManager,"gameStartAbsTick",1);ThingDefOf.Human.destroyable=true;
            if(!xenotypeInitialized){foreach(var type in new[]{typeof(XenotypeDefOf),typeof(NeedDefOf)}){RuntimeHelpers.RunClassConstructor(type.TypeHandle);var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;if(problems.Any(p=>p.StartsWith("Tried to use an uninitialized DefOf of type "+type.Name+".")))RuntimeLog.AcceptHeadlessDefOfInitialization(type.Name);}xenotypeInitialized=true;}
            oldMagicIndexes=magicIndexes.ToArray();magicIndexes.Add(DefDatabase<TraitDef>.GetNamed("InnerFire").index);TM_ClassUtility.CustomClasses=[];
            Set(Find.World,"worldPawns",new WorldPawns());
            Set(Find.World,"worldObjects",new WorldObjectsHolder());
            Native=new(w.Native);harmony=Activator.CreateInstance(ht,id)!;
            var map=w.Pawn.Map;
            map.reservationManager=new ReservationManager(map);map.physicalInteractionReservationManager=new PhysicalInteractionReservationManager();
            if(DefDatabase<DesignationDef>.DefCount==0)DefDatabase<DesignationDef>.Add(new DesignationDef{defName="RaidFixtureDesignation"});map.designationManager=new DesignationManager(map);
            map.attackTargetReservationManager=new AttackTargetReservationManager(map);map.pawnDestinationReservationManager=new PawnDestinationReservationManager();
            map.info.parent.def=new WorldObjectDef{canBePlayerHome=true};Set(map.info.parent,"factionInt",w.Pawn.Faction);
            var tribe=new FactionDef{defName="TribeSavage",techLevel=TechLevel.Neolithic,modContentPack=ThingDefOf.Human.modContentPack};
            DefDatabase<FactionDef>.Add(tribe);w.Target.Faction.def=tribe;
            var body=BodyDefOf.Human;body.corePart=new BodyPartRecord{def=new BodyPartDef{defName="RaidNativeCore",hitPoints=100}};body.AllParts.Add(body.corePart);
            ThingDefOf.Human.race.lifeStageAges=[new LifeStageAge{minAge=0,def=new LifeStageDef{defName="RaidAdult",developmentalStage=DevelopmentalStage.Adult}}];
            var components=(List<MapComponent>)typeof(Map).GetField("components",F)!.GetValue(map)!;
            Saved=Activator.CreateInstance(T("FireMageRaidMap"),[map])!;components.Add((MapComponent)Saved);
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeRaidGenerationTests).GetMethod(nameof(Wealth),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[typeof(Map).GetProperty("PlayerWealthForStoryteller")!.GetMethod!,hm,null,null,null]);
            var observer=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeRaidGenerationTests).GetMethod(nameof(Permanent),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[T("FireMageAppraisal").GetMethod("PermanentChanged",F)!,observer,null,null,null]);
            Native.UseNamed(Body);
            Check.Equal(true,map.IsPlayerHome,"actual native home parent input");
            Check.Equal(true,(bool)T("FireMageRaidEnvelope").GetProperty("Loaded",F)!.GetValue(null)!,"actual named XML and pinned native core descriptor");
        }
        Pawn Body(PawnGenerationRequest request)
        {
            var p=World.Native.W.W.W.Pawn(200+Bodies.Count,request.Faction,new(8+Bodies.Count%10,0,6));
            p.def=ThingDefOf.Human;p.kindDef=request.KindDef;Set(p,"mapIndexOrState",(sbyte)-1);
            p.ageTracker=new Pawn_AgeTracker(p);Set(p.ageTracker,"ageBiologicalTicksInt",20L*3600000L);Set(p.ageTracker,"cachedLifeStageIndex",0);
            p.story=new Pawn_StoryTracker(p);p.story.traits=new TraitSet(p);p.apparel=new Pawn_ApparelTracker(p);p.equipment=new Pawn_EquipmentTracker(p);
            p.jobs=new Pawn_JobTracker(p);p.stances=new Pawn_StanceTracker(p);p.rotationTracker=new Pawn_RotationTracker(p);p.carryTracker=new Pawn_CarryTracker(p);
            p.needs=Blank<Pawn_NeedsTracker>();Set(p.needs,"pawn",p);Set(p.needs,"needs",new List<Need>());
            var mana=Blank<Need_Mana>();Set(mana,"pawn",p);mana.def=DefDatabase<NeedDef>.GetNamed("TM_Mana");p.needs.AllNeeds.Add(mana);
            var comp=new CompAbilityUserMagic{parent=p,maxMP=1f,customIndex=-1};var data=new MagicData();Set(data,"magicPawn",p);Set(comp,"magicData",data);
            _=data.MagicPowersCustom;Set(data,"allMagicPowersList",new List<MagicPower>{new(){TMabilityDefs=[]}});Set(data,"allMagicPowersWithSkillsList",new List<MagicPower>{new(){TMabilityDefs=[]}});
            Set(p,"comps",new List<ThingComp>{comp});TM_Calc.InvalidateCompCache(p);mana.CurLevel=1f;
            var core=ThingDefOf.Human.modContentPack;
            var weapon=Blank<ThingDef>();weapon.defName="MeleeWeapon_Ikwa";weapon.modContentPack=core;weapon.category=ThingCategory.Item;weapon.equipmentType=EquipmentType.Primary;weapon.destroyable=true;
            weapon.tools=[new Tool{power=9,cooldownTime=2},new Tool{power=15,cooldownTime=2},new Tool{power=15,cooldownTime=2}];
            var ikwa=new ThingWithComps{def=weapon};Set(ikwa,"comps",new List<ThingComp>{new CompQuality{parent=ikwa},new CompEquippable{parent=ikwa}});Set(ikwa.GetComp<CompQuality>(),"qualityInt",QualityCategory.Poor);
            p.equipment.AllEquipmentListForReading.Add(ikwa);Set(ikwa,"holdingOwner",p.equipment.GetDirectlyHeldThings());
            var veil=Blank<ThingDef>();veil.defName="Apparel_WarVeil";veil.modContentPack=core;veil.category=ThingCategory.Item;veil.apparel=new ApparelProperties();veil.destroyable=true;
            var apparel=new Apparel{def=veil};Set(apparel,"comps",new List<ThingComp>{new CompQuality{parent=apparel}});Set(apparel.GetComp<CompQuality>(),"qualityInt",QualityCategory.Poor);p.apparel.WornApparel.Add(apparel);Set(apparel,"holdingOwner",p.apparel.GetDirectlyHeldThings());
            if(Foreign)Set(p,"comps",new List<ThingComp>{comp,new ForeignComp{parent=p}});
            Bodies.Add(p);return p;
        }
        internal void Fire(){Rand.PushState(731);try{Native.FireNamed(44*60000+1000);}finally{Rand.PopState();}}
        internal object Request=>Get(Saved,"Current");
        public void Dispose(){onPermanent=null;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);Native.Dispose();DefDatabase<FactionDef>.Clear();foreach(var d in factions)DefDatabase<FactionDef>.Add(d);DefDatabase<DesignationDef>.Clear();foreach(var d in designations)DefDatabase<DesignationDef>.Add(d);magicIndexes.Clear();magicIndexes.UnionWith(oldMagicIndexes);TM_ClassUtility.CustomClasses=oldClasses;}
    }
    sealed class ForeignComp:ThingComp{}
    static string SaveRequest(RuntimeFixture f,Generation g)
    {
        string path=Path.Combine(f.WorkingDirectory,"raid-request.xml");
        try{Scribe.saver.InitSaving(path,"raid");((MapComponent)g.Saved).ExposeData();foreach(var p in g.Bodies)Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(p,p.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        return File.ReadAllText(path);
    }
    static object LoadRequest(RuntimeFixture f,Generation g,string text)
    {
        string path=Path.Combine(f.WorkingDirectory,"raid-loaded.xml");File.WriteAllText(path,text);var loaded=(MapComponent)Activator.CreateInstance(T("FireMageRaidMap"),[g.World.Pawn.Map])!;
        try{Scribe.loader.InitLoading(path);loaded.ExposeData();var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var p in g.Bodies)directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[p]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        return loaded;
    }
    static IEnumerable<TestCase> NativeCases()
    {
        yield return new("ReforgeRaidGeneration.NativePrepaidRoster",f=>ReforgeGameplayFixture.Run(f,w=>{
            using var generation=new Generation(w);generation.Fire();var request=generation.Request;
            Check.Equal(2,(int)Get(request,"Phase"),"actual native named incident arrived its prepaid roster: "+Get(request,"Reason"));
            var budget=Get(request,"Budget");Check.Equal((int)Get(budget,"Count"),generation.Bodies.Count,"one native outer generation call per frozen ordinal");
            Check.Equal(true,generation.Bodies.All(p=>p.Spawned&&p.Map==w.Pawn.Map),"actual arrival boundary retains every exact fresh body");
            int carriers=0;for(int i=0;i<generation.Bodies.Count;i++){
                var p=generation.Bodies[i];var a=Call("PawnCareerRepository","TryGet",p);
                bool carrier=(bool)Act(budget,"Carrier",i)!;Check.Equal(carrier,a!=null,"only frozen prepaid ordinal receives archive");
                if(!carrier)continue;carriers++;var origin=Get(a!,"CareerOrigin");Check.Equal((string)Get(budget,"RequestId"),(string)Get(origin,"RequestId"),"actual request provenance");
                var family=Act(Get(a!,"Ledger"),"GetFamily","InnerFire")!;Check.Equal(1,(int)Get(family,"Level"),"fresh carrier starts level1");Check.Equal(0L,(long)Get(family,"LifetimeUnits"),"no generation XP");
                Check.Equal(true,(bool)Call("FireMageNpc","EnemyOnly",p)!,"actual shared NPC origin/AI profile");
            }
            Check.Equal(true,carriers>0,"native fixture selected a real paid carrier");Check.Equal((int)Get(budget,"CarrierCount"),carriers,"frozen budget exact class count");
            Check.Equal(true,Convert.ToDouble(Get(budget,"Spent"))<=1000d,"base and class cost fit original suppliedB");
        }));
        yield return new("ReforgeRaidGeneration.NativeForeignResultFailsWholeRequest",f=>ReforgeGameplayFixture.Run(f,w=>{
            using var generation=new Generation(w){Foreign=true};generation.Fire();
            Check.Equal(3,(int)Get(generation.Request,"Phase"),"foreign body result terminally refuses original request");
            Check.Equal(1,generation.Bodies.Count,"unsupported first result does not reroll or continue roster");
            Check.Equal(true,generation.Bodies.All(p=>!p.Spawned&&Call("PawnCareerRepository","TryGet",p)==null),"no arrival or free career on failure");
            Check.Equal(false,(bool)Call("FireMageRaid","Authorizes",generation.Bodies[0],(string)Get(Get(generation.Request,"Budget"),"RequestId"))!,"retained callback body cannot authorize later");
        }));
        foreach(bool afterComplete in new[]{false,true})yield return new("ReforgeRaidGeneration.NativeRetainedFailureRevokesAll."+afterComplete,f=>ReforgeGameplayFixture.Run(f,w=>{
            using var g=new Generation(w);var admitted=new List<Pawn>();int observed=0;
            g.Native.RefuseAfterRoster=afterComplete;
            g.Native.AtArrival=roster=>{
                admitted.AddRange(roster.Where(p=>Call("PawnCareerRepository","TryGet",p)!=null));
                if(!afterComplete)foreach(var p in admitted)Set(p,"factionInt",w.Pawn.Faction);
                onPermanent=p=>{
                    if(!admitted.Contains(p))return;observed++;
                    Check.Equal(3,(int)Get(g.Request,"Phase"),"request terminal before actual retirement callback");
                    Check.Equal(0,((System.Collections.ICollection)g.Request.GetType().GetField("roster",F)!.GetValue(g.Request)!).Count,"saved references cleared before callback");
                    foreach(var own in admitted){var a=Call("PawnCareerRepository","TryGet",own)!;Check.Equal(false,(bool)Act(Get(a,"CareerOrigin"),"Matches",a)!,"every exact origin invalidated before first callback");}
                };
            };
            g.Fire();Check.Equal(true,admitted.Count>1,"native roster admits multiple actual carriers");Check.Equal(admitted.Count,observed,"every owned session retires even after arrival");
            foreach(var p in admitted){Check.Equal(true,p.Spawned&&!p.Destroyed,"spawned/callback-owned pawn retained");Check.Equal(false,(bool)Call("FireMageNpc","Transfer",p)!,"failed exact request can never unlock player progression");Check.Equal(false,(bool)Call("FireMageGameplay","Rebind",p)!,"failed origin remains refused");}
        }));
        yield return new("ReforgeRaidGeneration.SavedTerminalMissingPawnAllowsNextRequest",f=>ReforgeGameplayFixture.Run(f,w=>{
            using var g=new Generation(w);g.Fire();var xml=new XmlDocument();xml.LoadXml(SaveRequest(f,g));xml.SelectSingleNode("//roster/li")!.InnerText="null";
            var loaded=LoadRequest(f,g,xml.OuterXml);var request=Get(loaded,"Current");Check.Equal(true,(bool)Get(request,"Valid"),"terminal missing pawn keeps stable roster identity history valid");
            Check.Equal(false,(bool)Act(request,"RosterIs",g.Bodies)!,"terminal missing reference cannot authenticate a live roster");
            var next=Act(loaded,"Freeze",1000f,500000f,w.Target.Faction,Find.TickManager.TicksGame,"OnOffCycle");Check.NotNull(next,"old destroyed/discarded pawn cannot permanently block future requests");
            Check.Equal(false,(string)Get(Get(request,"Budget"),"RequestId")== (string)Get(Get(next!,"Budget"),"RequestId"),"monotonic next request identity");
        }));
        yield return new("ReforgeRaidGeneration.SavedIncompleteNeverResumesAdmission",f=>ReforgeGameplayFixture.Run(f,w=>{
            using var g=new Generation(w);string? saved=null;g.Native.AtArrival=_=>saved=SaveRequest(f,g);g.Fire();
            var original=Get(g.Request,"Budget");var loaded=LoadRequest(f,g,Check.NotNull(saved,"actual generation saves phase1 before arrival commits"));var request=Get(loaded,"Current");
            Check.Equal(3,(int)Get(request,"Phase"),"unsaved native FI stack loads terminal");Check.Equal((string)Get(original,"RequestId"),(string)Get(Get(request,"Budget"),"RequestId"),"same frozen request retained");
            for(int i=0;i<g.Bodies.Count;i++){Check.Equal((bool)Act(original,"Carrier",i)!,(bool)Act(Get(request,"Budget"),"Carrier",i)!,"frozen choices never rerolled");var p=g.Bodies[i];Check.Equal(false,(bool)Call("FireMageRaid","Authorizes",p,(string)Get(original,"RequestId"))!,"retained callback pawn cannot resume");if(Call("PawnCareerRepository","TryGet",p) is {} a)Check.Equal(false,(bool)Act(Get(a,"CareerOrigin"),"Matches",a)!,"incomplete load revokes each exact staged carrier");}
        }));
    }
}
