using System.Collections.Generic;
using System.Linq;
using TorannMagic.ClassProgression;
using UnityEngine;
using Verse;

namespace TorannMagic
{
    public partial class Window_TMGrimoire
    {
        internal static void OpenPathGuide(Pawn pawn)
        {
            if (pawn != null && !pawn.Destroyed && ClassProgressionFeature.Enabled)
                Find.WindowStack.Add(new PathGuide(new Window_TMGrimoire(pawn)));
        }

        private sealed partial class PathGuide : Window
        {
            private readonly Window_TMGrimoire grimoire;
            private Vector2 scroll;

            internal PathGuide(Window_TMGrimoire grimoire)
            {
                this.grimoire = grimoire;
                if (!ClassProgressionFeature.Enabled) SelectSection(GuideSection.Bestiary);
                doCloseX = true;
                absorbInputAroundWindow = true;
            }

            public override Vector2 InitialSize => FitGrimoireDialog(760f,760f);

            private IEnumerable<(string text, bool heading)> Entries()
            {
                var pawn = grimoire.pawn;
                var enrolled = ClassIdentity.TryGetState(pawn, out var state);
                if (!enrolled || state.Disciplines.Count == 0)
                {
                    yield return ("TM_PathGuideStartTitle".Translate(), true);
                    yield return ("TM_PathGuideStart".Translate(), false);
                }
                if (enrolled)
                    foreach (var path in state.Disciplines)
                    {
                        yield return (ClassIdentity.DisciplineLabel(path.ClassId), true);
                        var profile = ClassIdentity.Profile(path.ClassId);
                        var last = path.ClassId switch
                        {
                            "rwom.shadow" => InitiationStage.Adept,
                            "rwom.wanderer" => InitiationStage.Master,
                            _ => InitiationStage.Ascended
                        };
                        for (var stage = InitiationStage.Foundation; stage <= last; stage++)
                        {
                            string status = stage < path.Stage ? "TM_PathGuideDone" : stage == path.Stage ? "TM_PathGuideCurrent" : "TM_PathGuideLater";
                            string row = status.Translate(("TM_ProgressionStage_" + stage).Translate());
                            var book = stage == InitiationStage.Foundation ? profile?.foundationBook : stage == InitiationStage.Adept ? profile?.adeptBook : stage == InitiationStage.Master ? profile?.masterBook : null;
                            if (book != null) row += "\n" + "TM_PathGuideBook".Translate(book.LabelCap);
                            var spells = profile?.spells?.Where(s => s?.stage == stage && s.ability != null)
                                .Select(s => s.ability.LabelCap.ToString()).Distinct().ToList();
                            if (path.ClassId == "rwom.wanderer" && stage == InitiationStage.Foundation &&
                                (path.Domain & DisciplineDomain.Might) != 0)
                            {
                                if (path.Domain == DisciplineDomain.Might) spells = new List<string>();
                                spells ??= new List<string>();
                                foreach (var ability in new[] { TorannMagicDefOf.TM_WayfarerCraft, TorannMagicDefOf.TM_FieldTraining })
                                    if (ability != null) spells.Add(ability.LabelCap);
                            }
                            if (spells?.Count > 0) row += "\n" + string.Join(", ", spells);
                            yield return (row, false);
                        }
                    }
                if (enrolled)
                {
                    yield return ("TM_PathGuideNext".Translate(), true);
                    yield return (grimoire.InitiationRequirements(), false);
                }
                if (!enrolled || state.Disciplines.Count == 0 || state.Disciplines.Any(path =>
                    path.ClassId == "rwom.wanderer" || ClassIdentity.Profile(path.ClassId)?.masterBook != null))
                {
                    yield return ("TM_PathGuideTomeTitle".Translate(), true);
                    yield return ("TM_PathGuideTomes".Translate(), false);
                }
                yield return ("TM_PathGuideOldTitle".Translate(), true);
                yield return ("TM_PathGuideOld".Translate(), false);
                yield return ("TM_WikiConversionHelp".Translate(), false);
                if (!enrolled && !ClassEnrollment.CanEnrollMage(pawn) && !ClassEnrollment.UnenrolledWarrior(pawn))
                    yield return ("TM_GrimoireClassicRequirements".Translate(), false);
            }

            public override void DoWindowContents(Rect rect)
            {
                var pawn = grimoire.pawn;
                if (pawn == null || pawn.Destroyed || (grimoire.possessionHost != null &&
                    SpiritHostActivities.GrimoireOwner(grimoire.possessionHost) != pawn)) { Close(); return; }
                try
                {
                    Text.Font = GameFont.Medium;
                    Widgets.Label(new Rect(0f, 0f, rect.width - 32f, 38f), "TM_WikiTitle".Translate() + " — " + pawn.LabelShortCap);
                    Text.Font = GameFont.Small;
                    DrawSections(new Rect(0f, 40f, rect.width, 32f));
                    var area = new Rect(0f, 80f, rect.width, rect.height - 80f);
                    if (section != GuideSection.Path) { DrawCatalog(area); return; }
                    float width = area.width - 20f;
                    var entries = Entries().ToList();
                    var heights = new List<float>(entries.Count);
                    foreach (var entry in entries)
                    {
                        Text.Font = entry.heading ? GameFont.Medium : GameFont.Small;
                        heights.Add(Text.CalcHeight(entry.text, width) + (entry.heading ? 4f : 12f));
                    }
                    Widgets.BeginScrollView(area, ref scroll, new Rect(0f, 0f, width, heights.Sum()));
                    try
                    {
                        float y = 0f;
                        for (int i = 0; i < entries.Count; i++)
                        {
                            Text.Font = entries[i].heading ? GameFont.Medium : GameFont.Small;
                            GUI.color = entries[i].heading ? Utils.TMIsekaiUI.HeaderGold : Color.white;
                            Widgets.Label(new Rect(0f, y, width, heights[i]), entries[i].text);
                            y += heights[i];
                        }
                    }
                    finally { Widgets.EndScrollView(); }
                }
                finally { Text.Font = GameFont.Small; GUI.color = Color.white; }
            }
        }
    }
}
