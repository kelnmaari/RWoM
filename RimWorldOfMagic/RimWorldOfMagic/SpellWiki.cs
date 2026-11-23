using System;
using System.Collections.Generic;
using System.Linq;
using AbilityUser;
using RimWorld;
using TorannMagic.ClassProgression;
using TorannMagic.SpellItems;
using Verse;

namespace TorannMagic
{
    internal static class SpellWiki
    {
        private sealed class Article
        {
            public readonly List<string> Routes = new List<string>();
            public ThingDef Icon;
            public bool HasLearningRoute;
            public bool HasDiscipline;
            public bool HasClassicClass;
            public void Learning(string key, string detail = null)
            {
                HasLearningRoute = true;
                Add(key, detail);
            }
            public void Add(string key, string detail = null)
            {
                string label = ("TM_SpellWiki" + key).Translate();
                string line = detail == null ? label : label + " — " + detail;
                if (!Routes.Contains(line)) Routes.Add(line);
            }
        }

        internal static IEnumerable<WikiEntry> Entries(Pawn pawn)
        {
            // An independent power table keeps wiki browsing from initializing or repairing a pawn's save.
            var content = TorannMagicDefOf.TM_Firebolt?.modContentPack;
            if (content == null) yield break;
            var data = new MagicData();
            var articles = new Dictionary<TMAbilityDef, Article>();
            var roots = new Dictionary<TMAbilityDef, TMAbilityDef>();
            foreach (var power in data.AllMagicPowers)
            {
                if (!(power?.GetAbilityDef(0) is TMAbilityDef root) || root.modContentPack != content) continue;
                foreach (var rank in power.TMabilityDefs.OfType<TMAbilityDef>())
                    if (rank.modContentPack == content && !roots.ContainsKey(rank)) roots.Add(rank, root);
                if (!articles.ContainsKey(root)) articles.Add(root, new Article());
            }

            Article For(TMAbilityDef ability)
            {
                if (roots.TryGetValue(ability, out var root)) ability = root;
                if (!articles.TryGetValue(ability, out var article))
                    articles.Add(ability, article = new Article());
                return article;
            }

            var enrolled = ClassIdentity.TryGetState(pawn, out var state);
            foreach (var profile in DefDatabase<ClassDisciplineDef>.AllDefsListForReading)
            {
                if (profile.domain != DisciplineDomain.Magic || profile.spells == null) continue;
                foreach (var spell in profile.spells)
                {
                    if (spell?.ability == null || spell.stage < InitiationStage.Foundation || spell.stage > InitiationStage.Ascended) continue;
                    var article = For(spell.ability);
                    article.HasDiscipline = true;
                    article.Learning("Discipline", ClassIdentity.DisciplineLabel(profile.profileId) + " · "
                        + ("TM_ProgressionStage_" + spell.stage).Translate());
                    if (spell.stage == InitiationStage.Ascended && ClassAscension.Ultimate(profile.profileId) == spell.ability)
                    {
                        var offering = DefDatabase<ThingDef>.GetNamedSilentFail(ClassAscension.OfferingDefName(profile.profileId));
                        if (offering != null) article.Add("Ascend", offering.LabelCap);
                    }
                    var path = enrolled ? state.Find(profile.profileId) : null;
                    if (path?.Domain == profile.domain)
                        For(spell.ability).Add("Current", ClassIdentity.DisciplineLabel(profile.profileId) + " · "
                            + ("TM_ProgressionStage_" + path.Stage).Translate());
                }
            }
            foreach (var map in TM_ClassGroups.MagicEntriesField)
            {
                var trait = DefDatabase<TraitDef>.GetNamedSilentFail(map.trait);
                if (trait == null) continue;
                foreach (var power in TM_ClassGroups.ResolveMagicList(data, map.field))
                    if (power?.GetAbilityDef(0) is TMAbilityDef ability && (ability.defName != "TM_DeathBolt" || map.trait == "Lich"))
                    {
                        var article = For(ability);
                        article.HasClassicClass = true;
                        article.Learning("Classic", TraitName(trait));
                    }
            }
            foreach (var custom in TM_ClassUtility.CustomClasses)
            {
                if (custom?.isMage != true || custom.classTrait == null || custom.classMageAbilities == null) continue;
                foreach (var ability in custom.classMageAbilities.Where(a => a != null))
                {
                    var article = For(ability);
                    article.HasClassicClass = true;
                    article.Learning("Custom", TraitName(custom.classTrait, custom.traitDegree));
                }
            }

            foreach (var power in data.AllMagicPowersWithSkills)
                if (power?.GetAbilityDef(0) is TMAbilityDef lesson && lesson.shouldInitialize && lesson.canCopy)
                    For(lesson).Learning("Wanderer");
            foreach (var novice in NoviceLearning.Options) For(novice).Learning("Novice");
            foreach (var power in data.AllMagicPowersForChaosMage)
                if (power?.GetAbilityDef(0) is TMAbilityDef ability) For(ability).Add("Chaos");
            foreach (var ability in DefDatabase<TMAbilityDef>.AllDefsListForReading)
            {
                if (ability.modContentPack != content) continue;
                // Some standalone or granted spells have no serialized MagicPower (e.g. a linked command).
                if (ability.defName != "TM_CompVerb" && ability.abilityClass != null && typeof(MagicAbility).IsAssignableFrom(ability.abilityClass))
                    For(ability);
                var scroll = ability.learnItem;
                if (scroll?.comps?.Any(c => c?.compClass != null && typeof(CompUseEffect_LearnSpell).IsAssignableFrom(c.compClass)) == true)
                {
                    var article = For(ability);
                    article.Icon = scroll;
                    article.Learning("Scroll", scroll.LabelCap);
                    var traits = scroll.GetModExtension<DefModExtension_LearnAbilityRequiredTraits>()?.traits;
                    var specific = ScrollProfile(scroll);
                    if (specific != null) article.Add(GolemancerBrands.IsBrandScroll(scroll) ? "EnrolledReader" : "NativeReader", ClassIdentity.DisciplineLabel(specific));
                    else if (traits == null || traits.Count == 0) article.Add("MageReader");
                    if (traits?.Count > 0 && scroll.defName != "SpellOf_FadeEmotions") article.Add("Traits", string.Join(", ", traits.Where(t => t != null).Select(t => TraitName(t))));
                    if (ClassSpellAccess.SharedScrollOwner(data, scroll) != null) article.Add("Shared");
                    if (GolemancerBrands.IsBrandScroll(scroll))
                    {
                        article.Add("Brand");
                        article.Add("ClassicBrand");
                    }
                    if (scroll.defName == "SpellOf_LichForm") article.Add("Traits", TraitName(TorannMagicDefOf.Necromancer));
                    if (scroll.defName == "SpellOf_ArcaneBolt" || scroll.defName == "SpellOf_LightningTrap") article.Add("Violence");
                    if (TM_Data.RestrictedAbilities.Contains(scroll))
                    {
                        var classes = TM_ClassUtility.CustomClasses.Where(c => c?.isMage == true && c.classTrait != null
                            && c.learnableSpells?.Contains(scroll) == true).Select(c => TraitName(c.classTrait, c.traitDegree)).Distinct().ToList();
                        article.Add(classes.Count > 0 ? "CustomReaders" : "NoCustom", classes.Count > 0 ? string.Join(", ", classes) : null);
                    }
                    else article.Add("CustomCantrip");
                }
                if (ability.childAbilities != null)
                    foreach (var child in ability.childAbilities.Where(c => c != null))
                        if (articles.ContainsKey(roots.TryGetValue(ability, out var parentRoot) ? parentRoot : ability))
                            For(child).Add("Parent", ability.LabelCap);
                if (ability.chainedAbility != null && roots.ContainsKey(ability))
                    For(ability.chainedAbility).Add("Chain", ability.LabelCap);
            }
            foreach (var thing in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (thing.comps == null) continue;
                foreach (var comp in thing.comps)
                {
                    if (comp is CompProperties_AbilityItem gear && gear.Abilities != null)
                        foreach (var a in gear.Abilities.OfType<TMAbilityDef>()) For(a).Add("Item", thing.LabelCap);
                    if (comp is CompProperties_AnimalController animal && animal.abilities != null)
                        foreach (var a in animal.abilities.Where(a => a != null)) For(a).Add("Innate", thing.LabelCap);
                }
            }
            foreach (var recipe in DefDatabase<RecipeDef>.AllDefsListForReading)
            {
                var a = recipe.GetModExtension<SpellItemRecipeRequirement>()?.requiredSpell;
                if (a == null || recipe.products == null) continue;
                foreach (var product in recipe.products)
                    if (product.thingDef?.comps?.Any(c => c is CompProperties_SpellItem) == true)
                        For(a).Add("Item", product.thingDef.LabelCap);
            }

            foreach (var entry in articles.Where(e => e.Key.modContentPack == content).OrderBy(e => e.Key.label, StringComparer.CurrentCultureIgnoreCase))
            {
                var ability = entry.Key;
                var article = entry.Value;
                string special = SpecialRule(ability);
                if (special != null) article.Add(special);
                if (FacelessImitation.Kind(ability) != EchoKind.None) article.Add("Copy");
                if (article.HasDiscipline) article.Add("OtherClasses");
                if (article.HasClassicClass) article.Add("OtherClassic");
                if (article.Icon != null) article.Add("OtherReaders");
                if (!article.HasLearningRoute && special != "Teach" && special != "Space") article.Add("NoRoute");
                yield return new WikiEntry(ability.LabelCap, ability.description + "\n\n" + string.Join("\n", article.Routes), article.Icon);
            }
        }

        private static string TraitName(TraitDef trait, int degree = 0)
            => trait?.degreeDatas?.FirstOrDefault(d => d.degree == degree)?.label ?? trait?.label ?? "?";

        // Native scroll effects with a hard-coded class check in addition to XML trait requirements.
        internal static string ScrollProfile(ThingDef scroll)
        {
            if (GolemancerBrands.IsBrandScroll(scroll)) return "rwom.golemancer";
            switch (scroll?.defName)
            {
                case "SpellOf_HeatShield": case "SpellOf_CauterizeWound": case "SpellOf_DryGround": case "SpellOf_Firestorm": return "rwom.fire";
                case "SpellOf_WetGround": case "SpellOf_Blizzard": return "rwom.ice";
                case "SpellOf_ChargeBattery": case "SpellOf_EyeOfTheStorm": return "rwom.lightning";
                case "SpellOf_RegrowLimb": case "SpellOf_FertileLands": case "SpellOf_BriarPatch": return "rwom.druid";
                case "SpellOf_FoldReality": return "rwom.arcanist";
                case "SpellOf_Resurrection": return "rwom.priest";
                case "SpellOf_BattleHymn": return "rwom.bard";
                case "SpellOf_HolyWrath": return "rwom.paladin";
                case "SpellOf_LichForm": return "rwom.necromancer";
                case "SpellOf_SummonPoppi": return "rwom.summoner";
                case "SpellOf_Scorn": return "rwom.succubus";
                case "SpellOf_PsychicShock": return "rwom.warlock";
                case "SpellOf_Meteor": return "rwom.geomancer";
                case "SpellOf_OrbitalStrike": case "SpellOf_Sabotage": case "SpellOf_TechnoShield": case "SpellOf_Overdrive":
                case "SpellOf_MechaniteReprogramming": return "rwom.technomancer";
                case "SpellOf_Shapeshift": case "SpellOf_BlankMind": return "rwom.enchanter";
                case "SpellOf_BloodMoon": return "rwom.bloodmage";
                case "SpellOf_Recall": return "rwom.chronomancer";
                case "SpellOf_FadeEmotions": return "rwom.empath";
                case "SpellOf_GuardianSpirit": return "rwom.shaman";
                case "SpellOf_LivingWall": return "rwom.golemancer";
                case "SpellOf_SpiritOfLight": return "rwom.brightmage";
                default: return null;
            }
        }

        private static string SpecialRule(TMAbilityDef a)
        {
            if (Odyssey.SpaceSpellProgression.IsSpaceSpell(a)) return "Space";
            switch (a.defName)
            {
                case "TM_TeachMagic": return "Teach";
                case "TM_ShadowStep": case "TM_ShadowCall": return "Bond";
                case "TM_DeathBolt": case "TM_Flight": return "Lich";
                case "TM_EnchantedAura": return "Aura";
                case "TM_ShapeshiftDW": return "Wolf";
                case "TM_TimeMark": return "TimeMark";
                case "TM_LightSkipMass": return "Mass";
                case "TM_LightSkipGlobal": return "Global";
                case "TM_NanoStimulant": return "Nano";
                default: return null;
            }
        }
    }
}
