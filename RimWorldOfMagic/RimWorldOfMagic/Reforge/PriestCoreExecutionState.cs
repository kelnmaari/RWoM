#if RW17
using System;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    internal enum PriestCoreReceiptStatus { Claimed=1,Paid=2,Completed=3,Faulted=4 }
    internal sealed class PriestCoreReceipt:IExposable
    {
        int schema=1,kind,status=1,commitTick=-1,cooldownUntil=-1,rank=-1,handsRank=-1,casterId=-1,mapId=-1;
        long sequence,effectIdentity;bool invalid,paidConfirmed,referencesReady=true;
        float arcane;string pawnId;Pawn caster;Map map;IntVec3 center=IntVec3.Invalid;
        public PriestCoreReceipt(){}
        internal PriestCoreKind Kind=>(PriestCoreKind)kind;internal PriestCoreReceiptStatus Status=>(PriestCoreReceiptStatus)status;
        internal long Sequence=>sequence;internal long EffectIdentity=>effectIdentity;internal int CommitTick=>commitTick;internal int CooldownUntil=>cooldownUntil;
        internal bool PaidConfirmed=>paidConfirmed;internal int Rank=>rank;internal int HandsRank=>handsRank;
        internal PriestCorePolicy Policy=>PriestCorePolicy.Create(Kind,rank,handsRank,arcane);
        internal Pawn Caster=>caster;internal Map Map=>map;
        internal string PawnId=>pawnId;
        internal bool Terminal=>status==3 || status==4;
        internal bool Valid=>!invalid && schema==1 && Policy!=null && sequence>0 && effectIdentity>0 && status>=1 && status<=4
            && commitTick>=0 && commitTick<=int.MaxValue-Policy.CooldownTicks && cooldownUntil==commitTick+Policy.CooldownTicks
            && SupportCareHistory.Identity(pawnId) && casterId>0 && mapId>=0 && (Kind==PriestCoreKind.HealingCircle?center.IsValid && center.y==0:!center.IsValid)
            && (status==1?!paidConfirmed:status==2 || status==3?paidConfirmed:true)
            && (!referencesReady || (caster==null || caster.thingIDNumber==casterId && caster.GetUniqueLoadID()==pawnId)
                && (map==null || map.uniqueID==mapId && (Kind!=PriestCoreKind.HealingCircle || center.InBounds(map))));
        internal static PriestCoreReceipt Claim(PriestCorePreparationState p,int rank,int hands,float arcane,int tick)
            =>new PriestCoreReceipt{kind=(int)p.Kind,sequence=p.PaidSequence,effectIdentity=p.EffectIdentity,commitTick=tick,
                cooldownUntil=tick+PriestCoreExecutionState.Neutral(p.Kind).CooldownTicks,rank=rank,handsRank=hands,arcane=arcane,
                caster=p.Caster,pawnId=p.PawnId,casterId=p.CasterId,map=p.Map,mapId=p.MapId,center=p.Center};
        internal bool CircleMatches(PriestHealingCircle circle,CareerProviderBinding binding)=>Kind==PriestCoreKind.HealingCircle && circle!=null
            && circle.MatchesCommit(casterId,mapId,caster,map,center,effectIdentity,binding,commitTick,Policy);
        internal bool MatchesPreparation(PriestCorePreparationState p)=>p!=null && p.Kind==Kind && p.PawnId==pawnId && p.CasterId==casterId
            && p.MapId==mapId && p.Center==center && p.PaidSequence==sequence && p.EffectIdentity==effectIdentity && p.StartTick+p.Duration==commitTick;
        internal void Confirm(){if(status!=1)throw new InvalidOperationException("Priest debit already resolved");paidConfirmed=true;status=2;}
        internal void Finish(bool success){if(status==1 || status==2)status=success && paidConfirmed?3:4;}
        internal static void Shape(XmlNode node)=>PriestCoreExecutionState.Shape(node,
            "schema kind status commitTick cooldownUntil rank handsRank casterId mapId sequence effectIdentity pawnId arcane paidConfirmed caster map center","invalid",null);
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref kind,"kind",-1,ref invalid);
            ReforgeScalar.Look(ref status,"status",-1,ref invalid);ReforgeScalar.Look(ref commitTick,"commitTick",-1,ref invalid);ReforgeScalar.Look(ref cooldownUntil,"cooldownUntil",-1,ref invalid);
            ReforgeScalar.Look(ref rank,"rank",-1,ref invalid);ReforgeScalar.Look(ref handsRank,"handsRank",-1,ref invalid);
            ReforgeScalar.Look(ref casterId,"casterId",-1,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);
            ReforgeScalar.Look(ref sequence,"sequence",-1L,ref invalid);ReforgeScalar.Look(ref effectIdentity,"effectIdentity",-1L,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);
            PriestCoreExecutionState.Float(ref arcane,"arcane",ref invalid);PriestCoreExecutionState.Bool(ref paidConfirmed,"paidConfirmed",ref invalid);
            Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref map,"map");Scribe_Values.Look(ref center,"center",IntVec3.Invalid,true);
            if(Scribe.mode==LoadSaveMode.LoadingVars)referencesReady=false;
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;invalid|=!Valid;}
        }
    }
    // Closed separately marked envelope. Validation never calls back into archive.IsValid.
    internal sealed class PriestCoreExecutionState:IExposable
    {
        int schema=1;bool invalid;long preparationGeneration,effectSequence;
        string lineageId,registrationId,familyId,providerId,providerVersion,profile="Priest.tree.v1",pawnId;
        PriestCorePreparationState pending;PriestCoreReceipt advancedHeal,healingCircle,purify;
        PriestHealingCircle circle,canonicalCircle;
        PriestDefensiveReceipt triage,ward;
        PriestDefensiveState triageEffect,wardEffect,canonicalTriage,canonicalWard;
        PriestVigilReceipt vigil;PriestVigilState vigilEffect,canonicalVigil;
        internal PriestVigilState VigilEffect=>vigilEffect;
        internal PriestCorePreparationState Pending=>pending;internal PriestHealingCircle Circle=>circle;
        internal PriestDefensiveState TriageEffect=>triageEffect;internal PriestDefensiveState WardEffect=>wardEffect;
        internal long PreparationGeneration=>preparationGeneration;internal long EffectSequence=>effectSequence;
        public PriestCoreExecutionState(){}
        internal static bool KindValid(PriestCoreKind k)=>k==PriestCoreKind.AdvancedHeal || k==PriestCoreKind.HealingCircle || k==PriestCoreKind.Purify;
        internal static PriestCorePolicy Neutral(PriestCoreKind k)=>PriestCorePolicy.Create(k,0,0,1f);
        internal static bool Finite(float f)=>!float.IsNaN(f) && !float.IsInfinity(f);
        internal static PriestCoreExecutionState Create(Pawn pawn,CareerProviderBinding b)=>new PriestCoreExecutionState{
            pawnId=pawn.GetUniqueLoadID(),lineageId=b.LineageId,registrationId=b.RegistrationId,familyId=b.FamilyId,providerId=b.ProviderId,providerVersion=b.ProviderVersion};
        internal PriestCoreReceipt Receipt(PriestCoreKind k)=>k==PriestCoreKind.AdvancedHeal?advancedHeal:k==PriestCoreKind.HealingCircle?healingCircle:k==PriestCoreKind.Purify?purify:null;
        internal PriestCastReceipt ReceiptOrdinary(PriestCastKind kind)
        {
            if(PriestOwnedCastPolicy.TryCore(kind,out var k)){var r=Receipt(k);return r==null?null:new PriestCastReceipt(r);}
            if(kind==PriestCastKind.Vigil)return vigil==null?null:new PriestCastReceipt(vigil);
            var d=kind==PriestCastKind.Triage?triage:kind==PriestCastKind.Ward?ward:null;return d==null?null:new PriestCastReceipt(d);
        }
        internal bool UpgradeForDefense(CareerProviderBinding binding,string owner)
        {if(!Matches(binding,owner) || pending!=null && (pending.Preparing || pending.Dispatching))return false;schema=Math.Max(2,schema);return true;}
        internal bool UpgradeForVigil(CareerProviderBinding binding,string owner)
        {if(!Matches(binding,owner) || pending!=null && (pending.Preparing || pending.Dispatching))return false;schema=3;return true;}
        internal bool Matches(CareerProviderBinding b,string originalPawnId)
        {
            if(invalid || schema<1 || schema>3 || schema<3 && (vigil!=null || vigilEffect!=null || pending?.CastKind==PriestCastKind.Vigil)
                || schema==1 && (triage!=null || ward!=null || triageEffect!=null || wardEffect!=null || pending!=null && (int)pending.CastKind>=3)
                || b==null || !b.IsValid || b.Schema!=1 || b.FamilyId!="Priest" || familyId!="Priest"
                || !PriestGameplay.IsProductionIdentity(registrationId,providerId,providerVersion) || b.LineageId!=lineageId || b.RegistrationId!=registrationId
                || b.ProviderId!=providerId || b.ProviderVersion!=providerVersion || profile!="Priest.tree.v1" || pawnId!=originalPawnId
                || !SupportCareHistory.Identity(pawnId) || preparationGeneration<0 || effectSequence<0)return false;
            var receipts=Enumerable.Range(0,6).Select(i=>ReceiptOrdinary((PriestCastKind)i)).ToArray();long max=0,total=0;
            for(int i=0;i<receipts.Length;i++)
            {
                var r=receipts[i];if(r==null)continue;
                if(!r.Valid || r.PawnId!=pawnId || (int)r.Kind!=i || r.EffectIdentity>effectSequence || r.Sequence>r.EffectIdentity || r.Sequence>long.MaxValue-total
                    || receipts.Any(other=>other!=null && other!=r && other.EffectIdentity==r.EffectIdentity))return false;
                max=Math.Max(max,r.EffectIdentity);total+=r.Sequence;
            }
            if(max!=effectSequence || total!=effectSequence || effectSequence>preparationGeneration)return false;
            if(pending==null){if(preparationGeneration!=0 || effectSequence!=0)return false;}
            else
            {
                if(!pending.Valid || pending.PawnId!=pawnId || pending.Generation!=preparationGeneration)return false;
                var r=ReceiptOrdinary(pending.CastKind);bool paid=pending.Status==PriestCorePreparationStatus.Dispatching || pending.Status==PriestCorePreparationStatus.Completed || pending.Status==PriestCorePreparationStatus.Faulted;
                if(paid)
                {
                    if(r==null || !r.MatchesPreparation(pending) || r.EffectIdentity!=effectSequence)return false;
                    if(r.Defense!=null && r.PaidConfirmed && (r.Kind==PriestCastKind.Triage?triageEffect:wardEffect)?.PrimaryId!=pending.TargetId)return false;
                    if(pending.Status==PriestCorePreparationStatus.Dispatching?r.Terminal:pending.Status==PriestCorePreparationStatus.Completed?r.Status!=PriestCoreReceiptStatus.Completed:r.Status!=PriestCoreReceiptStatus.Faulted)return false;
                }
                else if(effectSequence==long.MaxValue || pending.EffectIdentity!=effectSequence+1
                    || (r==null?pending.PaidSequence!=1:r.Sequence==long.MaxValue || pending.PaidSequence!=r.Sequence+1 || pending.StartTick<r.CooldownUntil))return false;
            }
            foreach(var r in receipts)if(r!=null && !r.Terminal && (pending==null || !pending.Dispatching || !r.Same(ReceiptOrdinary(pending.CastKind))))return false;
            if(circle!=null && (healingCircle==null || !healingCircle.PaidConfirmed || !healingCircle.CircleMatches(circle,b)))return false;
            if(healingCircle!=null && healingCircle.PaidConfirmed && circle==null)return false;
            if(circle!=null && !circle.Ended && (healingCircle.Status==PriestCoreReceiptStatus.Faulted || !healingCircle.PaidConfirmed))return false;
            if(!DefenseLink(triage,triageEffect,b) || !DefenseLink(ward,wardEffect,b))return false;
            if(vigilEffect!=null && (vigil==null || vigil.Fee || !vigil.PaidConfirmed || !vigilEffect.MatchesCommit(vigil,b) || !vigilEffect.Ended && vigil.Status==PriestCoreReceiptStatus.Faulted))return false;
            if(vigil!=null && vigil.PaidConfirmed && !vigil.Fee && vigilEffect==null)return false;
            return true;
        }
        static bool DefenseLink(PriestDefensiveReceipt receipt,PriestDefensiveState effect,CareerProviderBinding binding)
            =>effect==null?receipt==null || !receipt.PaidConfirmed:receipt!=null && receipt.PaidConfirmed && effect.MatchesCommit(receipt,binding)
                && (effect.Ended || receipt.Status!=PriestCoreReceiptStatus.Faulted);
        internal bool CanPrepare(PriestCoreKind kind,long generation,long sequence,int tick)
            =>KindValid(kind) && CanPrepareOrdinary((PriestCastKind)(int)kind,generation,sequence,tick);
        internal bool CanPrepareOrdinary(PriestCastKind kind,long generation,long sequence,int tick)
        {
            PriestOwnedCastPolicy.TryGet(kind,out var policy);var receipt=ReceiptOrdinary(kind);
            return policy!=null && tick>=0 && tick<=int.MaxValue-policy.PreparationTicks-policy.CooldownTicks
                && preparationGeneration<long.MaxValue && generation==preparationGeneration+1 && effectSequence<long.MaxValue
                && (pending==null || !pending.Preparing && !pending.Dispatching)
                && (vigilEffect==null || vigilEffect.Ended)
                && (receipt==null?sequence==1:receipt.Terminal && receipt.Sequence<long.MaxValue && sequence==receipt.Sequence+1 && tick>=receipt.CooldownUntil)
                && (kind!=PriestCastKind.HealingCircle || circle==null || circle.Ended)
                && (kind!=PriestCastKind.Triage || triageEffect==null || triageEffect.Ended)
                && (kind!=PriestCastKind.Ward || wardEffect==null || wardEffect.Ended)
                && (kind!=PriestCastKind.Vigil || circle==null || circle.Ended);
        }
        internal void Prepare(PriestCorePreparationState value)
        {
            if(value==null || !value.Valid || (int)value.CastKind>=3 && schema<2 || value.CastKind==PriestCastKind.Vigil && schema!=3 || !CanPrepareOrdinary(value.CastKind,value.Generation,value.PaidSequence,value.StartTick) || value.EffectIdentity!=effectSequence+1)throw new InvalidOperationException("Invalid Priest preparation");
            pending=value;preparationGeneration=value.Generation;
        }
        internal PriestCoreReceipt Claim(PriestCorePreparationState value,int rank,int hands,float arcane,int tick)
        {
            if(value!=pending || !pending.Preparing || pending.EffectIdentity!=effectSequence+1 || tick!=pending.StartTick+pending.Duration
                || PriestCorePolicy.Create(pending.Kind,rank,hands,arcane)==null)throw new InvalidOperationException("Invalid Priest paid commitment");
            var receipt=PriestCoreReceipt.Claim(pending,rank,hands,arcane,tick);
            if(pending.Kind==PriestCoreKind.AdvancedHeal)advancedHeal=receipt;
            else if(pending.Kind==PriestCoreKind.Purify)purify=receipt;
            else {circle=null;canonicalCircle=null;healingCircle=receipt;}
            effectSequence=pending.EffectIdentity;pending.Dispatch();return receipt;
        }
        internal PriestCastReceipt ClaimOrdinary(PriestCorePreparationState value,int rank,int hands,int doctrine,float arcane,int tick)
        {
            if(PriestOwnedCastPolicy.TryCore(value.CastKind,out _))return new PriestCastReceipt(Claim(value,rank,hands,arcane,tick));
            if(value.CastKind==PriestCastKind.Vigil){if(rank!=1 || doctrine!=0)throw new InvalidOperationException();return ClaimVigil(value,false,tick);}
            if(schema<2 || value!=pending || !pending.Preparing || effectSequence==long.MaxValue || pending.EffectIdentity!=effectSequence+1
                || tick!=pending.StartTick+pending.Duration || rank<1 || rank>3 || doctrine<0 || doctrine>3 || (int)pending.CastKind<3 || (int)pending.CastKind>4)
                throw new InvalidOperationException("Invalid Priest defensive commitment");
            var receipt=PriestDefensiveReceipt.Claim(pending,rank,doctrine,tick);
            if(pending.CastKind==PriestCastKind.Triage){triage=receipt;triageEffect=canonicalTriage=null;}
            else{ward=receipt;wardEffect=canonicalWard=null;}
            effectSequence=pending.EffectIdentity;pending.Dispatch();return new PriestCastReceipt(receipt);
        }
        internal PriestCastReceipt ClaimVigil(PriestCorePreparationState value,bool fee,int tick)
        {
            if(schema!=3 || value!=pending || !value.Preparing || value.CastKind!=PriestCastKind.Vigil || effectSequence==long.MaxValue || value.EffectIdentity!=effectSequence+1
                || tick<value.StartTick || tick>int.MaxValue-(fee?6000:120000) || !fee && tick!=value.StartTick+300)throw new InvalidOperationException("Invalid Vigil claim");
            var r=PriestVigilReceipt.Claim(value,fee,tick,vigil?.SuccessUntil??0);if(!r.Valid)throw new InvalidOperationException("Invalid Vigil receipt");
            vigil=r;vigilEffect=canonicalVigil=null;effectSequence=value.EffectIdentity;pending.Dispatch();return new PriestCastReceipt(r);
        }
        internal void ConfirmVigil(PriestCastReceipt receipt,PriestVigilState effect,CareerProviderBinding binding)
        {
            var r=receipt?.Vigil;if(r==null || r!=vigil || pending==null || !pending.Dispatching || !r.MatchesPreparation(pending)
                || (r.Fee?effect!=null:effect==null || !effect.MatchesCommit(r,binding)))throw new InvalidOperationException("Invalid Vigil confirmation");
            r.Confirm();vigilEffect=canonicalVigil=effect;
        }
        internal bool CanonicalVigil(PriestVigilState effect,PriestCastReceipt receipt)=>effect!=null && receipt?.Vigil==vigil && receipt.Vigil!=null && effect==vigilEffect && effect==canonicalVigil;
        internal void RejectVigil(){invalid=true;vigilEffect?.Retire();}
        internal void ConfirmPaid(PriestCoreReceipt receipt,PriestHealingCircle plannedCircle)
        {
            if(receipt==null || Receipt(receipt.Kind)!=receipt || pending==null || !pending.Dispatching || pending.EffectIdentity!=receipt.EffectIdentity
                || (receipt.Kind==PriestCoreKind.HealingCircle?plannedCircle==null:plannedCircle!=null))throw new InvalidOperationException("Invalid Priest debit confirmation");
            receipt.Confirm();if(plannedCircle!=null){circle=plannedCircle;canonicalCircle=plannedCircle;}
        }
        internal void Finish(PriestCoreReceipt receipt,bool success)
        {
            if(receipt==null || Receipt(receipt.Kind)!=receipt)return;
            if(!success && receipt.Kind==PriestCoreKind.HealingCircle)circle?.Retire();
            receipt.Finish(success);if(pending?.EffectIdentity==receipt.EffectIdentity)pending.Finish(success);
        }
        internal void ConfirmOrdinary(PriestCastReceipt receipt,PriestHealingCircle plannedCircle,PriestDefensiveState defense,CareerProviderBinding binding)
        {
            if(receipt?.Core!=null){if(defense!=null)throw new InvalidOperationException();ConfirmPaid(receipt.Core,plannedCircle);return;}
            if(receipt==null || receipt.Defense==null || !receipt.Same(ReceiptOrdinary(receipt.Kind)) || pending==null || !pending.Dispatching || pending.EffectIdentity!=receipt.EffectIdentity
                || defense==null || !defense.MatchesCommit(receipt.Defense,binding) || defense.PrimaryId!=pending.TargetId || plannedCircle!=null)throw new InvalidOperationException("Invalid Priest defensive debit confirmation");
            receipt.Defense.Confirm();
            if(receipt.Kind==PriestCastKind.Triage)triageEffect=canonicalTriage=defense;else wardEffect=canonicalWard=defense;
        }
        internal void FinishOrdinary(PriestCastReceipt receipt,bool success)
        {
            if(receipt?.Core!=null){Finish(receipt.Core,success);return;}
            if(receipt==null || !receipt.Same(ReceiptOrdinary(receipt.Kind)))return;
            if(receipt.Vigil!=null){if(!success)vigilEffect?.Retire();receipt.Vigil.Finish(success);if(pending?.EffectIdentity==receipt.EffectIdentity)pending.Finish(success);return;}
            if(!success)(receipt.Kind==PriestCastKind.Triage?triageEffect:wardEffect)?.Retire();
            receipt.Defense.Finish(success);if(pending?.EffectIdentity==receipt.EffectIdentity)pending.Finish(success);
        }
        internal bool CanonicalDefense(PriestDefensiveState effect,PriestCastReceipt receipt)
            =>effect!=null && receipt?.Defense!=null && receipt.Same(ReceiptOrdinary(effect.Kind))
                && (effect.Kind==PriestCastKind.Triage?effect==triageEffect && effect==canonicalTriage:effect==wardEffect && effect==canonicalWard);
        internal bool Canonical(PriestHealingCircle candidate,PriestCoreReceipt receipt)=>candidate!=null && candidate==circle && candidate==canonicalCircle && receipt==healingCircle;
        internal void Retire()
        {
            pending?.Cancel();circle?.Retire();triageEffect?.Retire();wardEffect?.Retire();vigilEffect?.Retire();
            foreach(var r in new[]{advancedHeal,healingCircle,purify})if(r!=null && !r.Terminal)Finish(r,false);
            foreach(var r in new[]{triage,ward})if(r!=null && !r.Terminal)FinishOrdinary(new PriestCastReceipt(r),false);
            if(vigil!=null && !vigil.Terminal)FinishOrdinary(new PriestCastReceipt(vigil),false);
        }
        internal void ReconcileLoaded()
        {
            // Patient PostLoad order is independent. Retire only structurally
            // untrusted legacy/missing tokens here; native guards match resolved
            // source/member lives later, after all Scribe callbacks complete.
            circle?.ReconcileLife();triageEffect?.ReconcileLife();wardEffect?.ReconcileLife();vigilEffect?.ReconcileLife();
            foreach(var r in new[]{advancedHeal,healingCircle,purify})if(r!=null && !r.Terminal)Finish(r,false);
            foreach(var r in new[]{triage,ward})if(r!=null && !r.Terminal)FinishOrdinary(new PriestCastReceipt(r),false);
            if(vigil!=null && !vigil.Terminal)FinishOrdinary(new PriestCastReceipt(vigil),false);
            canonicalCircle=circle;canonicalTriage=triageEffect;canonicalWard=wardEffect;canonicalVigil=vigilEffect;
        }
        internal static void Shape(XmlNode node)
        {
            string version=node["schema"]?.InnerText;
            string extra=version=="2" || version=="3"?" triage ward triageEffect wardEffect":"";if(version=="3")extra+=" vigil vigilEffect";
            Shape(node,"schema preparationGeneration effectSequence lineageId registrationId familyId providerId providerVersion profile pawnId",
                "invalid pending advancedHeal healingCircle purify circle"+extra,"pending advancedHeal healingCircle purify circle"+extra);
            if(node["pending"]!=null)PriestCorePreparationState.Shape(node["pending"]);
            foreach(var name in new[]{"advancedHeal","healingCircle","purify"})if(node[name]!=null)PriestCoreReceipt.Shape(node[name]);
            foreach(var name in new[]{"triage","ward"})if(node[name]!=null)PriestDefensiveReceipt.Shape(node[name]);
            foreach(var name in new[]{"triageEffect","wardEffect"})if(node[name]!=null)PriestDefensiveState.Shape(node[name]);
            if(node["vigil"]!=null)PriestVigilReceipt.Shape(node["vigil"]);if(node["vigilEffect"]!=null)PriestVigilState.Shape(node["vigilEffect"]);
            // Circle retains its own closed shape parser; no duplicate parser lives here.
        }
        internal static void Shape(XmlNode node,string requiredText,string optionalText,string deepText)
        {
            var required=requiredText.Split(' ');var optional=(optionalText??"").Split(' ');var deep=(deepText??"").Split(' ');
            if((node.Attributes?.Count??0)!=0 || required.Any(name=>node.SelectNodes(name).Count!=1))throw new FormatException();
            foreach(XmlNode n in node.ChildNodes)
                if(n.NodeType!=XmlNodeType.Element || !required.Contains(n.Name) && !optional.Contains(n.Name) || node.SelectNodes(n.Name).Count!=1
                    || (n.Attributes?.Count??0)!=0 || (!deep.Contains(n.Name) && (n.ChildNodes.Count!=1 || n.FirstChild.NodeType!=XmlNodeType.Text)))throw new FormatException();
        }
        internal static void Float(ref float value,string name,ref bool bad)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){var n=Scribe.loader.curXmlParent[name];if(n==null || !float.TryParse(n.InnerText,NumberStyles.Float,CultureInfo.InvariantCulture,out value) || !Finite(value))bad=true;}
            else Scribe_Values.Look(ref value,name,0f,true);
        }
        internal static void Bool(ref bool value,string name,ref bool bad)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){var n=Scribe.loader.curXmlParent[name];if(n==null || !bool.TryParse(n.InnerText,out value))bad=true;}
            else Scribe_Values.Look(ref value,name,false,true);
        }
        void Slot<T>(ref T value,string name)where T:class,IExposable,new()
        {if(Scribe.mode!=LoadSaveMode.Saving || value!=null)Scribe_Deep.Look(ref value,name);}
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);
            ReforgeScalar.Look(ref preparationGeneration,"preparationGeneration",-1L,ref invalid);ReforgeScalar.Look(ref effectSequence,"effectSequence",-1L,ref invalid);
            ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);ReforgeScalar.Text(ref familyId,"familyId",false,ref invalid);
            ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);ReforgeScalar.Text(ref profile,"profile",false,ref invalid);ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);
            Slot(ref pending,"pending");Slot(ref advancedHeal,"advancedHeal");Slot(ref healingCircle,"healingCircle");Slot(ref purify,"purify");Slot(ref circle,"circle");
            if(schema>=2){Slot(ref triage,"triage");Slot(ref ward,"ward");Slot(ref triageEffect,"triageEffect");Slot(ref wardEffect,"wardEffect");}
            if(schema==3){Slot(ref vigil,"vigil");Slot(ref vigilEffect,"vigilEffect");}
            if(Scribe.mode==LoadSaveMode.LoadingVars){canonicalCircle=null;canonicalTriage=canonicalWard=null;canonicalVigil=null;}
            // Archive validates the original transient shape before recovery at PostLoadInit.
        }
    }
}
#endif
