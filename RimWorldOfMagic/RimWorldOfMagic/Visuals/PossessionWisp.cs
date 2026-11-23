using HarmonyLib;
using RimWorld;
using TorannMagic.Compatibility;
using UnityEngine;
using Verse;

namespace TorannMagic.Visuals
{
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(Pawn), "DrawAt")]
    internal static class PossessionWisp
    {
        private const string TexturePath = "Motes/PossessionWisp";
        private const float WispSize = .63f;
        private static Material calm;
        private static Material drafted;

        static void Postfix(Pawn __instance, Vector3 drawLoc)
        {
            var material = MaterialFor(__instance);
            if (material == null) return;

            var center = PositionFor(__instance, drawLoc, Find.TickManager.TicksGame);
            var size = new Vector3(WispSize, 1f, WispSize);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(center, Quaternion.identity, size), material, 0);
        }

        internal static Material MaterialFor(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Dead || pawn.Map != Find.CurrentMap || TM_SpiritCommands.Possession(pawn) == null
                || pawn.Position.Fogged(pawn.Map) || pawn.IsHiddenFromPlayer()) return null;

            return pawn.Drafted
                ? drafted ??= MakeMaterial(new Color(1f, .27f, .23f))
                : calm ??= MakeMaterial(new Color(.3f, .94f, .94f));
        }

        private static Material MakeMaterial(Color color)
            => MaterialPool.MatFrom(ContentFinder<Texture2D>.Get(TexturePath), ShaderDatabase.Mote, color);

        internal static Vector3 PositionFor(Pawn pawn, Vector3 origin, int tick)
        {
            var renderer = pawn.Drawer.renderer;
            if (pawn.RaceProps.Humanlike && pawn.GetPosture() == PawnPosture.Standing)
            {
                origin += renderer.BaseHeadOffsetAt(pawn.Rotation);
                origin.z += .56f;
            }
            else
            {
                float bodyHeight = renderer.BodyGraphic?.drawSize.y ?? 1f;
                origin.z += Mathf.Clamp(.22f + bodyHeight * .31f, .44f, 1.22f);
            }

            float phase = (tick % 120 + pawn.thingIDNumber % 120) * (Mathf.PI * 2f / 120f);
            origin.x += Mathf.Sin(phase) * .045f;
            origin.z += Mathf.Cos(phase) * .04f;
            origin.y = AltitudeLayer.MoteOverhead.AltitudeFor();
            return origin;
        }
    }
}
