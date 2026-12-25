using UnityEngine;
using Verse;

namespace TorannMagic
{
    /// <summary>
    /// Designated area for automatic TM_ChargeBattery casting by idle Lightning Mages
    /// (mirrors Area_TMTransmutate and Area_TMSprite).
    /// </summary>
    public class Area_TMChargeBattery : Area
    {
        public override string Label => "charge battery";
        public override Color Color => new Color(0.95f, 0.85f, 0.25f);
        public override int ListPriority => 3000;

        public Area_TMChargeBattery()
        {
        }

        public Area_TMChargeBattery(AreaManager areaManager)
            : base(areaManager)
        {
        }

        public override bool AssignableAsAllowed() => true;

        public override string GetUniqueLoadID() => "Area_" + ID + "_TMChargeBattery";
    }
}
