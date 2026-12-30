using System.Collections.Generic;
using RimWorld;
using TorannMagic.Golems.Extended;
using UnityEngine;
using Verse;

namespace TorannMagic.Golems
{
    internal static class GolemRuneVisuals
    {
        internal static void InstallRenderWorker()
        {
            // Keep the XML usable with the bundled assembly until it is rebuilt for a release.
            var tree = DefDatabase<PawnRenderTreeDef>.GetNamedSilentFail("TM_RunicGolem");
            var body = tree?.root?.children?.Find(node => node.tagDef == PawnRenderNodeTagDefOf.Body);
            if (body == null)
            {
                Log.Error("[RWoM] Runic golem render tree has no body node for the rune overlay.");
                return;
            }

            body.workerClass = typeof(PawnRenderNodeWorker_RunicGolemBody);
        }

        private static readonly Dictionary<(string, Vector2), Graphic> runeGraphics = new Dictionary<(string, Vector2), Graphic>();

        // Rune art lives beside the body art as "<texPath>_Runes_<direction>"; golems without it stay unlit.
        internal static Graphic RunesFor(string texPath, Vector2 drawSize)
        {
            if (texPath == null)
                return null;

            if (!runeGraphics.TryGetValue((texPath, drawSize), out var runes))
            {
                string path = texPath + "_Runes";
                runes = ContentFinder<Texture2D>.Get(path + "_south", false) == null ? null :
                    GraphicDatabase.Get<Graphic_Multi>(path, ShaderDatabase.Transparent, drawSize, Color.white);
                runeGraphics[(texPath, drawSize)] = runes;
            }

            return runes;
        }

        internal static void DrawDormant(Building_TMGolemBase station, Vector3 drawLoc, bool flip)
        {
            var graphicData = station.def.graphicData;
            if (graphicData == null || !HasCarvedRunes(station.GolemPawn))
                return;

            var runes = RunesFor(graphicData.texPath, graphicData.drawSize);
            if (runes == null)
                return;

            drawLoc.y += 0.001f;
            runes.Draw(drawLoc, flip ? station.Rotation.Opposite : station.Rotation, station);
        }

        internal static bool HasCarvedRunes(Pawn pawn)
        {
            if (pawn?.health == null || pawn.Dead)
                return false;

            // Bone golems carry their runes as the Carve Skull upgrade level rather than a rune hediff.
            if (BoneGolem.Is(pawn) && BoneGolem.UpgradeLevel(pawn, pawn.TryGetComp<CompBoneGolem>()?.Props.skullUpgrade) > 0)
                return true;

            if (pawn.RaceProps?.body?.defName == "TM_CrabBody" &&
                (SphereUtil.UpgradeLevel(pawn, "TM_Crab_JointRunes") > 0 ||
                 SphereUtil.UpgradeLevel(pawn, "TM_Crab_WingRunes") > 0))
                return true;

            var hediffs = pawn.health.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
                return false;

            var runeDefs = GolemRuneUtil.RuneDefs;
            for (int i = 0; i < hediffs.Count; i++)
                if (runeDefs.Contains(hediffs[i].def))
                    return true;

            return false;
        }
    }

    public sealed class PawnRenderNodeWorker_RunicGolemBody : PawnRenderNodeWorker
    {
        private static Graphic RunesFor(Pawn pawn)
        {
            // Every stone variant shares one rune layer because the carved silhouette is identical.
            if (pawn.RaceProps.body.defName == "TM_StoneGolem")
                return GolemRuneVisuals.RunesFor("Golems/Stone/Aetheric/Stone", Vector2.one);

            var bodyGraphic = pawn.ageTracker?.CurKindLifeStage?.bodyGraphicData;
            return GolemRuneVisuals.RunesFor(bodyGraphic?.texPath, Vector2.one);
        }

        public override void PostDraw(PawnRenderNode node, PawnDrawParms parms, Mesh mesh, Matrix4x4 matrix)
        {
            if (mesh == null || parms.Statue || !GolemRuneVisuals.HasCarvedRunes(parms.pawn))
                return;

            var runes = RunesFor(parms.pawn);
            if (runes == null)
                return;

            // The native body mesh and matrix already account for life-stage size, rotation and posture.
            matrix.m13 += 0.001f;
            Material material = runes.MatAt(parms.facing);
            var block = GetMaterialPropertyBlock(node, material, parms);
            GenDraw.DrawMeshNowOrLater(mesh, matrix, material, parms.DrawNow, block);
            block?.Clear();
        }
    }
}
