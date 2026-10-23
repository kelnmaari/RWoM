#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal enum CrownPhase { Preparing=1, Committing=2, Active=3, Canceled=4, Ended=5, Faulted=6 }
    internal sealed class CrownRecipient : IExposable
    {
        internal Pawn Pawn; internal string Id;
        public CrownRecipient() { }
        internal CrownRecipient(Pawn p) { Pawn=p;Id=p.GetUniqueLoadID(); }
        public void ExposeData() { Scribe_References.Look(ref Pawn,"pawn");Scribe_Values.Look(ref Id,"id",null,true); }
    }
    // Reservation metadata only. The native need is the only saved/spendable balance.
    internal sealed class CrownState : IExposable
    {
        int schema=1,geometry=1,phase=1,jobId,startTick,commitTick=-1,cooldownUntil,nextPulse,axis;
        long generation;
        bool invalid,dispatching,referencesReady=true;
        string pawnId,lineageId,registrationId,familyId,providerId,providerVersion,diagnostic="None";
        Pawn caster;Map map;IntVec3 source,center;
        float nominal,storage,cost,fee;
        List<CrownRecipient> cohort=new List<CrownRecipient>();
        public CrownState() { }
        internal long Generation=>generation;
        internal CrownPhase Phase=>(CrownPhase)phase;
        internal int StartTick=>startTick;
        internal int CommitTick=>commitTick;
        internal int EndTick=>commitTick+1200;
        internal int CooldownUntil=>cooldownUntil;
        internal int NextPulse=>nextPulse;
        internal int Axis=>axis;
        internal Map Map=>map;
        internal IntVec3 Source=>source;
        internal IntVec3 Center=>center;
        internal float Nominal=>nominal;
        internal float Storage=>storage;
        internal float Cost=>cost;
        internal float Fee=>fee;
        internal bool Dispatching=>dispatching;
        internal string Diagnostic=>diagnostic;
        internal CrownRecipient[] Recipients=>cohort.ToArray();
        internal bool Terminal=>phase>=4;
        internal bool Matches(CareerProviderBinding b)=>!invalid && schema==1 && geometry==1 && generation>0 && jobId>=0
            && startTick>=0 && startTick<=int.MaxValue-120300 && axis>=0 && axis<=1 && source.IsValid && center.IsValid
            && CrownCast.Finite(nominal) && nominal>0f && CrownCast.Finite(storage) && storage>=nominal
            && cost==.60f*nominal && fee==.06f*nominal && fee>0f && cost>fee && phase>=1 && phase<=6
            && cooldownUntil>=0 && nextPulse>=0 && nextPulse<=3 && cohort!=null && cohort.Count<=6
            && cohort.All(r=>r!=null && ProgressionLedger.Key(r.Id)) && cohort.Select(r=>r.Id).Distinct().Count()==cohort.Count
            && (phase==1 ? commitTick==-1 && nextPulse==0 && cohort.Count==0 : phase==2 || phase==3 || phase==5 ? commitTick==startTick+300 && cooldownUntil==commitTick+120000 : true)
            && ProgressionLedger.Key(pawnId) && b!=null && b.IsValid && lineageId==b.LineageId && registrationId==b.RegistrationId
            && familyId=="InnerFire" && familyId==b.FamilyId && providerId==b.ProviderId && providerVersion==b.ProviderVersion;
        internal bool Owns(Pawn p)=>referencesReady && p!=null && caster==p && pawnId==p.GetUniqueLoadID();
        internal bool Owns(Pawn p,Job j,long key)=>Owns(p) && key==generation && j!=null && j.loadID==jobId && j.targetA.Cell==center
            && j.def?.defName=="TM_ReforgeCrown" && j.def.driverClass==typeof(JobDriver_CastCrown);
        internal static CrownState Create(Pawn p,Job j,long g,CareerProviderBinding b,int now,IntVec3 target,int direction,float n,float s)
            =>new CrownState {caster=p,pawnId=p.GetUniqueLoadID(),map=p.Map,source=p.Position,center=target,axis=direction,
                jobId=j.loadID,generation=g,startTick=now,nominal=n,storage=s,cost=.60f*n,fee=.06f*n,
                lineageId=b.LineageId,registrationId=b.RegistrationId,familyId=b.FamilyId,providerId=b.ProviderId,providerVersion=b.ProviderVersion};
        internal void Cancel(int now,string reason) { if(phase!=1)return;phase=4;cooldownUntil=now+6000;diagnostic=reason; }
        internal void Commit(int now) { if(phase!=1 || now!=startTick+300)throw new InvalidOperationException("Invalid Crown commitment");phase=2;commitTick=now;cooldownUntil=now+120000; }
        internal void Activate(IEnumerable<Pawn> selected) { if(phase!=2)throw new InvalidOperationException("Invalid Crown activation");cohort=selected.Select(p=>new CrownRecipient(p)).ToList();phase=3; }
        internal void End(string reason) { if(phase==3){phase=5;diagnostic=reason;} }
        internal void Fault(string reason) {phase=6;dispatching=false;diagnostic=reason;}
        internal void BeginPulse(int cursor) { if(phase!=3 || dispatching || cursor<nextPulse || cursor>2)throw new InvalidOperationException("Invalid Crown pulse");nextPulse=cursor+1;dispatching=true; }
        internal void FinishPulse() {dispatching=false;}
        internal void BeginMaintenance() {if(phase!=3 || dispatching)throw new InvalidOperationException("Crown callback dispatch already active");dispatching=true;}
        internal void SkipPulses(int cursor) {if(phase==3 && !dispatching)nextPulse=Math.Max(nextPulse,Math.Min(3,cursor));}
        static void Float(ref float value,string name,ref bool bad)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
                try {if(!float.TryParse(FireboltHitDescriptor.Text(Scribe.loader.curXmlParent,name),NumberStyles.Float,CultureInfo.InvariantCulture,out value) || !CrownCast.Finite(value))bad=true;}
                catch(FormatException){bad=true;}
            else Scribe_Values.Look(ref value,name,0f,true);
        }
        internal static void Shape(XmlNode node)
        {
            string[] fields={"schema","geometry","invalid","phase","jobId","startTick","commitTick","cooldownUntil","nextPulse","axis","generation","dispatching","pawnId","lineageId","registrationId","familyId","providerId","providerVersion","diagnostic","caster","map","source","center","nominal","storage","cost","fee","cohort"};
            if((node.Attributes?.Count??0)!=0 || node.ChildNodes.Cast<XmlNode>().Any(n=>n.NodeType!=XmlNodeType.Element || !fields.Contains(n.Name)))throw new FormatException();
            foreach(string f in fields.Where(f=>f!="cohort" && f!="invalid"))FireboltHitDescriptor.Text(node,f);
            if(node.SelectNodes("invalid").Count!=0)FireboltHitDescriptor.Text(node,"invalid");
            foreach(string f in new[]{"source","center"}) {string pos=FireboltHitDescriptor.Text(node,f);if(!pos.StartsWith("(") || !pos.EndsWith(")"))throw new FormatException();var parts=pos.Substring(1,pos.Length-2).Split(',');if(parts.Length!=3 || parts.Any(p=>!int.TryParse(p,NumberStyles.Integer,CultureInfo.InvariantCulture,out _)))throw new FormatException();}
            var lists=node.SelectNodes("cohort");if(lists.Count!=1 || (lists[0].Attributes?.Count??0)!=0 || lists[0].ChildNodes.Count>6)throw new FormatException();
            foreach(XmlNode r in lists[0].ChildNodes) {if(r.Name!="li" || (r.Attributes?.Count??0)!=0 || r.ChildNodes.Count!=2)throw new FormatException();FireboltHitDescriptor.Text(r,"pawn");FireboltHitDescriptor.Text(r,"id");}
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");
            ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref geometry,"geometry",0,ref invalid);
            ReforgeScalar.Look(ref phase,"phase",0,ref invalid);ReforgeScalar.Look(ref jobId,"jobId",-1,ref invalid);
            ReforgeScalar.Look(ref startTick,"startTick",-1,ref invalid);ReforgeScalar.Look(ref commitTick,"commitTick",-1,ref invalid);
            ReforgeScalar.Look(ref cooldownUntil,"cooldownUntil",-1,ref invalid);ReforgeScalar.Look(ref nextPulse,"nextPulse",-1,ref invalid);
            ReforgeScalar.Look(ref axis,"axis",-1,ref invalid);ReforgeScalar.Look(ref generation,"generation",-1L,ref invalid);
            if(Scribe.mode==LoadSaveMode.LoadingVars) {try {if(!bool.TryParse(FireboltHitDescriptor.Text(Scribe.loader.curXmlParent,"dispatching"),out dispatching))invalid=true;}catch(FormatException){invalid=true;}}
            else Scribe_Values.Look(ref dispatching,"dispatching",false,true);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);
            ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);ReforgeScalar.Text(ref familyId,"familyId",false,ref invalid);
            ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            Scribe_Values.Look(ref diagnostic,"diagnostic","",true);
            Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref map,"map");
            Scribe_Values.Look(ref source,"source",IntVec3.Invalid,true);Scribe_Values.Look(ref center,"center",IntVec3.Invalid,true);
            Float(ref nominal,"nominal",ref invalid);Float(ref storage,"storage",ref invalid);Float(ref cost,"cost",ref invalid);Float(ref fee,"fee",ref invalid);
            Scribe_Collections.Look(ref cohort,"cohort",LookMode.Deep);
            if(Scribe.mode==LoadSaveMode.LoadingVars)referencesReady=false;
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                referencesReady=true;
                if(startTick>FireboltHitDescriptor.Now || commitTick>FireboltHitDescriptor.Now || (!Terminal && (caster==null || map==null || !center.InBounds(map) || !source.InBounds(map))))invalid=true;
                if(phase==2 || dispatching)Fault("SavedCallbackInProgress");
            }
        }
    }
}
#endif
