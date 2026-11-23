using System.Reflection;
using System.Xml.Linq;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI.Group;

namespace RWoM.RegressionTests;

internal static class FactionClassAssignmentTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("FactionRoster.ExplicitRolesAndNoMerchantCoercion", Roles);
        yield return new("FactionRoster.ExistingOwnershipAndDeliberateRemovalStayUntouched", Ownership);
        yield return new("FactionRoster.NewHybridStartsAtFoundation", HybridFoundation);
        yield return new("MageHunters.DefinitionsHostileWithDistinctRoles", MageHunterDefinitions);
        yield return new("MageHunters.RaidSavesOriginalQuarry", MageHunterRaidSave);
        yield return new("MageHunters.SuppressorPulseAndRadius", MageHunterPulse);
        yield return new("MageHunters.CaptureReceiptPreservesPawnIdentity", MageHunterCaptureSave);
        yield return new("MageHunters.FieldCampLimitsWavesAndStopsOnDiscovery", MageHunterCampSchedule);
        foreach (bool granted in new[] { false, true })
            yield return new("FactionRoster.ClassicNecromancerMasterRoll." + granted, f => NecromancerRoll(f, granted));
    }

    static void MageHunterCampSchedule(RuntimeFixture fixture)
    {
        var type = typeof(TorannMagic.Factions.ReclaimedFactions).Assembly.GetType("TorannMagic.Factions.MageHunterFieldCamp", true)!;
        var schedule = type.GetMethod("WaveDue", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Due(bool discovered, int waves, int tick) => (bool)schedule.Invoke(null, [discovered, waves, 1000, tick])!;
        Check.Equal(false, Due(false, 0, 999), "warning interval prevents first wave");
        Check.Equal(true, Due(false, 0, 1000), "undiscovered camp sends its first wave");
        Check.Equal(true, Due(false, 2, 1001), "third wave may arrive");
        Check.Equal(false, Due(false, 3, 1001), "fourth wave is never generated");
        Check.Equal(false, Due(true, 0, int.MaxValue), "scouting cancels every future wave");
    }

    static void MageHunterCaptureSave(RuntimeFixture fixture)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(fixture);
        var pawn = GrimoireProgressionTests.PawnWithComps(true, false).pawn;
        var type = typeof(TorannMagic.Factions.ReclaimedFactions).Assembly.GetType("TorannMagic.Factions.MageHunterCaptivity", true)!;
        var make = type.GetMethod("CreateReceipt", BindingFlags.Static | BindingFlags.NonPublic)!;
        var tile = RimWorld.Planet.PlanetTile.Invalid;
        IExposable receipt = (IExposable)make.Invoke(null, [pawn, null, tile, 12345])!;
        var file = Path.Combine(fixture.WorkingDirectory, "mage-hunter-captivity.xml");
        try
        {
            Scribe.saver.InitSaving(file, "captivity");
            Scribe_Deep.Look(ref receipt, "receipt");
            Scribe.saver.FinalizeSaving();
        }
        finally { Scribe.ForceStop(); }

        IExposable loaded = null!;
        try
        {
            Scribe.loader.InitLoading(file);
            Scribe_Deep.Look(ref loaded, "receipt");
            var refs = Scribe.loader.crossRefs;
            var directory = refs.GetType().GetField("loadedObjectDirectory", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(refs)!;
            directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory, [pawn]);
            Scribe.loader.FinalizeLoading();
        }
        finally { Scribe.ForceStop(); }
        Check.Same(pawn, loaded.GetType().GetField("Pawn")!.GetValue(loaded), "capture stores one original pawn, not a clone");
        Check.Equal(12345, (int)loaded.GetType().GetField("AtTick")!.GetValue(loaded)!, "capture clock survives reload");
    }

    static void MageHunterPulse(RuntimeFixture fixture)
    {
        var assembly = typeof(TorannMagic.Factions.ReclaimedFactions).Assembly;
        var building = assembly.GetType("TorannMagic.Factions.Building_MageHunterSuppressor", true)!;
        var pulse = building.GetMethod("PulseAt", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Active(int now) => (bool)pulse.Invoke(null, [1000, now])!;
        Check.Equal(false, Active(1179), "warning period");
        Check.Equal(true, Active(1180), "first pulse");
        Check.Equal(true, Active(1329), "last tick of the first pulse");
        Check.Equal(false, Active(1330), "safe interval");
        Check.Equal(true, Active(1780), "second pulse");
        Check.Equal(false, Active(4600), "device expires");
        var covers = building.GetMethod("Covers", BindingFlags.Static | BindingFlags.NonPublic)!;
        var origin = new IntVec3(20, 0, 20);
        Check.Equal(true, (bool)covers.Invoke(null, [origin, new IntVec3(27, 0, 20)])!, "edge of the seven-cell field");
        Check.Equal(false, (bool)covers.Invoke(null, [origin, new IntVec3(27, 0, 21)])!, "diagonal outside the field escapes");
    }

    static void MageHunterRaidSave(RuntimeFixture fixture)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(fixture);
        var quarry = GrimoireProgressionTests.PawnWithComps(true, false).pawn;
        var type = typeof(TorannMagic.Factions.ReclaimedFactions).Assembly.GetType("TorannMagic.Factions.LordJob_MageHunterRaid", true)!;
        LordJob job = (LordJob)Activator.CreateInstance(type, [null, quarry, true, true])!;
        var file = Path.Combine(fixture.WorkingDirectory, "hunter-raid.xml");
        try
        {
            Scribe.saver.InitSaving(file, "raid");
            Scribe_Deep.Look(ref job, "lordJob");
            Scribe.saver.FinalizeSaving();
        }
        finally { Scribe.ForceStop(); }

        LordJob loaded = null!;
        try
        {
            Scribe.loader.InitLoading(file);
            Scribe_Deep.Look(ref loaded, "lordJob");
            var refs = Scribe.loader.crossRefs;
            var directory = refs.GetType().GetField("loadedObjectDirectory", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(refs)!;
            directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory, [quarry]);
            Scribe.loader.FinalizeLoading();
        }
        finally { Scribe.ForceStop(); }
        Check.Same(quarry, type.GetProperty("Quarry")!.GetValue(loaded), "reloaded raid resolves the original pawn reference");
        Check.Equal(true, loaded is LordJob_AssaultColony, "capture quest uses RimWorld's native assault and carry-out state graph");
    }

    static void MageHunterDefinitions(RuntimeFixture fixture)
    {
        const string factionId = "TM_MageHunters";
        var faction = XDocument.Load(Path.Combine(fixture.Repository, "v1.7/Defs/FactionDefs/Faction_MageHunters.xml"))
            .Root!.Elements("FactionDef").Single(d => (string?)d.Element("defName") == factionId);
        Check.Equal("true", (string?)faction.Element("naturalEnemy"), "Mage Hunters start hostile");
        var groupMakers = faction.Element("pawnGroupMakers")!.Elements("li").ToArray();
        var combat = groupMakers.Single(d => (string?)d.Element("kindDef") == "Combat");
        Check.Equal(true, groupMakers.Any(d => (string?)d.Element("kindDef") == "Settlement"), "settlement defenders exist");
        var deployed = combat.Element("options")!.Elements().ToDictionary(d => d.Name.LocalName, d => (float)d);
        var roles = XDocument.Load(Path.Combine(fixture.Repository, "v1.7/Defs/PawnDefs/PawnKinds_MageHunters.xml"))
            .Root!.Elements("PawnKindDef").ToDictionary(d => (string)d.Element("defName")!);
        Check.Equal(true, deployed.Keys.ToHashSet().SetEquals(roles.Keys), "all and only hunter roles roll in their combat group");
        foreach (var role in roles.Values)
            Check.Equal(factionId, (string?)role.Element("defaultFactionDef"), "combat role belongs to the correct faction");
        var heavy = roles["TM_MageHunterVanguard"];
        var catcher = roles["TM_MageHunterTracker"];
        var operatorRole = roles["TM_MageHunterSuppressor"];
        Check.Equal(true, heavy.Element("apparelRequired")!.Elements("li").Any(d => d.Value == "Apparel_PlateArmor"), "heavy role has plate armor");
        Check.Equal(true, catcher.Element("apparelRequired")!.Elements("li").Any(d => d.Value == "Apparel_Duster"), "tracker has light clothing");
        Check.Equal(true, (int)catcher.Element("combatPower")! < (int)heavy.Element("combatPower")!, "trackers cost less than heavy fighters");
        Check.Equal(true, deployed["TM_MageHunterSuppressor"] < deployed["TM_MageHunterTracker"], "support is rarer than troops");
        Check.Equal("true", (string?)operatorRole.Element("factionLeader"), "the faction has a leader kind");
    }

    static void NecromancerRoll(RuntimeFixture fixture, bool granted)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(fixture);
        var p = GrimoireProgressionTests.PawnWithComps(true, false);
        var data = p.magic.MagicData;
        var deathBolt = data.MagicPowersN.Single(x => x.TMabilityDefs.Contains(TorannMagicDefOf.TM_DeathBolt));
        deathBolt.learned = true; // Native NPC initialization sets this even when the master roll fails.
        deathBolt.level = 2;
        p.magic.AbilityData.Powers.Add(new AbilityUser.PawnAbility { Def = TorannMagicDefOf.TM_RaiseUndead });
        if (granted) p.magic.AbilityData.Powers.Add(new AbilityUser.PawnAbility { Def = TorannMagicDefOf.TM_DeathBolt_II });
        var before = p.magic.AbilityData.Powers.ToArray();
        var method = typeof(TorannMagic.Factions.FactionClassAssignment).GetMethod("AlignNewNecromancerMasterRoll", BindingFlags.NonPublic | BindingFlags.Static);
        Check.NotNull(method, "creation-time master roll alignment exists");
        method!.Invoke(null, [p.magic]);
        Check.Equal(granted, deathBolt.learned, "saved ownership matches actual native master roll");
        Check.Equal(2, deathBolt.level, "owner rank stays untouched");
        Check.Same(data, p.magic.MagicData, "data bank remains unchanged");
        Check.Same(deathBolt, data.MagicPowersN.Single(x => x.TMabilityDefs.Contains(TorannMagicDefOf.TM_DeathBolt)), "power owner stays unchanged");
        Check.Equal(true, before.SequenceEqual(p.magic.AbilityData.Powers), "native granted runtime abilities stay untouched");
    }

    static void HybridFoundation(RuntimeFixture fixture)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(fixture);
        var p = GrimoireProgressionTests.PawnWithComps(true, true);
        var profiles = DefDatabase<TorannMagic.ClassProgression.ClassDisciplineDef>.AllDefsListForReading.ToArray();
        try
        {
            DefDatabase<TorannMagic.ClassProgression.ClassDisciplineDef>.Clear();
            DefDatabase<TorannMagic.ClassProgression.ClassDisciplineDef>.Add(new TorannMagic.ClassProgression.ClassDisciplineDef()
            {
                defName = "TestShadowFoundation", profileId = "rwom.shadow", magicPowerList = "magicPowerShadow",
                spells = [new() { ability = TorannMagicDefOf.TM_ShadowWalk, stage = TorannMagic.ClassProgression.InitiationStage.Foundation }]
            });
            foreach (var power in p.magic.MagicData.MagicPowersShadow) power.learned = true;
            foreach (var power in p.might.MightData.MightPowersShadow) power.learned = true;
            var magicOwner = p.magic.MagicData;
            var mightOwner = p.might.MightData;
            var method = typeof(TorannMagic.Factions.FactionClassAssignment).GetMethod("LimitNewHybridToFoundation", BindingFlags.NonPublic | BindingFlags.Static);
            Check.NotNull(method, "fresh hybrid stage limiter exists");
            Check.Equal(true, (bool)method!.Invoke(null, [p.pawn])!, "foundation owners validated");
            Check.Same(magicOwner, p.magic.MagicData, "magic owner retained");
            Check.Same(mightOwner, p.might.MightData, "might owner retained");
            Check.Equal("TM_ShadowWalk", string.Join(",", magicOwner.MagicPowersShadow.Where(x => x.learned).Select(x => x.abilityDef.defName)), "only metadata foundation magic learned");
            Check.Equal("TM_ShadowStrike", string.Join(",", mightOwner.MightPowersShadow.Where(x => x.learned).Select(x => x.abilityDef.defName)), "no Nightshade or Veil to import as adept/master");
        }
        finally { DefDatabase<TorannMagic.ClassProgression.ClassDisciplineDef>.Clear(); foreach(var profile in profiles) DefDatabase<TorannMagic.ClassProgression.ClassDisciplineDef>.Add(profile); }
    }

    static void Roles(RuntimeFixture fixture)
    {
        var assembly = typeof(CompAbilityUserMagic).Assembly;
        var extension = assembly.GetType("TorannMagic.Factions.FactionClassRole", true)!;
        var api = assembly.GetType("TorannMagic.Factions.FactionClassAssignment", true)!;
        var marker = (DefModExtension)Activator.CreateInstance(extension)!;
        extension.GetField("profileId")!.SetValue(marker, "rwom.fire");
        var pawn = new Pawn { kindDef = new PawnKindDef { modExtensions = [marker] } };
        var hasRole = api.GetMethod("HasExplicitRole", BindingFlags.Static | BindingFlags.Public)!;
        Check.Equal(true, (bool)hasRole.Invoke(null, [pawn])!, "explicit specialist suppresses random rolls");
        pawn.kindDef = new PawnKindDef();
        Check.Equal(true, !(bool)hasRole.Invoke(null, [pawn])!, "ordinary merchant is not classed by faction membership");
        Check.Equal(true, !(bool)api.GetMethod("EnsureClass")!.Invoke(null, [pawn])!, "unmarked pawn stays unchanged");
        Check.Equal(true, !(bool)api.GetMethod("EnsureClass")!.Invoke(null, [null])!, "null generation result is harmless");
    }

    static void Ownership(RuntimeFixture fixture)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(fixture);
        var p = GrimoireProgressionTests.PawnWithComps(true, false);
        p.pawn.kindDef = new PawnKindDef { modExtensions = [new TorannMagic.Factions.FactionClassRole { profileId = "rwom.fire" }] };
        var ownerField = typeof(CompAbilityUserMagic).GetField("magicData", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var owner = ownerField.GetValue(p.magic);
        Check.Equal(false, TorannMagic.Factions.FactionClassAssignment.EnsureClass(p.pawn), "existing owner refuses class replacement");
        Check.Same(owner, ownerField.GetValue(p.magic), "ownership and ranks preserved");
        GrimoireProgressionTests.Set(p.magic, "magicData", null);
        Check.Equal(true, TorannMagic.Factions.FactionClassAssignment.EnsureClass(p.pawn), "receipt remembers handled pawn after explicit removal");
        Check.Equal(true, ownerField.GetValue(p.magic) == null, "receipt does not recreate removed data");
        Check.Equal(0, p.pawn.story.traits.allTraits.Count, "receipt does not regrant class trait");
        var carrier = new ReceiptCarrier { Pawn = p.pawn };
        var path = Path.Combine(fixture.WorkingDirectory, "faction-class-receipt.xml");
        try { Scribe.saver.InitSaving(path, "test"); Scribe_Deep.Look(ref carrier, "carrier"); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        carrier = null!;
        try { Scribe.loader.InitLoading(path); Scribe_Deep.Look(ref carrier, "carrier"); Scribe.loader.FinalizeLoading(); }
        finally { Scribe.ForceStop(); }
        Check.Equal(true, TorannMagic.Factions.FactionClassAssignment.EnsureClass(carrier.Pawn), "saved receipt survives reload on fresh pawn instance");
        Check.Equal(0, carrier.Pawn.story.traits.allTraits.Count, "reload does not restore deliberately removed class");
    }

    public sealed class ReceiptCarrier : IExposable
    {
        public Pawn Pawn = GrimoireProgressionTests.PawnWithComps(false, false).pawn;
        public ReceiptCarrier() { Pawn.kindDef = new PawnKindDef { modExtensions = [new TorannMagic.Factions.FactionClassRole { profileId = "rwom.fire" }] }; }
        public void ExposeData() => typeof(TorannMagic.Factions.FactionClassAssignment)
            .GetNestedType("SavedReceipt", BindingFlags.NonPublic)!.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [Pawn]);
    }
}


