#if RW17
using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TorannMagic.Reforge
{
    // Contextual outputs only. These reads neither authorize work nor authenticate
    // useful clinical work, and never award contribution or mutate a patient's HP.
    internal static class PriestMedicalPassives
    {
        sealed class MedicalReads { internal StatDef Tend, Operation; }
        static readonly ConditionalWeakTable<Pawn,MedicalReads> reads=new ConditionalWeakTable<Pawn,MedicalReads>();
        static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
        static bool Core(Def d)=>d?.modContentPack?.PackageId?.ToLowerInvariant()=="ludeon.rimworld";
        static bool MedicalStat(StatDef stat,out bool tend)
        {
            tend=stat?.defName=="MedicalTendSpeed";
            return stat!=null && (tend || stat.defName=="MedicalOperationSpeed") && Core(stat) && !stat.immutable
                && ReferenceEquals(DefDatabase<StatDef>.GetNamedSilentFail(stat.defName),stat)
                && (!tend || ReferenceEquals(stat,StatDefOf.MedicalTendSpeed));
        }
        // Each weak pawn entry remembers at most the two originally admitted
        // native definitions. Replaced definitions are unsupported for new bonuses.
        static bool Remember(Pawn p,StatDef stat,bool tend)
        {
            var prior=reads.GetValue(p,_=>new MedicalReads());
            if(tend){if(prior.Tend==null)prior.Tend=stat;return ReferenceEquals(prior.Tend,stat);}
            if(prior.Operation==null)prior.Operation=stat;
            return ReferenceEquals(prior.Operation,stat);
        }
        internal static bool BypassCache(Pawn p,StatDef stat)
        {
            try
            {
                if(p==null || stat==null)return false;
                if(reads.TryGetValue(p,out var prior) && (ReferenceEquals(prior.Tend,stat)||ReferenceEquals(prior.Operation,stat)))return true;
                return MedicalStat(stat,out var tend) && PriestGameplay.IsProductionBinding(PawnCareerRepository.TryGet(p)) && Remember(p,stat,tend);
            }
            catch{return false;}
        }
        static bool Doctor(Pawn p)=>p!=null && p.Spawned && !p.Destroyed && p.health!=null && !p.Dead && !p.Downed
            && WorkTypeDefOf.Doctor!=null && !p.WorkTypeIsDisabled(WorkTypeDefOf.Doctor);
        static bool Patient(Pawn doctor,Pawn patient)=>SupportPatientPolicy.Valid(doctor,patient,SupportPatientMode.Ordinary);

        internal static float Rehabilitation(Pawn doctor,Pawn patient,float potency,float cap,float nativeResult)
        {
            try
            {
                if(Scribe.mode!=LoadSaveMode.Inactive || !Finite(potency) || potency<0 || !Finite(cap) || cap<0
                    || !Finite(nativeResult) || nativeResult<0 || nativeResult>cap || !Doctor(doctor) || !Patient(doctor,patient)
                    || !patient.health.HasHediffsNeedingTend() || !PriestGameplay.TryGetMedicalRanks(doctor,out var rank,out _)
                    || rank<=0 || rank>5)return nativeResult;
                float multiplier=1f+.02f*rank;
                float adjusted=nativeResult*multiplier;
                return Finite(multiplier) && multiplier>=1 && Finite(adjusted)?Mathf.Clamp(adjusted,0,cap):nativeResult;
            }
            catch{return nativeResult;}
        }
        static bool CurrentWork(Pawn doctor,StatDef stat,bool tend,out Pawn patient)
        {
            patient=null;
            var job=doctor.CurJob;var driver=doctor.jobs?.curDriver;
            if(job==null || driver==null || driver.ended || driver.pawn!=doctor || !ReferenceEquals(driver.job,job))return false;
            patient=job.targetA.Pawn;
            if(!Patient(doctor,patient))return false;
            if(tend)return JobDefOf.TendPatient!=null && ReferenceEquals(job.def,JobDefOf.TendPatient)
                && driver.GetType()==typeof(JobDriver_TendPatient) && job.def.driverClass==typeof(JobDriver_TendPatient)
                && patient.health.HasHediffsNeedingTend();
            var bill=job.bill as Bill_Medical;var recipe=bill?.recipe;
            if(JobDefOf.DoBill==null || !ReferenceEquals(job.def,JobDefOf.DoBill) || driver.GetType()!=typeof(JobDriver_DoBill)
                || job.def.driverClass!=typeof(JobDriver_DoBill) || recipe==null || bill.suspended || !Core(recipe)
                || !ReferenceEquals(DefDatabase<RecipeDef>.GetNamedSilentFail(recipe.defName),recipe)
                || SkillDefOf.Medicine==null || !ReferenceEquals(recipe.workSkill,SkillDefOf.Medicine)
                || !ReferenceEquals(recipe.workSpeedStat,stat))return false;
            var worker=recipe.Worker;
            return worker is Recipe_Surgery && worker.GetType().Module==typeof(Recipe_Surgery).Module;
        }
        internal static float QuietMinistry(Pawn doctor,StatDef stat,float nativeResult)
        {
            try
            {
                if(Scribe.mode!=LoadSaveMode.Inactive || !Finite(nativeResult) || nativeResult<=0 || !MedicalStat(stat,out var tend)
                    || !Doctor(doctor) || !CurrentWork(doctor,stat,tend,out _) || !PriestGameplay.TryGetMedicalRanks(doctor,out _,out var rank)
                    || rank<=0 || rank>5)return nativeResult;
                var room=doctor.GetRoom();
                if(room==null || !ReferenceEquals(room.Map,doctor.Map) || room.PsychologicallyOutdoors || RoomStatDefOf.Cleanliness==null)return nativeResult;
                float cleanliness=room.GetStat(RoomStatDefOf.Cleanliness);
                if(!Finite(cleanliness) || cleanliness<0 || !Remember(doctor,stat,tend))return nativeResult;
                float adjusted=nativeResult*(1f+.02f*rank);
                return Finite(adjusted) && Finite(stat.minValue) && Finite(stat.maxValue) && stat.minValue<=stat.maxValue
                    ?Mathf.Clamp(adjusted,stat.minValue,stat.maxValue):nativeResult;
            }
            catch{return nativeResult;}
        }
    }

    [HarmonyPatch(typeof(TendUtility),nameof(TendUtility.CalculateBaseTendQuality),new[]{typeof(Pawn),typeof(Pawn),typeof(float),typeof(float)})]
    internal static class PriestRehabilitationPatch
    {
        static void Postfix(Pawn doctor,Pawn patient,float medicinePotency,float medicineQualityMax,ref float __result)
            =>__result=PriestMedicalPassives.Rehabilitation(doctor,patient,medicinePotency,medicineQualityMax,__result);
    }
    // The outer Thing overload may cache its inner result. Bypass that cache
    // before it can retain a contextual grant, including after owner removal.
    [HarmonyPatch(typeof(StatWorker),nameof(StatWorker.GetValue),new[]{typeof(Thing),typeof(bool),typeof(int)})]
    internal static class PriestMedicalCacheBypassPatch
    {
        static void Prefix(Thing thing,StatDef ___stat,ref int cacheStaleAfterTicks)
        {if(PriestMedicalPassives.BypassCache(thing as Pawn,___stat))cacheStaleAfterTicks=-1;}
    }
    [HarmonyPatch(typeof(StatWorker),nameof(StatWorker.GetValue),new[]{typeof(StatRequest),typeof(bool)})]
    internal static class PriestQuietMinistryPatch
    {
        static void Postfix(StatRequest req,StatDef ___stat,ref float __result)
            =>__result=PriestMedicalPassives.QuietMinistry(req.Thing as Pawn,___stat,__result);
    }
}
#endif
