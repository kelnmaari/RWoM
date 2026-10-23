#if RW17
using System;
using System.Globalization;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.Reforge
{
    internal static class FireMageGrimoire
    {
        static readonly Color Muted = new Color(.65f, .65f, .70f);
        internal static void Draw(Rect bounds, Pawn p, ref Vector2 scroll)
        {
            var view = FireMageGameplayView.Read(p);
            float width = bounds.width - 20f;
            Rect content = new Rect(0f, 0f, width, Math.Max(bounds.height, 870f + 126f * view.Lines.Count));
            Widgets.BeginScrollView(bounds, ref scroll, content);
            Text.Font = GameFont.Medium;
            Label(new Rect(0f, 0f, width, 32f), "Grimoire", Utils.TMIsekaiUI.HeaderGold);
            Text.Font = GameFont.Small;
            Label(new Rect(0f, 34f, width, 48f), p.LabelShortCap + " — " + view.Status, Utils.TMIsekaiUI.LabelGold);
            Text.Font = GameFont.Tiny;
            Label(new Rect(0f, 86f, width, 44f), FireMageGameplayView.Scope, Muted);
            float y = 136f;
            Rect summary = new Rect(0f, y, width, 114f); Utils.TMIsekaiUI.Panel(summary);
            Text.Font = GameFont.Small;
            Label(new Rect(12f, y + 8f, width - 24f, 22f), "Family level " + view.Level + "   ·   Unspent points " + view.Points + "   ·   Tree " + view.Spent + "/39", Utils.TMIsekaiUI.LabelGold);
            Text.Font = GameFont.Tiny;
            Label(new Rect(12f, y + 36f, width - 24f, 18f), "XP " + XP(view.RemainderUnits) + " / " + XP(view.NextLevelUnits) + "   ·   " + view.ResourceText, Color.white);
            Label(new Rect(12f, y + 58f, width - 24f, 44f), view.ProgressionText, Muted);
            y += 126f;
            Label(new Rect(0f, y, width, 40f), view.CrownText, Muted); y += 44f;
            DrawAssessments(p,width,ref y,view.Active);
            foreach (var line in view.Lines)
            {
                Rect card = new Rect(0f, y, width, 116f); Utils.TMIsekaiUI.Panel(card);
                Text.Font = GameFont.Small;
                Label(new Rect(12f, y + 8f, width - 180f, 22f), line.Label + "   " + line.Rank + "/" + line.Maximum
                    + (line.Innate ? "   ·   innate core available" : ""), Utils.TMIsekaiUI.LabelGold);
                Rect action = new Rect(width - 150f, y + 8f, 138f, 26f);
                bool canBuy = view.Active && line.CanPurchase;
                GUI.color = canBuy ? Color.white : Muted;
                if (Widgets.ButtonText(action, line.Rank >= line.Maximum ? "Mastered" : "Upgrade · 1 point") && canBuy)
                {
                    // The ledger rechecks current ownership, prerequisites and points. This snapshot never writes ranks.
                    if (!FireMageGameplay.Purchase(p, line.Id))
                        Messages.Message("This upgrade is no longer available. Reopen the current tree and check its requirements.", RimWorld.MessageTypeDefOf.RejectInput, false);
                }
                GUI.color = Color.white; Text.Font = GameFont.Tiny;
                Label(new Rect(12f, y + 40f, width - 24f, 40f), line.Description, Color.white);
                Label(new Rect(12f, y + 82f, width - 24f, 24f), canBuy ? "Available: spend one earned family point." : !view.Active ? view.Status : line.PurchaseReason, Muted);
                y += 126f;
            }
            Widgets.EndScrollView(); Text.Font = GameFont.Small;
        }
        static string XP(long units) => (units / 1000m).ToString("0.###", CultureInfo.InvariantCulture);
        static void DrawAssessments(Pawn p,float width,ref float y,bool active)
        {
            if(FireMageNpc.EnemyOnly(p))
            {
                Text.Font=GameFont.Tiny;
                Label(new Rect(0,y,width,56),"This prepaid career awaits explicit player transfer. A conscious, undrafted free colonist and a map without active hostile threats are required. Transfer preserves mana, cooldowns and earned XP.",Muted);y+=60;
                bool ready=active && FireMageNpc.CanTransfer(p);GUI.color=ready?Color.white:Muted;
                if(Widgets.ButtonText(new Rect(0,y,230,28),"Authorize player transfer") && ready && !FireMageNpc.Transfer(p))AssessmentFailed();
                GUI.color=Color.white;y+=40;return;
            }
            var attempt=FireMageAssessment.View(p);
            Text.Font=GameFont.Small;
            Label(new Rect(0,y,width,24),"Practical assessments",Utils.TMIsekaiUI.LabelGold);y+=28;
            Text.Font=GameFont.Tiny;
            Label(new Rect(0,y,width,36),"Collect real Silver and personally work at a selected safe cell. Paid attempts have no refund. Interrupted work resumes the same attempt.",Muted);y+=40;
            if(attempt?.Active==true)
            {
                Label(new Rect(0,y,width,40),attempt.Title+" · "+attempt.Status+" · Silver "+attempt.Collected+"/"+attempt.Silver
                    +" · work "+attempt.Worked+"/"+attempt.RequiredWork+" ticks",Color.white);y+=42;
                Label(new Rect(0,y,width,52),attempt.PracticalSteps+" Allies "+attempt.Allies+"; routes "+attempt.Routes+"; support ticks "+attempt.SupportTicks+".",Muted);y+=56;
                if(Widgets.ButtonText(new Rect(0,y,138,26),"Resume") && active && !FireMageAssessment.Resume(p))AssessmentFailed();
                if(Widgets.ButtonText(new Rect(148,y,138,26),"Abandon"))
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("Abandon this assessment? Paid Silver is not refunded; unpaid goods remain in native inventory.",()=>FireMageAssessment.Abandon(p)));
                y+=34;return;
            }
            for(int kind=1;kind<=3;kind++)
            {
                var d=FireMageAssessmentDescriptor.For(kind);int selected=kind;
                Label(new Rect(0,y,width-150,24),d.Title+" · "+d.Silver+" Silver · "+d.Work+" work ticks",Color.white);
                bool can=active && FireMageAssessment.CanStart(p,kind);
                GUI.color=can?Color.white:Muted;
                if(Widgets.ButtonText(new Rect(width-138,y,138,26),"Choose work cell") && can)
                    Find.Targeter.BeginTargeting(new TargetingParameters{canTargetLocations=true},t=>
                    {if(!FireMageAssessment.Begin(p,selected,t.Cell))AssessmentFailed();},caster:p);
                GUI.color=Color.white;y+=30;
                Label(new Rect(0,y,width,64),d.PracticalSteps,Muted);y+=70;
            }
        }
        static void AssessmentFailed()=>Messages.Message("The assessment cannot start or resume here. Check safe work space, reachable Silver, current ownership and prerequisites.",RimWorld.MessageTypeDefOf.RejectInput,false);
        static void Label(Rect rect, string text, Color color)
        {
            Color before = GUI.color; GUI.color = color; Widgets.Label(rect, text ?? ""); GUI.color = before;
            if(!string.IsNullOrEmpty(text))TooltipHandler.TipRegion(rect,text);
        }
    }
}
#endif
