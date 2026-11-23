using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using TorannMagic;
using Verse;
using RimWorld.Planet;

namespace RWoM.RegressionTests;

internal static class FactionSettlementSupplyTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("FactionSettlementSupplies.RegeneratedMapAndWorldSave", r =>
        {
            var assembly = typeof(CompAbilityUserMagic).Assembly;
            var type = assembly.GetType("TorannMagic.Factions.FactionSettlementSupplyWorldRecord");
            Check.Equal(true, type != null, "settlement receipt must outlive removed map");
            var ledger = (WorldComponent)Activator.CreateInstance(type!, new object?[] { null })!;
            var claim = type!.GetMethod("TryConsume")!;
            var recordType = assembly.GetType("TorannMagic.Factions.FactionSettlementSupplyRecord")!;
            MapComponent Record() => (MapComponent)Activator.CreateInstance(recordType, new object[] { RuntimeHelpers.GetUninitializedObject(typeof(Map)) })!;
            var settlement = (Settlement)RuntimeHelpers.GetUninitializedObject(typeof(Settlement));
            settlement.ID = 8123;
            var original = Record();
            Check.Equal(true, (bool)claim.Invoke(ledger, new object[] { settlement, original })!, "first map claims settlement supplies");
            var revisited = Record();
            Check.Equal(false, (bool)claim.Invoke(ledger, new object[] { settlement, revisited })!, "new map for same surviving settlement cannot refill");
            Check.Equal(true, (bool)recordType.GetField("Consumed")!.GetValue(revisited)!, "regenerated map is also marked consumed");
            string file = Path.Combine(r.WorkingDirectory, "settlement-world-supplies.xml");
            try { Scribe.saver.InitSaving(file, "supplies"); ledger.ExposeData(); Scribe.saver.FinalizeSaving(); }
            finally { Scribe.ForceStop(); }
            var loaded = (WorldComponent)Activator.CreateInstance(type, new object?[] { null })!;
            try { Scribe.loader.InitLoading(file); loaded.ExposeData(); Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            var sameSavedSettlement = (Settlement)RuntimeHelpers.GetUninitializedObject(typeof(Settlement));
            sameSavedSettlement.ID = settlement.ID;
            Check.Equal(false, (bool)claim.Invoke(loaded, new object[] { sameSavedSettlement, Record() })!, "saved world receipt survives replacement settlement object and new map");
            var independent = (Settlement)RuntimeHelpers.GetUninitializedObject(typeof(Settlement));
            independent.ID = 8124;
            Check.Equal(true, (bool)claim.Invoke(loaded, new object[] { independent, Record() })!, "another settlement retains its own first supply");
            var legacy = (Settlement)RuntimeHelpers.GetUninitializedObject(typeof(Settlement));
            legacy.ID = 8125;
            var oldMap = Record();
            recordType.GetField("Consumed")!.SetValue(oldMap, true);
            Check.Equal(false, (bool)claim.Invoke(loaded, new object[] { legacy, oldMap })!, "loaded consumed map migrates into world receipt without granting");
            Check.Equal(false, (bool)claim.Invoke(loaded, new object[] { legacy, Record() })!, "legacy map migration also blocks subsequent regenerated map");
        });
        yield return new("FactionSettlementSupplies.LoadedMapCannotRefill", r =>
        {
            var type = typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.Factions.FactionSettlementSupplies")!;
            var add = type.GetMethod("AddGeneratedSupplies")!;
            Map prior = MapGenerator.mapBeingGenerated;
            try
            {
                MapGenerator.mapBeingGenerated = null;
                var loadedMap = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
                Check.Equal(0, (int)add.Invoke(null, new object[] { loadedMap, new CellRect(0, 0, 10, 10) })!,
                    "a loaded map cannot create loot even when it has no component or faction data");
                Check.Equal(0, (int)add.Invoke(null, new object?[] { null, CellRect.Empty })!, "absent map is harmless");
            }
            finally { MapGenerator.mapBeingGenerated = prior; }
        });
        yield return new("FactionSettlementSupplies.ScopeAndProfiles", r =>
        {
            var type = typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.Factions.FactionSettlementSupplies");
            Check.Equal(true, type != null, "actual settlement supplies implementation exists");
            var profile = type!.GetMethod("Profile")!;
            var ids = new[] { "TM_DarkCoven", "TM_WarriorOrder", "TM_AssassinGuild" };
            var definitions = Directory.GetFiles(Path.Combine(r.Repository, "v1.7/Defs"), "*.xml", SearchOption.AllDirectories)
                .SelectMany(path => XDocument.Load(path).Root!.Elements("ThingDef"))
                .Select(e => (string?)e.Element("defName")).Where(s => s != null).ToHashSet();
            foreach (string id in ids)
            {
                var entries = ((System.Collections.IEnumerable)profile.Invoke(null, new object[] { id })!).Cast<object>().ToArray();
                Check.Equal(true, entries.Length >= 4 && entries.Length <= 6, "bounded equipment/book/scroll/resource supply");
                var names = entries.Select(e => (string)e.GetType().GetField("DefName")!.GetValue(e)!).ToArray();
                Check.Equal(true, names.Contains("RawMagicyte"), "each settlement has a modest magicyte reserve");
                Check.Equal(true, names.Any(n => n.StartsWith("BookOf")), "class book is physically present");
                Check.Equal(true, names.Any(n => n.StartsWith("SpellOf_") || n.StartsWith("SkillOf_")), "scroll is physically present");
                foreach (string name in names.Where(n => !n.StartsWith("MeleeWeapon_") && !n.StartsWith("Apparel_") && !n.StartsWith("Gun_")))
                    Check.Equal(true, definitions.Contains(name), "real content ThingDef: " + name);
            }
            foreach (string id in new[] { "TM_Arcane", "OutlanderCivil", "", "TM_DarkCoven_typo" })
                Check.Equal(0, ((System.Collections.IEnumerable)profile.Invoke(null, new object[] { id })!).Cast<object>().Count(), "existing factions unchanged");
        });
        yield return new("FactionSettlementSupplies.NativeSaveOneShot", r =>
        {
            var type = typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.Factions.FactionSettlementSupplyRecord")!;
            var record = (MapComponent)Activator.CreateInstance(type, new object?[] { null })!;
            var consumed = type.GetField("Consumed")!;
            Check.Equal(false, (bool)consumed.GetValue(record)!, "fresh generated map starts eligible");
            consumed.SetValue(record, true);
            string file = Path.Combine(r.WorkingDirectory, "settlement-supplies.xml");
            try { Scribe.saver.InitSaving(file, "supplies"); record.ExposeData(); Scribe.saver.FinalizeSaving(); }
            finally { Scribe.ForceStop(); }
            var loaded = (MapComponent)Activator.CreateInstance(type, new object?[] { null })!;
            try { Scribe.loader.InitLoading(file); loaded.ExposeData(); Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            Check.Equal(true, (bool)consumed.GetValue(loaded)!, "loot removal and reentry cannot reset saved ledger");
            File.WriteAllText(file, "<?xml version=\"1.0\"?><supplies />");
            var legacy = (MapComponent)Activator.CreateInstance(type, new object?[] { null })!;
            try { Scribe.loader.InitLoading(file); legacy.ExposeData(); Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            Check.Equal(true, (bool)consumed.GetValue(legacy)!, "old generated map with absent ledger never receives retroactive loot");
        });
    }
}
