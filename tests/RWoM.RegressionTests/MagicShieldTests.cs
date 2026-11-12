using System.Reflection;
using System.Runtime.CompilerServices;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class MagicShieldTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("MagicShield.UnspawnedExpiresNormally", _ => Expires());
        yield return new("MagicShield.UnspawnedSeverityLossSkipsEffects", _ => SeverityLoss());
        yield return new("PaladinShield.SaveLoadPreservesRemainingDuration", PaladinDuration);
        yield return new("PaladinShield.LegacySavePreservesRemainingDuration", f=>PaladinDuration(f,true));
        yield return new("PaladinShield.SaveBeforeFirstTickInitializes", f=>PaladinDuration(f,false,true));
    }

    private static HediffComp_MagicShield Create()
    {
        // No map or graphics services: this is the world-pawn state from the report.
        var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName = "ShieldWorldPawn";
        def.size = new IntVec2(1, 1);
        var pawn = new Pawn { def = def };
        var hediff = new HediffWithComps { pawn = pawn };
        return new HediffComp_MagicShield { parent = hediff };
    }

    private static void Expires()
    {
        var shield = Create();
        float adjustment = 0;
        for (int tick = 0; tick < 2699; tick++)
        {
            shield.CompPostTick(ref adjustment);
            Check.Equal(0f, adjustment, "shield must not expire early off-map");
        }
        Check.Equal(1f, shield.Energy, "world pawn timer must advance");
        shield.CompPostTick(ref adjustment);
        Check.Equal(-10f, adjustment, "normal removal requested at expiry");
        Check.Equal(0f, shield.Energy, "expired shield energy");
    }

    private static void SeverityLoss()
    {
        var shield = Create();
        // Simulate a recorded hit between ticks; avoid a real damage/map pipeline.
        typeof(HediffComp_MagicShield).GetField("lastSev", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(shield, 1f);
        float adjustment = 0;
        shield.CompPostTick(ref adjustment);
        Check.Equal(2699f, shield.Energy, "hit visuals must not interrupt world pawn ticking");
        Check.Equal(0f, adjustment, "hit must not force early expiry");
    }

    public sealed class PaladinEnvelope : IExposable
    {
        public HediffComp_Shield Shield = new();
        public void ExposeData() => Shield.CompExposeData();
    }
    private static void PaladinDuration(RuntimeFixture f) => PaladinDuration(f,false);
    private static void PaladinDuration(RuntimeFixture f,bool legacy,bool fresh=false)
    {
        var culture=System.Globalization.CultureInfo.CurrentCulture;
        try { System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;PaladinDurationCore(f,legacy,fresh); }
        finally { System.Globalization.CultureInfo.CurrentCulture=culture; }
    }
    private static bool SkipMaterial() => false;
    private static void PaladinDurationCore(RuntimeFixture f,bool legacy,bool fresh)
    {
        // Other fixtures register synthetic mod packs without asset directories.
        // Initialize graphics statics without consulting those fake bundles.
        var packs=LoadedModManager.RunningModsListForReading.ToArray();
        var harmonyType=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        var id="rwom.paladinshield.material."+Guid.NewGuid();var harmony=Activator.CreateInstance(harmonyType,id)!;
        try
        {
            var hook=Activator.CreateInstance(harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(MagicShieldTests).GetMethod(nameof(SkipMaterial),BindingFlags.NonPublic|BindingFlags.Static)!)!;
            foreach(var method in typeof(MaterialPool).GetMethods().Where(m=>m.Name==nameof(MaterialPool.MatFrom)))harmonyType.GetMethod("Patch")!.Invoke(harmony,[method,hook,null,null,null]);
            LoadedModManager.RunningModsListForReading.Clear();RuntimeHelpers.RunClassConstructor(typeof(HediffComp_Shield).TypeHandle);
        }
        finally { LoadedModManager.RunningModsListForReading.AddRange(packs);harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony,[id]); }
        var value=new PaladinEnvelope();
        typeof(HediffComp_Shield).GetField("energy",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(value.Shield,fresh?0f:.25f);
        typeof(HediffComp_Shield).GetField("initializing",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(value.Shield,fresh);
        var file=Path.Combine(f.WorkingDirectory,"paladin-shield-duration.xml");
        try { Scribe.saver.InitSaving(file,"regression");Scribe_Deep.Look(ref value,"data");Scribe.saver.FinalizeSaving(); } finally { Scribe.ForceStop(); }
        if(legacy)
        {
            var doc=System.Xml.Linq.XDocument.Load(file);
            foreach(var node in doc.Descendants("TM_shieldInitializing").ToList())node.Remove();doc.Save(file);
        }
        PaladinEnvelope loaded=null!;
        try { Scribe.loader.InitLoading(file);Scribe_Deep.Look(ref loaded,"data");Scribe.loader.FinalizeLoading(); } finally { Scribe.ForceStop(); }
        var pawn=GrimoireProgressionTests.PawnWithComps(false,false).pawn;
        loaded.Shield.parent=new HediffWithComps {pawn=pawn};
        float adjustment=0;loaded.Shield.CompPostTick(ref adjustment);
        float expected=fresh?.5f:.25f;
        Check.Equal(true,loaded.Shield.Energy<expected&&loaded.Shield.Energy>expected-.001f,"loaded shield must consume its remaining timer instead of restarting");
        Check.Equal(0f,adjustment,"loaded active shield remains active");
    }
}
