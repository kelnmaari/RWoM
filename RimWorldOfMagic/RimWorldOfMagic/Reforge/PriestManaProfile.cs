#if RW17
using System;
using System.Linq;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    // Exact separate descriptor; contains no spendable amount and never uses equipped maxMP as a base.
    internal sealed class PriestManaProfile : IExposable
    {
        internal const string Id="Priest.mana.ordinary-adult.v1";
        internal const float Base=1f;
        int schema=1,baseMilli=1000;
        string profileId=Id,lineage,registration,provider,providerVersion;
        bool invalid;
        public PriestManaProfile() { }
        internal static PriestManaProfile Create(CareerProviderBinding b)=>new PriestManaProfile
        {lineage=b.LineageId,registration=b.RegistrationId,provider=b.ProviderId,providerVersion=b.ProviderVersion};
        internal bool Matches(CareerProviderBinding b)=>!invalid && schema==1 && baseMilli==1000 && profileId==Id
            && b!=null && b.IsValid && b.FamilyId=="Priest" && lineage==b.LineageId
            && registration==b.RegistrationId && provider==b.ProviderId && providerVersion==b.ProviderVersion;
        internal static void Shape(XmlNode node)
        {
            var required=new[]{"schema","baseMilli","profileId","lineage","registration","provider","providerVersion"};
            if((node.Attributes?.Count??0)!=0 || required.Any(n=>node.SelectNodes(n).Count!=1)
                || node.SelectNodes("invalid").Count>1 || node.ChildNodes.Cast<XmlNode>().Any(n=>n.NodeType!=XmlNodeType.Element
                    || !required.Contains(n.Name) && n.Name!="invalid" || (n.Attributes?.Count??0)!=0
                    || n.ChildNodes.Count!=1 || n.FirstChild.NodeType!=XmlNodeType.Text))throw new FormatException();
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref baseMilli,"baseMilli",0,ref invalid);
            ReforgeScalar.Text(ref profileId,"profileId",false,ref invalid);ReforgeScalar.Text(ref lineage,"lineage",false,ref invalid);
            ReforgeScalar.Text(ref registration,"registration",false,ref invalid);ReforgeScalar.Text(ref provider,"provider",false,ref invalid);
            ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            if(Scribe.mode==LoadSaveMode.LoadingVars || Scribe.mode==LoadSaveMode.PostLoadInit)invalid|=schema!=1 || baseMilli!=1000 || profileId!=Id;
        }
    }
}
#endif
