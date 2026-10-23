#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    // Optional storage in the one PawnCareerArchive. No save patch and no second XP balance.
    internal sealed class FireMageResearchState : IExposable
    {
        int schema=1;
        bool invalid;
        string pawnId,lineageId,registrationId,providerId,providerVersion;
        long researchThrough,supportThrough,sequence,supportDay=-1,supportUnits,supportTicks;
        ResearchContributionPortion research=new ResearchContributionPortion(),support=new ResearchContributionPortion();
        ResearchSupportCoverage coverage=new ResearchSupportCoverage(),previousCoverage=new ResearchSupportCoverage();
        List<ResearchSupportDay> days=new List<ResearchSupportDay>();
        object claimedArchive;
        public FireMageResearchState() { }
        internal static FireMageResearchState Create(Pawn pawn,PawnCareerArchive archive)
        {
            if(pawn==null || archive==null || !archive.IsValid || archive.OriginalPawnId!=pawn.GetUniqueLoadID()
                || archive.Binding?.IsValid!=true || archive.Binding.FamilyId!="InnerFire")
                throw new ArgumentException("Exact bound Fire Mage archive required");
            var b=archive.Binding;
            return new FireMageResearchState {pawnId=archive.OriginalPawnId,lineageId=b.LineageId,registrationId=b.RegistrationId,providerId=b.ProviderId,providerVersion=b.ProviderVersion};
        }
        internal bool Valid=>!invalid && schema==1 && new[]{pawnId,lineageId,registrationId,providerId,providerVersion}.All(ProgressionLedger.Key)
            && researchThrough>=0 && supportThrough>=0 && researchThrough<=int.MaxValue && supportThrough<=int.MaxValue && sequence>=0
            && research?.Valid==true && support?.Valid==true && research.Last<=researchThrough && support.Last<=supportThrough
            && coverage?.Valid==true && previousCoverage?.Valid==true && (previousCoverage.Day==-1 || previousCoverage.Day==coverage.Day-1)
            && (coverage.Day==-1 || supportThrough>0 && coverage.Day<=(supportThrough-1)/60000)
            && coverage.Latest<=supportThrough && previousCoverage.Latest<=supportThrough
            && supportDay>=-1 && supportUnits>=0 && supportUnits<=1200000 && supportTicks>=0 && supportTicks<=60000
            && (supportDay==-1 || supportThrough>0 && supportDay<=(supportThrough-1)/60000)
            && (supportDay!=-1 || supportUnits==0 && supportTicks==0) && days!=null && days.Count<=30
            && days.All(d=>d!=null && d.Valid && d.Day<=supportDay)
            && days.Select(d=>d.Day).Distinct().Count()==days.Count
            && days.Zip(days.Skip(1),(a,b)=>a.Day<b.Day).All(x=>x)
            && Enumerable.Range(0,3).All(g=>days.Count(d=>d.Group==g)<=10);
        internal bool Matches(PawnCareerArchive archive)
        {
            var b=archive?.Binding;
            return Valid && b?.IsValid==true && archive.OriginalPawnId==pawnId && archive.LineageId==lineageId
                && b.LineageId==lineageId && b.FamilyId=="InnerFire" && b.RegistrationId==registrationId
                && b.ProviderId==providerId && b.ProviderVersion==providerVersion;
        }
        internal bool Claim(PawnCareerArchive archive)
        {
            if(!Matches(archive) || claimedArchive!=null && !ReferenceEquals(claimedArchive,archive)) return false;
            claimedArchive=archive;return true;
        }
        internal bool NotFuture(int now)=>now>=0 && researchThrough<=now+1L && supportThrough<=now+1L;
        // Only the native witnessed-work adapter calls this. Half-open intervals contain actual
        // productive simulation ticks, not elapsed job age. Watermarks consume even capped work.
        internal long Contribute(ProgressionLedger ledger,bool isSupport,int start,int end,string project)
        {
            if(!Valid || ledger==null || !ledger.IsValid || ledger.LineageId!=lineageId || ledger.ActiveFamilyId!="InnerFire"
                || start<0 || end<=start || !ProgressionLedger.Key(project) || sequence==long.MaxValue) return 0;
            long through=isSupport?supportThrough:researchThrough;
            if(!isSupport && end<=through)return 0;
            if(!isSupport)start=(int)Math.Max(start,through);
            if(isSupport)supportThrough=Math.Max(supportThrough,end);else researchThrough=end;
            var portion=isSupport?support:research;
            long awarded=0;
            while(start<end)
            {
                long day=start/60000L;
                int until=(int)Math.Min((long)end,(day+1)*60000);
                long ticks=isSupport?Cover(day,start,until):until-start;
                if(ticks==0){start=until;continue;}
                if(portion.Ticks>0 && (portion.Day!=day || portion.Project!=project)) awarded+=Flush(ledger,portion,isSupport);
                portion.Add(day,project,ticks,until);
                if(portion.Ticks>=250)awarded+=Flush(ledger,portion,isSupport);
                start=until;
            }
            return awarded;
        }
        internal void DiscardSupport(int start,int end)
        {
            if(!Valid || start<0 || end<=start)return;
            supportThrough=Math.Max(supportThrough,end);
            while(start<end)
            {
                long day=start/60000L;
                int until=(int)Math.Min((long)end,(day+1)*60000);
                Cover(day,start,until);start=until;
            }
        }
        long Cover(long day,int start,int end)
        {
            if(day>coverage.Day)
            {
                previousCoverage=day==coverage.Day+1?coverage:new ResearchSupportCoverage();
                coverage=new ResearchSupportCoverage(day);
            }
            var selected=day==coverage.Day?coverage:day==previousCoverage.Day?previousCoverage:null;
            return selected?.Claim(start%60000,end-start)??0;
        }
        long Flush(ProgressionLedger ledger,ResearchContributionPortion portion,bool isSupport)
        {
            if(portion.Ticks<=0 || sequence==long.MaxValue)return 0;
            long ticks=portion.Ticks,day=portion.Day,last=portion.Last;
            string project=portion.Project;
            // Commit the interval/receipt identity before the ledger, so save/re-entry cannot retry it.
            portion.Clear();long id=++sequence;
            long amount=ledger.Credit(new ContributionReceipt("research:"+(isSupport?"support:":"fallback:")+id,last-1,
                "InnerFire",isSupport?"Work":"Fallback",ticks*(isSupport?40:20),project,ticks),last-1);
            if(isSupport)
            {
                if(day>supportDay){supportDay=day;supportUnits=supportTicks=0;}
                if(day==supportDay)
                {
                    supportUnits=Math.Min(1200000,supportUnits+amount);
                    supportTicks=Math.Min(60000,supportTicks+ticks);
                    if(supportUnits>=100000 && supportTicks>=2500)Qualify(ledger,day);
                }
            }
            return amount;
        }
        void Qualify(ProgressionLedger ledger,long day)
        {
            if(days.Any(d=>d.Day==day) || days.Count>=30)return;
            string[] trials={"InnerFire.support-days","InnerFire.protect-allies","InnerFire.safe-firebreaks"};
            var existing=ledger.GetFamily("InnerFire")?.Build?.TrialReceipts;
            int group=0;
            if(days.Count(d=>d.Group==0)>=10)
            {
                group=1;
                while(group<3 && (days.Count(d=>d.Group==group)>=10 || existing?.Contains(trials[group])==true))group++;
            }
            if(group>=3)return;
            days.Add(new ResearchSupportDay(day,group));
            if(days.Count(d=>d.Group==group)==10)ledger.RecordTrial("InnerFire","InnerFire.tree.v1",trials[group]);
        }
        // Slot envelope is optional for old archives; explicit nulls/duplicates/unknown types are not absent.
        internal static void ExposeSlot(ref bool committed,ref FireMageResearchState value,ref bool bad)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                value=null;
                try
                {
                    var parent=Scribe.loader.curXmlParent;
                    var markers=parent.SelectNodes("researchContributionCommitted");
                    committed=false;
                    if(markers.Count!=0 && (markers.Count!=1 || markers[0].Attributes?.Count>0
                        || markers[0].ChildNodes.Count!=1 || markers[0].FirstChild.NodeType!=XmlNodeType.Text
                        || !bool.TryParse(markers[0].InnerText,out committed)))throw new FormatException();
                    var nodes=parent.SelectNodes("researchContribution");
                    if((nodes.Count!=0)!=committed)throw new FormatException();
                    if(nodes.Count==0)return;
                    if(nodes.Count!=1)throw new FormatException();
                    Shape(nodes[0]);Scribe_Deep.Look(ref value,"researchContribution");
                    if(value==null || !value.Valid)bad=true;
                }
                catch(FormatException){value=new FireMageResearchState {invalid=true};bad=true;}
            }
            else if(Scribe.mode==LoadSaveMode.Saving)
            {
                Scribe_Values.Look(ref committed,"researchContributionCommitted",false);
                if(value!=null)Scribe_Deep.Look(ref value,"researchContribution");
            }
        }
        internal static void Shape(XmlNode node)
        {
            Closed(node,"schema","invalid","pawnId","lineageId","registrationId","providerId","providerVersion","researchThrough","supportThrough","sequence","supportDay","supportUnits","supportTicks","research","support","coverage","previousCoverage","days");
            foreach(string name in new[]{"research","support"})Closed(node[name],"day","ticks","last","project");
            foreach(string name in new[]{"coverage","previousCoverage"})Closed(node[name],"day","bits");
            var list=node["days"];
            if((list.Attributes?.Count??0)!=0 || list.ChildNodes.Count>30)throw new FormatException();
            foreach(XmlNode item in list.ChildNodes){if(item.Name!="li")throw new FormatException();Closed(item,"day","group");}
        }
        internal static void Closed(XmlNode node,params string[] fields)
        {
            if(node==null || (node.Attributes?.Count??0)!=0 || node.ChildNodes.Cast<XmlNode>().Any(c=>c.NodeType!=XmlNodeType.Element || !fields.Contains(c.Name) || (c.Attributes?.Count??0)!=0)
                || fields.Any(f=>node.SelectNodes(f).Count!=1))throw new FormatException();
        }
        public void ExposeData()
        {
            ReforgeScalar.Look(ref schema,"schema",0,ref invalid);
            if(Scribe.mode==LoadSaveMode.Saving)Scribe_Values.Look(ref invalid,"invalid",false,true);else ReforgeScalar.Flag(ref invalid,"invalid");
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);
            ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            ReforgeScalar.Look(ref researchThrough,"researchThrough",-1L,ref invalid);ReforgeScalar.Look(ref supportThrough,"supportThrough",-1L,ref invalid);
            ReforgeScalar.Look(ref sequence,"sequence",-1L,ref invalid);ReforgeScalar.Look(ref supportDay,"supportDay",-2L,ref invalid);
            ReforgeScalar.Look(ref supportUnits,"supportUnits",-1L,ref invalid);ReforgeScalar.Look(ref supportTicks,"supportTicks",-1L,ref invalid);
            Scribe_Deep.Look(ref research,"research");Scribe_Deep.Look(ref support,"support");ReforgeScalar.Collection(ref days,"days",LookMode.Deep,ref invalid);
            Scribe_Deep.Look(ref coverage,"coverage");Scribe_Deep.Look(ref previousCoverage,"previousCoverage");
            if(Scribe.mode==LoadSaveMode.LoadingVars || Scribe.mode==LoadSaveMode.PostLoadInit)invalid|=!Valid;
        }
    }
    // Two bounded day bitmaps authenticate the exact union of recipient batches, including
    // unequal deltas ending at the same tick. Older days are closed forever on advancement.
    internal sealed class ResearchSupportCoverage : IExposable
    {
        long day=-1;
        string encoded="";
        byte[] bits;
        int latest=-2;
        bool invalid;
        public ResearchSupportCoverage() { }
        internal ResearchSupportCoverage(long value){day=value;bits=new byte[7500];}
        internal long Day=>day;
        internal long Latest
        {
            get
            {
                if(day<0)return 0;
                if(latest==-2)
                {
                    latest=-1;
                    if(bits!=null)for(int i=59999;i>=0;i--)if((bits[i>>3]&(1<<(i&7)))!=0){latest=i;break;}
                }
                return latest<0?0:day*60000+latest+1;
            }
        }
        internal bool Valid
        {
            get
            {
                if(invalid || day< -1 || day>int.MaxValue/60000)return false;
                if(day==-1)return bits==null && encoded=="";
                if(bits==null)
                {
                    try {bits=Convert.FromBase64String(encoded);if(bits.Length!=7500 || Convert.ToBase64String(bits)!=encoded)invalid=true;}
                    catch(FormatException){invalid=true;}
                    catch(ArgumentNullException){invalid=true;}
                }
                return !invalid && bits?.Length==7500;
            }
        }
        internal long Claim(int start,int count)
        {
            if(!Valid || day<0 || start<0 || count<0 || start+count>60000)return 0;
            long added=0;
            for(int tick=start;tick<start+count;tick++)
            {
                int index=tick>>3,mask=1<<(tick&7);
                if((bits[index]&mask)==0){bits[index]|=(byte)mask;latest=Math.Max(latest,tick);added++;}
            }
            return added;
        }
        public void ExposeData()
        {
            ReforgeScalar.Look(ref day,"day",-2L,ref invalid);
            if(Scribe.mode==LoadSaveMode.Saving && bits!=null)encoded=Convert.ToBase64String(bits);
            ReforgeScalar.Text(ref encoded,"bits",false,ref invalid);
            if(Scribe.mode==LoadSaveMode.LoadingVars){bits=null;latest=-2;invalid|=!Valid;}
        }
    }
    internal sealed class ResearchContributionPortion : IExposable
    {
        long day=-1,ticks,last;
        string project="none";
        bool invalid;
        public ResearchContributionPortion() { }
        internal long Day=>day;
        internal long Ticks=>ticks;
        internal long Last=>last;
        internal string Project=>project;
        internal bool Valid=>!invalid && (ticks==0?day==-1 && last==0 && project=="none":day>=0 && ticks>0 && ticks<250 && last>0 && (last-1)/60000==day && ProgressionLedger.Key(project));
        internal void Add(long d,string p,long t,long end){day=d;project=p;ticks+=t;last=end;}
        internal void Clear(){day=-1;ticks=last=0;project="none";}
        public void ExposeData()
        {
            ReforgeScalar.Look(ref day,"day",-2L,ref invalid);ReforgeScalar.Look(ref ticks,"ticks",-1L,ref invalid);
            ReforgeScalar.Look(ref last,"last",-1L,ref invalid);ReforgeScalar.Text(ref project,"project",false,ref invalid);
        }
    }
    internal sealed class ResearchSupportDay : IExposable
    {
        long day;
        int group;
        bool invalid;
        public ResearchSupportDay() { }
        internal ResearchSupportDay(long d,int g){day=d;group=g;}
        internal long Day=>day;
        internal int Group=>group;
        internal bool Valid=>!invalid && day>=0 && group>=0 && group<=2;
        public void ExposeData(){ReforgeScalar.Look(ref day,"day",-1L,ref invalid);ReforgeScalar.Look(ref group,"group",-1,ref invalid);}
    }
}
#endif
