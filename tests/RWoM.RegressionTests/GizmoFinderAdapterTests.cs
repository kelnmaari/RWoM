using System.Reflection;
using System.Runtime.CompilerServices;
using AbilityUser;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class GizmoFinderAdapterTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("IntegrationPackage.GizmoFinder.SearchAliases", _ => Run((adapter,settings,command) =>
        {
            bool Match(string text) => (bool)adapter.GetMethod("MatchesExtra")!.Invoke(null,[command,new QuickSearchFilter{Text=text},settings])!;
            Check.Equal(true,Match("restoration"),"localized spell name is searchable despite renamed button");
            Check.Equal(true,Match("TM_TestHeal"),"internal name is searchable");
            settings.GetType().GetField("searchSpellNames")!.SetValue(settings,false);
            Check.Equal(false,Match("restoration"),"spell alias switch respected");
            settings.GetType().GetField("searchDefNames")!.SetValue(settings,false);
            Check.Equal(false,Match("TM_TestHeal"),"internal alias switch respected");
            Check.Equal(true,Match("custom caption"),"original caption remains searchable");
            var foreign=(AbilityUser.AbilityDef)RuntimeHelpers.GetUninitializedObject(typeof(AbilityUser.AbilityDef));
            foreign.defName="Foreign";foreign.label="restoration";command.pawnAbility.Def=foreign;
            Check.Equal(false,Match("custom caption"),"foreign abilities untouched");
        }));
        yield return new("IntegrationPackage.GizmoFinder.DisplayModes", _ => Run((adapter,settings,command) =>
        {
            string Label() => (string)adapter.GetMethod("DisplayLabel")!.Invoke(null,[command,"Custom caption",settings])!;
            Check.Equal("Custom caption",Label(),"default preserves original");
            var field=settings.GetType().GetField("labelMode")!;
            field.SetValue(settings,Enum.ToObject(field.FieldType,1));
            Check.Equal("Restoration",Label(),"localized spell label");
            field.SetValue(settings,Enum.ToObject(field.FieldType,2));
            Check.Equal("Restoration [TM_TestHeal]",Label(),"diagnostic label");
            Check.Equal("Custom caption",command.defaultLabel,"display does not mutate source caption");
            field.SetValue(settings,Enum.ToObject(field.FieldType,99));
            Check.Equal("Custom caption",Label(),"unknown saved mode safely falls back");
        }));
        yield return new("IntegrationPackage.GizmoFinder.Optional", _ => Run((adapter,settings,command) =>
        {
            Check.Equal(false,(bool)adapter.GetMethod("Available")!.Invoke(null,null)!,"absent vendor does not enable adapter");
            Check.Equal("Other",(string)adapter.GetMethod("DisplayLabel")!.Invoke(null,[new Command_Action(),"Other",settings])!,"ordinary commands unchanged");
        }));
    }
    static void Run(Action<Type,object,Command_PawnAbility> test)
    {
        var asm=Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!);
        var adapter=asm.GetType("TorannMagic.Integrations.GizmoFinderAdapter",true)!;
        var settings=Activator.CreateInstance(asm.GetType("TorannMagic.Integrations.IntegrationSettings",true)!)!;
        var def=(TMAbilityDef)RuntimeHelpers.GetUninitializedObject(typeof(TMAbilityDef));
        def.defName="TM_TestHeal";def.label="restoration";
        var owner=new PawnAbility{Def=def};
        var command=new Command_PawnAbility(null,owner,0){defaultLabel="Custom caption"};
        test(adapter,settings,command);
    }
}
