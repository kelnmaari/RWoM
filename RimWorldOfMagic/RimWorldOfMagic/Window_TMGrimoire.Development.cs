using TorannMagic.ClassProgression;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic
{
    public partial class Window_TMGrimoire
    {
        private sealed class ClassEffectsWindow : Window
        {
            private readonly string details;
            private Vector2 scroll;
            public ClassEffectsWindow(Pawn owner)
            {
                doCloseX = true;
                absorbInputAroundWindow = true;
                details = string.Join("\n\n",DisciplineTraitEffects.DisplaySources(owner).Select(t=>t.TipString(owner)));
                if (details.Length==0) details="TM_ClassEffectsEmpty".Translate();
            }
            public override Vector2 InitialSize => FitGrimoireDialog(640f,620f);
            public override void DoWindowContents(Rect rect)
            {
                Text.Font=GameFont.Medium;
                Widgets.Label(new Rect(0,0,rect.width-40,38),"TM_ClassEffectsTitle".Translate());
                Text.Font=GameFont.Small;
                rect.yMin+=45;
                var view=new Rect(0,0,rect.width-20,Text.CalcHeight(details,rect.width-20)+10);
                Widgets.BeginScrollView(rect,ref scroll,view);
                try { Widgets.Label(view,details); }
                finally { Widgets.EndScrollView(); }
            }
        }

        private sealed class DevelopmentWindow : Window
        {
            private readonly Pawn owner;
            private Vector2 scroll;
            public DevelopmentWindow(Pawn owner)
            {
                this.owner = owner;
                doCloseX = true;
                closeOnClickedOutside = true;
                absorbInputAroundWindow = true;
            }
            public override Vector2 InitialSize => FitGrimoireDialog(680f,550f);
            public override void DoWindowContents(Rect rect)
            {
                string title = "TM_InfiniteTitle".Translate() + " — " + owner.LabelShortCap;
                Text.Font = GameFont.Medium;
                float titleHeight = Text.CalcHeight(title, rect.width - 30f);
                Widgets.Label(new Rect(0, 0, rect.width - 30f, titleHeight), title);
                Text.Font = GameFont.Small;

                rect.yMin += titleHeight + 12f;
                float width = rect.width - 20f;
                var account = InfiniteProgression.Inspect(owner);
                bool compatible = account != null && ClassIdentity.TryGetState(owner, out var career) && account.Vocation == career.Vocation;
                string summary = account == null ? "TM_InfiniteRequirements".Translate().ToString()
                    : "TM_InfiniteBalance".Translate(account.Level.ToString("N0"), account.Experience.ToString("N0"),
                        account.NextCost.ToString("N0"), account.AvailablePoints.ToString("N0")).ToString();
                string archived = account != null && !compatible ? "TM_InfiniteArchived".Translate().ToString() : "";
                string countdown = account?.RespecDueTick >= 0 ? "TM_InfiniteRespecTime".Translate(
                    ((int)System.Math.Max(0, account.RespecDueTick - Find.TickManager.TicksGame)).ToStringTicksToPeriod()).ToString() : "";
                float labelWidth = (width - 54f) * .45f;
                float valueWidth = width - 54f - labelWidth - 10f;
                var rows = account == null ? null : InfiniteProgression.Attributes(account.Vocation).Select(attribute =>
                {
                    long rank = account.Points(attribute);
                    string label = ("TM_Infinite_" + attribute).Translate();
                    string current = InfiniteProgression.Bonus(attribute, rank).ToString("P3");
                    string next = InfiniteProgression.Bonus(attribute, rank == long.MaxValue ? rank : rank + 1).ToString("P3");
                    string values = rank.ToString("N0") + "   " + current + " → " + next;
                    float height = Mathf.Max(32f, Text.CalcHeight(label, labelWidth), Text.CalcHeight(values, valueWidth));
                    return (attribute, rank, label, values, height);
                }).ToArray();
                bool canRespec = account != null && InfiniteProgression.CanStartRespec(owner);
                float summaryHeight = Text.CalcHeight(summary, width) + 16f;
                float archivedHeight = archived.Length == 0 ? 0f : Text.CalcHeight(archived, width) + 8f;
                float countdownHeight = countdown.Length == 0 ? 0f : Text.CalcHeight(countdown, width) + 8f;
                float height = summaryHeight + archivedHeight + countdownHeight + (rows?.Sum(row => row.height + 12f) ?? 0f);
                if (canRespec || countdown.Length != 0) height += 36f;

                Widgets.BeginScrollView(rect, ref scroll, new Rect(0, 0, width, height));
                try
                {
                    Widgets.Label(new Rect(0, 0, width, summaryHeight), summary);
                    if (rows == null) return;
                    float y = summaryHeight;
                    if (archivedHeight > 0f)
                    {
                        Widgets.Label(new Rect(0, y, width, archivedHeight), archived);
                        y += archivedHeight;
                    }
                    foreach (var row in rows)
                    {
                        Widgets.Label(new Rect(0, y, labelWidth, row.height), row.label);
                        Widgets.Label(new Rect(labelWidth + 10f, y, valueWidth, row.height), row.values);
                        TooltipHandler.TipRegion(new Rect(0, y, width - 54f, row.height), ("TM_InfiniteTip_" + row.attribute).Translate().ToString());
                        if (account.AvailablePoints > 0 && compatible && Widgets.ButtonText(new Rect(width - 48f, y, 48f, 32f), "+"))
                            ProgressionCommands.BuyAttribute(owner, row.attribute, row.rank);
                        y += row.height + 12f;
                    }
                    if (countdownHeight > 0f)
                    {
                        Widgets.Label(new Rect(0, y, width, countdownHeight), countdown);
                        if (Widgets.ButtonText(new Rect(0, y + countdownHeight, width, 32f), "TM_InfiniteRespecCancel".Translate()))
                            ProgressionCommands.CancelRespec(owner, account.RespecDueTick);
                    }
                    else if (canRespec && Widgets.ButtonText(new Rect(0, y, width, 32f), "TM_InfiniteRespec".Translate()))
                        ProgressionCommands.RequestRespec(owner);
                }
                finally { Widgets.EndScrollView(); }
            }
        }
    }
}
