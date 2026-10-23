#if RW17
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    internal enum PatientLifeStatus { Living=1, DeathPending=2, Dead=3, Resurrecting=4, Terminal=5 }

    // Consumers get values, never the mutable repository record. The nonce scopes
    // counters across an absent legacy root followed by a new live observation.
    internal sealed class PatientLifeToken:IExposable
    {
        int schema=1,patientId=-1,status;long generation,eventSequence;string pawnId,lifelineId;bool invalid,parsed=true;
        public PatientLifeToken(){}
        internal PatientLifeToken(int id,string load,string lineage,long life,long watermark,PatientLifeStatus phase)
        {patientId=id;pawnId=load;lifelineId=lineage;generation=life;eventSequence=watermark;status=(int)phase;}
        internal int PatientId=>patientId;internal string PawnId=>pawnId;internal string LifelineId=>lifelineId;
        internal long Generation=>generation;internal long EventSequence=>eventSequence;internal PatientLifeStatus Status=>(PatientLifeStatus)status;
        internal bool Valid=>!invalid && schema==1 && patientId>=0 && SupportCareHistory.Identity(pawnId) && Nonce(lifelineId)
            && generation>0 && eventSequence>=generation && status>=1 && status<=5;
        internal static bool Nonce(string value)=>Guid.TryParseExact(value,"N",out _);
        internal bool Same(PatientLifeToken other)=>Valid && other?.Valid==true && patientId==other.patientId && pawnId==other.pawnId
            && lifelineId==other.lifelineId && generation==other.generation && eventSequence==other.eventSequence && status==other.status;
        internal bool ReferenceMatches(Pawn p){try{return p!=null && p.thingIDNumber==patientId && p.GetUniqueLoadID()==pawnId;}catch{return false;}}
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)try{PriestCoreExecutionState.Shape(Scribe.loader.curXmlParent,"schema patientId pawnId lifelineId generation eventSequence status","invalid",null);}catch{invalid=true;parsed=false;}
            if(!parsed && Scribe.mode!=LoadSaveMode.Saving)return;
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref patientId,"patientId",-1,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);ReforgeScalar.Text(ref lifelineId,"lifelineId",false,ref invalid);
            ReforgeScalar.Look(ref generation,"generation",-1L,ref invalid);ReforgeScalar.Look(ref eventSequence,"eventSequence",-1L,ref invalid);ReforgeScalar.Look(ref status,"status",0,ref invalid);
            if(Scribe.mode==LoadSaveMode.LoadingVars && !Valid)invalid=true;
        }
    }
    internal sealed class PatientDeathSnapshot
    {
        internal PatientLifeToken Life {get;}internal long EventSequence {get;}internal bool OwnedAtDeath {get;}
        internal string Refusal {get;}internal int CorpseId {get;}internal string CorpseLoadId {get;}internal bool Settled {get;}
        internal PatientDeathSnapshot(PatientLifeToken life,long death,bool owned,string refusal,int bodyId,string bodyLoad,bool settled)
        {Life=life;EventSequence=death;OwnedAtDeath=owned;Refusal=refusal;CorpseId=bodyId;CorpseLoadId=bodyLoad;Settled=settled;}
    }
    internal sealed class PatientLifeState:IExposable
    {
        internal int schema=2,patientId=-1,phase=(int)PatientLifeStatus.Terminal,killDepth,deathDepth,corpseId=-1;
        internal long generation,eventSequence,generationFloor,eventFloor,deathGeneration,deathEvent;
        internal string pawnId,lifelineId,resurrectionRefusal="None",candidateRefusal="None",corpseLoadId="None";
        internal bool invalid,transitionCommitted,candidate,candidateReady,candidateOwned,ownedAtDeath,deathCommitted,bodyBound,settled,consumed;
        internal Pawn patient;internal Corpse corpse;internal bool referencesReady=true,parsed=true;bool legacy;
        public PatientLifeState(){}
        internal PatientLifeStatus Status=>(PatientLifeStatus)phase;
        // Separate native invocation depth cannot be cleared by a nested
        // operation finishing its own transition latch.
        internal bool InFlight=>transitionCommitted || killDepth!=0 || deathDepth!=0;
        internal PatientLifeToken Token=>new PatientLifeToken(patientId,pawnId,lifelineId,generation,eventSequence,invalid?PatientLifeStatus.Terminal:Status);
        internal bool Valid {get{try{return StructuralValid;}catch{return false;}}}
        bool StructuralValid=>!invalid && schema==2 && patientId>=0 && SupportCareHistory.Identity(pawnId) && PatientLifeToken.Nonce(lifelineId)
            && generation>0 && eventSequence>=generation && generationFloor==generation && eventFloor==eventSequence
            && phase>=1 && phase<=5 && killDepth>=0 && killDepth<=32 && deathDepth>=0 && deathDepth<=32 && SupportCareHistory.Identity(resurrectionRefusal) && SupportCareHistory.Identity(candidateRefusal)
            && (Status==PatientLifeStatus.Terminal || eventSequence-generation==(Status==PatientLifeStatus.Dead || Status==PatientLifeStatus.Resurrecting?generation:generation-1))
            && (!deathCommitted?deathGeneration==0 && deathEvent==0 && !bodyBound && !settled && !consumed:
                deathGeneration>0 && deathGeneration<=generation && deathEvent>0 && deathEvent<=eventSequence && deathEvent-deathGeneration==deathGeneration)
            && (Status!=PatientLifeStatus.Dead && Status!=PatientLifeStatus.Resurrecting || deathCommitted && deathGeneration==generation && deathEvent==eventSequence)
            && (Status!=PatientLifeStatus.Living || !candidate && (!deathCommitted || consumed && deathGeneration<generation))
            && (!bodyBound?corpseId==-1 && corpseLoadId=="None":corpseId>=0 && SupportCareHistory.Identity(corpseLoadId))
            && (!settled || deathCommitted && bodyBound && !consumed) && (!candidate || transitionCommitted && Status==PatientLifeStatus.DeathPending)
            && (!candidateReady || candidate)
            && (!referencesReady || patient!=null && patient.thingIDNumber==patientId && patient.GetUniqueLoadID()==pawnId);
        internal void Reject(){invalid=true;phase=(int)PatientLifeStatus.Terminal;settled=false;consumed|=deathCommitted;candidate=candidateReady=false;transitionCommitted=false;killDepth=deathDepth=0;}
        internal bool Advance(bool life)
        {
            if(!Valid || eventSequence==long.MaxValue || life && generation==long.MaxValue){Reject();return false;}
            eventSequence++;eventFloor=eventSequence;if(life){generation++;generationFloor=generation;}return true;
        }
        internal bool BodyExact(Pawn p,Corpse body)
        {try{return bodyBound && p!=null && body!=null && body==corpse && body.GetType()==typeof(Corpse) && !body.Destroyed
            && body.thingIDNumber==corpseId && body.GetUniqueLoadID()==corpseLoadId && body.InnerPawn==p && p.Corpse==body;}catch{return false;}}
        internal void LoseBody(){settled=false;consumed=true;corpse=null;}
        const string LegacyFields="schema patientId pawnId lifelineId generation eventSequence generationFloor eventFloor phase killDepth transitionCommitted candidate candidateReady candidateOwned candidateRefusal ownedAtDeath deathCommitted deathGeneration deathEvent bodyBound corpseId corpseLoadId settled consumed resurrectionRefusal patient corpse";
        const string Fields=LegacyFields+" deathDepth";
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){referencesReady=false;try{
                var node=Scribe.loader.curXmlParent;var version=node?["schema"]?.InnerText;legacy=version=="1";
                PriestCoreExecutionState.Shape(node,legacy?LegacyFields:Fields,"invalid",null);
                if(version!="1" && version!="2")throw new InvalidOperationException();
            }catch{Reject();parsed=false;}}
            if(!parsed && Scribe.mode!=LoadSaveMode.Saving)return;
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref patientId,"patientId",-1,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);ReforgeScalar.Text(ref lifelineId,"lifelineId",false,ref invalid);
            ReforgeScalar.Look(ref generation,"generation",-1L,ref invalid);ReforgeScalar.Look(ref eventSequence,"eventSequence",-1L,ref invalid);
            ReforgeScalar.Look(ref generationFloor,"generationFloor",-1L,ref invalid);ReforgeScalar.Look(ref eventFloor,"eventFloor",-1L,ref invalid);
            ReforgeScalar.Look(ref phase,"phase",0,ref invalid);ReforgeScalar.Look(ref killDepth,"killDepth",-1,ref invalid);
            if(!legacy || Scribe.mode==LoadSaveMode.Saving)ReforgeScalar.Look(ref deathDepth,"deathDepth",-1,ref invalid);
            PriestCoreExecutionState.Bool(ref transitionCommitted,"transitionCommitted",ref invalid);PriestCoreExecutionState.Bool(ref candidate,"candidate",ref invalid);
            PriestCoreExecutionState.Bool(ref candidateReady,"candidateReady",ref invalid);
            PriestCoreExecutionState.Bool(ref candidateOwned,"candidateOwned",ref invalid);ReforgeScalar.Text(ref candidateRefusal,"candidateRefusal",false,ref invalid);
            PriestCoreExecutionState.Bool(ref ownedAtDeath,"ownedAtDeath",ref invalid);PriestCoreExecutionState.Bool(ref deathCommitted,"deathCommitted",ref invalid);
            ReforgeScalar.Look(ref deathGeneration,"deathGeneration",-1L,ref invalid);ReforgeScalar.Look(ref deathEvent,"deathEvent",-1L,ref invalid);
            PriestCoreExecutionState.Bool(ref bodyBound,"bodyBound",ref invalid);ReforgeScalar.Look(ref corpseId,"corpseId",-2,ref invalid);
            ReforgeScalar.Text(ref corpseLoadId,"corpseLoadId",false,ref invalid);ReforgeScalar.Text(ref resurrectionRefusal,"resurrectionRefusal",false,ref invalid);
            PriestCoreExecutionState.Bool(ref settled,"settled",ref invalid);PriestCoreExecutionState.Bool(ref consumed,"consumed",ref invalid);
            Scribe_References.Look(ref patient,"patient");Scribe_References.Look(ref corpse,"corpse");
            // Version one cannot prove that a direct SetDead callback finished.
            // Preserve its identity/history as a terminal tombstone, never infer
            // completion from an absent depth or mint a replacement lifeline.
            if(Scribe.mode==LoadSaveMode.LoadingVars && legacy){schema=2;Reject();}
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;
                if(!Valid || InFlight || candidate || Status==PatientLifeStatus.DeathPending || Status==PatientLifeStatus.Resurrecting)Reject();
                else if(bodyBound && !consumed && !BodyExact(patient,corpse))LoseBody();
            }
            if(Scribe.mode==LoadSaveMode.LoadingVars && !Valid)Reject();
        }
    }
    internal static class PatientLifeRepository
    {
        const string Root="TM_ReforgePatientLife",Marker="TM_ReforgePatientLifeCommitted";
        static readonly ConditionalWeakTable<Pawn,PatientLifeState> states=new ConditionalWeakTable<Pawn,PatientLifeState>();
        internal static PatientLifeState State(Pawn p)=>p!=null && states.TryGetValue(p,out var value)?value:null;
        internal static PatientLifeToken ReadLife(Pawn p)=>State(p)?.Token;
        internal static bool Matches(Pawn p,PatientLifeToken token)
        {
            try{if(Scribe.mode!=LoadSaveMode.Inactive)return false;
                var s=State(p);return p!=null && !p.Destroyed && !p.Dead && s?.Valid==true && s.referencesReady && s.patient==p
                    && s.Status==PatientLifeStatus.Living && !s.InFlight && token?.Status==PatientLifeStatus.Living && token.Same(s.Token);}
            catch{return false;}
        }
        internal static PatientLifeToken ObserveLiving(Pawn p)
        {
            if(Scribe.mode!=LoadSaveMode.Inactive || p==null || p.Destroyed || p.Dead || !PriestGameplay.PatientObservationPermitted)return null;
            var s=State(p);if(s!=null)return Matches(p,s.Token)?s.Token:null;
            if(!PatientResurrectionPolicy.LifeIdentity(p))return null;
            s=new PatientLifeState{patient=p,patientId=p.thingIDNumber,pawnId=p.GetUniqueLoadID(),lifelineId=Guid.NewGuid().ToString("N"),
                generation=1,eventSequence=1,generationFloor=1,eventFloor=1,phase=(int)PatientLifeStatus.Living};
            states.Add(p,s);return s.Token;
        }
        internal static PatientDeathSnapshot ReadConfirmedDeath(Pawn p,Corpse body)
        {
            var s=State(p);
            if(Scribe.mode!=LoadSaveMode.Inactive || s?.Valid!=true || !s.referencesReady || s.patient!=p || !p.Dead || s.Status!=PatientLifeStatus.Dead
                || s.InFlight || !s.deathCommitted || !s.settled || s.consumed || !s.ownedAtDeath || s.resurrectionRefusal!="None"
                || !s.BodyExact(p,body) || PatientResurrectionPolicy.Refusal(p,body)!="None")return null;
            return new PatientDeathSnapshot(new PatientLifeToken(s.patientId,s.pawnId,s.lifelineId,s.deathGeneration,s.deathEvent,PatientLifeStatus.Dead),
                s.deathEvent,s.ownedAtDeath,s.resurrectionRefusal,s.corpseId,s.corpseLoadId,true);
        }
        // Historical immutable event view for later clinical deduplication. It
        // grants no body/ritual permission and never repairs missing references.
        internal static PatientDeathSnapshot ReadLatestDeath(Pawn p)
        {
            var s=State(p);if(Scribe.mode!=LoadSaveMode.Inactive || s?.Valid!=true || !s.referencesReady || s.patient!=p || !s.deathCommitted)return null;
            return new PatientDeathSnapshot(new PatientLifeToken(s.patientId,s.pawnId,s.lifelineId,s.deathGeneration,s.deathEvent,PatientLifeStatus.Dead),
                s.deathEvent,s.ownedAtDeath,s.resurrectionRefusal,s.corpseId,s.corpseLoadId,s.settled && !s.consumed && !s.InFlight);
        }
        internal static void Reject(Pawn p){State(p)?.Reject();}
        internal static void Expose(Pawn p)
        {
            if(p==null)return;var state=State(p);bool malformed=false;
            if(Scribe.mode==LoadSaveMode.LoadingVars){states.Remove(p);state=null;var parent=Scribe.loader.curXmlParent;
                var roots=parent.SelectNodes(Root);var markers=parent.SelectNodes(Marker);
                if(roots.Count==0 && markers.Count==0)return;
                malformed=roots.Count!=1 || markers.Count!=1 || roots[0].Attributes?.Count>0;
                if(!malformed){var m=markers[0];malformed=(m.Attributes?.Count??0)!=0 || m.ChildNodes.Count!=1 || m.FirstChild.NodeType!=XmlNodeType.Text
                    || !bool.TryParse(m.InnerText,out var committed) || !committed;}
                if(malformed){state=new PatientLifeState();state.Reject();states.Add(p,state);return;}
            }
            if(state==null && Scribe.mode!=LoadSaveMode.LoadingVars)return;
            if(Scribe.mode==LoadSaveMode.Saving){bool committed=true;Scribe_Values.Look(ref committed,Marker,false,true);}
            Scribe_Deep.Look(ref state,Root);
            if(Scribe.mode==LoadSaveMode.LoadingVars){if(state==null){state=new PatientLifeState();state.Reject();}states.Add(p,state);}
            if(Scribe.mode==LoadSaveMode.PostLoadInit && state!=null && (state.patient!=p || state.patientId!=p.thingIDNumber || state.pawnId!=p.GetUniqueLoadID()))state.Reject();
        }
    }
}
#endif
