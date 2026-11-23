using System.Collections.Generic;
using System.Linq;
using RimWorld;
using TorannMagic.ClassProgression;
using UnityEngine;
using Verse;

namespace TorannMagic
{
    public partial class Window_TMGrimoire
    {
        private const float SpiritWorkHeaderHeight = 36f;
        private bool spiritWorkExpanded;
        private ILookup<int, SkillDef> penalizedWorkSkills;
        private bool HasMagicPage => magic != null && (magic.IsMagicUser || SpiritProgression.HasGrimoire(pawn));
        private float SpiritWorkHeight(float width)
        {
            if (!SpiritProgression.HasGrimoire(pawn)) return 0f;
            if (!spiritWorkExpanded) return SpiritWorkHeaderHeight;
            Text.Font = GameFont.Tiny;
            float h = SpiritWorkHeaderHeight + 8f + Text.CalcHeight("TM_SpiritWorkRules".Translate(), width - 24f);
            for (int i = 0; i < SpiritProgression.WorkGroupCount; i++)
                h += Text.CalcHeight(SpiritWorkDetail(i), width - 28f) + 58f;
            Text.Font = GameFont.Small;
            return h;
        }
        private float DrawSpiritWork(Rect view, float y)
        {
            if (!SpiritProgression.HasGrimoire(pawn)) return y;
            Text.Font = GameFont.Small;
            bool expanded = spiritWorkExpanded;
            if (Widgets.ButtonText(new Rect(0, y, view.width, 30), "TM_SpiritWorkTitle".Translate() + (expanded ? " ▾" : " ▸")))
                ToggleSpiritWork();
            y += SpiritWorkHeaderHeight;
            // This event's scroll view was measured before the button was drawn.
            if (!expanded) return y;
            Text.Font = GameFont.Tiny;
            var summary = "TM_SpiritWorkRules".Translate();
            float summaryHeight = Text.CalcHeight(summary, view.width - 24f);
            DrawSpiritWorkText(new Rect(12, y, view.width - 24f, summaryHeight), summary);
            y += summaryHeight + 8;
            for (int i = 0; i < SpiritProgression.WorkGroupCount; i++)
            {
                int rank = SpiritProgression.Rank(pawn, i);
                Text.Font = GameFont.Tiny;
                string desc = SpiritWorkDetail(i);
                float height = Text.CalcHeight(desc, view.width - 28f) + 50f;
                Utils.TMIsekaiUI.Panel(new Rect(0, y, view.width, height));
                Text.Font = GameFont.Small;
                Label(new Rect(12, y + 8, view.width - 130, 26), ("TM_SpiritWork" + i).Translate() + " " + rank + "/3", TextAnchor.MiddleLeft, Utils.TMIsekaiUI.LabelGold);
                bool previous = GUI.enabled;
                GUI.enabled = previous && rank < 3 && magic.MagicData.MagicAbilityPoints > 0;
                if (Widgets.ButtonText(new Rect(view.width - 104, y + 8, 92, 26), "+1 (1 " + "TM_SpiritPoint".Translate() + ")") && SpiritProgression.Buy(pawn, i))
                    viewHeightKey = long.MinValue;
                GUI.enabled = previous;
                Text.Font = GameFont.Tiny;
                DrawSpiritWorkText(new Rect(12, y + 42, view.width - 28, height - 46), desc);
                y += height + 8;
            }
            Text.Font = GameFont.Small;
            return y;
        }

        private void ToggleSpiritWork() => spiritWorkExpanded = !spiritWorkExpanded;

        private static void DrawSpiritWorkText(Rect rect, string text)
        {
            Color previousColor = GUI.color;
            GUI.color = TextGray;
            Widgets.Label(rect, text);
            GUI.color = previousColor;
        }

        private string SpiritWorkDetail(int group)
        {
            int rank = SpiritProgression.Rank(pawn, group);
            if (group == 0)
                return "TM_SpiritWorkLogisticsDetail".Translate(50 + rank * 50 / 3, (int)System.Math.Round(SpiritProgression.CostPerTick(rank) * 60000));
            int penalty = -SpiritProgression.Penalty(rank);
            string detail = group switch
            {
                <= 3 => "TM_SpiritWorkEnergyDetail".Translate(penalty, (int)System.Math.Round(SpiritProgression.CostPerTick(rank) * 60000)),
                >= 10 and <= 13 => "TM_SpiritWorkSpeedDetail".Translate(100 + rank * 10),
                14 => "TM_SpiritWorkOtherDetail".Translate(penalty, 50 + rank * 50 / 3),
                _ => "TM_SpiritWorkSkillDetail".Translate(penalty)
            };
            if (pawn.skills == null) return detail;
            penalizedWorkSkills ??= DefDatabase<WorkTypeDef>.AllDefsListForReading
                .Where(type => !SpiritProgression.WasAvailable(type.defName) && type.relevantSkills != null)
                .SelectMany(type => type.relevantSkills.Select(skill => (Group: SpiritProgression.WorkBranch(type), Skill: skill)))
                .Distinct()
                .ToLookup(entry => entry.Group, entry => entry.Skill);
            List<string> levels = null;
            foreach (var skill in penalizedWorkSkills[group])
            {
                var stat = pawn.skills.GetSkill(skill);
                if (stat == null || stat.TotallyDisabled) continue;
                int level = stat.Level;
                int effective = SpiritProgression.EffectiveLevel(level, false, rank);
                (levels ??= new List<string>()).Add($"{skill.LabelCap} {level} → {effective}");
            }
            return levels == null ? detail : detail + "\n" + "TM_SpiritWorkEffectiveSkills".Translate(string.Join(", ", levels));
        }
    }
}
