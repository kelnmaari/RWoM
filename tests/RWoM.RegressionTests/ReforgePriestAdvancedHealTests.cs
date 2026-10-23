using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

internal static class ReforgePriestAdvancedHealTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), "owned Priest " + name);
    static object? Call(string type, string method, params object?[] args) => T(type).GetMethod(method, F)!.Invoke(null, args);
    static V Get<V>(object value, string name) => (V)value.GetType().GetProperty(name, F)!.GetValue(value)!;
    static object Policy(int rank = 3, int hands = 0, int kind = 0) => Call("PriestCorePolicy", "Create", Enum.ToObject(T("PriestCoreKind"), kind), rank, hands, 1f)!;
    static object? Create(World w, Func<bool>? authority = null, object? policy = null, Pawn? target = null)
        => Call("PriestAdvancedHeal", "Create", w.Caster, target ?? w.Patient, policy ?? Policy(), authority);
    static object Ready(World w, Func<bool>? authority = null, object? policy = null, Pawn? target = null)
        => Check.NotNull(Create(w, authority ?? (() => true), policy, target), "closed AH prepared");
    static object Execute(object op) => op.GetType().GetMethod("Execute", F)!.Invoke(op, null)!;
    static bool Valid(World w, int mode = 0, Pawn? target = null) => (bool)Call("SupportPatientPolicy", "Valid", w.Caster, target ?? w.Patient, Enum.ToObject(T("SupportPatientMode"), mode))!;
    static void Near(float x, float y, string why) => FleshStatTests.Near(x, y, why);
    static void Result(object result, float hp, int wounds, int seals, bool authority = true, bool completed = true)
    {
        Near(hp, Get<float>(result, "RestoredHp"), "bounded native restoration");
        Check.Equal(wounds, Get<int>(result, "WoundOperations"), "positive wound operations");
        Check.Equal(seals, Get<int>(result, "SealedParts"), "native seals are separate utility");
        Check.Equal(authority, Get<bool>(result, "AuthorityCurrent"), "current authority");
        Check.Equal(completed, Get<bool>(result, "NativeOperationsCompleted"), "native completion");
    }
    public static IEnumerable<TestCase> Cases() => CasesCore().Select(test => new TestCase(test.Name, f =>
    { T("SupportPatientPolicy"); T("PriestAdvancedHeal"); test.Body(f); }));
    static IEnumerable<TestCase> CasesCore()
    {
        foreach (var v in new[] { (0, 0, 12.6f), (1, 0, 25.2f), (3, 5, 46.2f) })
            yield return new("ReforgePriestAdvancedHeal.AuthoredCap." + v.Item1 + "." + v.Item2, _ =>
            {
                using var w = new World(); var injury = w.Wound(100); var op = Ready(w, policy: Policy(v.Item1, v.Item2));
                Result(Execute(op), v.Item3, 1, 0); Near(100 - v.Item3, injury.Severity, "actual native Heal obeys closed rank and Hands");
                Result(Execute(op), 0, 0, 0, false, false); Check.Equal(1, w.HealOrder.Count, "one-use whole cast");
            });
        yield return new("ReforgePriestAdvancedHeal.OrderAndWholeCastBudget", _ =>
        {
            using var w = new World(); var a = w.Wound(10, id: 30); var b = w.Wound(20, id: 20); var c = w.Wound(20, id: 10);
            Result(Execute(Ready(w)), 42, 3, 0);
            Check.Equal("10,20,30", string.Join(',', w.HealOrder), "descending severity then native ID");
            Near(8, a.Severity, "remaining budget only on final native wound"); Near(0, b.Severity, "second tie"); Near(0, c.Severity, "first tie");
        });
        yield return new("ReforgePriestAdvancedHeal.FivePerPartAndSevenShared", _ =>
        {
            using var w = new World(); for (int i = 0; i < 7; i++) w.Wound(1, part: w.Parts[0]);
            var sixth = w.Wound(1, part: w.Parts[1]); var seal = w.Missing(w.Parts[2]); var extra = w.Missing(w.Parts[3]);
            Result(Execute(Ready(w)), 6, 6, 1); Near(0, sixth.Severity, "other part uses sixth wound slot");
            Check.Equal(false, seal.IsFresh, "seventh shared operation seals first anatomy"); Check.Equal(true, extra.IsFresh, "eighth shared operation denied");
            Check.Equal(2, w.Patient.health.hediffSet.hediffs.OfType<Hediff_Injury>().Count(x => x.Severity == 1), "sixth and seventh wound on same part remain");
        });
        yield return new("ReforgePriestAdvancedHeal.ExhaustedHpStillSealsAndNeverRegrows", _ =>
        {
            using var w = new World(); w.Wound(100); var m = w.Missing(w.Parts[2]); var child = w.Child(w.Parts[2]); var nested = w.Missing(child);
            var scar = w.Wound(5, part: w.Parts[1]); scar.comps.Add(new HediffComp_GetsPermanent { parent = scar, props = new HediffCompProperties_GetsPermanent(), IsPermanent = true });
            Result(Execute(Ready(w)), 42, 1, 2); Near(5, scar.Severity, "permanent scar remains");
            Check.Equal(false, m.IsFresh, "actual native IsFresh setter"); Check.Equal(false, nested.IsFresh, "missing ancestor legitimate for seal");
            Check.Equal(true, w.Patient.health.hediffSet.PartIsMissing(w.Parts[2]), "seal does not regrow anatomy");
        });
        yield return new("ReforgePriestAdvancedHeal.SealOnlyZeroHpAndStableAnatomyOrder", _ =>
        {
            using var w = new World(); var reverse = w.Parts.AsEnumerable().Reverse().Select(p => w.Missing(p)).ToArray();
            Result(Execute(Ready(w)), 0, 0, 7);
            Check.Equal(false, reverse.Last().IsFresh, "first actual anatomy sealed"); Check.Equal(true, reverse.First().IsFresh, "eighth actual anatomy untouched");
        });
        yield return new("ReforgePriestAdvancedHeal.SupportRelationships", _ =>
        {
            using var w = new World(); Check.Equal(true, Valid(w), "same faction"); Check.Equal(true, Valid(w, 1), "allied mode same faction");
            w.Relationship(FactionRelationKind.Ally); Check.Equal(true, Valid(w), "actual faction ally"); Check.Equal(true, Valid(w, 1), "allied narrow accepts ally");
            w.Relationship(FactionRelationKind.Neutral); Check.Equal(false, Valid(w), "neutral stranger refused");
            w.Host(GuestStatus.Guest); Check.Equal(true, Valid(w), "native hosted neutral guest care"); Check.Equal(false, Valid(w, 1), "narrow mode excludes guest");
            w.Relationship(FactionRelationKind.Hostile); Check.Equal(false, Valid(w), "enemy free guest cannot claim mere host status");
            w.Host(GuestStatus.Prisoner); Check.Equal(true, Valid(w), "enemy-faction prisoner in actual custody"); Check.Equal(false, Valid(w, 1), "narrow mode excludes prisoner");
            FleshStatTests.Set(w.Patient.guest, "hostFactionInt", w.OtherFaction); Check.Equal(false, Valid(w), "other faction custody refused");
            FleshStatTests.Set(w.Patient, "factionInt", null!); w.Host(GuestStatus.Guest); Check.Equal(true, Valid(w), "explicit factionless native care guest");
            FleshStatTests.Set(w.Patient.guest, "hostFactionInt", null!); Check.Equal(false, Valid(w), "factionless stranger refused");
            FleshStatTests.Set(w.Caster, "factionInt", null!); Check.Equal(true, Valid(w, target: w.Caster), "self allowed without faction"); Check.Equal(false, Valid(w), "null caster faction cannot care for stranger");
        });
        yield return new("ReforgePriestAdvancedHeal.DownedSelfAndSupportedAnimal", _ =>
        {
            using var w = new World(); FleshStatTests.Set(w.Patient.health, "healthState", PawnHealthState.Down); w.Wound(2);
            Result(Execute(Ready(w)), 2, 1, 0); w.Patient.def.race.intelligence = Intelligence.Animal; Check.Equal(true, Valid(w), "native flesh animal valid");
            w.Wound(2, patient: w.Caster); Result(Execute(Ready(w, target: w.Caster)), 2, 1, 0);
        });
        yield return new("ReforgePriestAdvancedHeal.NativeRefusalsCauseZeroHarm", _ =>
        {
            foreach (string why in new[] { "mech", "undead", "foreignmap", "unspawned", "dead", "destroyed", "foreignbody", "outofbounds", "hostile", "casterdown", "polymorph" })
            {
                using var w = new World(); var injury = w.Wound(10); w.Mutate(why);
                Check.Equal<object?>(null, Create(w, () => true), "native " + why + " refuses"); Near(10, injury.Severity, "invalid target receives zero harm or healing"); Check.Equal(0, w.HealOrder.Count, "no native effect");
            }
        });
        yield return new("ReforgePriestAdvancedHeal.StrictRangeNoLosAndDistanceFreePatientPolicy", _ =>
        {
            using var w = new World(); w.Wound(1); w.Position(w.Patient, new(35, 0, 10));
            Check.Equal(true, Valid(w), "patient validity independent of cast range"); Check.Equal<object?>(null, Create(w, () => true), "exact25 rejected");
            w.Position(w.Patient, new(34, 0, 10)); Result(Execute(Ready(w)), 1, 1, 0);
            // Map has no fog, path, roof or LOS grids. Successful execution exercises the authored no-LOS contract.
        });
        yield return new("ReforgePriestAdvancedHeal.StaleSnapshotAndCallbackCreatedWoundsExcluded", _ =>
        {
            using var w = new World(); var first = w.Wound(3); var stale = w.Wound(2); var replaced = w.Wound(1); var missing = w.Missing(w.Parts[4]);
            w.Callback(first).After = () =>
            {
                stale.Severity = 5; w.Patient.health.hediffSet.hediffs.Remove(replaced); w.Wound(50, id: replaced.loadID);
                w.Patient.health.hediffSet.hediffs.Remove(missing); w.Missing(missing.Part, id: missing.loadID); w.Wound(99);
            };
            Result(Execute(Ready(w)), 3, 1, 0); Near(5, stale.Severity, "mutated original skipped"); Check.Equal(1, w.HealOrder.Count, "no callback-created or replaced target admitted");
        });
        yield return new("ReforgePriestAdvancedHeal.ReentrantGuardAndNativeCallbackSpent", _ =>
        {
            using var w = new World(); var first = w.Wound(30); w.Wound(20); object? op = null;
            op = Ready(w, () => { if (op != null) Result(Execute(op), 0, 0, 0, false, false); return true; });
            w.Callback(first).After = () => Result(Execute(op!), 0, 0, 0, false, false);
            Result(Execute(op), 42, 2, 0); Check.Equal(2, w.HealOrder.Count, "guard/native reentry cannot exceed bounded once-only whole cast");
        });
        yield return new("ReforgePriestAdvancedHeal.AuthorityLossAndNativeRelationshipChangeStop", _ =>
        {
            foreach (bool loseAuthority in new[] { true, false })
            {
                using var w = new World(); bool authorized = true; var first = w.Wound(3); var later = w.Wound(2); var missing = w.Missing(w.Parts[4]);
                w.Callback(first).After = () => { if (loseAuthority) authorized = false; else w.Relationship(FactionRelationKind.Hostile); };
                var result = Execute(Ready(w, () => authorized));
                Check.Equal(1, w.HealOrder.Count, "change stops later wounds and seals"); Near(2, later.Severity, "later wound untouched"); Check.Equal(true, missing.IsFresh, "no seal after invalidation");
                Check.Equal(false, Get<bool>(result, "AuthorityCurrent"), "combined authority/native patient status lost");
            }
            foreach (string denial in new[] { "none", "authority", "native-context" })
            {
                using var w = new World(); var first = w.Wound(3); var later = w.Wound(2); var missing = w.Missing(w.Parts[4]);
                int guardCalls = 0;
                var op = Ready(w, () =>
                {
                    guardCalls++;
                    // Admission and the loop check pass. The shared Prepare's
                    // callback observes one denial, then the supplied guard would
                    // pass again if called. Native relationship loss is equally final.
                    if (denial == "native-context")
                    {
                        if (guardCalls == 3) w.Relationship(FactionRelationKind.Hostile);
                        else if (guardCalls > 3) w.Relationship(FactionRelationKind.Ally);
                    }
                    return denial != "authority" || guardCalls != 3;
                });
                var result = Execute(op);
                bool allowed = denial == "none";
                Result(result, allowed ? 5 : 0, allowed ? 2 : 0, allowed ? 1 : 0, allowed);
                Near(allowed ? 0 : 3, first.Severity, "transient Prepare denial prevents first native heal");
                Near(allowed ? 0 : 2, later.Severity, "transient Prepare denial cannot resume later wounds");
                Check.Equal(!allowed, missing.IsFresh, "transient Prepare denial cannot resume seals");
                Check.Equal(allowed ? 2 : 0, w.HealOrder.Count, "permanently true control and denied native calls");
                if (!allowed) Check.Equal(3, guardCalls, "combined guard never reevaluates after first observed refusal");
                int beforeReplay = guardCalls;
                Result(Execute(op), 0, 0, 0, false, false);
                Check.Equal(beforeReplay, guardCalls, "spent replay invokes no authority callback");
            }
        });
        yield return new("ReforgePriestAdvancedHeal.NoOpDoesNotSpendSuccessSlots", _ =>
        {
            foreach(bool uncertain in new[]{false,true})
            {
                using var capped=new World();var initial=capped.Wound(100);var later=capped.Wound(100);var seal=capped.Missing(capped.Parts[4]);
                capped.Callback(initial).After=()=>{if(uncertain)initial.def=new HediffDef{defName="PriestNaturalWound",maxSeverity=10000};else initial.Severity=100;};
                var cast=Ready(capped);var outcome=Execute(cast);
                Near(uncertain?58:100,initial.Severity,"real initial native Heal occurs before identity uncertainty/net-noop");
                Near(uncertain?100:58,later.Severity,"untrusted native observation cannot refund requested HP into later wound");
                Check.Equal(uncertain,seal.IsFresh,"uncertainty stops later seals; trusted noop still allows utility");
                Check.Equal(uncertain?1:2,capped.HealOrder.Count,"whole cast stops after uncertain native result");
                Result(outcome,uncertain?0:42,uncertain?0:1,uncertain?0:1,true,!uncertain);
                Result(Execute(cast),0,0,0,false,false);
            }
            using var w = new World(); var first = w.Wound(3); w.Callback(first).After = () => first.Severity = 3;
            for (int i = 0; i < 6; i++) w.Missing(w.Parts[i + 1]);
            Result(Execute(Ready(w)), 0, 0, 6); Near(3, first.Severity, "actual observed no-op supplies no HP or success slot");
        });
        yield return new("ReforgePriestAdvancedHeal.ExceptionsSpendWholeCast", _ =>
        {
            foreach (bool native in new[] { true, false })
            {
                using var w = new World(); var injury = w.Wound(3); bool throwing = false; var expected = new InvalidOperationException("bounded AH callback uncertainty");
                var op = Ready(w, () => throwing && !native ? throw expected : true); throwing = true;
                if (native) w.Callback(injury).After = () => throw expected;
                try { Execute(op); throw new Exception("uncertain callback swallowed"); } catch (TargetInvocationException e) when (ReferenceEquals(e.InnerException, expected)) { }
                throwing = false; Result(Execute(op), 0, 0, 0, false, false); Check.Equal(native ? 1 : 0, w.HealOrder.Count, "exception cannot replay cast");
            }
        });
        yield return new("ReforgePriestAdvancedHeal.InvalidIdsAndClosedFactory", _ =>
        {
            using var w = new World(); Check.Equal<object?>(null, Create(w), "authority required"); Check.Equal<object?>(null, Create(w, () => true, Policy(kind: 1)), "AH closed policy only");
            int factoryCallbacks = 0;
            Check.NotNull(Create(w, () => { factoryCallbacks++; return true; }), "native factory admission");
            Check.Equal(0, factoryCallbacks, "factory never invokes caller authority before Execute owns the latch");
            Check.Equal(false, T("PriestAdvancedHeal").GetConstructors(F).Any(c => !c.IsPrivate), "closed construction");
            var a = w.Wound(2); var b = w.Wound(1); b.loadID = a.loadID; Result(Execute(Ready(w)), 0, 0, 0, true, false);
            Near(2, a.Severity, "duplicate identities fail snapshot conservatively");
            b.loadID = -1; Result(Execute(Ready(w)), 0, 0, 0, true, false);
            Near(2, a.Severity, "unassigned negative native identity fails whole snapshot");
            // Pinned UniqueIDsManager starts nextHediffID at zero and returns it
            // before incrementing. Zero is a real native identity, unlike -1.
            b.loadID = 0; Result(Execute(Ready(w)), 3, 2, 0);
        });
        yield return new("ReforgePriestAdvancedHeal.ResultImmutableAndDormant", _ =>
        {
            using var w = new World(); var op = Ready(w); var result = Execute(op); Result(result, 0, 0, 0);
            Check.Equal(true, result.GetType().GetFields(F).Where(x => !x.IsStatic).All(x => x.IsInitOnly), "result readonly");
            Check.Equal(false, result.GetType().GetProperties(F).Any(p => p.GetSetMethod(true) != null), "no result mutation");
            Check.Equal(false, op is IExposable || result is IExposable, "ephemeral mechanics cannot resume after reload");
        });
    }
    public sealed class CallbackComp : HediffComp
    {
        public Action? After;
        public override void CompPostInjuryHeal(float amount) { active!.HealOrder.Add(parent.loadID); After?.Invoke(); }
    }
    static World? active;
    static bool Cache(HediffSet __instance) => active == null || !(ReferenceEquals(__instance, active.Patient.health.hediffSet) || ReferenceEquals(__instance, active.Caster.health.hediffSet));
    static bool State(Pawn_HealthTracker __instance) => active == null || !(ReferenceEquals(__instance, active.Patient.health) || ReferenceEquals(__instance, active.Caster.health));
    // Plain Hediff_Injury.Heal, natural eligibility, native relation/hostility/map/body APIs,
    // and native Hediff_MissingPart.IsFresh all execute. Only health notifications/cache
    // and renderer collaborators for these two headless fixture pawns are controlled.
    sealed class World : IDisposable
    {
        internal readonly Pawn Caster, Patient;
        internal readonly Faction Faction, OtherFaction;
        internal readonly List<BodyPartRecord> Parts = new();
        internal readonly List<int> HealOrder = new();
        readonly Game? previous = Current.Game;
        readonly Type ht = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id = "rwom.priest-ah.fixture." + Guid.NewGuid();
        int next = 100;
        static V Blank<V>() => (V)RuntimeHelpers.GetUninitializedObject(typeof(V));
        internal World()
        {
            Current.Game = Blank<Game>(); FleshStatTests.Set(Current.Game, "tickManager", new TickManager());
            var map = Blank<Map>(); map.info = new MapInfo { Size = new(100, 1, 100) };
            var foreignMap = Blank<Map>(); foreignMap.info = new MapInfo { Size = new(100, 1, 100) };
            FleshStatTests.Set(Current.Game, "maps", new List<Map> { map, foreignMap });
            Faction = new Faction { def = new FactionDef { defName = "PriestFaction" } }; OtherFaction = new Faction { def = new FactionDef { defName = "PriestOtherFaction" } };
            var root = new BodyPartRecord { def = new BodyPartDef { defName = "PriestRoot" } };
            var body = new BodyDef { corePart = root }; body.AllParts.Add(root);
            for (int i = 0; i < 8; i++) { var part = new BodyPartRecord { def = new BodyPartDef { defName = "PriestPart" + i }, parent = root }; root.parts.Add(part); Parts.Add(part); body.AllParts.Add(part); }
            Caster = Pawn(51, body); Patient = Pawn(52, body); Position(Caster, new(10, 0, 10)); Position(Patient, new(11, 0, 10));
            active = this; harmony = Activator.CreateInstance(ht, id)!;
            Patch(typeof(HediffSet).GetMethod("DirtyCache")!, nameof(Cache)); Patch(typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange")!, nameof(State));
        }
        Pawn Pawn(int id, BodyDef body)
        {
            var def = Blank<ThingDef>(); def.defName = "PriestHuman"; def.category = ThingCategory.Pawn; def.size = new(1, 1);
            def.race = new RaceProperties { intelligence = Intelligence.Humanlike, body = body }; FleshStatTests.Set(def.race, "fleshType", new FleshTypeDef { isOrganic = true });
            var p = new Pawn { def = def, thingIDNumber = id, kindDef = new PawnKindDef() };
            p.health = new Pawn_HealthTracker(p); p.needs = new Pawn_NeedsTracker(p); p.mindState = new Pawn_MindState(p);
            // Pinned native GetComp<T> reads comps[0] for any non-null count<3.
            // Real spawned pawns have initialized components; seed an inert actual
            // component so the fixture follows that native small-list contract.
            FleshStatTests.Set(p, "comps", new List<ThingComp> { new CompForbiddable { parent = p } });
            FleshStatTests.Set(p, "factionInt", Faction); FleshStatTests.Set(p, "mapIndexOrState", (sbyte)0);
            // Construct only the renderer collaborator required by the real native
            // missing-part setter; avoid starting the graphics/render-tree lifecycle.
            var drawer = Blank<Pawn_DrawTracker>(); drawer.renderer = Blank<PawnRenderer>();
            FleshStatTests.Set(drawer.renderer, "woundOverlays", new PawnWoundDrawer(p));
            FleshStatTests.Set(p, "drawer", drawer);
            return p;
        }
        internal void Position(Pawn p, IntVec3 position) => FleshStatTests.Set(p, "positionInt", position);
        internal Hediff_Injury Wound(float hp, BodyPartRecord? part = null, int? id = null, Pawn? patient = null)
        {
            var p = patient ?? Patient; var injury = new Hediff_Injury { pawn = p, Part = part ?? Parts[0], loadID = id ?? next++, def = new HediffDef { defName = "PriestNaturalWound", maxSeverity = 10000 } };
            injury.comps = [new CallbackComp { parent = injury, props = new HediffCompProperties() }]; injury.Severity = hp; p.health.hediffSet.hediffs.Add(injury); return injury;
        }
        internal CallbackComp Callback(Hediff_Injury h) => (CallbackComp)h.comps[0];
        internal Hediff_MissingPart Missing(BodyPartRecord part, int? id = null)
        {
            var h = new Hediff_MissingPart { pawn = Patient, Part = part, loadID = id ?? next++, def = new HediffDef { defName = "PriestMissing" } };
            FleshStatTests.Set(h, "isFreshInt", true); Patient.health.hediffSet.hediffs.Add(h); return h;
        }
        internal BodyPartRecord Child(BodyPartRecord parent)
        { var child = new BodyPartRecord { def = new BodyPartDef { defName = "PriestNested" }, parent = parent }; parent.parts.Add(child); Patient.def.race.body.AllParts.Add(child); return child; }
        internal void Relationship(FactionRelationKind kind)
        {
            FleshStatTests.Set(Patient, "factionInt", OtherFaction);
            FleshStatTests.Set(Faction, "relations", new List<FactionRelation> { new() { other = OtherFaction, kind = kind } });
            FleshStatTests.Set(OtherFaction, "relations", new List<FactionRelation> { new() { other = Faction, kind = kind } });
        }
        internal void Host(GuestStatus status)
        { Patient.guest ??= new Pawn_GuestTracker(Patient); Patient.guest.guestStatusInt = status; FleshStatTests.Set(Patient.guest, "hostFactionInt", Faction); }
        internal void Mutate(string why)
        {
            switch (why)
            {
                case "mech": FleshStatTests.Set(Patient.def.race, "fleshType", new FleshTypeDef { isOrganic = false }); Patient.def.race.intelligence = Intelligence.ToolUser; break;
                case "undead": Patient.health.hediffSet.hediffs.Add(new Hediff { pawn = Patient, def = new HediffDef { defName = "ROM_VampFixture" }, loadID = next++ }); break;
                case "foreignmap": FleshStatTests.Set(Patient, "mapIndexOrState", (sbyte)1); break;
                case "unspawned": FleshStatTests.Set(Patient, "mapIndexOrState", (sbyte)-1); break;
                case "dead": FleshStatTests.Set(Patient.health, "healthState", PawnHealthState.Dead); break;
                case "destroyed": FleshStatTests.Set(Patient, "mapIndexOrState", (sbyte)-2); break;
                case "foreignbody": Patient.def.race.body = new BodyDef(); break;
                case "outofbounds": Position(Patient, new(-1, 0, 10)); break;
                case "hostile": Relationship(FactionRelationKind.Hostile); break;
                case "casterdown": FleshStatTests.Set(Caster.health, "healthState", PawnHealthState.Down); break;
                case "polymorph": var cp = new CompPolymorph { parent = Patient }; FleshStatTests.Set(cp, "original", Caster); Patient.AllComps.Add(cp); break;
                default: throw new ArgumentException(why);
            }
        }
        void Patch(MethodBase method, string name)
        { var hm = ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!; var prefix = Activator.CreateInstance(hm, typeof(ReforgePriestAdvancedHealTests).GetMethod(name, F)!)!; ht.GetMethod("Patch")!.Invoke(harmony, [method, prefix, null, null, null]); }
        public void Dispose() { active = null; ht.GetMethod("UnpatchAll")!.Invoke(harmony, [id]); Current.Game = previous; }
    }
}
