using System;
using System.Collections.Generic;
using System.Linq;
using TorannMagic.ClassProgression;
using UnityEngine;
using Verse;

namespace TorannMagic
{
    public partial class Window_TMGrimoire
    {
        private sealed partial class PathGuide
        {
            private enum GuideSection { Path, Bestiary, Spells }
            private GuideSection section;
            private string query = "";
            private List<WikiEntry> catalog, matches;
            private WikiEntry selected;
            private Vector2 listScroll, detailScroll;

            private void SelectSection(GuideSection next)
            {
                section = next;
                query = "";
                catalog = matches = null;
                selected = null;
                listScroll = detailScroll = Vector2.zero;
            }

            private void DrawSections(Rect area)
            {
                bool showPath = ClassProgressionFeature.Enabled;
                float width = (area.width + 4f) / (showPath ? 3 : 2);
                if (showPath) Tab(GuideSection.Path, "TM_PathGuide");
                Tab(GuideSection.Bestiary, "TM_WikiBestiary");
                Tab(GuideSection.Spells, "TM_WikiSpells");

                void Tab(GuideSection value, string key)
                {
                    var button = new Rect(area.x, area.y, width - 4f, area.height);
                    if (Widgets.ButtonText(button, key.Translate()) && section != value) SelectSection(value);
                    if (section == value) Widgets.DrawBoxSolid(new Rect(button.x, button.yMax - 2f, button.width, 2f), Utils.TMIsekaiUI.HeaderGold);
                    area.x += width;
                }
            }

            private void DrawCatalog(Rect area)
            {
                string label = "TM_WikiSearch".Translate();
                float labelWidth = Text.CalcSize(label).x + 10f;
                Widgets.Label(new Rect(area.x, area.y + 5f, labelWidth, 30f), label);
                string term = Widgets.TextField(new Rect(area.x + labelWidth, area.y, area.width - labelWidth, 30f), query);
                if (catalog == null)
                {
                    var rows = section == GuideSection.Bestiary ? BestiaryWiki.Entries(grimoire.pawn) : SpellWiki.Entries(grimoire.pawn);
                    catalog = rows.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                }
                if (matches == null || query != term)
                {
                    query = term;
                    var needle = term.Trim();
                    matches = needle.Length == 0 ? catalog : catalog.Where(e =>
                        e.Title.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
                    selected = matches.FirstOrDefault();
                    listScroll = detailScroll = Vector2.zero;
                }
                area.yMin += 40f;
                if (selected == null) { Widgets.Label(area, "TM_WikiEmpty".Translate()); return; }
                var left = new Rect(area.x, area.y, Mathf.Floor(area.width * .38f), area.height);
                const float rowHeight = 40f;
                var list = new Rect(0f, 0f, left.width - 18f, matches.Count * rowHeight);
                Widgets.BeginScrollView(left, ref listScroll, list);
                try
                {
                    int first = Mathf.Max(0, Mathf.FloorToInt(listScroll.y / rowHeight));
                    int end = Mathf.Min(matches.Count, Mathf.CeilToInt((listScroll.y + left.height) / rowHeight) + 1);
                    for (int i = first; i < end; i++)
                    {
                        var row = new Rect(0f, i * rowHeight, list.width, rowHeight);
                        var entry = matches[i];
                        if (entry == selected) Widgets.DrawHighlightSelected(row);
                        Widgets.DrawHighlightIfMouseover(row);
                        Widgets.Label(row.ContractedBy(3f), entry.Title.Truncate(row.width - 6f));
                        TooltipHandler.TipRegion(row, entry.Title);
                        if (Widgets.ButtonInvisible(row)) { selected = entry; detailScroll = Vector2.zero; }
                    }
                }
                finally { Widgets.EndScrollView(); }
                var right = new Rect(left.xMax + 12f, area.y, area.xMax - left.xMax - 12f, area.height);
                float w = right.width - 18f;
                float inset = selected.Icon == null ? 0f : 50f;
                Text.Font = GameFont.Medium;
                float heading = Mathf.Max(inset, Text.CalcHeight(selected.Title, w - inset)) + 8f;
                Text.Font = GameFont.Small;
                float body = Text.CalcHeight(selected.Body, w);
                Widgets.BeginScrollView(right, ref detailScroll, new Rect(0f, 0f, w, heading + body + 8f));
                try
                {
                    if (selected.Icon != null) Widgets.ThingIcon(new Rect(0f, 0f, 46f, 46f), selected.Icon);
                    Text.Font = GameFont.Medium;
                    Widgets.Label(new Rect(inset, 0f, w - inset, heading), selected.Title);
                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(0f, heading, w, body + 4f), selected.Body);
                }
                finally { Widgets.EndScrollView(); }
            }
        }
    }
}
