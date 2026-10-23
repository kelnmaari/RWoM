#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class FireMageRaidRequest:IExposable
    {
        internal const string Profile="InnerFire.npc.ordinary-l1.v1";
        FireMageRaidBudget budget;int schema=1,phase,created;string profile=Profile,provider=FireMageGameplay.ProviderVersion,providerId=FireMageGameplay.ProviderId,campaign=FireMageGameplay.PilotPolicy,descriptor=FireMageLoadedContract.Fingerprint,gameVersion=VersionControl.CurrentVersionString,source,reason;bool invalid;
        List<Pawn> roster=new List<Pawn>();List<string> rosterIds=new List<string>();
        public FireMageRaidRequest(){}
        internal static FireMageRaidRequest Create(FireMageRaidBudget value,int tick,string source)=>new FireMageRaidRequest{budget=value,created=tick,source=source};
        internal FireMageRaidBudget Budget=>budget;
        internal int Phase=>phase; //0 frozen,1 generating,2 spawned,3 failed/incomplete
        internal string Reason=>reason;
        internal bool Valid=>!invalid&&schema==1&&profile==Profile&&provider==FireMageGameplay.ProviderVersion&&providerId==FireMageGameplay.ProviderId&&campaign==FireMageGameplay.PilotPolicy&&descriptor==FireMageLoadedContract.Fingerprint&&gameVersion==VersionControl.CurrentVersionString&&budget?.IsValid==true&&created>=0&&phase>=0&&phase<=3
            &&(source=="OnOffCycle"||source=="RandomMain")&&roster!=null&&roster.Count<=FireMageRaidBudget.MaximumCount
            &&rosterIds!=null&&((phase==2||phase==1&&roster.Count!=0)?roster.Count==budget.Count&&rosterIds.Count==budget.Count&&rosterIds.All(ProgressionLedger.Key)&&rosterIds.Distinct().Count()==rosterIds.Count&&roster.Select((p,i)=>p==null||p.GetUniqueLoadID()==rosterIds[i]).All(x=>x):roster.Count==0&&rosterIds.Count==0);
        internal bool Begin(){if(!Valid||phase!=0)return false;phase=1;return true;}
        internal void Fail(string why){var affected=roster.Where(p=>p!=null).ToArray();phase=3;reason=why;roster.Clear();rosterIds.Clear();FireMageGameplay.RevokeNpcAdmissions(affected,budget.RequestId);}
        internal void StageRoster(List<Pawn> actual){if(!Valid||phase!=1||roster.Count!=0||actual.Count!=budget.Count||actual.Any(p=>p==null)||actual.Distinct().Count()!=actual.Count)throw new InvalidOperationException();roster=actual.ToList();rosterIds=actual.Select(p=>p.GetUniqueLoadID()).ToList();}
        internal void Spawned(List<Pawn> actual){if(!Valid||phase!=1||actual.Count!=budget.Count||!actual.SequenceEqual(roster))throw new InvalidOperationException();phase=2;}
        internal bool RosterIs(List<Pawn> actual)=>Valid&&phase==2&&actual!=null&&roster.All(p=>p!=null)&&actual.SequenceEqual(roster);
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref phase,"phase",-1,ref invalid);ReforgeScalar.Look(ref created,"created",-1,ref invalid);
            ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref campaign,"campaign",false,ref invalid);ReforgeScalar.Text(ref descriptor,"descriptor",false,ref invalid);ReforgeScalar.Text(ref gameVersion,"gameVersion",false,ref invalid);ReforgeScalar.Text(ref profile,"profile",false,ref invalid);ReforgeScalar.Text(ref provider,"provider",false,ref invalid);ReforgeScalar.Text(ref source,"source",false,ref invalid);ReforgeScalar.Text(ref reason,"reason",true,ref invalid);
            Scribe_Deep.Look(ref budget,"budget");ReforgeScalar.Collection(ref roster,"roster",LookMode.Reference,ref invalid);ReforgeScalar.Collection(ref rosterIds,"rosterIds",LookMode.Value,ref invalid);
            if(Scribe.mode==LoadSaveMode.PostLoadInit){if(!Valid)invalid=true;else if(phase<2)Fail("The unsaved native incident/generation stack cannot be resumed.");}
        }
    }
    public sealed class FireMageRaidMap:MapComponent
    {
        int schema=1,mapId;long next=1;bool invalid;FireMageRaidRequest current;
        public FireMageRaidMap(Map map):base(map){mapId=map.uniqueID;}
        internal FireMageRaidRequest Current=>current;
        bool Valid=>!invalid&&schema==1&&mapId==map.uniqueID&&mapId>0&&next>0&&(current==null||current.Valid);
        internal FireMageRaidRequest Freeze(float b,float w,Faction faction,int tick,string source)
        {
            if(current==null&&!invalid)mapId=map.uniqueID;
            if(!Valid||next==long.MaxValue||current!=null&&current.Phase<2)return null;
            int count=FireMageRaidBudget.RosterCount(b,w);if(count==0)return null;
            string id="fm-prepaid:"+mapId+":"+next++;
            var rolls=new float[count];for(int i=0;i<count;i++)rolls[i]=Rand.Value;
            var plan=FireMageRaidBudget.Plan(id,map.GetUniqueLoadID(),faction.GetUniqueLoadID(),b,w,rolls);
            if(plan==null)return null;return current=FireMageRaidRequest.Create(plan,tick,source);
        }
        internal bool Owns(FireMageRaidRequest request)=>Valid&&ReferenceEquals(current,request)&&request.Valid;
        internal bool Holds(FireMageRaidRequest request)=>Owns(request)&&request.Phase==1;
        public override void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.Saving&&current==null)return;
            if(Scribe.mode==LoadSaveMode.LoadingVars&&Scribe.loader.curXmlParent.SelectNodes("schema").Count==0){current=null;return;}
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);ReforgeScalar.Look(ref next,"next",0L,ref invalid);Scribe_Deep.Look(ref current,"request");
            if(Scribe.mode==LoadSaveMode.PostLoadInit&&current!=null&&!Valid)invalid=true;
        }
    }
}
#endif
