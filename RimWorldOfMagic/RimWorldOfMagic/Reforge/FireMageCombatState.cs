#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class FireMageCombatClaim:IExposable
    {
        internal string Packet,Episode;internal int MapId;bool invalid;
        internal bool Valid=>!invalid&&ProgressionLedger.Key(Packet)&&ProgressionLedger.Key(Episode)&&MapId>0;
        public void ExposeData(){ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Text(ref Packet,"packet",false,ref invalid);ReforgeScalar.Text(ref Episode,"episode",false,ref invalid);ReforgeScalar.Look(ref MapId,"mapId",-1,ref invalid);}
    }
    internal sealed class FireMageCombatState:IExposable
    {
        const int MaxPackets=65536;
        int schema=1;bool invalid;string pawnId,lineageId,registrationId,providerId,providerVersion;
        long carryDay=-1,lastParticipation=-1;double carry;List<FireMageCombatClaim> packets=new List<FireMageCombatClaim>();
        HashSet<string> index;PawnCareerArchive claimedArchive;
        public FireMageCombatState() { }
        internal static FireMageCombatState Create(Pawn p,PawnCareerArchive a)=>new FireMageCombatState
        {pawnId=p.GetUniqueLoadID(),lineageId=a.Binding.LineageId,registrationId=a.Binding.RegistrationId,providerId=a.Binding.ProviderId,providerVersion=a.Binding.ProviderVersion};
        bool Valid=>!invalid&&schema==1&&new[]{pawnId,lineageId,registrationId,providerId,providerVersion}.All(ProgressionLedger.Key)
            &&carryDay>=-1&&lastParticipation>=-1&&FireMageCombatWire.Finite(carry)&&carry>=0d&&carry<1d&&(carryDay>=0||carry==0d)
            &&packets!=null&&packets.Count<=MaxPackets&&EnsureIndex();
        bool EnsureIndex(){if(index==null){index=new HashSet<string>(packets.Where(p=>p!=null).Select(p=>p.Packet));if(index.Count!=packets.Count||packets.Any(s=>s==null||!s.Valid))invalid=true;}return !invalid;}
        internal bool Matches(PawnCareerArchive a)=>Valid&&a?.Binding!=null&&a.Binding.IsValid&&a.OriginalPawnId==pawnId
            &&a.LineageId==lineageId&&a.Binding.LineageId==lineageId&&a.Binding.FamilyId=="InnerFire"&&a.Binding.RegistrationId==registrationId
            &&a.Binding.ProviderId==providerId&&a.Binding.ProviderVersion==providerVersion;
        internal bool Claim(PawnCareerArchive a){if(!Matches(a)||claimedArchive!=null&&claimedArchive!=a)return false;claimedArchive=a;return true;}
        internal bool NotFuture(int now)=>now>=0&&carryDay<=now/60000&&lastParticipation<=now;
        internal void RetireClosed()
        {
            if(!Valid||Current.Game==null)return;
            var timelines=Current.Game.Maps.Select(m=>new{Map=m,State=m.GetComponent<FireMageCombatMap>()}).Where(m=>m.State!=null)
                .Select(m=>new{Id=m.Map.uniqueID,Episodes=m.State.ActiveEpisodes}).ToArray();
            // An unresolved existing map cannot authorize either cleanup or new damage; wait for trusted bootstrap.
            if(timelines.Any(m=>m.Episodes==null))return;
            int removed=packets.RemoveAll(p=>!timelines.Any(m=>m.Id==p.MapId&&m.Episodes.Contains(p.Episode)));
            if(removed>0){index=null;EnsureIndex();}
        }
        internal bool ClaimPacket(string key,string episode,int mapId)
        {RetireClosed();if(!Valid||!ProgressionLedger.Key(key)||!ProgressionLedger.Key(episode)||mapId<=0||packets.Count>=MaxPackets||!index.Add(key))return false;packets.Add(new FireMageCombatClaim{Packet=key,Episode=episode,MapId=mapId});return true;}
        internal long Credit(ProgressionLedger ledger,string packet,string episode,int now,double actualHp)
        {
            if(!Valid||ledger==null||ledger.LineageId!=lineageId||ledger.ActiveFamilyId!="InnerFire"||!index.Contains(packet)||!ProgressionLedger.Key(episode)
                ||!NotFuture(now)||!FireMageCombatWire.Finite(actualHp)||actualHp<=0d)return 0L;
            long day=now/60000;if(carryDay!=day){carry=0d;carryDay=day;}
            double scaled=actualHp*500d+carry;if(!FireMageCombatWire.Finite(scaled)||scaled>long.MaxValue){invalid=true;return 0L;}
            long units=(long)Math.Floor(scaled);carry=scaled-units;if(units<=0)return 0L;
            long ticks=lastParticipation==now?0L:1L;lastParticipation=now;
            return ledger.Credit(new ContributionReceipt(packet,now,"InnerFire","Encounter",units,episode,ticks),now);
        }
        internal static void ExposeSlot(ref bool committed,ref FireMageCombatState state,ref bool archiveInvalid)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                state=null;committed=false;var root=Scribe.loader.curXmlParent;var markers=root.SelectNodes("combatContributionCommitted");var nodes=root.SelectNodes("combatContribution");
                if(markers.Count==0&&nodes.Count==0)return;
                try{if(markers.Count!=1||FireboltHitDescriptor.Text(root,"combatContributionCommitted")!="True"||nodes.Count!=1||nodes[0].Attributes?["IsNull"]!=null)throw new FormatException();committed=true;Scribe_Deep.Look(ref state,"combatContribution");}
                catch(FormatException){committed=true;archiveInvalid=true;state=new FireMageCombatState{invalid=true};}
            }
            else if(Scribe.mode!=LoadSaveMode.Saving||committed)
            {if(Scribe.mode==LoadSaveMode.Saving)Scribe_Values.Look(ref committed,"combatContributionCommitted",false,true);Scribe_Deep.Look(ref state,"combatContribution");}
        }
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){index=null;claimedArchive=null;}
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);
            ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            ReforgeScalar.Look(ref carryDay,"carryDay",-2L,ref invalid);ReforgeScalar.Look(ref lastParticipation,"lastParticipation",-2L,ref invalid);
            FireMageCombatWire.Number(ref carry,"carry",ref invalid);ReforgeScalar.Collection(ref packets,"packets",LookMode.Deep,ref invalid);
            if(Scribe.mode==LoadSaveMode.PostLoadInit&&!Valid)invalid=true;
        }
    }
}
#endif
