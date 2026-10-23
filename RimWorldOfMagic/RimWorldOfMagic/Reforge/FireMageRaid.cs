#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class FireMageRaidRefused:Exception {internal FireMageRaidRefused(string message):base(message){}}
    internal static class FireMageRaid
    {
        internal const string IncidentName="TM_ReforgeFireMageRaid",StrategyName="TM_ReforgeFireMageImmediateAttack";
        internal static RaidStrategyDef Strategy=>DefDatabase<RaidStrategyDef>.GetNamedSilentFail(StrategyName);
        internal static bool IsIncident(IncidentDef def)=>def!=null&&def==DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentName)
            &&def.modContentPack?.PackageId?.ToLowerInvariant()==FireMageGameplay.PackageId&&def.Worker.GetType()==typeof(IncidentWorker_FireMageRaid);
        internal static double Wealth(Map map)=>((IIncidentTarget)map).PlayerWealthForStoryteller;
        internal static bool FactionSupported(Faction faction)=>faction!=null&&faction.def==DefDatabase<FactionDef>.GetNamedSilentFail("TribeSavage")
            &&FireMageRaidEnvelope.Core(faction.def)&&faction.def.techLevel==TechLevel.Neolithic&&!faction.deactivated&&faction.HostileTo(Faction.OfPlayer);
        internal static bool CanRun(IncidentParms parms)
        {
            if(!(parms?.target is Map map)||!map.IsPlayerHome||parms.forced||parms.bypassStorytellerSettings||parms.points<=0f||parms.points>10000f
                ||!FireMageCombatWire.Finite(parms.points)||parms.quest!=null||parms.questScriptDef!=null||parms.controllerPawn!=null||parms.lord!=null||parms.pawnKind!=null
                ||parms.pawnGroups!=null||parms.pawnGroupKind!=null&&parms.pawnGroupKind!=PawnGroupKindDefOf.Combat||parms.raidForceOneDowned||parms.raidArrivalModeForQuickMilitaryAid||parms.raidStrategy!=null&&parms.raidStrategy!=Strategy
                ||parms.raidArrivalMode!=null&&parms.raidArrivalMode!=PawnsArrivalModeDefOf.EdgeWalkIn||map.IncidentTargetTags().Contains(IncidentTargetTagDefOf.Map_RaidBeacon)
                ||CampaignBoundary.PolicyFor(Verse.Current.Game)!=FireMageGameplay.PilotPolicy||!FireMageGameplay.Available(out _)||!FireMageRaidEnvelope.Loaded
                ||Strategy?.Worker?.GetType()!=typeof(RaidStrategyWorker_FireMageRaid)||Strategy.modContentPack?.PackageId?.ToLowerInvariant()!=FireMageGameplay.PackageId)return false;
            if(parms.faction!=null)return FactionSupported(parms.faction);
            return Find.FactionManager.AllFactionsListForReading.Any(FactionSupported);
        }
        internal sealed class Scope
        {
            internal IncidentParms Parms;internal Map Map;internal FireMageRaidRequest Request;internal PawnGroupMakerParms Group;
            internal readonly HashSet<Pawn> Fresh=new HashSet<Pawn>();internal readonly List<Pawn> Returned=new List<Pawn>();
            internal bool NativeActive;internal int NativeDepth;internal Pawn Selected;
        }
        [ThreadStatic]static Scope current;
        static bool Current(Scope s)=>s!=null&&current==s&&s.Map.GetComponent<FireMageRaidMap>()?.Holds(s.Request)==true
            &&FireMageCombatIncidents.NamedScope(s.Parms)?.Paid==s.Request;
        internal static bool SuppressIndependentClassRoll(Pawn p)=>Current(current)&&current.NativeActive&&current.NativeDepth==1&&p!=null
            &&p.kindDef==FireMageRaidEnvelope.Kind&&p.Faction==current.Parms.faction&&!p.Spawned;
        internal static bool BlocksLegacyBeforeEnrollment(Pawn p)=>SuppressIndependentClassRoll(p)||Current(current)&&current.Selected==p&&!p.Spawned;
        internal static bool Authorizes(Pawn p,string requestId)=>Current(current)&&current.Selected==p&&current.Fresh.Contains(p)&&current.Returned.Contains(p)
            &&current.Request.Budget.RequestId==requestId&&!p.Spawned&&!p.Destroyed&&!p.Dead&&!p.Downed&&p.Faction==current.Parms.faction
            &&p.guest?.HostFaction==null&&PawnCareerRepository.TryGet(p)==null;
        internal static Scope EnterNative(){if(current==null||!current.NativeActive)return null;current.NativeDepth++;return current;}
        internal static void ExitNative(Scope scope){if(scope!=null&&scope.NativeDepth>0)scope.NativeDepth--;}
        internal static void Fresh(Pawn p,PawnGenerationRequest request)
        {
            if(current==null||!current.NativeActive||current.NativeDepth!=1||p==null||p.Spawned||request.KindDef!=FireMageRaidEnvelope.Kind
                ||request.Context!=PawnGenerationContext.NonPlayer||request.Faction!=current.Parms.faction||!request.ForceGenerateNewPawn)return;
            current.Fresh.Add(p);
        }
        internal static FireMageRaidRequest Begin(IncidentParms parms)
        {
            var native=FireMageCombatIncidents.NamedScope(parms);if(native==null||native.Paid!=null||!CanRun(parms))return null;
            if(parms.faction==null){var factions=Find.FactionManager.AllFactionsListForReading.Where(FactionSupported).ToArray();if(factions.Length==0)return null;parms.faction=factions.RandomElement();}
            var map=(Map)parms.target;
            string source=native.Incident.source.GetType()==typeof(StorytellerComp_RandomMain)?"RandomMain":"OnOffCycle";
            var request=map.GetComponent<FireMageRaidMap>()?.Freeze((float)native.Points,(float)native.NamedWealth,parms.faction,native.Tick.Tick,source);
            if(request==null||!request.Begin())return null;return native.Paid=request;
        }
        internal static bool OverrideGroup(PawnGroupMakerParms group,out IEnumerable<Pawn> pawns)
        {pawns=null;if(!Current(current)||!ReferenceEquals(current.Group,group))return false;pawns=Generate(current);return true;}
        static IEnumerable<Pawn> Generate(Scope scope)
        {
            for(int i=0;i<scope.Request.Budget.Count;i++)
            {
                if(!Current(scope))throw new FireMageRaidRefused("The frozen native request is no longer current.");
                Pawn p;scope.NativeActive=true;
                try{p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(FireMageRaidEnvelope.Kind,scope.Parms.faction,PawnGenerationContext.NonPlayer,scope.Map.Tile,
                    forceGenerateNewPawn:true,allowDead:false,allowDowned:false,canGeneratePawnRelations:true,mustBeCapableOfViolence:true,forceAddFreeWarmLayerIfNeeded:false,
                    allowPregnant:false,allowAddictions:false,fixedBiologicalAge:20f,fixedChronologicalAge:20f,forceNoIdeo:true,forbidAnyTitle:true,
                    forcedXenotype:XenotypeDefOf.Baseliner,forceBaselinerChance:1f));}
                finally{scope.NativeActive=false;}
                if(!Current(scope)||!scope.Fresh.Contains(p)||scope.Returned.Contains(p)||!FireMageRaidEnvelope.Pawn(p,scope.Parms.faction,false))
                    throw new FireMageRaidRefused("The first native unspawned result differs from the frozen ordinary tribal envelope.");
                scope.Returned.Add(p);yield return p;
            }
        }
        internal static List<Pawn> Materialize(IncidentParms parms)
        {
            var native=FireMageCombatIncidents.NamedScope(parms);var request=native?.Paid;
            if(current!=null||request==null||!((Map)parms.target).GetComponent<FireMageRaidMap>().Holds(request))throw new FireMageRaidRefused("A frozen authenticated native request is required.");
            var s=new Scope{Parms=parms,Map=(Map)parms.target,Request=request};current=s;
            try
            {
                s.Group=IncidentParmsUtility.GetDefaultPawnGroupMakerParms(PawnGroupKindDefOf.Combat,parms);
                var roster=PawnGroupMakerUtility.GeneratePawns(s.Group).ToList();
                if(!Current(s)||roster.Count!=request.Budget.Count||!roster.SequenceEqual(s.Returned))throw new FireMageRaidRefused("The actual roster differs from its prepaid proposal.");
                request.StageRoster(roster);
                for(int i=0;i<roster.Count;i++)if(request.Budget.Carrier(i))
                {
                    var p=roster[i];s.Selected=p;
                    p.story.traits.GainTrait(new Trait(DefDatabase<TraitDef>.GetNamed("InnerFire"),0));
                    var comp=p.GetCompAbilityUserMagic();if(comp==null)throw new FireMageRaidRefused("The native magic component is missing.");
                    comp.SetIsMagicUser();comp.Initialize();p.needs.AddOrRemoveNeedsAsAppropriate();
                    if(!Authorizes(p,request.Budget.RequestId)||!FireMageGameplay.InitializeNpc(p,request.Budget.RequestId))throw new FireMageRaidRefused("The prepaid native career could not be committed.");
                    var a=PawnCareerRepository.TryGet(p);var f=a.Ledger.GetFamily("InnerFire");
                    if(a.CareerOrigin?.RequestId!=request.Budget.RequestId||f.Level!=1||f.LifetimeUnits!=0)throw new FireMageRaidRefused("NPC admission cannot invent earned progress.");
                }
                s.Selected=null;
                for(int i=0;i<roster.Count;i++)if(!Current(s)||!FireMageRaidEnvelope.Pawn(roster[i],parms.faction,request.Budget.Carrier(i)))throw new FireMageRaidRefused("A callback changed the unspawned roster.");
                parms.raidArrivalMode.Worker.Arrive(roster,parms);
                if(!Current(s)||roster.Any(p=>!p.Spawned||p.Map!=s.Map||p.Faction!=parms.faction))throw new FireMageRaidRefused("The native arrival did not retain the owned roster.");
                request.Spawned(roster);return roster;
            }
            catch(FireMageRaidRefused e){request.Fail(e.Message);throw;}
            catch{request.Fail("Native generation or arrival failed.");throw;}
            finally
            {
                s.Selected=null;s.NativeActive=false;if(current==s)current=null;
                if(request.Phase!=2)foreach(var p in s.Fresh)if(p!=null&&!p.Spawned&&!p.Destroyed&&p.ParentHolder==null&&p.MapHeld==null&&p.Corpse==null
                    &&!Find.WorldPawns.Contains(p)&&p.kindDef==FireMageRaidEnvelope.Kind&&p.Faction==parms.faction&&p.Faction!=Faction.OfPlayer
                    &&!p.IsPrisoner&&!p.IsSlave&&p.guest?.HostFaction==null)
                {var a=PawnCareerRepository.TryGet(p);if(a==null||a.CareerOrigin?.RequestId==request.Budget.RequestId)p.Destroy(DestroyMode.Vanish);}
            }
        }
        internal static bool SupportedRoster(FireMageCombatIncidents.RaidScope scope,List<Pawn> roster)=>scope?.Paid?.RosterIs(roster)==true&&((Map)scope.Parms.target).GetComponent<FireMageRaidMap>()?.Owns(scope.Paid)==true
            &&scope.Parms.raidStrategy==Strategy&&scope.Parms.raidArrivalMode==PawnsArrivalModeDefOf.EdgeWalkIn;
    }
    public sealed class IncidentWorker_FireMageRaid:IncidentWorker_RaidEnemy
    {
        protected override bool CanFireNowSub(IncidentParms parms)=>FireMageRaid.CanRun(parms);
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var request=FireMageRaid.Begin(parms);if(request==null)return false;
            bool completed=false;
            try{return completed=base.TryExecuteWorker(parms)&&request.Phase==2;}
            catch(FireMageRaidRefused e){request.Fail(e.Message);return false;}
            finally{if(!completed)request.Fail("The native incident did not complete.");}
        }
        protected override bool TryResolveRaidFaction(IncidentParms parms)=>FireMageRaid.FactionSupported(parms.faction);
        public override void ResolveRaidStrategy(IncidentParms parms,PawnGroupKindDef groupKind)
        {if(parms.raidStrategy!=null&&parms.raidStrategy!=FireMageRaid.Strategy)throw new FireMageRaidRefused("Unsupported raid strategy.");parms.raidStrategy=FireMageRaid.Strategy;}
        public override bool TryResolveRaidArriveMode(IncidentParms parms){parms.raidArrivalMode=PawnsArrivalModeDefOf.EdgeWalkIn;return parms.raidArrivalMode!=null;}
        public override void ResolveRaidAgeRestriction(IncidentParms parms){parms.raidAgeRestriction=null;}
    }
    public sealed class RaidStrategyWorker_FireMageRaid:RaidStrategyWorker_ImmediateAttack
    {public override bool CanUseWith(IncidentParms parms,PawnGroupKindDef groupKind)=>false;public override List<Pawn> SpawnThreats(IncidentParms parms)=>FireMageRaid.Materialize(parms);}
    [HarmonyPatch(typeof(PawnGroupMakerUtility),nameof(PawnGroupMakerUtility.GeneratePawns))]
    internal static class FireMageRaidGroupPatch
    {static bool Prefix(PawnGroupMakerParms parms,ref IEnumerable<Pawn> __result){if(!FireMageRaid.OverrideGroup(parms,out var own))return true;__result=own;return false;}}
    [HarmonyPatch(typeof(PawnGenerator),"GenerateNewPawnInternal")]
    internal static class FireMageRaidDepthPatch
    {static void Prefix(out FireMageRaid.Scope __state)=>__state=FireMageRaid.EnterNative();static void Postfix(Pawn __result,PawnGenerationRequest request)=>FireMageRaid.Fresh(__result,request);static void Finalizer(FireMageRaid.Scope __state)=>FireMageRaid.ExitNative(__state);}
}
#endif
