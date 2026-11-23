using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.ClassProgression
{
    public readonly struct SpiritPersonaSkill
    {
        public int BaseLevel { get; }
        public int WorkLevel { get; }
        public int Penalty { get; }
        public bool IsHunting { get; }
        internal int Group { get; }

        internal SpiritPersonaSkill(int baseLevel, int workLevel, int penalty, int group)
        {
            BaseLevel = baseLevel;
            WorkLevel = workLevel;
            Penalty = penalty;
            Group = group;
            IsHunting = group == 7;
        }

        public string Annotation => IsHunting ? "TM_SpiritPersonaHunt".Translate(WorkLevel).ToString() : $"{BaseLevel} − {Penalty}";
        public string CompactAnnotation => IsHunting ? $"*{WorkLevel}" : $"−{Penalty}";
        public string Explanation => "TM_SpiritPersonaSkillTip".Translate(
            $"TM_SpiritWork{Group}".Translate(), BaseLevel, Penalty, WorkLevel).ToString();
    }

    public static class SpiritPersonaSkills
    {
        // Optional UI adapters can draw the original row to measure other mods' changes.
        [ThreadStatic] public static bool SuppressPresentation;

        public static bool TryGet(SkillRecord skill, out SpiritPersonaSkill display)
        {
            display = default;
            if (SuppressPresentation || skill == null || !SpiritRebirthFormPolicy.IsSpawnedEthereal(skill.Pawn) || skill.TotallyDisabled)
                return false;

            // These rows summarize their primary work. Shooting also represents combat,
            // so its work penalty is shown alongside the normal combat level.
            int group = skill.def.defName switch
            {
                "Plants" => 1, "Mining" => 2, "Construction" => 3, "Medicine" => 4,
                "Animals" => 5, "Cooking" => 6, "Shooting" => 7, "Crafting" => 8, "Artistic" => 9,
                _ => -1
            };
            if (group < 0) return false;
            int rank = SpiritProgression.Rank(skill.Pawn, group);
            int penalty = SpiritProgression.Penalty(rank);
            if (penalty == 0) return false;

            int baseLevel = skill.GetLevel();
            display = new SpiritPersonaSkill(baseLevel, SpiritProgression.EffectiveLevel(baseLevel, false, rank), penalty, group);
            return true;
        }

        public static int DisplayedLevel(SkillRecord skill, bool includeAptitudes)
            => TryGet(skill, out var display) && !display.IsHunting ? display.WorkLevel : skill.GetLevel(includeAptitudes);

        // Replace the level read in the row renderer only. XP, hover-card stats
        // and other consumers keep their usual SkillRecord reads.
        public static IEnumerable<CodeInstruction> UseDisplayedLevel(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(SkillRecord), nameof(SkillRecord.GetLevel));
            var replacement = AccessTools.Method(typeof(SpiritPersonaSkills), nameof(DisplayedLevel));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        public static float AnnotationWidth(SpiritPersonaSkill display, float available, out string annotation)
        {
            const float padding = 6f;
            var font = Text.Font;
            Text.Font = GameFont.Tiny;
            annotation = display.Annotation;
            float width = Mathf.Ceil(Text.CalcSize(annotation).x) + padding;
            if (width > available)
            {
                annotation = display.CompactAnnotation;
                width = Mathf.Ceil(Text.CalcSize(annotation).x) + padding;
            }
            Text.Font = font;
            return width <= available ? width : 0f;
        }

        public static void DrawAnnotation(Rect rect, string annotation)
        {
            var font = Text.Font;
            var anchor = Text.Anchor;
            var wrap = Text.WordWrap;
            var color = GUI.color;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.WordWrap = false;
            GUI.color *= new Color(0.89f, 0.73f, 0.62f);
            Widgets.Label(rect, annotation);
            GUI.color = color;
            Text.WordWrap = wrap;
            Text.Anchor = anchor;
            Text.Font = font;
        }
    }

    [HarmonyPatch(typeof(SkillUI), nameof(SkillUI.DrawSkill),
        new[] { typeof(SkillRecord), typeof(Rect), typeof(SkillUI.SkillDrawMode), typeof(string) })]
    internal static class SpiritPersonaVanillaRow
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => SpiritPersonaSkills.UseDisplayedLevel(instructions);

        static void Prefix(SkillRecord skill, ref Rect holdingRect, ref string tooltipPrefix,
            float ___levelLabelWidth, out (Rect Rect, string Text) __state)
        {
            __state = default;
            if (!SpiritPersonaSkills.TryGet(skill, out var display)) return;

            tooltipPrefix = tooltipPrefix.NullOrEmpty() ? display.Explanation : tooltipPrefix + "\n\n" + display.Explanation;
            float width = SpiritPersonaSkills.AnnotationWidth(display, holdingRect.width - ___levelLabelWidth - 64f, out var annotation);
            if (width <= 0f) return;
            holdingRect.width -= width;
            __state = (new Rect(holdingRect.xMax, holdingRect.y, width, holdingRect.height), annotation);
        }

        static void Postfix(SkillRecord skill, (Rect Rect, string Text) __state)
        {
            if (__state.Text == null) return;
            SpiritPersonaSkills.DrawAnnotation(__state.Rect, __state.Text);
            if (Mouse.IsOver(__state.Rect) && SpiritPersonaSkills.TryGet(skill, out var display))
                TooltipHandler.TipRegion(__state.Rect, new TipSignal(display.Explanation, skill.def.shortHash ^ 0x7558));
        }
    }
}
