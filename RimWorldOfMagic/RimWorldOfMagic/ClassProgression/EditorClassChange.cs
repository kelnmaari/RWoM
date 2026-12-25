using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AbilityUser;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    // Explicit editor transaction, never called during ordinary trait edits or loading.
    public static class EditorClassChange
    {
        public sealed class Snapshot
        {
            internal List<Trait> Traits;
            internal string Classes;
            internal EditorExperience Credit;
            internal bool? RequestedBeta;
            internal bool ForceModeChange;
        }

        private static readonly HashSet<string> NonCoexistingClassTraits = new HashSet<string>(StringComparer.Ordinal)
        {
            "Lich", "TM_Possessor", "Faceless", "TM_TheShadow", "TM_Wanderer", "TM_Wayfarer", "Undead"
        };

        public static (bool isMage, bool isFighter) GetClassDomain(TraitDef def)
        {
            if (def == null) return (false, false);
            bool isMage = false;
            bool isFighter = false;
            var custom = TM_ClassUtility.CustomClasses?.FirstOrDefault(c => c?.classTrait == def);
            if (custom != null)
            {
                isMage |= custom.isMage;
                isFighter |= custom.isFighter;
            }
            if (TM_ClassGroups.MagicEntriesField.Any(e => e.trait == def.defName)) isMage = true;
            if (TM_ClassGroups.MightEntriesField.Any(e => e.trait == def.defName)) isFighter = true;
            if (!isMage && !isFighter)
            {
                var profile = DefDatabase<ClassDisciplineDef>.AllDefsListForReading.FirstOrDefault(p => p?.legacyTrait == def);
                if (profile != null)
                {
                    isMage = profile.domain == DisciplineDomain.Magic || profile.domain == DisciplineDomain.WarriorMage;
                    isFighter = profile.domain == DisciplineDomain.Might || profile.domain == DisciplineDomain.WarriorMage;
                }
            }
            return (isMage, isFighter);
        }

        private static bool IsAdvancedCustomClass(TraitDef def)
            => def != null && TM_ClassUtility.CustomClasses?.Any(c => c?.classTrait == def && c.isAdvancedClass) == true;

        public static bool CanCoexistWith(TraitDef a, TraitDef b)
        {
            if (a == null || b == null || a == b) return false;
            if (MulticlassSystem.MaxClassesAllowed < 2) return false;
            if (NonCoexistingClassTraits.Contains(a.defName) || NonCoexistingClassTraits.Contains(b.defName)) return false;
            if (IsAdvancedCustomClass(a) || IsAdvancedCustomClass(b)) return false;
            var da = GetClassDomain(a);
            var db = GetClassDomain(b);
            return (da.isMage && !da.isFighter && db.isFighter && !db.isMage)
                || (da.isFighter && !da.isMage && db.isMage && !db.isFighter);
        }

        public static bool IsClass(Trait trait) => trait?.def != null &&
            (trait.def.defName.StartsWith("TM_Vocation", StringComparison.Ordinal)
             || TM_ClassGroups.MagicEntriesField.Any(e => e.trait == trait.def.defName)
             || TM_ClassGroups.MightEntriesField.Any(e => e.trait == trait.def.defName)
             || TM_ClassUtility.CustomClasses?.Any(c => c?.classTrait == trait.def) == true);
        private static string Identity(IEnumerable<Trait> traits) => string.Join("|", traits.Where(IsClass)
            .Select(t => t.def.defName + ":" + t.Degree).Distinct().OrderBy(s => s));
        public static Snapshot Capture(Pawn pawn)
        {
            if (pawn?.story?.traits == null || Scribe.mode != LoadSaveMode.Inactive) return null;
            var progression = pawn.AllComps?.OfType<CompClassProgression>().FirstOrDefault();
            var magic = pawn.GetCompAbilityUserMagic()?.ExistingMagicData;
            var might = pawn.GetCompAbilityUserMight()?.ExistingMightData;
            return new Snapshot {
                Traits = pawn.story.traits.allTraits.ToList(), Classes = Identity(pawn.story.traits.allTraits),
                Credit = progression?.State != null && ClassProgressionFeature.Enabled
                    ? new EditorExperience { Role = progression.State.Vocation, MagicLevel = magic?.MagicUserLevel ?? 0,
                        MagicXP = magic?.MagicUserXP ?? 0, MightLevel = might?.MightUserLevel ?? 0, MightXP = might?.MightUserXP ?? 0 }
                    : progression?.EditorCredit
            };
        }

        private static readonly FieldInfo MagicDataField = AccessTools.Field(typeof(CompAbilityUserMagic), "magicData");
        private static readonly FieldInfo MightDataField = AccessTools.Field(typeof(CompAbilityUserMight), "mightData");
        private static readonly FieldInfo RuntimeField = AccessTools.Field(typeof(CompAbilityUser), "abilityData");
        private static readonly FieldInfo StateField = AccessTools.Field(typeof(CompClassProgression), "state");
        private static readonly FieldInfo ColonistPowerCheckField = AccessTools.Field(typeof(CompAbilityUserMagic), "colonistPowerCheck");

        public static bool Apply(Pawn pawn, Snapshot before, out string error)
        {
            error = null;
            if (before == null || pawn?.story?.traits == null) return true;
            if (!before.ForceModeChange && before.Classes == Identity(pawn.story.traits.allTraits))
            {
                foreach (var group in pawn.story.traits.allTraits.Where(IsClass).GroupBy(t => (t.def, t.Degree)).Where(g => g.Count() > 1).ToList())
                {
                    var keep = group.FirstOrDefault(t => t.sourceGene != null) ?? group.FirstOrDefault(before.Traits.Contains) ?? group.First();
                    foreach (var duplicate in group.Where(t => !ReferenceEquals(t, keep))) pawn.story.traits.allTraits.Remove(duplicate);
                }
                return true;
            }
            var progression = pawn.AllComps.OfType<CompClassProgression>().FirstOrDefault();
            if (pawn.Dead || progression?.SpiritRebirth != null || progression?.SpiritRitual != null)
                return Refuse(pawn, before, "Finish the spirit transformation before changing class.", out error);
            var current = pawn.story.traits.allTraits.Where(IsClass).Where(t => !t.def.defName.StartsWith("TM_Vocation")).ToList();
            var added = current.Where(t => !before.Traits.Any(old => old.def == t.def && old.Degree == t.Degree)).ToList();
            var target = added.LastOrDefault() ?? current.LastOrDefault();
            // Vocation traits are explicit beta enrollment choices in CE, not
            // legacy disciplines. Previously they were filtered out and erased.
            var vocationTarget = pawn.story.traits.allTraits.LastOrDefault(t =>
                t.def.defName.StartsWith("TM_Vocation", StringComparison.Ordinal)
                && !before.Traits.Any(old => old.def == t.def && old.Degree == t.Degree));
            Vocation requestedVocation = Vocation.None;
            if (vocationTarget != null)
            {
                if (!ClassProgressionFeature.Enabled || !Enum.TryParse(vocationTarget.def.defName.Substring("TM_Vocation".Length), out requestedVocation)
                    || requestedVocation == Vocation.None || (requestedVocation & ~Vocation.WarriorMage) != 0)
                    return Refuse(pawn, before, "Vocation traits require beta progression.", out error);
                target = vocationTarget;
            }
            if (!before.ForceModeChange && target != null && progression?.State != null && added.Contains(target))
            {
                string id = DefDatabase<ClassDisciplineDef>.AllDefsListForReading.FirstOrDefault(p => p.legacyTrait == target.def)?.profileId
                    ?? CustomClassProgression.ProfileForTrait(target.def)?.profileId;
                if (id == null && TM_ClassGroups.MightEntriesField.Any(e => e.trait == target.def.defName))
                    id = target.def.defName == "Bladedancer" ? BladeCareer.Id : target.def.defName == "TM_Wayfarer" ? "rwom.wanderer" : "rwom." + target.def.defName.Replace("TM_", "").ToLowerInvariant();
                if (id != null && progression.State.Find(id) != null)
                {
                    pawn.story.traits.allTraits.Remove(target);
                    return true; // Selecting the already-owned class is not a respec.
                }
            }
            if (before.Traits.Where(IsClass).Any(t => t.sourceGene != null))
                return Refuse(pawn, before, "Remove the class-granting gene before changing class.", out error);

            // Fast path: in Beta mode, adding a pure opposite-domain custom base class
            // to a pawn that already owns a single pure custom base discipline appends it
            // in-place as a WarriorMage multiclass instead of wiping the existing class.
            if (!before.ForceModeChange && requestedVocation == Vocation.None && target != null && added.Count == 1
                && ClassProgressionFeature.Enabled && progression?.State != null
                && progression.State.Disciplines.Count == 1
                && progression.State.Disciplines.Count < MulticlassSystem.MaxClassesAllowed)
            {
                var existingDisc = progression.State.Disciplines[0];
                var existingCls = CustomClassProgression.IsCustomProfileId(existingDisc?.ClassId)
                    ? CustomClassProgression.FindClassByProfileId(existingDisc.ClassId) : null;
                var incomingCls = CustomClassProgression.FindClassByTrait(target.def);
                if (existingCls != null && incomingCls != null && CanCoexistWith(existingCls.classTrait, incomingCls.classTrait))
                {
                    if (!ClassGrantTool.Options().Any(o => o.Id == target.def.defName))
                        return Refuse(pawn, before, "This class has no supported beta foundation.", out error);
                    pawn.story.traits.allTraits.Remove(target);
                    if (!CustomClassProgression.GrantMulticlassCustomBase(pawn, incomingCls))
                        return Refuse(pawn, before, "Could not add multiclass custom foundation.", out error);
                    return true;
                }
            }

            var targets = new List<Trait>();
            if (vocationTarget != null)
            {
                targets.Add(vocationTarget);
            }
            else if (target != null)
            {
                targets.Add(target);
                if (!before.ForceModeChange && MulticlassSystem.MaxClassesAllowed >= 2)
                {
                    foreach (var other in current)
                    {
                        if (ReferenceEquals(other, target)) continue;
                        if (targets.Count >= MulticlassSystem.MaxClassesAllowed) break;
                        if (targets.All(t => CanCoexistWith(other.def, t.def)))
                            targets.Insert(0, other);
                    }
                }
            }

            bool beta = ClassProgressionFeature.Enabled && (before.RequestedBeta ?? (before.Credit != null || requestedVocation != Vocation.None));
            if (beta && target != null && requestedVocation == Vocation.None
                && targets.Any(t => !ClassGrantTool.Options().Any(o => o.Id == t.def.defName)))
                return Refuse(pawn, before, "This class has no supported beta foundation.", out error);
            Utils.TM_PawnTracker.EnsureClassComps(pawn);
            var magic = pawn.GetCompAbilityUserMagic(); var might = pawn.GetCompAbilityUserMight();
            if (magic == null || might == null) return Refuse(pawn, before, "Ability components are unavailable.", out error);
            if (progression == null)
            {
                progression = new CompClassProgression { parent = pawn };
                pawn.AllComps.Add(progression);
            }
            var oldMagic = magic.ExistingMagicData; var oldMight = might.ExistingMightData;
            var oldMagicRuntime = RuntimeField.GetValue(magic); var oldMightRuntime = RuntimeField.GetValue(might);
            var oldState = progression.State; var oldCredit = progression.EditorCredit;
            bool oldClassic = progression.DebugKeepClassic, magicReady = magic.magicPowersInitialized, mightReady = might.mightPowersInitialized;
            bool oldColonistInit = magic.magicPowersInitializedForColonist;
            bool oldColonistCheck = (bool)(ColonistPowerCheckField?.GetValue(magic) ?? true);
#pragma warning disable CS0618
            bool oldMagicBaseInit = magic.IsInitialized, oldMightBaseInit = might.IsInitialized;
#pragma warning restore CS0618
            bool keepMagicData = !beta && !before.ForceModeChange && oldMagic != null &&
                before.Traits.Any(old => IsClass(old) && !old.def.defName.StartsWith("TM_Vocation", StringComparison.Ordinal)
                    && GetClassDomain(old.def).isMage
                    && targets.Any(x => x.def == old.def && x.Degree == old.Degree));
            bool keepMightData = !beta && !before.ForceModeChange && oldMight != null &&
                before.Traits.Any(old => IsClass(old) && !old.def.defName.StartsWith("TM_Vocation", StringComparison.Ordinal)
                    && GetClassDomain(old.def).isFighter
                    && targets.Any(x => x.def == old.def && x.Degree == old.Degree));
            var flags = new List<(object owner, FieldInfo field, object value)>();
            foreach (object owner in new object[] { magic, might })
                foreach (var field in owner.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)
                    .Where(f => f.FieldType == typeof(bool) && (f.Name.StartsWith("spell_") || f.Name.StartsWith("skill_") || f.Name == "recallSpell" || f.Name == "recallSet")))
                    flags.Add((owner, field, field.GetValue(owner)));
            var knowledge = pawn.TryGetComp<AbilityKnowledgeComp>();
            var oldKnowledge = knowledge?.Spells.ToList();
            // Scroll learning survives a class change; ranks and stat investments do not.
            var magicScrolls = oldMagic == null ? new HashSet<string>() : new HashSet<string>(oldMagic.MagicPowersStandalone
                .Concat(oldMagic.MagicPowersCustomStandalone).Where(p => p.learned).SelectMany(p => p.TMabilityDefs).Select(d => d.defName));
            var mightScrolls = oldMight == null ? new HashSet<string>() : new HashSet<string>(oldMight.MightPowersStandalone
                .Concat(oldMight.MightPowersCustomStandalone).Where(p => p.learned).SelectMany(p => p.TMabilityDefs).Select(d => d.defName));
            try
            {
                pawn.story.traits.allTraits.RemoveAll(IsClass);
                StateField.SetValue(progression, null);
                if (!keepMagicData)
                {
                    MagicDataField.SetValue(magic, null);
                    RuntimeField.SetValue(magic, null);
                    foreach (var flag in flags.Where(f => ReferenceEquals(f.owner, magic))) flag.field.SetValue(flag.owner, false);
                    magic.magicPowersInitialized = false;
                }
                if (!keepMightData)
                {
                    MightDataField.SetValue(might, null);
                    RuntimeField.SetValue(might, null);
                    foreach (var flag in flags.Where(f => ReferenceEquals(f.owner, might))) flag.field.SetValue(flag.owner, false);
                    might.mightPowersInitialized = false;
                }
                Utils.TM_PawnTracker.ResolveComps(pawn);
                if (requestedVocation != Vocation.None)
                {
                    if (!progression.BeginNewProgression(requestedVocation))
                        throw new InvalidOperationException("Could not initialize beta vocation.");
                }
                else if (beta && targets.Count > 0)
                {
                    if (!ClassGrantTool.TryGrant(pawn, targets[0].def.defName, out var reason)) throw new InvalidOperationException(reason);
                    for (int i = 1; i < targets.Count; i++)
                    {
                        var extraCls = CustomClassProgression.FindClassByTrait(targets[i].def);
                        if (extraCls != null)
                        {
                            if (!CustomClassProgression.GrantMulticlassCustomBase(pawn, extraCls))
                                throw new InvalidOperationException("Could not add multiclass custom foundation.");
                        }
                    }
                }
                if (targets.Count > 0 && (!beta || requestedVocation != Vocation.None))
                {
                    foreach (var t in targets)
                    {
                        t.pawn = pawn;
                        pawn.story.traits.allTraits.Add(t);
                    }
                }
                Utils.TM_PawnTracker.ResolveComps(pawn);
                if (!keepMagicData && magic.ExistingMagicData == null) MagicDataField.SetValue(magic, new MagicData(magic) { MagicUserXP = 0 });
                if (!keepMightData && might.ExistingMightData == null) MightDataField.SetValue(might, new MightData(might) { MightUserXP = 0 });
                var md = magic.ExistingMagicData; var wd = might.ExistingMightData;
                if (!keepMagicData)
                {
                    // Normal legacy constructors start with 1 XP. An editor respec
                    // explicitly starts at zero before any same-domain credit is applied.
                    md.MagicUserLevel = 0; md.MagicUserXP = 0; md.MagicAbilityPoints = 0;
                    foreach (var power in md.MagicPowersStandalone.Concat(md.MagicPowersCustomStandalone))
                        power.learned = power.TMabilityDefs.Any(d => magicScrolls.Contains(d.defName));
                }
                if (!keepMightData)
                {
                    wd.MightUserLevel = 0; wd.MightUserXP = 0; wd.MightAbilityPoints = 0;
                    foreach (var power in wd.MightPowersStandalone.Concat(wd.MightPowersCustomStandalone))
                        power.learned = power.TMabilityDefs.Any(d => mightScrolls.Contains(d.defName));
                }
                if (beta && target != null && before.Credit != null)
                {
                    var role = progression.State.Vocation;
                    if ((role & before.Credit.Role & Vocation.Mage) != 0)
                    { md.MagicUserLevel = before.Credit.MagicLevel; md.MagicUserXP = before.Credit.MagicXP; md.MagicAbilityPoints = Math.Max(0, before.Credit.MagicLevel - (progression.FiniteSkills?.Spent(false) ?? 0)); }
                    if ((role & before.Credit.Role & Vocation.Warrior) != 0)
                    { wd.MightUserLevel = before.Credit.MightLevel; wd.MightUserXP = before.Credit.MightXP; wd.MightAbilityPoints = Math.Max(0, before.Credit.MightLevel - (progression.FiniteSkills?.Spent(true) ?? 0)); }
                }
                if (!keepMagicData && !keepMightData)
                    knowledge?.ReplaceForEditor(new List<SpellKnowledge>());
                if (!keepMagicData) RuntimeField.SetValue(magic, null);
                if (!keepMightData) RuntimeField.SetValue(might, null);
                if (magic.IsMagicUser)
                {
                    if (!keepMagicData)
                    {
                        if (!beta) TM_ClassState.GrantCurrentMagicStarts(magic);
                        md.initialized = true;
                        TM_ClassState.RestoreCurrentMagicRuntime(magic);
                    }
                    magic.magicPowersInitialized = true;
                    magic.magicPowersInitializedForColonist = true;
                    ColonistPowerCheckField?.SetValue(magic, true);
#pragma warning disable CS0618
                    magic.IsInitialized = true;
#pragma warning restore CS0618
                }
                else
                {
#pragma warning disable CS0618
                    magic.IsInitialized = false;
#pragma warning restore CS0618
                }
                if (might.IsMightUser)
                {
                    if (!keepMightData)
                    {
                        if (!beta) TM_ClassState.GrantCurrentMightStarts(might);
                        wd.initialized = true;
                        TM_ClassState.RestoreCurrentMightRuntime(might);
                    }
                    might.mightPowersInitialized = true;
#pragma warning disable CS0618
                    might.IsInitialized = true;
#pragma warning restore CS0618
                }
                else
                {
#pragma warning disable CS0618
                    might.IsInitialized = false;
#pragma warning restore CS0618
                }
                progression.EditorCredit = target == null && beta ? before.Credit : null;
                progression.DebugKeepClassic = !beta || target == null;
            }
            catch (Exception failure)
            {
                MagicDataField.SetValue(magic, oldMagic); MightDataField.SetValue(might, oldMight);
                RuntimeField.SetValue(magic, oldMagicRuntime); RuntimeField.SetValue(might, oldMightRuntime);
                StateField.SetValue(progression, oldState); progression.EditorCredit = oldCredit; progression.DebugKeepClassic = oldClassic;
                magic.magicPowersInitialized = magicReady; might.mightPowersInitialized = mightReady;
                magic.magicPowersInitializedForColonist = oldColonistInit;
                ColonistPowerCheckField?.SetValue(magic, oldColonistCheck);
#pragma warning disable CS0618
                magic.IsInitialized = oldMagicBaseInit; might.IsInitialized = oldMightBaseInit;
#pragma warning restore CS0618
                foreach (var flag in flags) flag.field.SetValue(flag.owner, flag.value);
                if (oldKnowledge != null) knowledge.ReplaceForEditor(oldKnowledge);
                return Refuse(pawn, before, failure.Message, out error);
            }
            // Commit: end old class jobs and effects only after the new owner exists.
            pawn.jobs?.EndCurrentJob(Verse.AI.JobCondition.InterruptForced);
            if (!keepMagicData && !keepMightData)
                progression.EndEditorClassEffects();
            var classEffects = new HashSet<HediffDef>();
            if (!keepMagicData) classEffects.Add(TorannMagicDefOf.TM_MagicUserHD);
            if (!keepMightData) classEffects.Add(TorannMagicDefOf.TM_MightUserHD);
            if (!keepMagicData && !keepMightData)
            {
                classEffects.Add(TorannMagicDefOf.TM_LightCapacitanceHD);
                classEffects.Add(TorannMagicDefOf.TM_ChiHD);
                classEffects.Add(TorannMagicDefOf.TM_PsionicHD);
                classEffects.Add(TorannMagicDefOf.TM_HateHD);
                classEffects.Add(TorannMagicDefOf.TM_BloodHD);
                classEffects.Add(TorannMagicDefOf.TM_BowTrainingHD);
                classEffects.Add(TorannMagicDefOf.TM_BladeArtHD);
                classEffects.Add(TorannMagicDefOf.TM_TechnoBitHD);
                classEffects.Add(TorannMagicDefOf.TM_PredictionHD);
                classEffects.Add(TorannMagicDefOf.TM_EnchantedBodyHD);
                classEffects.Add(TorannMagicDefOf.TM_EnchantedAuraHD);
            }
            foreach (var hediff in pawn.health.hediffSet.hediffs.Where(h => classEffects.Contains(h.def) || ((!keepMagicData && !keepMightData) && h is Hediff_ClassDiscipline)).ToList())
                pawn.health.RemoveHediff(hediff);
            if (target != null) ClassEnrollment.ConsumePotentials(pawn);
            TM_ClassGenes.SyncClassGenes(pawn);
            if (magic.IsMagicUser) Compatibility.TM_LegacyRecovery.RestoreNeed(pawn, TorannMagicDefOf.TM_MagicUserHD, TorannMagicDefOf.TM_Mana);
            if (might.IsMightUser) Compatibility.TM_LegacyRecovery.RestoreNeed(pawn, TorannMagicDefOf.TM_MightUserHD, TorannMagicDefOf.TM_Stamina);
            progression.SynchronizeHealthDisplay();
            if (!keepMagicData && !keepMightData)
                knowledge?.ReimportForEditor();
            return true;
        }

        private static bool Refuse(Pawn pawn, Snapshot before, string reason, out string error)
        {
            pawn.story.traits.allTraits.Clear(); pawn.story.traits.allTraits.AddRange(before.Traits);
            Utils.TM_PawnTracker.ResolveComps(pawn); error = reason; return false;
        }
    }

    public sealed class EditorExperience : IExposable
    {
        public Vocation Role;
        public int MagicLevel, MagicXP, MightLevel, MightXP;
        public void ExposeData()
        {
            Scribe_Values.Look(ref Role, "role"); Scribe_Values.Look(ref MagicLevel, "magicLevel");
            Scribe_Values.Look(ref MagicXP, "magicXP"); Scribe_Values.Look(ref MightLevel, "mightLevel"); Scribe_Values.Look(ref MightXP, "mightXP");
        }
    }
}
