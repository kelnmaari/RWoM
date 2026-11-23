using System.Reflection;
using RimWorld;
using TorannMagic.Odyssey;
using Verse;

namespace RWoM.RegressionTests;

internal static partial class OdysseyCombatTests
{
    private static bool shotSucceeds;
    private static int launchAttempts;

    private static bool SimulateTurretShot(ref bool __result)
    {
        launchAttempts++;
        __result = shotSucceeds;
        return false;
    }

    private static void ManaTurretPayment()
    {
        Beacon(15, 15);
        var turret = Building(16, 15);
        turret.def.defName = "TM_GravshipManaTurret";
        var bank = (CompShieldManaBuffer)Comp(turret, "ShieldManaBuffer");
        bank.Props.manaCapacity = 30;
        var receiver = (CompManaNetworkEndpoint)Comp(turret, "ManaNetworkEndpoint");
        receiver.ManaMode = ManaNetworkMode.Receive;
        receiver.PostSpawnSetup(false);
        Check.Equal(2, receiver.ManaPriority, "turret has combat priority below life support");

        var tank = Building(14, 15);
        var source = (CompMagofuelReservoir)Comp(tank, "MagofuelReservoir");
        Set(source, "storedMana", 10f);
        Comp(tank, "ManaNetworkEndpoint").PostSpawnSetup(false);
        var gun = new ThingWithComps { def = turret.def };
        var verb = new Verb_ManaTurret { caster = turret, verbProps = new VerbProperties(), verbTracker = new VerbTracker(new CompEquippable { parent = gun }) };
        var method = typeof(Verb_ManaTurret).GetMethod("TryCastShot", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool Fire() => (bool)method.Invoke(verb, null)!;
        Check.Equal(false, Fire(), "empty turret cannot draw around network scheduling");
        Set(Find.TickManager, "ticksGameInt", 60);
        map.GetComponent<MapComponent_ManaNetwork>().MapComponentTick();
        Near(0, source.StoredMana, "sending tank debited once by network");
        Near(10, bank.StoredMana, "actual receiver charged");
        // Native line of sight or ammunition failure must refund the attempted shot.
        Check.Equal(false, Fire(), "native launch rejects missing projectile");
        Near(10, bank.StoredMana, "unlaunched bolt costs nothing");
        var harmonyAssembly = Assembly.Load("0Harmony");
        var harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony")!;
        const string patchId = "rwom.regression.mana-turret-shot";
        var harmony = Activator.CreateInstance(harmonyType, patchId)!;
        var prefix = Activator.CreateInstance(harmonyAssembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(OdysseyCombatTests).GetMethod(nameof(SimulateTurretShot), BindingFlags.Static | BindingFlags.NonPublic)!)!;
        try
        {
            var native = typeof(Verb_Shoot).GetMethod("TryCastShot", BindingFlags.NonPublic | BindingFlags.Instance)!;
            harmonyType.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5)
                .Invoke(harmony, [native, prefix, null, null, null]);
            shotSucceeds = true;
            launchAttempts = 0;
            var switchComp = new CompFlickable { parent = turret, props = new CompProperties_Flickable() };
            turret.AllComps.Add(switchComp);
            Set(switchComp, "switchOnInt", false);
            Check.Equal(false, Fire(), "switched-off turret cannot fire");
            Set(switchComp, "switchOnInt", true);
            receiver.ManaMode = ManaNetworkMode.Off;
            for (int i = 0; i < 3; i++) Check.Equal(true, Fire(), "one locally paid shot");
            Near(1, bank.StoredMana, "three bolts cost exactly nine mana");
            Check.Equal(false, Fire(), "partial charge cannot fire");
            Check.Equal(3, launchAttempts, "only paid shots reach the native launch");
            Near(1, bank.StoredMana, "partial charge retained");
        }
        finally { harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [patchId]); }
    }
}
