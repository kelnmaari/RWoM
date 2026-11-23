using System.Reflection;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class CareerFiniteTests
{
    public static IEnumerable<TestCase> Cases()
    {
        (string career, string[] skills)[] classes = [
            ("apothecary", ["ApothecaryAntitoxin", "ApothecaryGoldenHour"]),
            ("bladedancer", ["BladePassage", "BladeSevenSteps"]),
            ("commander", ["CommanderWorkCrew", "CommanderRally", "CommanderOperationEvac", "CommanderOperationAid"]),
            ("faceless", ["FacelessEcho"]),
            ("gladiator", ["GladiatorManeuver", "GladiatorSweep"]),
            ("monk", ["MonkPalmSeal", "MonkSilentMeridian"]),
            ("psionic", ["PsionicKineticCrucible"]),
            ("ranger", ["RangerBreakthrough", "RangerSafeTrail"]),
            ("sniper", ["SniperArmorFracture", "SniperAimedShot", "SniperSingleOpening"]),
            ("supersoldier", ["SuperSoldierFieldDressing"])
        ];
        foreach (var (career, skills) in classes)
            foreach (string name in skills)
                yield return new("CareerFinite." + name, f => CheckRanks(f, career, "TM_" + name));
    }

    private static void CheckRanks(RuntimeFixture fixture, string career, string id)
    {
        LoadBaseDefinitions(fixture);
        var p = PawnWithComps(false, true);
        var comp = new CompClassProgression { parent = p.pawn };
        p.pawn.AllComps.Add(comp);
        comp.BeginNewProgression(Vocation.Warrior);
        p.might.MightData.MightAbilityPoints = 6;
        Check.Equal(false, FiniteSkillTrees.TryBuy(p.pawn, id, 0, 0), "needs its own career");
        comp.State.TryAddFoundation("rwom." + career, DisciplineDomain.Might);
        var path = comp.State.Find("rwom." + career)!;
        Set(path, "stage", InitiationStage.Ascended);
        switch (career)
        {
            case "apothecary": SetFlag(path, "ApothecaryProgress", "GoldenHour"); break;
            case "bladedancer": Select(path, "BladeUltimate", "SevenSteps"); break;
            case "commander": SetFlag(path, "CommanderData", "Operation"); break;
            case "gladiator": Set(path, "GladiatorManeuver", true); Set(path, "Attack", GladiatorAttack.Sweep); break;
            case "monk": SetFlag(path, "MonkDisciplineData", "Meridian"); break;
            case "psionic": SetFlag(path, "PsionicProgress", "Crucible"); break;
            case "ranger": path.RecordCompletedTrial("rwom.ranger.routes"); Select(path, "RangerUltimate", "Breakthrough"); break;
            case "sniper": Set(path, "ShotChoice", SniperShotChoice.Aimed); Select(path, "SniperUltimate", "SingleOpening"); break;
        }
        string owner = id == "TM_CommanderOperationAid" ? "TM_CommanderOperationEvac" : id;
        for (int line = 0; line < 2; line++)
        {
            for (int before = 0; before < 3; before++)
            {
                Check.Equal(before, FiniteSkillTrees.Rank(p.pawn, owner, line), "read canonical rank");
                Check.Equal(true, FiniteSkillTrees.TryBuy(p.pawn, id, line, before), "buy from original owner");
                Check.Equal(false, FiniteSkillTrees.TryBuy(p.pawn, id, line, before), "stale purchase");
                if (line == 0 && id == "TM_BladePassage")
                    Check.Equal((float)(7 + before), new Verb_BladePassage { caster = p.pawn }.EffectiveRange, "actual passage reach");
                if (line == 1 && id.StartsWith("TM_CommanderOperation", StringComparison.Ordinal))
                {
                    var range = PrivateApi("CareerFiniteSkills", "OperationRange");
                    Check.Equal(new[] {15,15,16}[before], (int)range.Invoke(null, [p.pawn])!, "both operation variants use one cast range");
                }
            }
            Check.Equal(false, FiniteSkillTrees.TryBuy(p.pawn, id, line, 3), "cap");
        }
        Check.Equal(0, p.might.MightData.MightAbilityPoints, "six ranks spend six points");
        var state = comp.State;
        string file = Path.Combine(fixture.WorkingDirectory, "finite-" + id + ".xml");
        try { Scribe.saver.InitSaving(file, "test"); Scribe_Deep.Look(ref state, "state"); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        state = null!;
        try { Scribe.loader.InitLoading(file); Scribe_Deep.Look(ref state, "state"); Scribe.loader.FinalizeLoading(); }
        finally { Scribe.ForceStop(); }
        Set(comp, "state", state);
        Check.Equal(3, FiniteSkillTrees.Rank(p.pawn, id, 0), "loaded first line");
        Check.Equal(3, FiniteSkillTrees.Rank(p.pawn, id, 1), "loaded second line");
    }

    private static MethodInfo PrivateApi(string type, string method) => typeof(DisciplineProgress).Assembly
        .GetType("TorannMagic.ClassProgression." + type, true)!.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!;

    private static void SetFlag(DisciplineProgress path, string type, string flag)
    {
        var data = Activator.CreateInstance(typeof(DisciplineProgress).Assembly.GetType("TorannMagic.ClassProgression." + type, true)!, true)!;
        Set(data, flag, true);
        Set(path, "MartialData", data);
    }

    private static void Select(DisciplineProgress path, string field, string value)
    {
        var member = typeof(DisciplineProgress).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!;
        member.SetValue(path, Enum.Parse(member.FieldType, value));
    }
}
