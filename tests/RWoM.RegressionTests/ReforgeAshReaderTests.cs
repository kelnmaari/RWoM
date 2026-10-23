using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeAshReaderTests
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type? Optional(string name) => typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name);
    static Type T(string name) => Check.NotNull(Optional(name), name);
    static object? Call(string type, string method, params object?[] args) => T(type).GetMethod(method, Flags)!.Invoke(null, args);
    static object? Helper(Type type, string method, params object?[] args) => type.GetMethod(method, Flags)!.Invoke(null, args);
    static object Get(object obj, string property) => obj.GetType().GetProperty(property)!.GetValue(obj)!;
    static X Blank<X>() => (X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static void Set(object obj, string field, object? value) => FleshStatTests.Set(obj, field, value!);
    static float Gas(ShotReport report) => (float)typeof(ShotReport).GetField("factorFromCoveringGas", Flags)!.GetValue(report)!;
    static void Near(float expected, float actual, string label) => Check.Equal(true, Math.Abs(expected - actual) < .000001f, $"{label}: expected {expected}, got {actual}");
    static int NativeReports;
    static float WeaponAccuracy = .8f;
    static float DarknessOffset;
    static bool SupplyDarkness;
    // Only bounded stat inputs are supplied. Native report, gas, cover, roof,
    // weather and shoot-line methods execute unchanged.
    static bool Stats(StatDef stat, ref float __result)
    {
        if (new[] { StatDefOf.AccuracyTouch, StatDefOf.AccuracyShort, StatDefOf.AccuracyMedium, StatDefOf.AccuracyLong }.Contains(stat))
        { __result = WeaponAccuracy; return false; }
        if (stat == StatDefOf.ShootingAccuracyPawn) { __result = .97f; return false; }
        if (stat == StatDefOf.RangedWeapon_RangeMultiplier) { __result = 1; return false; }
        if (new[] { StatDefOf.ShootingAccuracyFactor_Touch, StatDefOf.ShootingAccuracyFactor_Short, StatDefOf.ShootingAccuracyFactor_Medium, StatDefOf.ShootingAccuracyFactor_Long }.Contains(stat))
        { __result = 1; return false; }
        if (stat == StatDefOf.ShootingAccuracyIndoorsDarkOffset) { __result = DarknessOffset; return false; }
        return true;
    }
    // Headless light input only; native darkness predicates and report ordering run.
    static bool GroundGlow(ref float __result) { if (!SupplyDarkness) return true; __result = 0; return false; }
    static void Observed(bool __runOriginal) { if (__runOriginal) NativeReports++; }
    static bool QuietConstruction() => false;
    static bool HasEvidence(Pawn pawn)
    {
        var table = T("AshReader").GetField("states", Flags)!.GetValue(null)!;
        return (bool)table.GetType().GetMethod("TryGetValue")!.Invoke(table, [pawn, null])!;
    }
    static bool Rank(Pawn pawn, out int rank)
    {
        object?[] args = [pawn, 0];
        bool found = (bool)Call("AshReader", "TryGetRank", args)!;
        rank = (int)args[1]!; return found;
    }
    static void SameExceptGas(ShotReport expected, ShotReport actual)
    {
        foreach (var field in typeof(ShotReport).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            if (field.Name == "factorFromCoveringGas") continue;
            var a = field.GetValue(expected); var b = field.GetValue(actual);
            if (field.Name == "covers")
            {
                var left = ((IEnumerable<CoverInfo>)a!).ToArray(); var right = ((IEnumerable<CoverInfo>)b!).ToArray();
                Check.Equal(left.Length, right.Length, "native cover count");
                for (int i = 0; i < left.Length; i++) { Check.Same(left[i].Thing, right[i].Thing, "same native cover"); Near(left[i].BlockChance, right[i].BlockChance, "cover chance"); }
            }
            else Check.Equal(a, b, "untouched native field " + field.Name);
        }
    }
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags)!.GetValue(obj)!;
    static string Save(RuntimeFixture f, Pawn pawn) => (string)Helper(typeof(ReforgePawnTests), "Save", f, pawn)!;
    static void Load(RuntimeFixture f, Pawn pawn, string xml) => Helper(typeof(ReforgePawnTests), "Load", f, pawn, xml);

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeAshReader.NativeSmokeRank1", f => Run(w =>
        {
            var baseline = w.Report();
            Near(.7f, Gas(baseline), "real native BlindSmoke penalty");
            Check.Equal(true, baseline.ShootLine.Source.IsValid, "native shoot line succeeds");
            Check.Equal((byte)100, w.Map.gasGrid.DensityAt(w.SmokeCell, GasType.BlindSmoke), "real GasGrid density");
            // RED still executes native report before the new boundary exists.
            if (Optional("AshReader") != null) Check.Equal(true, w.Bind(), "trusted current archive bind");
            var result = w.Report();
            Check.Equal(2, NativeReports, "both actual reports executed");
            Near(.712f, Gas(result), "rank1 recovers four percent of native .3 loss");
            SameExceptGas(baseline, result);
        }));
        foreach (int rank in Enumerable.Range(0, 6))
            yield return new("ReforgeAshReader.NativeRank." + rank, f => Run(w =>
            {
                var native = w.Report(); Check.Equal(true, w.Bind(), "explicit bind");
                var adjusted = w.Report(); Near(.7f + .012f * rank, Gas(adjusted), "rank gas recovery"); SameExceptGas(native, adjusted);
                Check.Equal(true, Rank(w.Pawn, out int current), "current authority"); Check.Equal(rank, current, "current rank");
                Near(adjusted.TotalEstimatedHitChance, w.Report().TotalEstimatedHitChance, "repeated reports do not compound");
                object?[] again = [w.Pawn, w.Verb, true, adjusted];
                Call("AshReaderShotReportPatch", "Postfix", again); Call("AshReaderShotReportPatch", "Postfix", again);
                Near(Gas(adjusted), Gas((ShotReport)again[3]!), "same native report cannot compound correction");
                SameExceptGas(adjusted, (ShotReport)again[3]!);
            }, rank));
        foreach (int days in new[] { 0, 1 })
            yield return new("ReforgeAshReader.EarlyPassiveWithoutCore3." + days, f => Run(w =>
            {
                var family = w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger, ["InnerFire"])!;
                Check.Equal(days == 0 ? 2 : 6, (int)Get(family, "Level"), "actual early passive gate level");
                Check.Equal(false, (bool)family.GetType().GetMethod("HasCoreAccess")!.Invoke(family, ["Core3"])!, "below aura access gate");
                Check.Equal(true, w.Bind(), "rank0 bind retained"); Near(.7f, Gas(w.Report()), "rank0 neutral");
                w.Buy(); Near(.712f, Gas(w.Report()), "later actual rank purchase read immediately");
                if (days == 1) { w.Buy(); Near(.724f, Gas(w.Report()), "level6 second passive rank without Core3"); }
                Check.Equal(true, w.Pawn.needs == null && w.Pawn.ageTracker == null && w.Pawn.GetComp<CompAbilityUserMagic>() == null, "no resource, age, magic or source collaborator");
            }, 0, days));
        foreach (string loss in new[] { "downed", "dead", "destroyed", "despawned", "nonColonist", "id", "archiveMissing", "archiveReplaced", "archiveInvalid", "authority", "family", "rank" })
            yield return new("ReforgeAshReader.ObservedLoss." + loss, f => Run(w =>
            {
                Check.Equal(true, w.Bind(), "initial bind"); Action restore;
                switch (loss)
                {
                    case "downed": Set(w.Pawn.health, "healthState", PawnHealthState.Down); restore = () => Set(w.Pawn.health, "healthState", PawnHealthState.Mobile); break;
                    case "dead": Set(w.Pawn.health, "healthState", PawnHealthState.Dead); restore = () => Set(w.Pawn.health, "healthState", PawnHealthState.Mobile); break;
                    case "destroyed": Set(w.Pawn, "mapIndexOrState", (sbyte)-2); restore = () => Set(w.Pawn, "mapIndexOrState", (sbyte)0); break;
                    case "despawned": Set(w.Pawn, "mapIndexOrState", (sbyte)-1); restore = () => Set(w.Pawn, "mapIndexOrState", (sbyte)0); break;
                    case "nonColonist": w.Pawn.Faction.def.isPlayer = false; restore = () => w.Pawn.Faction.def.isPlayer = true; break;
                    case "id": w.Pawn.thingIDNumber = 102; restore = () => w.Pawn.thingIDNumber = 101; break;
                    case "archiveMissing": case "archiveReplaced":
                        var table = T("PawnCareerRepository").GetField("states", Flags)!.GetValue(null)!;
                        var remove = table.GetType().GetMethod("Remove", [typeof(Pawn)])!;
                        remove.Invoke(table, [w.Pawn]);
                        if (loss == "archiveReplaced") table.GetType().GetMethod("Add")!.Invoke(table, [w.Pawn, typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(w.Archive, null)]);
                        restore = () => { remove.Invoke(table, [w.Pawn]); table.GetType().GetMethod("Add")!.Invoke(table, [w.Pawn, w.Archive]); }; break;
                    case "archiveInvalid": Set(w.Archive, "invalid", true); restore = () => Set(w.Archive, "invalid", false); break;
                    case "authority": var binding = Field(w.Archive, "binding"); Set(binding, "providerVersion", "v2"); restore = () => Set(binding, "providerVersion", "v1"); break;
                    case "family": w.Ledger.GetType().GetMethod("ActivateFamily")!.Invoke(w.Ledger, ["Priest"]); restore = () => w.Ledger.GetType().GetMethod("ActivateFamily")!.Invoke(w.Ledger, ["InnerFire"]); break;
                    default:
                        var build = Get(w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger, ["InnerFire"])!, "Build");
                        var counter = ((System.Collections.IEnumerable)Field(build, "ranks")).Cast<object>().Single();
                        Set(counter, "units", 6L); restore = () => Set(counter, "units", 1L); break;
                }
                Check.Equal(false, Rank(w.Pawn, out _), "loss observed"); Check.Equal(false, HasEvidence(w.Pawn), "entry retired");
                restore(); Near(.7f, Gas(w.Report()), "restoration cannot revive evidence");
                Check.Equal(true, w.Bind(), "fresh trusted rebind"); Near(.712f, Gas(w.Report()), "rebind restores benefit");
            }));
        foreach (string bad in new[] { "archiveNull", "detached", "otherPawn", "sameIdPawn", "registryNull", "Classic", "mode", "provider", "version", "registration", "pending", "selectorsNull", "selectorsEmpty", "nullSelector", "unknownSelector" })
            yield return new("ReforgeAshReader.RefusedRebind." + bad, f => Run(w =>
            {
                Check.Equal(true, w.Bind(), "prior valid evidence");
                Pawn pawn = w.Pawn; object? archive = w.Archive, registry = w.Registry, selectors = w.Selectors; string mode = "Reforge";
                switch (bad)
                {
                    case "archiveNull": archive = null; break;
                    case "detached": archive = Activator.CreateInstance(T("PawnCareerArchive")); break;
                    case "otherPawn": pawn = w.OtherPawn(102); break;
                    case "sameIdPawn": pawn = w.OtherPawn(101); break;
                    case "registryNull": registry = null; break;
                    case "Classic": mode = "Classic"; break;
                    case "mode": mode = "reforge"; break;
                    case "selectorsNull": selectors = null; break;
                    case "selectorsEmpty": selectors = Array.CreateInstance(T("CareerSelector"), 0); break;
                    case "nullSelector": selectors = Array.CreateInstance(T("CareerSelector"), 1); break;
                    case "unknownSelector": selectors = Helper(typeof(ReforgeAuthorityTests), "Items", "CareerSelector", new[] { Helper(typeof(ReforgeAuthorityTests), "Selector", "Unknown")! }); break;
                    default:
                        var entry = Helper(typeof(ReforgeAuthorityTests), "Entry", bad == "registration" ? "other" : "fire", "InnerFire", bad == "provider" ? "other.reforge" : "fire.reforge", bad == "version" ? "v2" : "v1", bad == "pending" ? "Pending" : "Ready", null)!;
                        registry = Helper(typeof(ReforgeAuthorityTests), "Registry", (object)new[] { entry }); break;
                }
                Check.Equal(false, (bool)Call("AshReader", "TryBind", pawn, archive, registry, mode, selectors)!, "invalid candidate rejected");
                Check.Equal(false, HasEvidence(pawn), "candidate has no retained entry");
                if (ReferenceEquals(pawn, w.Pawn)) Near(.7f, Gas(w.Report()), "failed rebind retired prior evidence");
                else { Check.Equal<object?>(null, Call("PawnCareerRepository", "TryGet", pawn), "same ID cannot find career"); Near(.712f, Gas(w.Report()), "other pawn cannot revoke exact owner"); }
            }));
        yield return new("ReforgeAshReader.CopiedSelectorsAndExplicitForget", f => Run(w =>
        {
            Check.Equal(true, w.Bind(), "bind"); w.Selectors.SetValue(null, 0);
            Near(.712f, Gas(w.Report()), "caller array mutation cannot alter captured query");
            Call("AshReader", "Forget", w.Pawn); Near(.7f, Gas(w.Report()), "explicit Forget");
            Check.Equal(false, w.Bind(), "mutated original query rejected on fresh bind");
        }));
        foreach (bool absent in new[] { false, true })
            yield return new("ReforgeAshReader.RealLoadForgets." + absent, f => Run(w =>
            {
                var xml = Save(f, w.Pawn); Check.Equal(true, w.Bind(), "bind");
                Check.Equal(xml, Save(f, w.Pawn), "passive evidence never serialized");
                Load(f, w.Pawn, absent ? "<root><data/></root>" : xml);
                Check.Equal(false, HasEvidence(w.Pawn), "LoadingVars forgets even absent node"); Near(.7f, Gas(w.Report()), "saved binding alone cannot authorize");
                Check.Equal(false, w.Bind(), "old archive cannot rebind replacement");
                var current = Call("PawnCareerRepository", "TryGet", w.Pawn);
                if (absent) Check.Equal<object?>(null, current, "absent node removes archive");
                else
                {
                    Check.Equal(xml, Save(f, w.Pawn), "career accounting unchanged after real Scribe");
                    Check.Equal(true, (bool)Call("AshReader", "TryBind", w.Pawn, current, w.Registry, "Reforge", w.Selectors)!, "fresh current archive binding");
                    Near(.712f, Gas(w.Report()), "fresh evidence after reload");
                }
            }));
        yield return new("ReforgeAshReader.ClassicAndAbsentNeverAllocate", f => Run(w =>
        {
            Check.Equal(false, HasEvidence(w.Pawn), "initial absence"); w.Report(); Check.Equal(false, HasEvidence(w.Pawn), "query never creates evidence");
            Check.Equal(true, w.Bind(), "bind dormant trusted evidence");
            var configuration = T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;
            configuration.GetType().GetField("<ActiveMode>k__BackingField", Flags)!.SetValue(configuration, "Classic");
            Set(w.Archive, "invalid", true); Near(.7f, Gas(w.Report()), "actual startup Classic wins over evidence mode");
            Check.Equal(true, HasEvidence(w.Pawn), "Classic fast return did not inspect invalid authority");
            Set(w.Archive, "invalid", false);
            var other = w.OtherPawn(102); w.Verb.caster = other;
            ShotReport.HitReportFor(other, w.Verb, w.Target);
            Check.Equal(false, HasEvidence(other), "ordinary Classic pawn no evidence");
            Check.Equal<object?>(null, Call("PawnCareerRepository", "TryGet", other), "ordinary Classic pawn no enrollment");
        }));
        foreach (string control in new[] { "noSmoke", "toxic", "immunity", "wall", "cover", "distance", "roof", "weather", "forcedMiss" })
            yield return new("ReforgeAshReader.NativeControl." + control, f => Run(w =>
            {
                float expected = .712f;
                switch (control)
                {
                    case "noSmoke": w.Map.gasGrid.SetDirect(w.SmokeCell, 0, 0, 0, 0); expected = 1; break;
                    case "toxic": typeof(ModsConfig).GetField("biotechActive", Flags)!.SetValue(null, true); w.Map.gasGrid.SetDirect(w.SmokeCell, 0, 100, 0, 0); Check.Equal((byte)100, w.Map.gasGrid.DensityAt(w.SmokeCell, GasType.ToxGas), "actual toxic gas"); expected = 1; break;
                    case "immunity": var comp = new CompUniqueWeapon { parent = w.Weapon }; Set(comp, "ignoreAccuracyMaluses", (bool?)true); ((List<ThingComp>)Field(w.Weapon, "comps")).Add(comp); expected = 1; break;
                    case "wall": w.Wall(); expected = 1; break;
                    case "cover": w.Cover(); break;
                    case "distance": w.Target = new IntVec3(30, 0, 5); break;
                    case "roof": Set(w.Map.roofGrid, "roofGrid", Enumerable.Repeat(new RoofDef(), w.Map.Area).ToArray()); break;
                    case "weather": w.Map.weatherManager.curWeather.accuracyMultiplier = .45f; break;
                    case "forcedMiss": Set(w.Verb.verbProps, "forcedMissRadius", 3f); break;
                }
                var native = w.Report(); Check.Equal(true, w.Bind(), "bind"); var adjusted = w.Report();
                Near(expected, Gas(adjusted), "native control"); SameExceptGas(native, adjusted);
                if (control == "wall") Check.Equal(false, native.ShootLine.Source.IsValid, "native failed shoot line");
                if (control == "cover") Check.Equal(true, adjusted.PassCoverChance < 1, "native actual cover affects report");
                if (expected == 1) Near(native.TotalEstimatedHitChance, adjusted.TotalEstimatedHitChance, "ineligible native result unchanged");
            }));
        foreach (string kind in new[] { "ability", "abilitySubclass", "apparel", "natural", "unequipped", "melee", "nonRanged", "wrongCaster", "nonPawn" })
            yield return new("ReforgeAshReader.ExcludedBoundary." + kind, f => Run(w =>
            {
                Check.Equal(true, w.Bind(), "bind"); Verb verb = w.Verb; Thing caster = w.Pawn;
                switch (kind)
                {
                    case "ability": verb = new AbilityUser.Verb_UseAbility { caster = w.Pawn, verbProps = w.Verb.verbProps, verbTracker = w.Equippable.verbTracker }; break;
                    case "abilitySubclass": verb = new AbilitySubclass { caster = w.Pawn, verbProps = w.Verb.verbProps, verbTracker = w.Equippable.verbTracker }; break;
                    case "apparel": var apparel = new CompApparelReloadable { parent = w.Weapon }; verb = new Verb_Shoot { caster = w.Pawn, verbProps = w.Verb.verbProps, verbTracker = new VerbTracker(apparel) }; break;
                    case "natural": verb = new Verb_Shoot { caster = w.Pawn, verbProps = w.Verb.verbProps, verbTracker = new VerbTracker(w.Pawn) }; break;
                    case "unequipped": w.Pawn.equipment.AllEquipmentListForReading.Clear(); break;
                    case "melee":
                        Call("AshReader", "Forget", w.Pawn); var native = w.Report(); Check.Equal(true, w.Bind(), "bind for melee gate");
                        w.Verb.verbProps.verbClass = typeof(Verb_MeleeAttackDamage);
                        object?[] args = [w.Pawn, w.Verb, true, native];
                        Call("AshReaderShotReportPatch", "Postfix", args);
                        Near(.7f, Gas((ShotReport)args[3]!), "melee gate refuses correction of a native gas report"); return;
                    case "nonRanged": w.Weapon.def.category = ThingCategory.Building; break;
                    case "wrongCaster": verb.caster = w.OtherPawn(102); break;
                    case "nonPawn": caster = new Building { def = w.Weapon.def }; Set(caster, "mapIndexOrState", (sbyte)0); Set(caster, "positionInt", w.Pawn.Position); verb.caster = caster; break;
                }
                var report = ShotReport.HitReportFor(caster, verb, w.Target); Near(.7f, Gas(report), "excluded report unchanged");
                Check.Equal(true, HasEvidence(w.Pawn), "ineligible report need not observe authority");
            }));
        yield return new("ReforgeAshReader.EquippedSecondaryAndSubclass", f => Run(w =>
        {
            w.Weapon.def.equipmentType = EquipmentType.None;
            var verb = new OrdinarySubclass { caster = w.Pawn, verbProps = w.Verb.verbProps, verbTracker = w.Equippable.verbTracker };
            Check.Equal(true, w.Pawn.equipment.Primary == null, "equipped secondary"); Check.Equal(true, w.Bind(), "bind");
            Near(.712f, Gas(ShotReport.HitReportFor(w.Pawn, verb, w.Target)), "ordinary subclass and equipped secondary supported");
        }));
        yield return new("ReforgeAshReader.SkippedOriginalAndUnexpectedFactor", f => Run(w =>
        {
            Check.Equal(true, w.Bind(), "bind"); using var hook = new Hooks(false); hook.Patch(typeof(ShotReport).GetMethod("HitReportFor")!, nameof(Synthetic));
            NativeReports = 0; Near(.7f, Gas(w.Report()), "foreign skipping prefix cannot qualify"); Check.Equal(0, NativeReports, "negative synthetic report did not execute native body");
            foreach (float value in new[] { 1f, .69f, .712f, float.NaN, float.PositiveInfinity })
                Check.Equal(value, (float)Call("AshReader", "AdjustGas", value, 5)!, "unexpected gas untouched");
            foreach (int rank in new[] { -1, 0, 6 }) Near(.7f, (float)Call("AshReader", "AdjustGas", .7f, rank)!, "bounded rank");
        }));
        foreach (string scenario in new[] { "posture", "execution", "smallSize", "largeSize", "darkness", "floor", "upperClamp", "shooterDistance" })
            yield return new("ReforgeAshReader.NativeFormula." + scenario, f => Run(w =>
            {
                var target = w.OtherPawn(102); Set(target, "positionInt", new IntVec3(scenario == "execution" ? 8 : 15, 0, 5));
                // Native BodySize uses the real age/life-stage/race properties.
                target.def = Blank<ThingDef>(); target.def.defName = "AshReaderTarget"; target.def.category = ThingCategory.Pawn; target.def.size = new(1, 1);
                target.def.race = new RaceProperties { intelligence = Intelligence.Humanlike, baseBodySize = scenario == "smallSize" ? .1f : scenario == "largeSize" || scenario == "upperClamp" ? 3 : 1,
                    lifeStageAges = [new LifeStageAge { def = new LifeStageDef { bodySizeFactor = 1 } }] };
                target.ageTracker = new Pawn_AgeTracker(target); Set(target.ageTracker, "cachedLifeStageIndex", 0); w.Target = target;
                if (scenario is "posture" or "execution") Set(target.health, "healthState", PawnHealthState.Down);
                if (scenario is "darkness" or "floor" or "upperClamp")
                {
                    typeof(ModsConfig).GetField("ideologyActive", Flags)!.SetValue(null, true); SupplyDarkness = true;
                    Set(w.Map.roofGrid, "roofGrid", Enumerable.Repeat(new RoofDef { isNatural = true, isThickRoof = true }, w.Map.Area).ToArray());
                    w.Map.glowGrid = Blank<GlowGrid>(); Set(w.Map.glowGrid, "map", w.Map);
                    DarknessOffset = scenario == "floor" ? -.9f : scenario == "upperClamp" ? .8f : .15f;
                }
                if (scenario == "shooterDistance") w.Verb.verbProps.canGoWild = true;
                var native = w.Report(); Check.Equal(true, w.Bind(), "bind"); var actual = w.Report(); SameExceptGas(native, actual); Near(.712f, Gas(actual), "gas alone adjusted");
                float shooter = (float)typeof(ShotReport).GetField("factorFromShooterAndDist", Flags)!.GetValue(actual)!;
                float weather = (float)typeof(ShotReport).GetField("factorFromWeather", Flags)!.GetValue(actual)!;
                float offset = (float)typeof(ShotReport).GetField("offsetFromDarkness", Flags)!.GetValue(actual)!;
                float size = (float)typeof(ShotReport).GetField("factorFromTargetSize", Flags)!.GetValue(actual)!;
                float standard = Math.Max(.0201f, shooter * WeaponAccuracy * weather * .712f * (scenario == "execution" ? 7.5f : 1) + offset);
                Near(standard, actual.AimOnTargetChance_StandardTarget, "native additive darkness and floor ordering");
                Near(standard * size * (scenario == "posture" ? .5f : 1), actual.AimOnTargetChance, "native size/posture ordering");
                Near(Math.Clamp(actual.AimOnTargetChance * actual.PassCoverChance, 0, 1), actual.TotalEstimatedHitChance, "native final clamp");
                if (scenario == "darkness") Near(.15f, offset, "native indoor-dark predicate contributed additive stat");
                if (scenario == "floor") Near(.0201f, actual.AimOnTargetChance_StandardTarget, "minimum floor preserved");
                if (scenario == "upperClamp") Near(1, actual.TotalEstimatedHitChance, "upper clamp preserved");
                if (scenario == "smallSize") Near(.5f, size, "native lower target-size clamp");
                if (scenario == "largeSize") Near(2, size, "native upper target-size clamp");
                if (scenario == "shooterDistance") Near((float)Math.Pow(.97f, 10), shooter, "native shooter distance exponent");
            }));
        yield return new("ReforgeAshReader.RepeatedReportsLeaveCareerAndResources", f => Run(w =>
        {
            var magic = new MagicData { MagicUserXP = 135 }; var comp = new CompAbilityUserMagic { parent = w.Pawn }; Set(comp, "magicData", magic);
            Set(w.Pawn, "comps", new List<ThingComp> { comp });
            var mana = Blank<Need_Mana>(); Set(mana, "curLevelInt", .6f); w.Pawn.needs = new Pawn_NeedsTracker(w.Pawn); w.Pawn.needs.AllNeeds.Add(mana);
            string career = Save(f, w.Pawn); Check.Equal(true, w.Bind(), "bind");
            for (int i = 0; i < 10; i++) Near(.712f, Gas(w.Report()), "stable independent native reports");
            Check.Equal(career, Save(f, w.Pawn), "no ledger/XP/cooldown/source state mutation or saved passive evidence");
            Near(.6f, mana.CurLevel, "no mana mutation"); Check.Equal(135, magic.MagicUserXP, "Classic XP unchanged"); Check.Same(magic, comp.MagicData, "same Classic resource owner");
        }));
    }

    static bool Synthetic(ref ShotReport __result)
    {
        object report = default(ShotReport); typeof(ShotReport).GetField("factorFromCoveringGas", Flags)!.SetValue(report, .7f);
        __result = (ShotReport)report; return false;
    }
    sealed class OrdinarySubclass : Verb_Shoot { }
    sealed class AbilitySubclass : AbilityUser.Verb_UseAbility { }

    static void Run(Action<World> action, int rank = 1, int days = 44)
    {
        var oldGame = Current.Game;
        var designationDefs = DefDatabase<DesignationDef>.AllDefsListForReading.ToArray();
        var configuration = T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;
        var mode = configuration.GetType().GetField("<ActiveMode>k__BackingField", Flags)!;
        var previous = mode.GetValue(configuration);
        var biotech = typeof(ModsConfig).GetField("biotechActive", Flags)!; var previousBiotech = biotech.GetValue(null);
        var ideology = typeof(ModsConfig).GetField("ideologyActive", Flags)!; var previousIdeology = ideology.GetValue(null);
        var stats = new[] { "AccuracyTouch", "AccuracyShort", "AccuracyMedium", "AccuracyLong", "RangedWeapon_RangeMultiplier", "ShootingAccuracyPawn", "ShootingAccuracyFactor_Touch", "ShootingAccuracyFactor_Short", "ShootingAccuracyFactor_Medium", "ShootingAccuracyFactor_Long", "ShootingAccuracyIndoorsDarkOffset" }
            .Select(name => typeof(StatDefOf).GetField(name)!).Select(field => (field, prior: field.GetValue(null))).ToArray();
        using var hooks = new Hooks();
        try
        {
            foreach (var (field, prior) in stats) field.SetValue(null, new StatDef { defName = field.Name });
            // Native equipment ownership removes stale designations. A single
            // empty definition lets its otherwise empty native manager exist.
            if (DefDatabase<DesignationDef>.DefCount == 0) DefDatabase<DesignationDef>.Add(new DesignationDef { defName = "AshReaderEmptyDesignation" });
            mode.SetValue(configuration, "Reforge"); NativeReports = 0; WeaponAccuracy = .8f; DarknessOffset = 0; SupplyDarkness = false;
            action(new World(rank, days));
        }
        finally
        {
            mode.SetValue(configuration, previous); biotech.SetValue(null, previousBiotech); ideology.SetValue(null, previousIdeology);
            foreach (var (field, prior) in stats) field.SetValue(null, prior);
            DefDatabase<DesignationDef>.Clear(); foreach (var def in designationDefs) DefDatabase<DesignationDef>.Add(def);
            Current.Game = oldGame;
        }
    }

    sealed class World
    {
        internal readonly Map Map;
        internal readonly Pawn Pawn;
        internal readonly ThingWithComps Weapon;
        internal readonly CompEquippable Equippable;
        internal readonly Verb_Shoot Verb;
        internal readonly object Archive, Ledger, Registry;
        internal readonly Array Selectors;
        internal readonly IntVec3 SmokeCell = new(8, 0, 5);
        internal LocalTargetInfo Target = new IntVec3(15, 0, 5);
        internal World(int rank, int days)
        {
            Current.Game = Blank<Game>();
            Set(Current.Game, "tickManager", new TickManager()); Set(Find.TickManager, "ticksGameInt", 100);
            var world = Blank<RimWorld.Planet.World>(); world.factionManager = new FactionManager(); Set(Current.Game, "worldInt", world);
            Map = Blank<Map>(); Map.info = new MapInfo { Size = new(50, 1, 50) };
            Set(Current.Game, "maps", new List<Map> { Map });
            Map.cellIndices = new CellIndices(Map); Map.thingGrid = new ThingGrid(Map); Map.edificeGrid = new EdificeGrid(Map);
            Map.coverGrid = new CoverGrid(Map); Map.fogGrid = new FogGrid(Map); Map.roofGrid = new RoofGrid(Map); Map.gasGrid = new GasGrid(Map);
            Map.designationManager = new DesignationManager(Map);
            Map.weatherManager = Blank<WeatherManager>(); Map.weatherManager.map = Map;
            Map.weatherManager.curWeather = Map.weatherManager.lastWeather = new WeatherDef { accuracyMultiplier = .9f };
            var def = Blank<ThingDef>(); def.defName = "AshReaderHuman"; def.category = ThingCategory.Pawn; def.size = new(1, 1);
            def.race = new RaceProperties { intelligence = Intelligence.Humanlike };
            Pawn = new Pawn { def = def, thingIDNumber = 101, kindDef = new PawnKindDef { race = def } };
            Pawn.health = new Pawn_HealthTracker(Pawn); Pawn.guest = new Pawn_GuestTracker(Pawn); Pawn.mindState = new Verse.AI.Pawn_MindState(Pawn);
            Set(Pawn, "factionInt", new Faction { def = new FactionDef { defName = "AshReaderPlayer", isPlayer = true } });
            Set(Pawn, "mapIndexOrState", (sbyte)0); Set(Pawn, "positionInt", new IntVec3(5, 0, 5));
            Pawn.equipment = new Pawn_EquipmentTracker(Pawn); Map.thingGrid.Register(Pawn);
            var weaponDef = Blank<ThingDef>(); weaponDef.defName = "AshReaderGun"; weaponDef.category = ThingCategory.Item; weaponDef.size = new(1, 1);
            var props = new VerbProperties { verbClass = typeof(Verb_Shoot), range = 40, requireLineOfSight = true, canGoWild = false, hasStandardCommand = true };
            Set(weaponDef, "verbs", new List<VerbProperties> { props }); weaponDef.equipmentType = EquipmentType.Primary; weaponDef.stackLimit = 1;
            Weapon = new ThingWithComps { def = weaponDef, thingIDNumber = 201 };
            Equippable = new CompEquippable { parent = Weapon }; Set(Weapon, "comps", new List<ThingComp> { Equippable });
            Verb = new Verb_Shoot { caster = Pawn, verbProps = props, verbTracker = Equippable.verbTracker };
            Set(Equippable.verbTracker, "verbs", new List<Verb> { Verb });
            Pawn.equipment.AddEquipment(Weapon);
            Check.Same(Pawn.equipment, Weapon.ParentHolder, "native equipment tracker owns the weapon");
            Check.Same(Equippable, Verb.DirectOwner, "actual equipped CompEquippable owns verb tracker");
            if (days == 0)
            {
                Ledger = Activator.CreateInstance(T("ProgressionLedger"), ["ash-reader-early"])!;
                Ledger.GetType().GetMethod("ActivateFamily")!.Invoke(Ledger, ["InnerFire"]);
                var receipt = Activator.CreateInstance(T("ContributionReceipt"), ["early", 1L, "InnerFire", "Work", 100000L, "project", 2500L])!;
                Check.Equal(100000L, (long)Ledger.GetType().GetMethod("Credit")!.Invoke(Ledger, [receipt, 1L])!, "earned level2");
            }
            else Ledger = Helper(typeof(ReforgeTreeTests), "Earn", days, "InnerFire")!;
            for (int i = 0; i < rank; i++) Buy();
            Archive = Call("PawnCareerRepository", "Attach", Pawn, Ledger)!;
            var entry = Helper(typeof(ReforgeAuthorityTests), "Entry", "fire", "InnerFire", "fire.reforge", "v1", "Ready", null)!;
            Registry = Helper(typeof(ReforgeAuthorityTests), "Registry", (object)new[] { entry })!;
            Selectors = (Array)Helper(typeof(ReforgeAuthorityTests), "Items", "CareerSelector", new[] { Helper(typeof(ReforgeAuthorityTests), "Selector", "Fire")! })!;
            Archive.GetType().GetMethod("AttachBinding", Flags)!.Invoke(Archive, [Helper(typeof(ReforgeAuthorityTests), "Resolution", Registry, "Reforge")]);
            Map.gasGrid.SetDirect(SmokeCell, 100, 0, 0, 0);
        }
        internal void Buy() => Check.Equal(true, (bool)Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(Ledger, ["InnerFire", "Passive3", false])!, "actual earned Passive3 purchase");
        internal bool Bind() => (bool)Call("AshReader", "TryBind", Pawn, Archive, Registry, "Reforge", Selectors)!;
        internal ShotReport Report() => ShotReport.HitReportFor(Pawn, Verb, Target);
        internal Pawn OtherPawn(int id)
        {
            var pawn = new Pawn { def = Pawn.def, thingIDNumber = id, kindDef = Pawn.kindDef };
            pawn.health = new Pawn_HealthTracker(pawn); pawn.guest = new Pawn_GuestTracker(pawn); pawn.equipment = new Pawn_EquipmentTracker(pawn); pawn.mindState = new Verse.AI.Pawn_MindState(pawn);
            Set(pawn, "factionInt", Pawn.Faction); Set(pawn, "mapIndexOrState", (sbyte)0); Set(pawn, "positionInt", Pawn.Position);
            return pawn;
        }
        internal void Wall()
        {
            var def = Blank<ThingDef>(); def.defName = "AshReaderWall"; def.size = new(1, 1); def.fillPercent = 1; def.blockLight = true; def.category = ThingCategory.Building;
            for (int z = 0; z < Map.Size.z; z++) { var wall = new Building { def = def }; Set(wall, "positionInt", new IntVec3(10, 0, z)); Set(wall, "mapIndexOrState", (sbyte)0); Map.edificeGrid.Register(wall); }
        }
        internal void Cover()
        {
            var def = Blank<ThingDef>(); def.defName = "AshReaderCover"; def.size = new(1, 1); def.fillPercent = .5f; def.category = ThingCategory.Building;
            var cover = new Building { def = def }; Set(cover, "positionInt", new IntVec3(14, 0, 5)); Set(cover, "mapIndexOrState", (sbyte)0); Map.thingGrid.Register(cover); Map.coverGrid.Register(cover);
        }
    }

    sealed class Hooks : IDisposable
    {
        readonly object harmony;
        readonly Type ht, hm;
        readonly string id = "ash-reader.tests." + Guid.NewGuid();
        internal Hooks(bool production = true)
        {
            var asm = Assembly.Load("0Harmony"); ht = asm.GetType("HarmonyLib.Harmony")!; hm = asm.GetType("HarmonyLib.HarmonyMethod")!;
            harmony = Activator.CreateInstance(ht, id)!;
            Patch(typeof(BuildableDef).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null)!, nameof(QuietConstruction));
            Patch(typeof(StatExtension).GetMethods().Single(m => m.Name == "GetStatValue" && m.GetParameters()[0].ParameterType == typeof(Thing)), nameof(Stats));
            Patch(typeof(GlowGrid).GetMethod("GroundGlowAt")!, nameof(GroundGlow));
            Patch(typeof(ShotReport).GetMethod("HitReportFor")!, nameof(Observed), true);
            if (production && Optional("AshReaderShotReportPatch") is Type type)
            {
                var processor = ht.GetMethod("CreateClassProcessor")!.Invoke(harmony, [type])!;
                processor.GetType().GetMethod("Patch")!.Invoke(processor, null);
            }
        }
        internal void Patch(MethodBase original, string method, bool postfix = false)
        {
            var hook = Activator.CreateInstance(hm, typeof(ReforgeAshReaderTests).GetMethod(method, Flags)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony, [original, postfix ? null : hook, postfix ? hook : null, null, null]);
        }
        public void Dispose() => ht.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }
}
