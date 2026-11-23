using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal struct ClassLineage
    {
        internal long Magic;
        internal long Might;
        internal bool Any => Magic > 0 || Might > 0;
        internal long Get(bool magic) => magic ? Magic : Might;

        internal void ExposeData()
        {
            Scribe_Values.Look(ref Magic, "TM_magicGeneration");
            Scribe_Values.Look(ref Might, "TM_mightGeneration");
        }
    }

    internal static class ClassLineages
    {
        internal static bool Enabled => ModsConfig.BiotechActive && ClassProgressionFeature.Enabled;
        private static ClassLineage Stored(Pawn pawn) => ClassIdentity.StoredComponent(pawn)?.Lineage ?? default;

        internal static bool Trained(Pawn pawn, bool magic)
        {
            if (ClassIdentity.TryGetState(pawn, out var state))
                return Trained(state, magic);
            return ClassEnrollment.HasChosenClass(pawn) && (magic ? TM_Calc.IsMagicUser(pawn) : TM_Calc.IsMightUser(pawn));
        }

        private static bool Trained(ClassProgressionState state, bool magic)
        {
            var side = magic ? DisciplineDomain.Magic : DisciplineDomain.Might;
            return state.Disciplines.Any(discipline => (discipline.Domain & side) != 0);
        }

        internal static long ParentGeneration(Pawn pawn, bool magic) =>
            Trained(pawn, magic) ? Math.Max(1, Stored(pawn).Get(magic)) : 0;

        internal static long DormantGeneration(Pawn pawn, bool magic) => Stored(pawn).Get(magic);

        internal static long NextGeneration(long generation) => generation == long.MaxValue ? generation : generation + 1;

        internal static (bool inherited, long generation) Roll(long father, long mother, int dormantCount,
            long dormantGeneration, Func<float, bool> chance)
        {
            long oldest = 0;
            if (father > 0 && chance(.5f)) oldest = father;
            if (mother > 0 && chance(.5f)) oldest = Math.Max(oldest, mother);
            if (oldest > 0) return (true, NextGeneration(oldest));
            return dormantCount > 0 && chance(dormantCount > 1 ? .5f : .1f)
                ? (true, dormantGeneration) : (false, 0);
        }

        internal static long Generation(Pawn pawn, bool magic)
        {
            if (!Enabled || !ClassIdentity.TryGetState(pawn, out var state)) return 0;
            return Trained(state, magic) ? Math.Max(1, Stored(pawn).Get(magic)) : 0;
        }

        internal static bool CanEdit(Pawn pawn) =>
            Prefs.DevMode && Enabled && pawn?.Destroyed == false && !pawn.Dead
            && ClassIdentity.StoredComponent(pawn) != null;

        internal static bool TrySetEditorGeneration(Pawn pawn, bool magic, long expected, long value)
        {
            if (!CanEdit(pawn) || Scribe.mode != LoadSaveMode.Inactive || value < 0) return false;
            var progression = ClassIdentity.StoredComponent(pawn);
            var lineage = progression.Lineage;
            if (lineage.Get(magic) != expected) return false;
            if (magic) lineage.Magic = value;
            else lineage.Might = value;
            progression.Lineage = lineage;
            return true;
        }

        internal static long EditorPreviewGeneration(Pawn pawn, bool magic, long proposed) =>
            Generation(pawn, magic) > 0 ? Math.Max(1, proposed) : proposed;

        private static double Bonus(long generation, double rate) => generation > 1 ? (generation - 1) * rate : 0;
        internal static double DamageBonus(long generation) => Bonus(generation, .02);
        internal static double RecoveryBonus(long generation) => Bonus(generation, .03);
        internal static double Damage(Pawn pawn, bool magic) => DamageBonus(Generation(pawn, magic));
        internal static double Recovery(Pawn pawn, bool magic) => RecoveryBonus(Generation(pawn, magic));

        internal static string Describe(Pawn pawn, bool? onlyMagic = null)
        {
            if (!Enabled) return "";
            string magic = onlyMagic == false ? "" : DescribeLine(pawn, true);
            string might = onlyMagic == true ? "" : DescribeLine(pawn, false);
            return magic.Length == 0 ? might : might.Length == 0 ? magic : magic + "\n" + might;
        }

        private static string DescribeLine(Pawn pawn, bool magic)
        {
            var generation = Generation(pawn, magic);
            if (generation == 0)
            {
                generation = Stored(pawn).Get(magic);
                return generation == 0 ? "" : "TM_LineageDormant".Translate(
                    (magic ? "TM_LineageMagic" : "TM_LineageMight").Translate(), generation.ToString());
            }
            return "TM_LineageActive".Translate((magic ? "TM_LineageMagic" : "TM_LineageMight").Translate(),
                generation.ToString(), DamageBonus(generation).ToString("P0"), RecoveryBonus(generation).ToString("P0"));
        }
    }

    // Vanilla transports this exact gene list from the genetic parents through
    // pregnancy/labor or IVF to birth. Keep the snapshot with the same list.
    internal static class ClassLineageInheritance
    {
        private sealed class Receipt { internal ClassLineage Value; }
        private static readonly ConditionalWeakTable<List<GeneDef>, Receipt> receipts = new();

        internal static ClassLineage Read(List<GeneDef> genes)
            => TryRead(genes, out var value) ? value : default;

        internal static bool TryRead(List<GeneDef> genes, out ClassLineage value)
        {
            value = default;
            if (genes == null || !receipts.TryGetValue(genes, out var receipt)) return false;
            value = receipt.Value;
            return true;
        }

        internal static void Record(List<GeneDef> genes, ClassLineage value)
        {
            if (genes != null) receipts.GetOrCreateValue(genes).Value = value;
        }

        internal static ClassLineage Restore(List<GeneDef> genes, Pawn father, Pawn mother)
        {
            if (TryRead(genes, out var value) || genes == null || !ClassLineages.Enabled) return value;
            value = TM_ClassGenes.LineageForExistingGenes(father, mother, genes);
            Record(genes, value);
            return value;
        }

        // The GeneSet factory copies the list. A birth with no list can also
        // generate one directly. Capture just the native call at each site.
        internal sealed class Capture
        {
            internal ClassLineage Value;
            internal bool Observed;
            internal readonly Capture Previous;
            internal Capture(Capture previous) => Previous = previous;
        }
        [ThreadStatic] private static Capture capture;
        internal static Capture Begin() => capture = new Capture(capture);
        internal static void End(Capture scope) => capture = scope.Previous;
        internal static void Observe(List<GeneDef> genes)
        {
            if (capture == null || capture.Observed) return;
            capture.Observed = true;
            capture.Value = Read(genes);
        }

        internal static void ApplyBirth(Pawn baby, ClassLineage value)
        {
            if (!value.Any || baby == null || ClassIdentity.StoredComponent(baby) is not CompClassProgression comp) return;
            comp.Lineage = value;
        }
    }

    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.GetInheritedGeneSet),
        new[] { typeof(Pawn), typeof(Pawn), typeof(bool) }, new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
    internal static class ClassLineageGeneSetFactory
    {
        static bool Prepare() => ModsConfig.BiotechActive;
        static void Prefix(out ClassLineageInheritance.Capture __state) => __state = ClassLineageInheritance.Begin();
        static void Postfix(GeneSet __result, ClassLineageInheritance.Capture __state)
        {
            if (__state.Observed) ClassLineageInheritance.Record(__result?.GenesListForReading, __state.Value);
        }
        static void Finalizer(ClassLineageInheritance.Capture __state) => ClassLineageInheritance.End(__state);
    }

    [HarmonyPatch(typeof(GeneSet), nameof(GeneSet.ExposeData))]
    internal static class ClassLineageGeneSetSave
    {
        static bool Prepare() => ModsConfig.BiotechActive;
        static void Postfix(GeneSet __instance)
        {
            var genes = __instance.GenesListForReading;
            bool recorded = ClassLineageInheritance.TryRead(genes, out var value);
            if (Scribe.mode == LoadSaveMode.Saving && !recorded) return;
            Scribe_Values.Look(ref recorded, "TM_lineageRecorded");
            value.ExposeData();
            // Version 1.7.2.39 saved nonzero generations without the marker.
            if (Scribe.mode == LoadSaveMode.LoadingVars && (recorded || value.Any))
                ClassLineageInheritance.Record(genes, value);
        }
    }

    [HarmonyPatch(typeof(GeneSet), nameof(GeneSet.Copy))]
    internal static class ClassLineageGeneSetCopy
    {
        static bool Prepare() => ModsConfig.BiotechActive;
        static void Postfix(GeneSet __instance, GeneSet __result)
        {
            if (ClassLineageInheritance.TryRead(__instance.GenesListForReading, out var value))
                ClassLineageInheritance.Record(__result?.GenesListForReading, value);
        }
    }

    [HarmonyPatch(typeof(HediffWithParents), nameof(HediffWithParents.ExposeData))]
    internal static class ClassLineageOldPregnancy
    {
        static bool Prepare() => ModsConfig.BiotechActive;
        static void Postfix(HediffWithParents __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                ClassLineageInheritance.Restore(__instance.geneSet?.GenesListForReading,
                    __instance.Father, __instance.Mother ?? __instance.pawn);
        }
    }

    [HarmonyPatch(typeof(HumanEmbryo), nameof(HumanEmbryo.ExposeData))]
    internal static class ClassLineageOldEmbryo
    {
        static bool Prepare() => ModsConfig.BiotechActive;
        static void Postfix(HumanEmbryo __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                ClassLineageInheritance.Restore(__instance.GeneSet?.GenesListForReading, __instance.Father, __instance.Mother);
        }
    }

    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
    internal static class ClassLineageBirth
    {
        static bool Prepare() => ModsConfig.BiotechActive;
        static void Prefix(out ClassLineageInheritance.Capture __state) => __state = ClassLineageInheritance.Begin();
        static void Postfix(Thing __result, List<GeneDef> genes, Pawn father, Pawn geneticMother, ClassLineageInheritance.Capture __state)
            => ClassLineageInheritance.ApplyBirth(__result is Corpse corpse ? corpse.InnerPawn : __result as Pawn,
                genes == null ? __state.Value : ClassLineageInheritance.Restore(genes, father, geneticMother));
        static void Finalizer(ClassLineageInheritance.Capture __state) => ClassLineageInheritance.End(__state);
    }
}
