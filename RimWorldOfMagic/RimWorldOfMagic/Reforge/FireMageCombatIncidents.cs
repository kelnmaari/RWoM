#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    internal static class FireMageCombatIncidents
    {
        internal sealed class TickScope {internal Storyteller Owner;internal int Tick;internal bool Invalid;}
        sealed class Stamp {internal FiringIncident Incident;internal IncidentParms Parms;internal TickScope Scope;internal double Points;internal bool Used;}
        internal sealed class RaidScope
        {
            internal RaidScope Previous;internal FiringIncident Incident;internal IncidentParms Parms;internal TickScope Tick;
            internal double Points,NamedWealth;internal FireMageRaidRequest Paid;internal int GroupDepth;internal bool Invalid;internal List<Pawn> Roster;
            internal readonly HashSet<Pawn> Fresh=new HashSet<Pawn>(),Group=new HashSet<Pawn>();
        }
        static readonly ConditionalWeakTable<FiringIncident,Stamp> stamps=new ConditionalWeakTable<FiringIncident,Stamp>();
        [ThreadStatic]static TickScope currentTick;[ThreadStatic]static RaidScope currentRaid;
        internal static TickScope EnterTick(Storyteller storyteller)
        {
            if(currentTick!=null){currentTick.Invalid=true;return null;}
            if(storyteller!=Find.Storyteller)return null;
            return currentTick=new TickScope{Owner=storyteller,Tick=FireboltHitDescriptor.Now};
        }
        internal static void ExitTick(TickScope scope){if(scope!=null&&currentTick==scope)currentTick=null;}
        static bool SameTick(TickScope scope)=>scope!=null&&!scope.Invalid&&currentTick==scope&&scope.Tick==FireboltHitDescriptor.Now&&scope.Owner==Find.Storyteller;
        static bool Parameters(IncidentParms p)=>p?.target is Map&& !((Map)p.target).IncidentTargetTags().Contains(IncidentTargetTagDefOf.Map_RaidBeacon)&&p.points>0f&&FireMageCombatWire.Finite(p.points)&&!p.forced&&!p.bypassStorytellerSettings
            &&p.quest==null&&p.questScriptDef==null&&p.controllerPawn==null&&!p.raidArrivalModeForQuickMilitaryAid&&p.lord==null
            &&p.pawnGroups==null&&p.pawnKind==null&&!p.raidForceOneDowned;
        static bool Def(FiringIncident fi)=>fi?.def!=null&&(fi.def==IncidentDefOf.RaidEnemy&&fi.def==DefDatabase<IncidentDef>.GetNamedSilentFail("RaidEnemy")
            &&fi.def.Worker.GetType()==typeof(IncidentWorker_RaidEnemy)||FireMageRaid.IsIncident(fi.def))&&fi.sourceQuestPart==null;
        internal static IEnumerable<FiringIncident> Observe(Storyteller owner,StorytellerComp comp,IEnumerable<FiringIncident> native)
        {
            foreach(var fi in native)
            {
                var tick=currentTick;
                if(SameTick(tick)&&tick.Owner==owner&&(comp?.GetType()==typeof(StorytellerComp_OnOffCycle)||comp?.GetType()==typeof(StorytellerComp_RandomMain))&&owner.storytellerComps.Contains(comp)
                    &&fi?.source==comp&&Def(fi)&&Parameters(fi.parms)&&((Map)fi.parms.target).GetComponent<FireMageCombatMap>()?.Ready==true)
                {stamps.Remove(fi);stamps.Add(fi,new Stamp{Incident=fi,Parms=fi.parms,Scope=tick,Points=fi.parms.points});}
                yield return fi;
            }
        }
        internal static RaidScope EnterFire(Storyteller owner,FiringIncident fi,bool queued)
        {
            if(currentRaid!=null){currentRaid.Invalid=true;return null;}
            if(queued||fi==null||!stamps.TryGetValue(fi,out var stamp)||stamp.Used||!SameTick(stamp.Scope)||owner!=stamp.Scope.Owner
                ||fi.parms!=stamp.Parms||fi.parms.points!=stamp.Points||!Def(fi)||!Parameters(fi.parms))return null;
            stamp.Used=true;
            var r=currentRaid=new RaidScope{Previous=currentRaid,Incident=fi,Parms=fi.parms,Tick=stamp.Scope,Points=stamp.Points};
            if(FireMageRaid.IsIncident(fi.def))
            {
                try{r.NamedWealth=FireMageRaid.Wealth((Map)fi.parms.target);if(!FireMageRaid.CanRun(fi.parms)||!FireMageCombatWire.Finite(r.NamedWealth)||r.NamedWealth<0d||r.NamedWealth>float.MaxValue)r.Invalid=true;}
                catch{r.Invalid=true;}
            }
            return r;
        }
        internal static RaidScope NamedScope(IncidentParms parms)
        {var r=currentRaid;return r!=null&&!r.Invalid&&r.Parms==parms&&SameTick(r.Tick)&&FireMageRaid.IsIncident(r.Incident.def)?r:null;}
        internal static IEnumerable<Pawn> Group(PawnGroupMakerParms parms,IEnumerable<Pawn> native)
        {
            var r=currentRaid;
            if(r==null||r.Invalid||!SameTick(r.Tick)||parms.faction!=r.Parms.faction||parms.groupKind!=PawnGroupKindDefOf.Combat)return native;
            return ObserveGroup(r,native);
        }
        static IEnumerable<Pawn> ObserveGroup(RaidScope r,IEnumerable<Pawn> native)
        {
            r.GroupDepth++;
            try{foreach(var p in native){if(p!=null&&r.Group.Count<4096)r.Group.Add(p);else r.Invalid=true;yield return p;}}
            finally{r.GroupDepth--;}
        }
        internal static void Fresh(Pawn p,PawnGenerationRequest request)
        {
            var r=currentRaid;
            if(r==null||r.Invalid||r.GroupDepth<=0||!SameTick(r.Tick)||p==null||p.Spawned||r.Fresh.Count>=4096
                ||request.Context!=PawnGenerationContext.NonPlayer||request.Faction!=r.Parms.faction||request.KindDef!=p.kindDef||p.kindDef?.race!=p.def)return;
            r.Fresh.Add(p);
        }
        internal static void Roster(IncidentWorker_Raid worker,IncidentParms parms,List<Pawn> pawns,bool debugTest,bool success)
        {
            var r=currentRaid;
            if(r==null||r.Invalid||r.Parms!=parms||debugTest||!success||worker!=r.Incident.def.Worker||!SameTick(r.Tick))return;
            bool named=FireMageRaid.IsIncident(r.Incident.def);
            if((named?!FireMageRaid.SupportedRoster(r,pawns):parms.raidStrategy!=RaidStrategyDefOf.ImmediateAttack||parms.raidArrivalMode!=PawnsArrivalModeDefOf.EdgeWalkIn)
                ||pawns==null||pawns.Count==0||pawns.Count>4096||pawns.Distinct().Count()!=pawns.Count||pawns.Any(p=>!r.Fresh.Contains(p)||!r.Group.Contains(p)))
            {r.Invalid=true;return;}
            r.Roster=pawns.ToList();
        }
        internal static void ExitFire(RaidScope r,bool success,Exception exception)
        {
            if(r==null)return;
            try
            {
                if(currentRaid!=r||r.Invalid||!success||exception!=null||r.Roster==null||!SameTick(r.Tick)||!Parameters(r.Parms))return;
                var map=(Map)r.Parms.target;
                string source=r.Incident.source.GetType()==typeof(StorytellerComp_RandomMain)?"RandomMain":"OnOffCycle";
                try{map.GetComponent<FireMageCombatMap>()?.Register(r.Tick.Tick,r.Points,r.Parms.faction,r.Roster,source+(FireMageRaid.IsIncident(r.Incident.def)?".FireMageRaid.tribal50.l1.v1":".RaidEnemy.ImmediateAttack.EdgeWalkIn.v1"));}catch{/* Unknown/unsupported native data grants no provenance; preserve the real incident result. */}
            }
            finally{if(currentRaid==r)currentRaid=r.Previous;}
        }
    }
    [HarmonyPatch(typeof(Storyteller),nameof(Storyteller.StorytellerTick))]
    internal static class FireMageCombatTickPatch
    {
        static void Prefix(Storyteller __instance,out FireMageCombatIncidents.TickScope __state)=>__state=FireMageCombatIncidents.EnterTick(__instance);
        static void Finalizer(FireMageCombatIncidents.TickScope __state)=>FireMageCombatIncidents.ExitTick(__state);
    }
    [HarmonyPatch(typeof(Storyteller),nameof(Storyteller.MakeIncidentsForInterval),new[]{typeof(StorytellerComp),typeof(List<IIncidentTarget>)})]
    internal static class FireMageCombatIntervalPatch
    {static void Postfix(Storyteller __instance,StorytellerComp comp,ref IEnumerable<FiringIncident> __result)=>__result=FireMageCombatIncidents.Observe(__instance,comp,__result);}
    [HarmonyPatch(typeof(Storyteller),nameof(Storyteller.TryFire))]
    internal static class FireMageCombatFirePatch
    {
        static void Prefix(Storyteller __instance,FiringIncident fi,bool queued,out FireMageCombatIncidents.RaidScope __state)=>__state=FireMageCombatIncidents.EnterFire(__instance,fi,queued);
        static void Finalizer(bool __result,Exception __exception,FireMageCombatIncidents.RaidScope __state)=>FireMageCombatIncidents.ExitFire(__state,__result,__exception);
    }
    [HarmonyPatch(typeof(PawnGroupMakerUtility),nameof(PawnGroupMakerUtility.GeneratePawns))]
    internal static class FireMageCombatGroupPatch
    {static void Postfix(PawnGroupMakerParms parms,ref IEnumerable<Pawn> __result)=>__result=FireMageCombatIncidents.Group(parms,__result);}
    [HarmonyPatch(typeof(PawnGenerator),"GenerateNewPawnInternal")]
    internal static class FireMageCombatFreshPatch
    {static void Postfix(Pawn __result,PawnGenerationRequest request)=>FireMageCombatIncidents.Fresh(__result,request);}
    [HarmonyPatch(typeof(IncidentWorker_Raid),nameof(IncidentWorker_Raid.TryGenerateRaidInfo))]
    internal static class FireMageCombatRosterPatch
    {static void Postfix(IncidentWorker_Raid __instance,IncidentParms parms,List<Pawn> pawns,bool debugTest,bool __result)=>FireMageCombatIncidents.Roster(__instance,parms,pawns,debugTest,__result);}
    [HarmonyPatch(typeof(Pawn_GuestTracker),nameof(Pawn_GuestTracker.SetGuestStatus))]
    internal static class FireMageCombatCustodyPatch
    {static void Prefix(Pawn ___pawn,Faction newHost){if(newHost!=null)FireMageCombatMap.Custody(___pawn);}}
    [HarmonyPatch(typeof(Thing),nameof(Thing.SetFactionDirect))]
    internal static class FireMageCombatFactionPatch
    {static void Postfix(Thing __instance){if(__instance is Pawn p)FireMageCombatMap.FactionChanged(p);}}
    [HarmonyPatch(typeof(Thing),nameof(Thing.SetFaction))]
    internal static class FireMageCombatFactionTransferPatch
    {static void Postfix(Thing __instance){if(__instance is Pawn p)FireMageCombatMap.FactionChanged(p);}}
}
#endif
