#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    internal enum FireMageAssessmentPhase {None,Collecting,Committing,Paid,Succeeded,Failed}
    internal sealed class FireMageAssessmentState : IExposable
    {
        int schema=1,kind,phase,paidTick=-1,worked,supportTicks;
        long sequence,workThrough,researchThrough,auraIntent,auraGeneration,lastFirebreak;
        string pawnId,lineageId,registrationId,providerId,providerVersion,mapId="none";
        bool invalid,referencesReady=true,busy;
        Map map;
        IntVec3 cell=IntVec3.Invalid;
        Pawn owner;
        object archiveClaim;
        List<FireMageAssessmentInput> inputs=new List<FireMageAssessmentInput>();
        List<string> pair=new List<string>(),researchers=new List<string>(),firstRoute=new List<string>();
        bool rubric;
        ResearchSupportCoverage coverage=new ResearchSupportCoverage(),previousCoverage=new ResearchSupportCoverage();
        public FireMageAssessmentState() { }
        internal static FireMageAssessmentState Create(Pawn p,PawnCareerArchive a)
        {
            var b=a?.Binding;
            if(p==null || a==null || !a.IsValid || a.OriginalPawnId!=p.GetUniqueLoadID() || b?.IsValid!=true || b.FamilyId!="InnerFire")throw new ArgumentException("Exact bound Fire Mage archive required");
            return new FireMageAssessmentState {owner=p,pawnId=a.OriginalPawnId,lineageId=b.LineageId,registrationId=b.RegistrationId,providerId=b.ProviderId,providerVersion=b.ProviderVersion};
        }
        internal FireMageAssessmentPhase Phase=>(FireMageAssessmentPhase)phase;
        internal int Kind=>kind;
        internal long Sequence=>sequence;
        internal bool Active=>phase>=1 && phase<=3;
        internal bool Paid=>paidTick>=0 && phase>=3;
        internal int PaidTick=>paidTick;
        internal int Worked=>worked;
        internal int SupportTicks=>supportTicks;
        internal int Allies=>kind==3?researchers.Count:pair.Count;
        internal int Routes=>rubric && kind==2?2:firstRoute.Count>0?1:0;
        internal long AuraGeneration=>auraGeneration;
        internal Map Map=>map;
        internal IntVec3 Cell=>cell;
        internal IReadOnlyList<string> ProtectedPair=>pair;
        internal int Collected=>inputs?.Where(i=>i!=null && i.HeldBy(pawnId)).Sum(i=>i.Count)??0;
        internal bool Valid=>!invalid && schema==1 && new[]{pawnId,lineageId,registrationId,providerId,providerVersion}.All(ProgressionLedger.Key)
            && phase>=0 && phase<=5 && sequence>=0 && (sequence==0?kind==0 && phase==0:FireMageAssessmentDescriptor.For(kind)!=null && phase!=0)
            && paidTick>=-1 && (phase==0 || phase==1?paidTick==-1:phase>=2 && phase<=4?paidTick>=0:true)
            && worked>=0 && worked<=(FireMageAssessmentDescriptor.For(kind)?.Work??0) && (paidTick>=0 || worked==0)
            && workThrough>=0 && workThrough<=int.MaxValue && researchThrough>=0 && researchThrough<=int.MaxValue
            && auraIntent>=0 && auraGeneration>=0 && auraGeneration<=auraIntent && lastFirebreak>=0 && supportTicks>=0 && supportTicks<=2500
            && inputs!=null && inputs.Count<=800 && inputs.All(i=>i!=null && i.Valid)
            && inputs.Select(i=>i.Id).Distinct().Count()==inputs.Count
            && Collected<=(FireMageAssessmentDescriptor.For(kind)?.Silver??0) && (phase==3 || phase==4?inputs.Count==0:true)
            && (phase!=4 || worked==FireMageAssessmentDescriptor.For(kind).Work && rubric)
            && pair!=null && researchers!=null && firstRoute!=null && pair.Count<=2 && researchers.Count<=2 && firstRoute.Count<=7
            && pair.Concat(researchers).All(ProgressionLedger.Key) && pair.Distinct().Count()==pair.Count && researchers.Distinct().Count()==researchers.Count
            && firstRoute.All(RouteCellValid) && firstRoute.Distinct().Count()==firstRoute.Count
            && coverage?.Valid==true && previousCoverage?.Valid==true && (previousCoverage.Day==-1 || previousCoverage.Day==coverage.Day-1)
            && (coverage.Day==-1 || researchThrough>0 && coverage.Day<=(researchThrough-1)/60000)
            && coverage.Latest<=researchThrough && previousCoverage.Latest<=researchThrough
            && PracticalCoherent()
            && (sequence==0?mapId=="none" && !cell.IsValid:ProgressionLedger.Key(mapId) && cell.IsValid && cell.x>=0 && cell.y==0 && cell.z>=0
                && (!referencesReady || (map==null?!Active:map.GetUniqueLoadID()==mapId && cell.InBounds(map))));
        internal bool Matches(PawnCareerArchive a)
        {
            var b=a?.Binding;
            return Valid && b?.IsValid==true && pawnId==a.OriginalPawnId && lineageId==a.LineageId && lineageId==b.LineageId
                && b.FamilyId=="InnerFire" && registrationId==b.RegistrationId && providerId==b.ProviderId && providerVersion==b.ProviderVersion;
        }
        internal bool Claim(Pawn p,PawnCareerArchive a)
        {
            if(p==null || p.GetUniqueLoadID()!=pawnId || !Matches(a) || archiveClaim!=null && !ReferenceEquals(archiveClaim,a))return false;
            archiveClaim=a;owner=p;return true;
        }
        internal bool NotFuture(int now)=>now>=0 && paidTick<=now && workThrough<=now+1L && researchThrough<=now+1L;
        internal bool Start(int selected,Map workMap,IntVec3 workCell)
        {
            if(!Valid || busy || Active || sequence==long.MaxValue || Collected!=0 || FireMageAssessmentDescriptor.For(selected)==null
                || workMap==null || !workCell.InBounds(workMap))return false;
            sequence++;kind=selected;phase=1;paidTick=-1;map=workMap;mapId=map.GetUniqueLoadID();cell=workCell;
            worked=supportTicks=0;workThrough=researchThrough=auraIntent=auraGeneration=lastFirebreak=0;rubric=false;
            pair.Clear();researchers.Clear();firstRoute.Clear();coverage=new ResearchSupportCoverage();previousCoverage=new ResearchSupportCoverage();return true;
        }
        internal int ClaimInventory(Pawn p)
        {
            if(!Valid || busy || phase!=1 || p!=owner || p.Map!=map || p.Position!=cell || p.inventory?.innerContainer==null || !FireMageAssessmentDescriptor.SilverAvailable)return 0;
            inputs.RemoveAll(i=>!i.HeldBy(pawnId));int before=Collected,remaining=FireMageAssessmentDescriptor.For(kind).Silver-before;
            foreach(var t in p.inventory.innerContainer.Where(t=>t.def==RimWorld.ThingDefOf.Silver && !t.Destroyed).ToList())
            {
                if(remaining<=0)break;
                var prior=inputs.FirstOrDefault(i=>i.Thing==t);int claimed=prior?.Count??0;int take=Math.Min(remaining,Math.Max(0,t.stackCount-claimed));
                if(take==0)continue;
                if(prior==null)inputs.Add(new FireMageAssessmentInput(t,take));else prior.Add(take);
                remaining-=take;
            }
            return Collected-before;
        }
        internal int Deliver(Pawn p)
        {
            if(!Valid || busy || phase!=1 || p!=owner || p.Map!=map || p.Position!=cell || p.inventory?.innerContainer==null || !FireMageAssessmentDescriptor.SilverAvailable)return 0;
            var actual=p.carryTracker?.CarriedThing;var d=FireMageAssessmentDescriptor.For(kind);
            if(actual==null || actual.def!=RimWorld.ThingDefOf.Silver || actual.Destroyed)return 0;
            int count=Math.Min(actual.stackCount,d.Silver-Collected);
            if(count<=0)return 0;
            busy=true;
            try
            {
                int moved=p.carryTracker.innerContainer.TryTransferToContainer(actual,p.inventory.innerContainer,count,out Thing held,false);
                if(moved>0 && held!=null && phase==1)inputs.Add(new FireMageAssessmentInput(held,moved));
                return moved;
            }
            finally{busy=false;}
        }
        internal bool Commit(Pawn p)
        {
            var d=FireMageAssessmentDescriptor.For(kind);
            if(!Valid || busy || phase!=1 || p!=owner || p.Map!=map || p.Position!=cell || d==null || Collected!=d.Silver || !FireMageAssessmentDescriptor.SilverAvailable)return false;
            // Exact full native inputs are held. Persist commitment before native Destroy/re-entry.
            phase=2;paidTick=FireboltHitDescriptor.Now;busy=true;
            try
            {
                foreach(var input in inputs.ToList())
                {
                    if(!input.HeldBy(pawnId)){phase=5;return false;}
                    Thing paid=input.Thing.SplitOff(input.Count);inputs.Remove(input);paid.Destroy(DestroyMode.Vanish);
                    if(phase!=2){inputs.Clear();return false;}
                }
                if(inputs.Count!=0){phase=5;return false;}
                phase=3;return true;
            }
            catch{phase=5;throw;}
            finally{busy=false;}
        }
        internal long ObserveWork(int start,int end)
        {
            if(!Valid || phase!=3 || start<paidTick || end<=start || end<=workThrough)return 0;
            start=(int)Math.Max(start,workThrough);workThrough=end;
            int added=Math.Min(end-start,FireMageAssessmentDescriptor.For(kind).Work-worked);worked+=added;return added;
        }
        internal void AuraPrepared(long generation)
        {if(Valid && phase==3 && generation>auraIntent)auraIntent=generation;}
        internal void AuraCommitted(long generation)
        {if(Valid && phase==3 && generation==auraIntent && generation>auraGeneration && !(kind==1 && rubric)){auraGeneration=generation;if(kind==1)pair.Clear();}}
        internal void Member(long generation,string recipient)
        {if(Valid && phase==3 && kind==1 && generation==auraGeneration && generation>0 && ProgressionLedger.Key(recipient) && recipient!=pawnId && pair.Count<2 && !pair.Contains(recipient))pair.Add(recipient);}
        internal bool Firebreak(long cast,IntVec3[] cells,bool pairProtected,bool allyPresent)
        {
            if(!Valid || phase!=3 || cast<=lastFirebreak || cells==null)return false;
            lastFirebreak=cast;
            if(kind==1){if(pair.Count==2 && auraGeneration>0 && pairProtected)rubric=true;return rubric;}
            if(kind!=2 || !allyPresent || cells.Length<3)return false;
            var encoded=cells.Select(CellKey).ToList();
            if(firstRoute.Count==0){firstRoute=encoded;return true;}
            if(!encoded.Any(firstRoute.Contains))rubric=true;
            return rubric;
        }
        internal long Research(long generation,string recipient,int start,int end)
        {
            if(!Valid || phase!=3 || kind!=3 || generation<=0 || generation!=auraGeneration || !ProgressionLedger.Key(recipient) || recipient==pawnId
                || start<paidTick || end<=start)return 0;
            // Both recipients must have genuine accepted work, including overlapping portions.
            if(researchers.Count<2 && !researchers.Contains(recipient))researchers.Add(recipient);
            researchThrough=Math.Max(researchThrough,end);long added=0;
            while(start<end)
            {
                long day=start/60000L;int until=(int)Math.Min((long)end,(day+1)*60000);
                if(day>coverage.Day){previousCoverage=day==coverage.Day+1?coverage:new ResearchSupportCoverage();coverage=new ResearchSupportCoverage(day);}
                var set=day==coverage.Day?coverage:day==previousCoverage.Day?previousCoverage:null;
                added+=set?.Claim(start%60000,until-start)??0;start=until;
            }
            supportTicks=(int)Math.Min(2500,supportTicks+added);rubric=supportTicks>=2500 && researchers.Count==2;return added;
        }
        internal bool Complete(ProgressionLedger ledger)
        {
            if(!Valid || phase!=3 || !rubric || worked<FireMageAssessmentDescriptor.For(kind).Work || ledger?.IsValid!=true || ledger.LineageId!=lineageId || ledger.ActiveFamilyId!="InnerFire")return false;
            phase=4;ledger.RecordTrial("InnerFire","InnerFire.tree.v1",FireMageAssessmentDescriptor.For(kind).Trial);return true;
        }
        internal void Abandon(Pawn p)
        {
            if((!Active && !(phase==5 && paidTick<0 && Collected>0)) || busy)return;
            bool uncommitted=paidTick<0;phase=5;
            // Unpaid goods never left the native pawn inventory; releasing claims is sufficient.
            if(uncommitted)inputs.Clear();
        }
        // A real death or lost target ends the attempt even while native item callbacks are running.
        // Untouched native inventory goods stay where they are; obsolete claims are not a refund.
        internal void FailAttempt(){if(Active){phase=5;inputs.Clear();}}
        internal void ConfirmDeath(Pawn p){if(p!=null && p.Dead && p.GetUniqueLoadID()==pawnId)FailAttempt();}
        internal void RefreshTarget()
        {
            if(referencesReady && Active && (map==null || map.GetUniqueLoadID()==mapId && Find.Maps!=null && !Find.Maps.Contains(map)))FailAttempt();
        }
        static string CellKey(IntVec3 c)=>c.x.ToString(CultureInfo.InvariantCulture)+":"+c.z.ToString(CultureInfo.InvariantCulture);
        bool RouteCellValid(string value)
        {
            var a=value?.Split(':');
            if(a?.Length!=2 || !int.TryParse(a[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out int x) || !int.TryParse(a[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out int z))return false;
            var c=new IntVec3(x,0,z);
            return x>=0 && z>=0 && CellKey(c)==value && (!referencesReady || (map==null?!Active:c.InBounds(map)));
        }
        bool PracticalCoherent()
        {
            if(pair.Contains(pawnId) || researchers.Contains(pawnId))return false;
            if(kind==3)return pair.Count==0 && firstRoute.Count==0
                && (supportTicks==0?researchers.Count==0:auraGeneration>0 && researchers.Count>0)
                && rubric==(supportTicks==2500 && researchers.Count==2);
            if(supportTicks!=0 || researchers.Count!=0 || researchThrough!=0 || coverage.Day!=-1 || previousCoverage.Day!=-1)return false;
            if(kind==1)return firstRoute.Count==0 && (pair.Count==0 || auraGeneration>0)
                && (!rubric || pair.Count==2 && auraGeneration>0 && lastFirebreak>0);
            if(kind==2)return pair.Count==0 && (firstRoute.Count==0 || firstRoute.Count>=3)
                && (!rubric || firstRoute.Count>=3 && lastFirebreak>=2);
            return !rubric && pair.Count==0 && firstRoute.Count==0 && auraIntent==0 && auraGeneration==0 && lastFirebreak==0;
        }
        internal static void ExposeSlot(ref bool committed,ref FireMageAssessmentState value,ref bool bad)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                value=null;committed=false;
                try
                {
                    var p=Scribe.loader.curXmlParent;var markers=p.SelectNodes("assessmentCommitted");var nodes=p.SelectNodes("assessment");
                    if(markers.Count==0 && nodes.Count==0)return;
                    if(markers.Count!=1 || FireboltHitDescriptor.Text(p,"assessmentCommitted")!="True" || nodes.Count!=1)throw new FormatException();
                    committed=true;Shape(nodes[0]);Scribe_Deep.Look(ref value,"assessment");if(value==null || !value.Valid)bad=true;
                }
                catch(FormatException){committed=true;bad=true;value=new FireMageAssessmentState {invalid=true};}
            }
            else if(Scribe.mode==LoadSaveMode.Saving && committed){Scribe_Values.Look(ref committed,"assessmentCommitted",false,true);Scribe_Deep.Look(ref value,"assessment");}
        }
        internal static void Shape(XmlNode node)
        {
            string[] fields={"schema","invalid","kind","phase","paidTick","worked","supportTicks","sequence","workThrough","researchThrough","auraIntent","auraGeneration","lastFirebreak","pawnId","lineageId","registrationId","providerId","providerVersion","mapId","map","cellX","cellZ","rubric","pair","researchers","firstRoute","coverage","previousCoverage","inputs"};
            FireMageResearchState.Closed(node,fields);
            foreach(string field in new[]{"pair","researchers","firstRoute"})
                if(node[field].ChildNodes.Count>(field=="firstRoute"?7:2) || node[field].ChildNodes.Cast<XmlNode>().Any(n=>n.Name!="li" || (n.Attributes?.Count??0)!=0 || n.ChildNodes.Cast<XmlNode>().Any(c=>c.NodeType==XmlNodeType.Element)))throw new FormatException();
            foreach(string field in new[]{"coverage","previousCoverage"})FireMageResearchState.Closed(node[field],"day","bits");
            if(node["inputs"].ChildNodes.Count>800)throw new FormatException();
            foreach(XmlNode input in node["inputs"].ChildNodes){if(input.Name!="li")throw new FormatException();FireMageResearchState.Closed(input,"thing","id","count");}
        }
        public void ExposeData()
        {
            ReforgeScalar.Look(ref schema,"schema",0,ref invalid);
            if(Scribe.mode==LoadSaveMode.Saving)Scribe_Values.Look(ref invalid,"invalid",false,true);else ReforgeScalar.Flag(ref invalid,"invalid");
            ReforgeScalar.Look(ref kind,"kind",-1,ref invalid);ReforgeScalar.Look(ref phase,"phase",-1,ref invalid);ReforgeScalar.Look(ref paidTick,"paidTick",-2,ref invalid);
            ReforgeScalar.Look(ref worked,"worked",-1,ref invalid);ReforgeScalar.Look(ref supportTicks,"supportTicks",-1,ref invalid);
            ReforgeScalar.Look(ref sequence,"sequence",-1L,ref invalid);ReforgeScalar.Look(ref workThrough,"workThrough",-1L,ref invalid);ReforgeScalar.Look(ref researchThrough,"researchThrough",-1L,ref invalid);
            ReforgeScalar.Look(ref auraIntent,"auraIntent",-1L,ref invalid);ReforgeScalar.Look(ref auraGeneration,"auraGeneration",-1L,ref invalid);ReforgeScalar.Look(ref lastFirebreak,"lastFirebreak",-1L,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);
            ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);ReforgeScalar.Text(ref mapId,"mapId",false,ref invalid);
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                try{string target=FireboltHitDescriptor.Text(Scribe.loader.curXmlParent,"map");if(target!="null" && target!=mapId)invalid=true;}
                catch(FormatException){invalid=true;}
            }
            Scribe_References.Look(ref map,"map");
            int x=cell.x,z=cell.z;ReforgeScalar.Look(ref x,"cellX",int.MinValue,ref invalid);ReforgeScalar.Look(ref z,"cellZ",int.MinValue,ref invalid);
            if(sequence==0){if(x!=IntVec3.Invalid.x || z!=IntVec3.Invalid.z)invalid=true;cell=IntVec3.Invalid;}else cell=new IntVec3(x,0,z);
            if(Scribe.mode==LoadSaveMode.LoadingVars){try{if(!bool.TryParse(FireboltHitDescriptor.Text(Scribe.loader.curXmlParent,"rubric"),out rubric))invalid=true;}catch(FormatException){invalid=true;}}
            else Scribe_Values.Look(ref rubric,"rubric",false,true);
            ReforgeScalar.Collection(ref pair,"pair",LookMode.Value,ref invalid);ReforgeScalar.Collection(ref researchers,"researchers",LookMode.Value,ref invalid);ReforgeScalar.Collection(ref firstRoute,"firstRoute",LookMode.Value,ref invalid);
            if(Scribe.mode==LoadSaveMode.Saving && paidTick<0)inputs.RemoveAll(i=>i.Thing==null || i.Thing.Destroyed);
            Scribe_Deep.Look(ref coverage,"coverage");Scribe_Deep.Look(ref previousCoverage,"previousCoverage");ReforgeScalar.Collection(ref inputs,"inputs",LookMode.Deep,ref invalid);
            if(Scribe.mode==LoadSaveMode.LoadingVars){referencesReady=false;owner=null;busy=false;invalid|=!Valid;}
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;if(phase==2)FailAttempt();RefreshTarget();invalid|=!Valid;}
        }
    }
    internal sealed class FireMageAssessmentInput : IExposable
    {
        Thing thing;
        string id;
        int count;
        bool invalid;
        public FireMageAssessmentInput() { }
        internal FireMageAssessmentInput(Thing value,int amount){thing=value;id=value.GetUniqueLoadID();count=amount;}
        internal Thing Thing=>thing;
        internal string Id=>id;
        internal int Count=>count;
        internal bool Valid=>!invalid && ProgressionLedger.Key(id) && count>0 && count<=800 && (thing==null || thing.GetUniqueLoadID()==id);
        internal bool HeldBy(string pawnId)=>Valid && thing!=null && !thing.Destroyed && thing.def==RimWorld.ThingDefOf.Silver && thing.stackCount>=count
            && thing.holdingOwner?.Owner is Pawn_InventoryTracker inventory && inventory.ParentHolder is Pawn p && p.GetUniqueLoadID()==pawnId;
        internal void Add(int amount){count+=amount;}
        public void ExposeData(){Scribe_References.Look(ref thing,"thing");ReforgeScalar.Text(ref id,"id",false,ref invalid);ReforgeScalar.Look(ref count,"count",-1,ref invalid);}
    }
}
#endif
