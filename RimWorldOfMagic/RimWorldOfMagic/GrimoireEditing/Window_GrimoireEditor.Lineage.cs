using System.Globalization;
using TorannMagic.ClassProgression;
using UnityEngine;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    public sealed partial class Window_GrimoireEditor
    {
        private bool showLineage;
        private Vector2 lineageScroll;
        private long originalMagicGeneration, originalMightGeneration;
        private string magicGenerationInput, mightGenerationInput;

        private void OpenLineage()
        {
            originalMagicGeneration = ClassLineages.DormantGeneration(pawn, true);
            originalMightGeneration = ClassLineages.DormantGeneration(pawn, false);
            magicGenerationInput = originalMagicGeneration.ToString(CultureInfo.CurrentCulture);
            mightGenerationInput = originalMightGeneration.ToString(CultureInfo.CurrentCulture);
            lineageScroll = Vector2.zero;
            showLineage = true;
            status = "";
        }

        private void DrawLineage(Rect rect)
        {
            Gold(new Rect(rect.x, rect.y, rect.width * .59f, 28), "TM_EditorLineage".Translate());
            if (Widgets.ButtonText(new Rect(rect.x + rect.width * .6f, rect.y, rect.width * .4f, 28),
                "TM_EditorLineageBack".Translate()))
            {
                showLineage = false;
                status = "";
                return;
            }

            var viewport = new Rect(rect.x, rect.y + 34, rect.width, rect.height - 34);
            float width = viewport.width - 18f;
            float hintHeight = Text.CalcHeight("TM_EditorLineageHint".Translate(), width) + 10f;
            float magicHeight = LineageRowHeight(width, true, magicGenerationInput);
            float mightHeight = LineageRowHeight(width, false, mightGenerationInput);
            var view = new Rect(0, 0, width, hintHeight + magicHeight + 12f + mightHeight);
            Widgets.BeginScrollView(viewport, ref lineageScroll, view);
            try
            {
                Widgets.Label(new Rect(0, 0, width, hintHeight), "TM_EditorLineageHint".Translate());
                DrawLineageRow(new Rect(0, hintHeight, width, magicHeight), true,
                    ref originalMagicGeneration, ref magicGenerationInput);
                DrawLineageRow(new Rect(0, hintHeight + magicHeight + 12f, width, mightHeight), false,
                    ref originalMightGeneration, ref mightGenerationInput);
            }
            finally { Widgets.EndScrollView(); }
        }

        private float LineageRowHeight(float width, bool magic, string input) =>
            104f + Text.CalcHeight(LineagePreview(magic, input), width);

        private static bool ParseGeneration(string input, out long generation) =>
            long.TryParse(input, NumberStyles.None, CultureInfo.CurrentCulture, out generation);

        private string LineagePreview(bool magic, string input)
        {
            if (!ParseGeneration(input, out var value)) return "TM_EditorLineageInvalid".Translate();
            var generation = ClassLineages.EditorPreviewGeneration(pawn, magic, value);
            if (generation == 0) return "TM_EditorLineageNone".Translate();
            bool active = ClassLineages.Generation(pawn, magic) > 0;
            return (active ? "TM_EditorLineageActivePreview" : "TM_EditorLineageDormantPreview").Translate(
                generation.ToString(CultureInfo.CurrentCulture),
                ClassLineages.DamageBonus(generation).ToString("P0"),
                ClassLineages.RecoveryBonus(generation).ToString("P0"));
        }

        private void DrawLineageRow(Rect rect, bool magic, ref long original, ref string input)
        {
            var label = (magic ? "TM_EditorLineageMagic" : "TM_EditorLineageMight").Translate();
            Gold(new Rect(rect.x, rect.y, rect.width, 24), label);
            input = Widgets.TextField(new Rect(rect.x, rect.y + 26, rect.width, 28), input);
            Widgets.Label(new Rect(rect.x, rect.y + 58, rect.width, rect.height - 96),
                LineagePreview(magic, input));
            float half = (rect.width - 8) / 2;
            var clear = new Rect(rect.x, rect.yMax - 30, half, 28);
            var apply = new Rect(clear.xMax + 8, clear.y, half, 28);
            if (Widgets.ButtonText(clear, "TM_EditorLineageClear".Translate())) input = "0";
            if (!Widgets.ButtonText(apply, "TM_EditorApply".Translate())) return;

            if (!ParseGeneration(input, out var generation))
                status = "TM_EditorLineageInvalid".Translate();
            else if (!ClassLineages.TrySetEditorGeneration(pawn, magic, original, generation))
                status = "TM_EditorStale".Translate();
            else
            {
                original = generation;
                status = "TM_EditorApplied".Translate();
            }
        }
    }
}
