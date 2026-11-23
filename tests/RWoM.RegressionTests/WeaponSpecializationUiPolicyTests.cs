using System.Reflection;
using System.Runtime.CompilerServices;
using Verse;

namespace RWoM.RegressionTests;

// Catches a fail-open edit policy when a recognized Multiplayer package is active
// but its optional API type is unavailable. No compile-time Integrations/MP reference.
internal static class WeaponSpecializationUiPolicyTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("WeaponSpecializationUiPolicy.NoMultiplayerAndNoApiAllowsEditing", _ => CheckPolicy(null, false));
        yield return new("WeaponSpecializationUiPolicy.ZetrithWithoutApiLocksEditing", _ => CheckPolicy("zetrith.multiplayer", true));
        yield return new("WeaponSpecializationUiPolicy.RwmtWithoutApiLocksEditing", _ => CheckPolicy("rwmt.multiplayer", true));
    }

    private static void CheckPolicy(string? packageId, bool expected)
    {
        Check.Equal(false, AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetType("Multiplayer.API.MP") != null),
            "missing-API fixture must not load the optional Multiplayer API");
        var assembly = Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!);
        var window = Check.NotNull(assembly.GetType("TorannMagic.Integrations.Window_WeaponSpecialization"), "native window exists");
        var policy = Check.NotNull(window.GetMethod("MultiplayerEditingLocked", BindingFlags.NonPublic | BindingFlags.Static), "private edit policy exists");
        var running = LoadedModManager.RunningModsListForReading;
        var originals = running.ToArray();
        try
        {
            running.Clear();
            running.AddRange(originals.Where(pack => pack.PackageId != "zetrith.multiplayer" && pack.PackageId != "rwmt.multiplayer"));
            if (packageId != null)
            {
                var pack = (ModContentPack)RuntimeHelpers.GetUninitializedObject(typeof(ModContentPack));
                foreach (var name in new[] { "packageIdInt", "packageIdPlayerFacingInt" })
                    Check.NotNull(typeof(ModContentPack).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic), "mod package field " + name)
                        .SetValue(pack, packageId);
                running.Add(pack);
            }
            Check.Equal(expected, (bool)policy.Invoke(null, null)!,
                packageId == null ? "no Multiplayer package/API leaves editing unlocked" : "active " + packageId + " without API must fail closed");
        }
        finally
        {
            running.Clear();
            running.AddRange(originals);
        }
    }
}
