#if RW17
using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;

namespace TorannMagic.Reforge
{
    /// <summary>Dormant accounting storage. Presence is not authority to run a provider or enroll a pawn.</summary>
    public sealed class PawnCareerArchive : IExposable
    {
        int schema = 2;
        InnerFireAuraHistory innerFireAuraHistory = new InnerFireAuraHistory();
        internal InnerFireAuraHistory InnerFireAuraHistory => innerFireAuraHistory;
        string originalPawnId, lineageId;
        ProgressionLedger ledger;
        SavedCareerProviderBinding binding;
        bool bindingCommitted;
        bool castCommitted;
        CastExecutionState firebreakCast;
        bool emberWritCommitted;
        CastExecutionState emberWritCast;
        bool fireboltCommitted, fireboltPreparationCommitted;
        CastExecutionState fireboltCast;
        FireboltPreparationState fireboltPreparation;
        bool fireballCommitted, fireballPreparationCommitted;
        CastExecutionState fireballCast;
        FireballPreparationState fireballPreparation;
        bool innerFireSourceCommitted;
        InnerFireSourceState innerFireSource;
        bool priestManaProfileCommitted;
        PriestManaProfile priestManaProfile;
        internal PriestManaProfile PriestManaProfile => priestManaProfile;
        bool priestCoreCommitted;
        PriestCoreExecutionState priestCore;
        internal PriestCoreExecutionState PriestCore => priestCore;
        internal void AttachPriestCore(PriestCoreExecutionState value)
        {
            if(!IsValid || priestCoreCommitted || priestCore!=null || value==null || !value.Matches(Binding,originalPawnId))
                throw new InvalidOperationException("Invalid Priest core envelope commitment");
            priestCore=value;priestCoreCommitted=true;
        }
        internal bool HasFireMagePayload => manaProfileCommitted || manaProfile != null || crownCommitted || crown != null
            || castCommitted || firebreakCast != null || emberWritCommitted || emberWritCast != null
            || fireboltCommitted || fireboltCast != null || fireboltPreparationCommitted || fireboltPreparation != null
            || fireballCommitted || fireballCast != null || fireballPreparationCommitted || fireballPreparation != null
            || innerFireSourceCommitted || innerFireSource != null || researchContributionCommitted || researchContribution != null
            || assessmentCommitted || assessment != null || combatContributionCommitted || combatContribution != null
            || careerOriginCommitted || careerOrigin != null || npcStateCommitted || npcState != null
            || innerFireAuraHistory?.Members.Count > 0;
        internal void AttachPriestManaProfile(PriestManaProfile profile)
        {
            if (!IsValid || priestManaProfileCommitted || priestManaProfile != null || profile == null || !profile.Matches(Binding))
                throw new InvalidOperationException("Invalid Priest native mana profile commitment");
            priestManaProfile=profile;priestManaProfileCommitted=true;
        }
        bool manaProfileCommitted;
        InnerFireManaProfile manaProfile;
        bool crownCommitted;
        CrownState crown;
        bool researchContributionCommitted;
        FireMageResearchState researchContribution;
        internal FireMageResearchState ResearchContribution=>researchContribution;
        internal void AttachResearchContribution(FireMageResearchState value)
        {
            if(!IsValid || researchContributionCommitted || researchContribution!=null || value==null || !value.Matches(this))
                throw new InvalidOperationException("Invalid research contribution commitment");
            researchContribution=value;researchContributionCommitted=true;
        }
        internal CrownState Crown=>crown;
        internal bool CanPrepareCrown(long generation,int tick)=>IsValid && Binding!=null && tick>=0 && tick<=int.MaxValue-120300
            && (crownCommitted ? crown!=null && crown.Terminal && crown.Phase!=CrownPhase.Faulted && crown.Generation<long.MaxValue && generation==crown.Generation+1 && tick>=crown.CooldownUntil : generation==1);
        internal void PrepareCrown(CrownState value)
        {if(value==null || !CanPrepareCrown(value.Generation,value.StartTick) || !value.Matches(Binding))throw new InvalidOperationException("Invalid Crown generation");crown=value;crownCommitted=true;}
        internal InnerFireManaProfile ManaProfile => manaProfile;
        internal void AttachManaProfile(InnerFireManaProfile profile)
        {
            if (!IsValid || manaProfileCommitted || manaProfile != null || profile == null || !profile.Matches(Binding))
                throw new InvalidOperationException("Invalid native mana profile commitment");
            manaProfile=profile;manaProfileCommitted=true;
        }
        internal InnerFireSourceState InnerFireSource => innerFireSource;
        internal bool CanPrepareInnerFire(long generation, int tick) => IsValid && Binding != null && generation > 0 && tick >= 0 && tick <= int.MaxValue - 900
            && (innerFireSourceCommitted ? innerFireSource.Phase == InnerFireSourcePhase.Revoked && innerFireSource.Generation < long.MaxValue
                && generation == innerFireSource.Generation + 1 && tick >= innerFireSource.CooldownUntil : generation == 1);
        internal void PrepareInnerFire(InnerFireSourceState value)
        { if (value == null || !CanPrepareInnerFire(value.Generation, value.StartTick) || !value.Matches(Binding)) throw new InvalidOperationException("Invalid source generation"); innerFireSource = value; innerFireSourceCommitted = true; }
        bool invalid;
        bool assessmentCommitted;
        FireMageAssessmentState assessment;
        internal FireMageAssessmentState Assessment => assessment;
        internal void AttachAssessment(FireMageAssessmentState value)
        {
            if (!IsValid || assessmentCommitted || assessment != null || value == null || !value.Matches(this))
                throw new InvalidOperationException("Invalid assessment commitment");
            assessment = value; assessmentCommitted = true;
        }
        bool combatContributionCommitted;
        FireMageCombatState combatContribution;
        internal FireMageCombatState CombatContribution => combatContribution;
        internal void AttachCombatContribution(FireMageCombatState value)
        {
            if (!IsValid || combatContributionCommitted || combatContribution != null || value == null || !value.Matches(this))
                throw new InvalidOperationException("Invalid combat contribution commitment");
            combatContribution = value; combatContributionCommitted = true;
        }
        bool careerOriginCommitted;
        bool npcStateCommitted;
        FireMageNpcState npcState;
        internal FireMageNpcState NpcState => npcState;
        internal void AttachNpcState(FireMageNpcState value)
        {
            if(!IsValid || npcStateCommitted || npcState!=null || value==null || !value.MatchesArchive(this))
                throw new InvalidOperationException("Invalid NPC state commitment");
            npcState=value;npcStateCommitted=true;
        }
        FireMageOrigin careerOrigin;
        internal FireMageOrigin CareerOrigin => careerOrigin;
        internal void AttachCareerOrigin(FireMageOrigin value)
        {
            if (!IsValid || careerOriginCommitted || careerOrigin != null || value == null || !value.Matches(this))
                throw new InvalidOperationException("Invalid career origin commitment");
            careerOrigin = value; careerOriginCommitted = true;
        }
        public PawnCareerArchive() { }
        internal PawnCareerArchive(Pawn pawn, ProgressionLedger value)
        {
            originalPawnId = pawn.GetUniqueLoadID();
            lineageId = value.LineageId;
            ledger = value;
        }
        public string OriginalPawnId => originalPawnId;
        public string LineageId => lineageId;
        public ProgressionLedger Ledger => ledger;
        public CareerProviderBinding Binding => binding?.View;
        internal CastExecutionState FirebreakCast => firebreakCast;
        internal CastExecutionState EmberWritCast => emberWritCast;
        internal CastExecutionState FireboltCast => fireboltCast;
        internal FireboltPreparationState FireboltPreparation => fireboltPreparation;
        internal bool CanBeginFirebolt(long sequence, int tick) => IsValid && Binding != null && sequence > 0
            && tick >= 0 && tick <= int.MaxValue - 240
            && (fireboltCommitted ? fireboltCast.Allows(Binding, ClosedCastPolicy.Firebolt, sequence, tick) : sequence == 1);
        internal CastExecutionState BeginFirebolt(long sequence, int tick)
        {
            if (!CanBeginFirebolt(sequence, tick)) throw new InvalidOperationException("Invalid Firebolt commitment");
            if (fireboltCast == null) fireboltCast = CastExecutionState.Begin(Binding, ClosedCastPolicy.Firebolt, sequence, tick);
            else fireboltCast.BeginNext(ClosedCastPolicy.Firebolt, sequence, tick);
            fireboltCommitted = true;
            return fireboltCast;
        }
        internal bool CanPrepareFirebolt(long generation) => IsValid && Binding != null && generation > 0
            && (fireboltPreparationCommitted ? fireboltPreparation.Status != FireboltPreparationStatus.Preparing
                && fireboltPreparation.Status != FireboltPreparationStatus.Dispatching && fireboltPreparation.Generation < long.MaxValue
                && generation == fireboltPreparation.Generation + 1 : generation == 1);
        internal void PrepareFirebolt(FireboltPreparationState pending)
        {
            if (pending == null || !CanPrepareFirebolt(pending.Generation) || !pending.Matches(Binding))
                throw new InvalidOperationException("Invalid Firebolt preparation");
            fireboltPreparation = pending; fireboltPreparationCommitted = true;
        }
        internal CastExecutionState FireballCast => fireballCast;
        internal FireballPreparationState FireballPreparation => fireballPreparation;
        internal bool CanBeginFireball(long sequence, int tick) => IsValid && Binding != null && sequence > 0
            && tick >= 0 && tick <= int.MaxValue - 1200
            && (fireballCommitted ? fireballCast.Allows(Binding, ClosedCastPolicy.Fireball, sequence, tick) : sequence == 1);
        internal CastExecutionState BeginFireball(long sequence, int tick)
        {
            if (!CanBeginFireball(sequence, tick)) throw new InvalidOperationException("Invalid Fireball commitment");
            if (fireballCast == null) fireballCast = CastExecutionState.Begin(Binding, ClosedCastPolicy.Fireball, sequence, tick);
            else fireballCast.BeginNext(ClosedCastPolicy.Fireball, sequence, tick);
            fireballCommitted = true;
            return fireballCast;
        }
        internal bool CanPrepareFireball(long generation) => IsValid && Binding != null && generation > 0
            && (fireballPreparationCommitted ? fireballPreparation.Status != FireballPreparationStatus.Preparing
                && fireballPreparation.Status != FireballPreparationStatus.Dispatching && fireballPreparation.Generation < long.MaxValue
                && generation == fireballPreparation.Generation + 1 : generation == 1);
        internal void PrepareFireball(FireballPreparationState pending)
        {
            if (pending == null || !CanPrepareFireball(pending.Generation) || !pending.Matches(Binding))
                throw new InvalidOperationException("Invalid Fireball preparation");
            fireballPreparation = pending; fireballPreparationCommitted = true;
        }
        internal bool CanBeginEmberWrit(long sequence, int tick) => IsValid && Binding != null && sequence > 0
            && tick >= 0 && tick <= int.MaxValue - 2400
            && (emberWritCommitted ? emberWritCast.Allows(Binding, ClosedCastPolicy.EmberWrit, sequence, tick) : sequence == 1);
        internal CastExecutionState BeginEmberWrit(long sequence, int tick)
        {
            if (!CanBeginEmberWrit(sequence, tick)) throw new InvalidOperationException("Invalid Writ commitment");
            if (emberWritCast == null) emberWritCast = CastExecutionState.Begin(Binding, ClosedCastPolicy.EmberWrit, sequence, tick);
            else emberWritCast.BeginNext(ClosedCastPolicy.EmberWrit, sequence, tick);
            emberWritCommitted = true;
            return emberWritCast;
        }
        internal bool CanBeginFirebreak(long sequence, int tick) => IsValid && Binding != null && sequence > 0
            && (castCommitted ? firebreakCast.Allows(Binding, sequence, tick) : sequence == 1);
        internal CastExecutionState BeginFirebreak(long sequence, int tick)
        {
            if (!CanBeginFirebreak(sequence, tick)) throw new InvalidOperationException("Invalid cast commitment");
            if (firebreakCast == null) firebreakCast = CastExecutionState.Begin(Binding, sequence, tick);
            else firebreakCast.BeginNext(sequence, tick);
            castCommitted = true;
            return firebreakCast;
        }
        public bool IsValid => !invalid && schema == 2 && innerFireAuraHistory != null && innerFireAuraHistory.Matches(this) && ProgressionLedger.Key(originalPawnId)
            && (assessmentCommitted ? assessment != null && assessment.Matches(this) : assessment == null)
            && (npcStateCommitted ? npcState != null && npcState.MatchesArchive(this) : npcState == null)
            && (combatContributionCommitted ? combatContribution != null && combatContribution.Matches(this) : combatContribution == null)
            && (careerOriginCommitted ? careerOrigin != null && careerOrigin.Matches(this) : careerOrigin == null)
            && (researchContributionCommitted ? researchContribution!=null && researchContribution.Matches(this) : researchContribution==null)
            && (crownCommitted ? crown!=null && crown.Matches(Binding) : crown==null)
            && (Binding?.FamilyId != "Priest" || !HasFireMagePayload)
            && (priestManaProfileCommitted ? priestManaProfile != null && priestManaProfile.Matches(Binding) : priestManaProfile == null)
            && (priestCoreCommitted ? priestCore != null && priestCore.Matches(Binding,originalPawnId) : priestCore == null)
            && (manaProfileCommitted ? manaProfile != null && manaProfile.Matches(Binding) : manaProfile == null)
            && ProgressionLedger.Key(lineageId) && ledger != null && ledger.LineageId == lineageId && ledger.IsValid
            && (bindingCommitted
                ? binding != null && binding.IsValid && binding.View.LineageId == lineageId && binding.View.FamilyId == ledger.ActiveFamilyId
                : binding == null)
            && (castCommitted ? firebreakCast != null && firebreakCast.Matches(Binding) : firebreakCast == null)
            && (emberWritCommitted ? emberWritCast != null && emberWritCast.Matches(Binding, ClosedCastPolicy.EmberWrit) : emberWritCast == null)
            && (fireboltCommitted ? fireboltCast != null && fireboltCast.Matches(Binding, ClosedCastPolicy.Firebolt) : fireboltCast == null)
            && (fireboltPreparationCommitted ? fireboltPreparation != null && fireboltPreparation.Matches(Binding)
                && FireboltSlotsMatch : fireboltPreparation == null)
            && (fireballCommitted ? fireballCast != null && fireballCast.Matches(Binding, ClosedCastPolicy.Fireball) : fireballCast == null)
            && (innerFireSourceCommitted ? innerFireSource != null && innerFireSource.Matches(Binding) : innerFireSource == null)
            && (fireballPreparationCommitted ? fireballPreparation != null && fireballPreparation.Matches(Binding)
                && FireballSlotsMatch : fireballPreparation == null);
        bool FireboltSlotsMatch
        {
            get
            {
                var pending = fireboltPreparation;
                bool paid = pending.Status == FireboltPreparationStatus.Dispatching || pending.Status == FireboltPreparationStatus.Launched
                    || pending.Status == FireboltPreparationStatus.Faulted;
                bool statusMatches = pending.Status == FireboltPreparationStatus.Launched ? fireboltCast?.Status == CastExecutionStatus.Completed
                    : pending.Status == FireboltPreparationStatus.Dispatching ? fireboltCast?.Status == CastExecutionStatus.Executing
                    : fireboltCast?.Status == CastExecutionStatus.Faulted || fireboltCast?.Status == CastExecutionStatus.Executing;
                return paid ? fireboltCommitted && pending.PaidSequence == fireboltCast.Sequence && statusMatches
                    && fireboltCast.CooldownUntil == pending.StartTick + 300
                    : fireboltCommitted ? fireboltCast.Sequence < long.MaxValue && pending.PaidSequence == fireboltCast.Sequence + 1
                    : pending.PaidSequence == 1;
            }
        }
        bool FireballSlotsMatch
        {
            get
            {
                var pending = fireballPreparation;
                bool paid = pending.Status == FireballPreparationStatus.Dispatching || pending.Status == FireballPreparationStatus.Launched
                    || pending.Status == FireballPreparationStatus.Faulted;
                bool statusMatches = pending.Status == FireballPreparationStatus.Launched ? fireballCast?.Status == CastExecutionStatus.Completed
                    : pending.Status == FireballPreparationStatus.Dispatching ? fireballCast?.Status == CastExecutionStatus.Executing
                    : fireballCast?.Status == CastExecutionStatus.Faulted || fireballCast?.Status == CastExecutionStatus.Executing;
                return paid ? fireballCommitted && pending.PaidSequence == fireballCast.Sequence && statusMatches
                    && fireballCast.CooldownUntil == pending.StartTick + pending.Duration + 1200
                    : fireballCommitted ? fireballCast.Sequence < long.MaxValue && pending.PaidSequence == fireballCast.Sequence + 1
                    : pending.PaidSequence == 1;
            }
        }
        // Future transactional enrollment building block; no runtime enrollment callers.
        internal void AttachBinding(CareerResolution resolution)
        {
            if (bindingCommitted || binding != null || !IsValid) throw new InvalidOperationException("Binding cannot replace or repair a career");
            var candidate = SavedCareerProviderBinding.Create(resolution, lineageId);
            if (candidate.View.FamilyId != ledger.ActiveFamilyId) throw new ArgumentException("Binding must match the active ledger family", nameof(resolution));
            binding = candidate;
            bindingCommitted = true;
        }
        internal void Reject() { invalid = true; }
        internal void Bind(Pawn pawn)
        {
            if (pawn.thingIDNumber <= 0 || originalPawnId != pawn.GetUniqueLoadID() || !IsValid) invalid = true;
            ProductionCareers.ObserveArchive(pawn, this);
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            FireMageAssessmentState.ExposeSlot(ref assessmentCommitted, ref assessment, ref invalid);
            FireMageCombatState.ExposeSlot(ref combatContributionCommitted, ref combatContribution, ref invalid);
            ExposeFireboltSlot(ref careerOriginCommitted, ref careerOrigin, "careerOriginCommitted", "careerOrigin");
            ExposeFireboltSlot(ref npcStateCommitted, ref npcState, "npcStateCommitted", "npcState");
            FireMageResearchState.ExposeSlot(ref researchContributionCommitted,ref researchContribution,ref invalid);
            bool crownShapeValid=true;
            if(Scribe.mode==LoadSaveMode.LoadingVars)
                try {var nodes=Scribe.loader.curXmlParent.SelectNodes("crown");if(nodes.Count>1)throw new FormatException();if(nodes.Count==1)CrownState.Shape(nodes[0]);}
                catch(FormatException){invalid=true;crownShapeValid=false;crownCommitted=true;crown=null;}
            if(crownShapeValid)ExposeFireboltSlot(ref crownCommitted,ref crown,"crownCommitted","crown");
            ExposeFireboltSlot(ref manaProfileCommitted,ref manaProfile,"manaProfileCommitted","manaProfile");
            bool priestShapeValid=true;
            if(Scribe.mode==LoadSaveMode.LoadingVars)
                try {var nodes=Scribe.loader.curXmlParent.SelectNodes("priestManaProfile");if(nodes.Count>1)throw new FormatException();if(nodes.Count==1)TorannMagic.Reforge.PriestManaProfile.Shape(nodes[0]);}
                catch(FormatException){invalid=true;priestShapeValid=false;priestManaProfileCommitted=true;priestManaProfile=null;}
            if(priestShapeValid)ExposeFireboltSlot(ref priestManaProfileCommitted,ref priestManaProfile,"priestManaProfileCommitted","priestManaProfile");
            bool priestCoreShapeValid=true;
            if(Scribe.mode==LoadSaveMode.LoadingVars)
                try {var nodes=Scribe.loader.curXmlParent.SelectNodes("priestCore");if(nodes.Count>1)throw new FormatException();if(nodes.Count==1)PriestCoreExecutionState.Shape(nodes[0]);}
                catch(FormatException){invalid=true;priestCoreShapeValid=false;priestCoreCommitted=true;priestCore=null;}
            if(priestCoreShapeValid)ExposeFireboltSlot(ref priestCoreCommitted,ref priestCore,"priestCoreCommitted","priestCore");
            InnerFireSourceState.ExposeSlot(ref innerFireSourceCommitted, ref innerFireSource, ref invalid);
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            InnerFireAuraHistory.Expose(ref innerFireAuraHistory, ref schema, ref invalid);
            ExposeFireboltSlot(ref fireboltCommitted, ref fireboltCast, "fireboltCommitted", "fireboltCast");
            ExposeFireboltSlot(ref fireboltPreparationCommitted, ref fireboltPreparation, "fireboltPreparationCommitted", "fireboltPreparation");
            ExposeFireboltSlot(ref fireballCommitted, ref fireballCast, "fireballCommitted", "fireballCast");
            ExposeFireboltSlot(ref fireballPreparationCommitted, ref fireballPreparation, "fireballPreparationCommitted", "fireballPreparation");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                var parent = Scribe.loader.curXmlParent;
                var markers = parent.SelectNodes("castCommitted");
                castCommitted = false;
                if (markers.Count != 0)
                {
                    var marker = markers[0];
                    if (markers.Count != 1 || marker.Attributes?["IsNull"] != null
                        || marker.ChildNodes.Count != 1 || marker.FirstChild.NodeType != System.Xml.XmlNodeType.Text
                        || !bool.TryParse(marker.InnerText, out castCommitted)) invalid = true;
                }
                var receipts = parent.SelectNodes("firebreakCast");
                if (receipts.Count > 1 || (receipts.Count == 1 && receipts[0].Attributes?["IsNull"] != null)) invalid = true;
                // Legacy absence remains absent. A previously committed missing receipt is invalid.
                if ((receipts.Count != 0) != castCommitted) invalid = true;
            }
            else Scribe_Values.Look(ref castCommitted, "castCommitted", false);
            if (Scribe.mode != LoadSaveMode.Saving || firebreakCast != null) Scribe_Deep.Look(ref firebreakCast, "firebreakCast");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                var parent = Scribe.loader.curXmlParent;
                var markers = parent.SelectNodes("emberWritCommitted");
                emberWritCommitted = false;
                if (markers.Count != 0)
                {
                    var marker = markers[0];
                    if (markers.Count != 1 || marker.Attributes?["IsNull"] != null
                        || marker.ChildNodes.Count != 1 || marker.FirstChild.NodeType != System.Xml.XmlNodeType.Text
                        || !bool.TryParse(marker.InnerText, out emberWritCommitted)) invalid = true;
                }
                var receipts = parent.SelectNodes("emberWritCast");
                if (receipts.Count > 1 || (receipts.Count == 1 && receipts[0].Attributes?["IsNull"] != null)) invalid = true;
                if ((receipts.Count != 0) != emberWritCommitted) invalid = true;
            }
            else Scribe_Values.Look(ref emberWritCommitted, "emberWritCommitted", false);
            if (Scribe.mode != LoadSaveMode.Saving || emberWritCast != null) Scribe_Deep.Look(ref emberWritCast, "emberWritCast");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // Parse envelope scalars strictly: Scribe's permissive defaults can otherwise
                // turn explicit nulls or malformed false flags into an apparently valid record.
                var parent = Scribe.loader.curXmlParent;
                var markers = parent.SelectNodes("bindingCommitted");
                bindingCommitted = false;
                if (markers.Count != 0)
                {
                    var marker = markers[0];
                    bool nested = false;
                    foreach (System.Xml.XmlNode child in marker.ChildNodes)
                        if (child.NodeType == System.Xml.XmlNodeType.Element) nested = true;
                    if (markers.Count != 1 || marker.Attributes?["IsNull"] != null || nested
                        || !bool.TryParse(marker.InnerText, out bindingCommitted)) invalid = true;
                }
                foreach (string field in new[] { "schema", "originalPawnId", "lineageId", "ledger" })
                    if (parent.SelectNodes(field).Count != 1) invalid = true;
                var bindings = parent.SelectNodes("binding");
                if (bindings.Count > 1) invalid = true;
                if (bindings.Count == 1 && bindings[0].Attributes?["IsNull"] != null
                    && (bindings[0].Attributes["IsNull"].Value != "True" || bindings[0].HasChildNodes)) invalid = true;
            }
            else
            {
                Scribe_Values.Look(ref bindingCommitted, "bindingCommitted", false);
            }
            Scribe_Values.Look(ref originalPawnId, "originalPawnId", null, true);
            Scribe_Values.Look(ref lineageId, "lineageId", null, true);
            Scribe_Deep.Look(ref ledger, "ledger");
            Scribe_Deep.Look(ref binding, "binding");
            // Persist invalidity, including ledger corruption, instead of repairing earned state.
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
                invalid = invalid || !IsValid;
            if(Scribe.mode==LoadSaveMode.PostLoadInit && !invalid)
            {
                priestCore?.ReconcileLoaded();
                invalid|=!IsValid;
            }
        }
        void ExposeFireboltSlot<T>(ref bool committed, ref T value, string markerName, string nodeName) where T : class, IExposable, new()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                var markers = Scribe.loader.curXmlParent.SelectNodes(markerName);
                committed = false;
                if (markers.Count != 0 && (markers.Count != 1 || markers[0].Attributes?["IsNull"] != null
                    || markers[0].ChildNodes.Count != 1 || markers[0].FirstChild.NodeType != System.Xml.XmlNodeType.Text
                    || !bool.TryParse(markers[0].InnerText, out committed))) invalid = true;
                var nodes = Scribe.loader.curXmlParent.SelectNodes(nodeName);
                if (nodes.Count > 1 || (nodes.Count == 1 && nodes[0].Attributes?["IsNull"] != null)
                    || (nodes.Count != 0) != committed) invalid = true;
            }
            else Scribe_Values.Look(ref committed, markerName, false);
            if (Scribe.mode != LoadSaveMode.Saving || value != null) Scribe_Deep.Look(ref value, nodeName);
        }
    }

    public static class PawnCareerRepository
    {
        private static readonly ConditionalWeakTable<Pawn, PawnCareerArchive> states = new ConditionalWeakTable<Pawn, PawnCareerArchive>();
        // A live ledger object can only ever be attached once, even after its pawn is collected.
        private static readonly ConditionalWeakTable<ProgressionLedger, object> attachedLedgers = new ConditionalWeakTable<ProgressionLedger, object>();
        public static PawnCareerArchive TryGet(Pawn pawn) => pawn != null && states.TryGetValue(pawn, out var state) ? state : null;
        // Reserved for future explicit enrollment after campaign/ownership verification. No live callers.
        internal static PawnCareerArchive Attach(Pawn pawn, ProgressionLedger ledger)
        {
            if (pawn == null || pawn.thingIDNumber <= 0 || !ProgressionLedger.Key(pawn.GetUniqueLoadID()))
                throw new ArgumentException("Stable pawn identity required", nameof(pawn));
            if (TryGet(pawn) != null) throw new InvalidOperationException("A pawn career archive cannot be replaced");
            if (ledger == null || !ledger.IsValid) throw new ArgumentException("Valid explicit lineage ledger required", nameof(ledger));
            if (attachedLedgers.TryGetValue(ledger, out _)) throw new InvalidOperationException("Ledger already attached");
            attachedLedgers.Add(ledger, new object());
            var archive = new PawnCareerArchive(pawn, ledger);
            states.Add(pawn, archive);
            ProductionCareers.ObserveArchive(pawn, archive);
            return archive;
        }
        public static void Expose(Pawn pawn)
        {
            if (pawn == null) return;
            var state = TryGet(pawn);
            bool malformed = false;
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                PriestGameplay.ForgetRuntime(pawn);
                InnerFireUpkeep.Forget(pawn);
                AshReader.Forget(pawn);
                ResourceDiscipline.Forget(pawn);
                CrownCast.Forget(pawn);
                FireMageResearch.Unbind(pawn);
                FireMageAssessment.Unbind(pawn);
                FireMageCombat.Unbind(pawn);
                states.Remove(pawn);
                state = null;
                var nodes = Scribe.loader.curXmlParent.SelectNodes("TM_ReforgeCareer");
                if (nodes.Count == 0) return;
                malformed = nodes.Count != 1;
            }
            // Untouched pawns remain absent, rather than receiving even an explicit null marker.
            if (Scribe.mode == LoadSaveMode.Saving && state == null) return;
            Scribe_Deep.Look(ref state, "TM_ReforgeCareer");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (state == null) { state = new PawnCareerArchive(); state.Reject(); }
                if (malformed) state.Reject();
                if (state.Ledger != null) attachedLedgers.Add(state.Ledger, new object());
                state.Bind(pawn);
                states.Add(pawn, state);
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit && state != null) state.Bind(pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    internal static class PawnCareerSavePatch
    {
        private static void Postfix(Pawn __instance)
        {
            // Known malformed roots are retained independently. Unexpected Scribe
            // exceptions propagate; never dispatch under a failed serializer's
            // possibly changed XML parent or attempt to repair that failure.
            PatientLifeRepository.Expose(__instance);
            PawnCareerRepository.Expose(__instance);
        }
    }
}
#endif
