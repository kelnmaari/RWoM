#if RW17
using System;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using Verse;
namespace TorannMagic.Reforge
{
    // This is bounded resurrection coverage, not the broader support policy.
    // Hidden arbitrary mod quest references have no universal negative detector.
    internal static class PatientResurrectionPolicy
    {
        internal static bool LifeIdentity(Pawn p)
        {
            try{return p!=null && p.GetType()==typeof(Pawn) && p.thingIDNumber>=0 && SupportCareHistory.Identity(p.GetUniqueLoadID())
                && p.health?.hediffSet?.hediffs!=null && p.RaceProps?.IsFlesh==true && (p.RaceProps.Humanlike || p.RaceProps.Animal)
                && p.RaceProps.body?.corePart!=null && p.RaceProps.body.AllParts.Contains(p.RaceProps.body.corePart)
                && (!p.Spawned || p.Map?.mapPawns?.AllPawnsSpawned.Count(x=>x!=null && x.thingIDNumber==p.thingIDNumber)==1);}
            catch{return false;}
        }
        internal static bool Owned(Pawn p)
        {try{return p!=null && p.Faction!=null && ReferenceEquals(p.Faction,Faction.OfPlayerSilentFail) && !p.IsPrisoner && (p.HostFaction==null || p.IsSlave) && !p.IsQuestLodger();}catch{return false;}}
        static bool Loaded<T>(T definition)where T:Def=>definition!=null && DefDatabase<T>.AllDefsListForReading.Count(d=>ReferenceEquals(d,definition))==1
            && DefDatabase<T>.AllDefsListForReading.Count(d=>d.defName==definition.defName)==1;
        static bool Official(Def d)=>d?.modContentPack!=null && (d.modContentPack.IsCoreMod || d.modContentPack.IsOfficialMod);
        internal static string Refusal(Pawn p,Corpse corpse)
        {
            try{
                if(!LifeIdentity(p))return "UnsupportedIdentity";
                var race=p.RaceProps;var body=race.body;
                if(!Loaded(p.def) || p.def.thingClass!=typeof(Pawn) || !Loaded(body) || body.AllParts.Count==0
                    || body.AllParts.Distinct().Count()!=body.AllParts.Count || body.AllParts.Any(part=>part==null || part.def==null)
                    || body.AllParts.Any(part=>part!=body.corePart && (part.parent==null || !body.AllParts.Contains(part.parent))))return "UnsupportedAnatomy";
                if(race.Humanlike){if(p.def!=ThingDefOf.Human || p.def.modContentPack?.PackageId!="ludeon.rimworld" || body!=BodyDefOf.Human)return "UnsupportedHuman";}
                else if(!race.Animal || !Official(p.def) || !Official(body) || !Loaded(race.FleshType) || !Official(race.FleshType))return "UnsupportedAnimal";
                if(race.corpseDef==null || !Loaded(race.corpseDef) || !Official(race.corpseDef) || race.corpseDef.thingClass!=typeof(Corpse))return "UnsupportedCorpseDef";
                if(corpse!=null && (corpse.GetType()!=typeof(Corpse) || corpse.def!=race.corpseDef || corpse.InnerPawn!=p))return "UnsupportedCorpse";
                if(p is TMPawnSummoned || p.AllComps.Any(c=>c is CompSummoned || c is CompPolymorph || c is CompAnimalController controller && controller.summonerPawn!=null)
                    || TM_Calc.IsGolem(p) || TM_Calc.IsElemental(p) || race.DeathActionWorker is DeathWorker_Poppi)return "CreatedOrigin";
                if(TM_Calc.IsUndead(p) || TM_Calc.IsSpirit(p) || TM_Calc.IsPossessedBySpirit(p) || TM_Calc.IsPolymorphed(p)
                    || p.health.hediffSet.HasHediff(TorannMagicDefOf.TM_ShapeshiftHD) || p.IsMutant || p.IsShambler || p.IsCreepJoiner)return "AbnormalOrigin";
                if(p.AllComps.Any(c=>c==null || c.GetType().Assembly!=typeof(Pawn).Assembly && c.GetType().Assembly!=typeof(CompAbilityUserMagic).Assembly
                    && c.GetType().Assembly!=typeof(AbilityUser.CompAbilityUser).Assembly))return "UnsupportedOriginAdapter";
                if(p.IsPrisoner || p.HostFaction!=null && !p.IsSlave || p.IsQuestLodger())return "Custody";
                return QuestRefusal(p,corpse);
            }catch{return "UncertainNativeContext";}
        }
        static string QuestRefusal(Pawn p,Corpse corpse)
        {
            if(Find.QuestManager==null || Find.QuestManager.QuestsListForReading==null)return "UnavailableQuestContext";
            if(QuestUtility.IsReservedByQuestOrQuestBeingGenerated(p) || p.IsQuestLodger())return "QuestReserved";
            if(p.questTags?.Count>0 || corpse?.questTags?.Count>0)return "UnexplainedQuestTags";
            var quests=Find.QuestManager.QuestsListForReading.ToArray();
            if(QuestGen.quest!=null)quests=quests.Concat(new[]{QuestGen.quest}).Distinct().ToArray();
            foreach(var quest in quests){
                if(quest==null)return "UncertainQuest";if(quest.Historical)continue;
                if(quest.QuestLookTargets.Any(t=>t.Thing==p || corpse!=null && t.Thing==corpse)
                    || quest.QuestSelectTargets.Any(t=>t.Thing==p || corpse!=null && t.Thing==corpse))return "QuestTarget";
                // Native parts can expose reservations/targets. Custom parts may
                // hide arbitrary references; no broad negative proof is invented.
                if(quest.PartsListForReading==null || quest.PartsListForReading.Any(part=>part==null || part.GetType().Assembly!=typeof(Quest).Assembly))return "UnsupportedQuestAdapter";
            }
            return "None";
        }
    }
}
#endif
