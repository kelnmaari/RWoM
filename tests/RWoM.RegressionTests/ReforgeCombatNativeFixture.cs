using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using TorannMagic;
using Verse;
using UnityEngine;
namespace RWoM.RegressionTests;
internal static partial class ReforgeCombatContributionTests
{
    static NativeRaid? raid;
    static bool Yes(ref bool __result){__result=true;return false;}
    static bool One(ref int __result){__result=1;return false;}
    static bool HealthOne(ref float __result){__result=1f;return false;}
    static bool Days(ref float __result){__result=100f;return false;}
    static bool Tags(ref IEnumerable<IncidentTargetTagDef> __result){__result=raid?.Beacon==true?[IncidentTargetTagDefOf.Map_RaidBeacon]:[];return false;}
    static bool Targets(ref List<IIncidentTarget> __result){__result=[raid!.World.Pawn.Map];return false;}
    static bool Parms(IIncidentTarget target,ref IncidentParms __result)
    {__result=new IncidentParms{target=target,points=raid!.Budget,faction=raid.World.W.Target.Faction,raidStrategy=raid.Named?null:RaidStrategyDefOf.ImmediateAttack,raidArrivalMode=PawnsArrivalModeDefOf.EdgeWalkIn};return false;}
    static bool SelectIncident(out IncidentDef foundDef,ref bool __result){foundDef=raid!.RaidDef;__result=true;return false;}
    static bool Execute(IncidentWorker_RaidEnemy __instance,IncidentParms parms,ref bool __result)
    {__result=__instance.TryGenerateRaidInfo(parms,out _)&&!raid!.RefuseAfterRoster;return false;} // Native generation/roster body executes; letters/lords/watchers are a world boundary.
    static bool Points(float points,ref float __result){__result=points;return false;}
    static bool GroupPawns(PawnGroupMakerParms parms,ref IEnumerable<Pawn> __result){if(raid!.Named)return true;__result=NewBodies(parms);return false;}
    static IEnumerable<Pawn> NewBodies(PawnGroupMakerParms parms)
    {
        foreach(int id in raid!.NextIds){object?[] args=[new PawnGenerationRequest(raid.Kind,parms.faction,PawnGenerationContext.NonPlayer,forceGenerateNewPawn:true)];
            var p=(Pawn)typeof(PawnGenerator).GetMethod("GenerateNewPawnInternal",F)!.Invoke(null,args)!;raid.Last.Add(p);yield return p;}
    }
    static bool FreshBody(PawnGenerationRequest request,ref Pawn __result)
    {
        var scope=raid!;if(scope.BodyFactory!=null){__result=scope.BodyFactory(request);scope.Last.Add(__result);return false;}
        int id=scope.NextIds[scope.Last.Count];var p=scope.World.W.W.W.Pawn(id,request.Faction,new IntVec3(8+scope.Last.Count,0,5));
        Set(p,"mapIndexOrState",(sbyte)-1);p.kindDef=scope.Kind;p.def=scope.Kind.race;
        p.ageTracker=new Pawn_AgeTracker(p);Set(p.ageTracker,"ageBiologicalTicksInt",20L*3600000L);p.guest=new Pawn_GuestTracker(p);
        Set(p,"comps",new List<ThingComp>());__result=p;return false; // Only native body materialization is controlled, not incident/group provenance.
    }
    static bool Arrive(List<Pawn> pawns,IncidentParms parms)
    {foreach(var p in pawns){Set(p,"mapIndexOrState",(sbyte)raid!.World.Pawn.Map.Index);raid.World.Pawn.Map.thingGrid.Register(p);((IList<Pawn>)raid.World.Pawn.Map.mapPawns.AllPawnsSpawned).Add(p);}raid!.AtArrival?.Invoke(pawns);return false;}
    static bool Quiet()=>false;
    // A headless process never renders this command texture; preserve every other resource lookup.
    static bool QuestTexture(string itemPath,ref Texture2D __result){if(itemPath!="UI/Commands/ViewQuest")return true;__result=null!;return false;}
    internal sealed class NativeRaid:IDisposable
    {
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;readonly string id="combat.native."+Guid.NewGuid();
        readonly IncidentDef[] incidentDefs=DefDatabase<IncidentDef>.AllDefsListForReading.ToArray();
        readonly IncidentDef oldRaid;readonly RaidStrategyDef oldStrategy;readonly PawnsArrivalModeDef oldArrival;readonly PawnGroupKindDef oldGroup;readonly IncidentCategoryDef oldCategory;
        readonly bool storytellerEnabled=DebugSettings.enableStoryteller;
        internal readonly ReforgeInnerFireSourceTests.World World;internal IncidentDef RaidDef;internal PawnKindDef Kind;internal readonly Storyteller Storyteller;
        internal bool Named;internal float Budget=100f;internal Func<PawnGenerationRequest,Pawn>? BodyFactory;
        internal bool RefuseAfterRoster;internal Action<List<Pawn>>? AtArrival;
        internal bool Beacon;internal int[] NextIds=[101];internal readonly List<Pawn> Last=[];
        internal NativeRaid(ReforgeInnerFireSourceTests.World w,bool random=false)
        {
            World=w;raid=this;harmony=Activator.CreateInstance(ht,id)!;
            Patch(typeof(ContentFinder<Texture2D>).GetMethod("Get",[typeof(string),typeof(bool)])!,nameof(QuestTexture));
            foreach(var t in new[]{typeof(IncidentDefOf),typeof(RaidStrategyDefOf),typeof(PawnsArrivalModeDefOf),typeof(PawnGroupKindDefOf),typeof(IncidentCategoryDefOf),typeof(IncidentTargetTagDefOf)})System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
            var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            var names=new[]{"IncidentDefOf","RaidStrategyDefOf","PawnsArrivalModeDefOf","PawnGroupKindDefOf","IncidentCategoryDefOf","IncidentTargetTagDefOf"}.Where(n=>problems.Any(p=>p.StartsWith("Tried to use an uninitialized DefOf of type "+n+"."))).ToArray();if(names.Length>0)RuntimeLog.AcceptHeadlessDefOfInitialization(names);
            oldRaid=IncidentDefOf.RaidEnemy;oldStrategy=RaidStrategyDefOf.ImmediateAttack;oldArrival=PawnsArrivalModeDefOf.EdgeWalkIn;oldGroup=PawnGroupKindDefOf.Combat;oldCategory=IncidentCategoryDefOf.ThreatBig;
            IncidentCategoryDefOf.ThreatBig??=new IncidentCategoryDef{defName="ThreatBig"};PawnGroupKindDefOf.Combat??=new PawnGroupKindDef{defName="Combat"};
            var asm=typeof(Pawn).Assembly;
            RaidStrategyDefOf.ImmediateAttack??=new RaidStrategyDef{defName="ImmediateAttack",workerClass=Check.NotNull(asm.GetType("RimWorld.RaidStrategyWorker_ImmediateAttack"),"native immediate worker")};
            PawnsArrivalModeDefOf.EdgeWalkIn??=new PawnsArrivalModeDef{defName="EdgeWalkIn",workerClass=Check.NotNull(asm.GetType("RimWorld.PawnsArrivalModeWorker_EdgeWalkIn"),"native edge worker")};
            RaidDef=new IncidentDef{defName="RaidEnemy",category=IncidentCategoryDefOf.ThreatBig,workerClass=typeof(IncidentWorker_RaidEnemy),baseChance=1f};
            DefDatabase<IncidentDef>.Clear();foreach(var def in incidentDefs.Where(d=>d.defName!=RaidDef.defName))DefDatabase<IncidentDef>.Add(def);DefDatabase<IncidentDef>.Add(RaidDef);IncidentDefOf.RaidEnemy=RaidDef;
            var body=new BodyDef{corePart=new BodyPartRecord{def=new BodyPartDef{defName="CombatCore",hitPoints=1000}}};body.AllParts.Add(body.corePart);
            var race=Blank<ThingDef>();race.defName="CombatHuman";race.category=ThingCategory.Pawn;race.size=new(1,1);race.race=new RaceProperties{intelligence=Intelligence.Humanlike,body=body};Kind=new PawnKindDef{defName="CombatRaider",race=race};
            var map=w.Pawn.Map;map.mapPawns=new MapPawns(map);((IList<Pawn>)map.mapPawns.AllPawnsSpawned).Add(w.Pawn);map.info.parent=Blank<MapParent>();Set(map.info.parent,"tile",PlanetTile.Invalid);
            map.storyState=new StoryState(map);Find.FactionManager.AllFactionsListForReading.Add(w.Pawn.Faction);Find.FactionManager.AllFactionsListForReading.Add(w.W.Target.Faction);Set(Find.FactionManager,"ofPlayer",w.Pawn.Faction);
            Set(Current.Game,"questManager",new QuestManager());
            Storyteller=new Storyteller{storytellerComps=[]};Set(Current.Game,"storyteller",Storyteller);
            StorytellerComp comp=random?new StorytellerComp_RandomMain{props=new StorytellerCompProperties_RandomMain{mtbDays=.001f,categoryWeights=[new IncidentCategoryEntry{category=IncidentCategoryDefOf.ThreatBig,weight=1f}],randomPointsFactorRange=new FloatRange(1f,1f)}}
                :new StorytellerComp_OnOffCycle{props=new StorytellerCompProperties_OnOffCycle{incident=RaidDef,minDaysPassed=0,onDays=1,offDays=0}};
            Storyteller.storytellerComps.Add(comp);DebugSettings.enableStoryteller=true;
            Static("FireMageCombatRegistration","Install",harmony);Static("FireMageCombatRegistration","Install",harmony);
            var info=ht.GetMethod("GetPatchInfo")!.Invoke(null,[typeof(Storyteller).GetMethod("TryFire")])!;
            var prefixes=((System.Collections.IEnumerable)info.GetType().GetField("Prefixes")!.GetValue(info)!).Cast<object>();
            Check.Equal(1,prefixes.Count(p=>(string)p.GetType().GetField("owner")!.GetValue(p)! == id),"actual ordered installer is idempotent on its production Harmony instance");
            Patch(typeof(Storyteller).GetProperty("AllIncidentTargets")!.GetMethod!,nameof(Targets));Patch(typeof(GenDate).GetProperty("DaysPassedSinceSettleFloat")!.GetMethod!,nameof(Days));
            Patch(typeof(Map).GetMethod("IncidentTargetTags")!,nameof(Tags));Patch(typeof(IncidentCycleUtility).GetMethod("IncidentCountThisInterval")!,nameof(One));
            Patch(typeof(StorytellerUtility).GetMethods(F).Single(m=>m.Name=="DefaultParmsNow"&&m.GetParameters().Length==2),nameof(Parms));
            Patch(typeof(StorytellerComp).GetMethod("TrySelectRandomIncident",F)!,nameof(SelectIncident));Patch(typeof(Rand).GetMethod("MTBEventOccurs",[typeof(float),typeof(float),typeof(float)])!,nameof(Yes));
            Patch(typeof(IncidentWorker).GetMethod("CanFireNow")!,nameof(Yes));Patch(typeof(IncidentWorker_RaidEnemy).GetMethod("TryExecuteWorker",F)!,nameof(Execute));
            Patch(typeof(IncidentWorker_Raid).GetMethod("AdjustedRaidPoints")!,nameof(Points));
            Patch(PawnsArrivalModeDefOf.EdgeWalkIn.Worker.GetType().GetMethod("TryResolveRaidSpawnCenter")!,nameof(Yes));Patch(PawnsArrivalModeDefOf.EdgeWalkIn.Worker.GetType().GetMethod("Arrive")!,nameof(Arrive));
            Patch(typeof(PawnGroupMakerUtility).GetMethod("GeneratePawns")!,nameof(GroupPawns));Patch(typeof(PawnGenerator).GetMethod("GenerateNewPawnInternal",F)!,nameof(FreshBody));
            Patch(typeof(IncidentWorker_RaidEnemy).GetMethod("GenerateRaidLoot",F)!,nameof(Quiet));Patch(typeof(StoryState).GetMethod("Notify_IncidentFired")!,nameof(Quiet));Patch(typeof(Pawn).GetProperty("HealthScale")!.GetMethod!,nameof(HealthOne));
        }
        void Patch(MethodBase method,string callback){var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeCombatContributionTests).GetMethod(callback,F)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[method,hm,null,null,null]);}
        internal void UseNamed(Func<PawnGenerationRequest,Pawn> factory,float budget=1000f)
        {
            Named=true;Budget=budget;BodyFactory=factory;RaidDef=DefDatabase<IncidentDef>.GetNamed("TM_ReforgeFireMageRaid");Kind=DefDatabase<PawnKindDef>.GetNamed("Tribal_Warrior");
            ((StorytellerCompProperties_OnOffCycle)Storyteller.storytellerComps[0].props).incident=RaidDef;
            foreach(string name in new[]{"FireMageRaidDepthPatch","FireMageRaidGroupPatch"}){
                var processor=ht.GetMethod("CreateClassProcessor")!.Invoke(harmony,[T(name)])!;processor.GetType().GetMethod("Patch")!.Invoke(processor,null);
            }
        }
        internal void FireNamed(int tick){Last.Clear();Set(Find.TickManager,"ticksGameInt",tick);Storyteller.StorytellerTick();}
        internal Pawn Fire(int tick,int id=101){Last.Clear();NextIds=[id];Set(Find.TickManager,"ticksGameInt",tick);Storyteller.StorytellerTick();Check.Equal(1,Last.Count,"actual native raid generation yielded one fresh body");return Last[0];}
        public void Dispose()
        {
            ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);DefDatabase<IncidentDef>.Clear();foreach(var d in incidentDefs)DefDatabase<IncidentDef>.Add(d);
            IncidentDefOf.RaidEnemy=oldRaid;RaidStrategyDefOf.ImmediateAttack=oldStrategy;PawnsArrivalModeDefOf.EdgeWalkIn=oldArrival;PawnGroupKindDefOf.Combat=oldGroup;IncidentCategoryDefOf.ThreatBig=oldCategory;DebugSettings.enableStoryteller=storytellerEnabled;raid=null;
        }
    }
    static IEnumerable<TestCase> NativeCases()
    {
        foreach(bool random in new[]{false,true})yield return new("ReforgeCombatContribution.NativeIncidentResult."+random,f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w);using var native=new NativeRaid(w,random);var target=native.Fire(44*60000+1000);long before=Xp(w);
            using((IDisposable)Check.NotNull(Static("FireMageCombat","Capture",w.Pawn,target,"Firebolt","Thing_Probe1",0),"native ordinary raid provenance accepted")){}
            typeof(ReforgeFireboltTests).GetField("Actual",F)!.SetValue(null,7f);w.W.W.Stamp();w.W.W.Impact(target);
            Check.Equal(before+3500L,Xp(w),"actual owned native final result7HP gives3.5XP, not nominal projectile damage");
        }));
    }
}
