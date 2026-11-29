using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace OMWMugShots
{
    public static class MugShotActions
    {
        [DebugActionYielder]
        private static List<DebugActionNode> MugShotDebugActions()
        {
            return new List<DebugActionNode>
            {
                MakeToolAction("OMW_MugShotFaceSouth", FaceSouth),
                MakeToolAction("OMW_MugShotFaceNorth", FaceNorth),
                MakeToolAction("OMW_MugShotFaceWest", FaceWest),
                MakeToolAction("OMW_MugShotFaceEast", FaceEast),
                MakeAction("OMW_MugShotSpawn50", SpawnRandomXenotypeColonists)
            };
        }

        private static DebugActionNode MakeAction(string labelKey, Action action)
        {
            return new DebugActionNode(labelKey.Translate().ToString(), DebugActionType.Action, action)
            {
                category = "Mug Shot"
            };
        }

        private static DebugActionNode MakeToolAction(string labelKey, Action action)
        {
            return new DebugActionNode(labelKey.Translate().ToString(), DebugActionType.ToolMap, action)
            {
                category = "Mug Shot"
            };
        }

        private static void FaceSouth() => FormUp(Rot4.South, UI.MouseCell());
        private static void FaceNorth() => FormUp(Rot4.North, UI.MouseCell());
        private static void FaceWest() => FormUp(Rot4.West, UI.MouseCell());
        private static void FaceEast() => FormUp(Rot4.East, UI.MouseCell());

        private static void SpawnRandomXenotypeColonists()
        {
            Map map = Find.CurrentMap;
            if (map == null) return;
            if (!ModsConfig.BiotechActive)
            {
                Messages.Message("OMW_MugShotRequiresBiotech".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            List<XenotypeDef> xenotypes = DefDatabase<XenotypeDef>.AllDefsListForReading
                .Where(xenotype => xenotype != XenotypeDefOf.Baseliner)
                .ToList();
            if (xenotypes.Count == 0)
            {
                Messages.Message("OMW_MugShotNoXenotypes".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            int spawned = 0;
            for (int i = 0; i < 50; i++)
            {
                if (!CellFinder.TryFindRandomCell(map, cell => cell.Standable(map) && !cell.GetThingList(map).Any(thing => thing is Pawn), out IntVec3 spawnCell))
                    break;

                XenotypeDef xenotype = xenotypes.RandomElement();
                PawnGenerationRequest request = new PawnGenerationRequest(
                    Faction.OfPlayer.def.basicMemberKind,
                    Faction.OfPlayer,
                    PawnGenerationContext.PlayerStarter,
                    map.Tile,
                    forceGenerateNewPawn: true,
                    allowDead: false,
                    allowDowned: false,
                    canGeneratePawnRelations: true,
                    mustBeCapableOfViolence: false,
                    forcedXenotype: xenotype);
                Pawn pawn = PawnGenerator.GeneratePawn(request);
                GenSpawn.Spawn(pawn, spawnCell, map);
                spawned++;
            }
            Messages.Message("OMW_MugShotSpawnedXenotypeColonists".Translate(spawned), MessageTypeDefOf.PositiveEvent);
        }

        private static void FormUp(Rot4 facing, IntVec3 anchor)
        {
            Map map = Find.CurrentMap;
            if (map == null || !anchor.InBounds(map)) return;

            List<Pawn> colonists = map.mapPawns.FreeColonists
                .Where(pawn => pawn.Spawned && !pawn.Dead)
                .OrderBy(pawn => pawn.LabelShort, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(pawn => pawn.thingIDNumber)
                .ToList();
            if (colonists.Count == 0)
            {
                Messages.Message("OMW_MugShotNoColonists".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            int nearRadius = Mathf.CeilToInt(Mathf.Sqrt(colonists.Count));
            if (colonists.All(pawn => Mathf.Abs(pawn.Position.x - anchor.x) <= nearRadius && Mathf.Abs(pawn.Position.z - anchor.z) <= nearRadius))
            {
                foreach (Pawn pawn in colonists)
                    pawn.Rotation = facing;
                Messages.Message("OMW_MugShotFacingUpdated".Translate(), MessageTypeDefOf.PositiveEvent);
                return;
            }
            if (!TryFindMugShotCells(map, colonists, anchor, out List<IntVec3> destinations))
            {
                Messages.Message("OMW_MugShotNoSpace".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            foreach (Pawn pawn in colonists)
            {
                pawn.jobs.StopAll();
                pawn.DeSpawn();
            }
            for (int i = 0; i < colonists.Count; i++)
            {
                GenSpawn.Spawn(colonists[i], destinations[i], map, facing, WipeMode.Vanish);
            }
            // Start waits only after every colonist has been spawned into position.
            foreach (Pawn pawn in colonists)
            {
                Job wait = JobMaker.MakeJob(JobDefOf.Wait);
                wait.expiryInterval = 450;
                pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
            }
            Messages.Message("OMW_MugShotSuccess".Translate(colonists.Count), MessageTypeDefOf.PositiveEvent);
        }

        private static bool TryFindMugShotCells(Map map, List<Pawn> colonists, IntVec3 anchor, out List<IntVec3> bestCells)
        {
            bestCells = new List<IntVec3>();
            HashSet<Pawn> movingColonists = colonists.ToHashSet();
            bool[,] blocked = new bool[map.Size.x, map.Size.z];
            for (int z = 0; z < map.Size.z; z++)
            {
                for (int x = 0; x < map.Size.x; x++)
                {
                    IntVec3 cell = new IntVec3(x, 0, z);
                    blocked[x, z] = !cell.Standable(map);
                    if (blocked[x, z]) continue;
                    foreach (Thing thing in cell.GetThingList(map))
                    {
                        if (thing is Pawn pawn && movingColonists.Contains(pawn)) continue;
                        blocked[x, z] = true;
                        break;
                    }
                }
            }

            List<(IntVec3 cell, float distance)> availableCells = new List<(IntVec3, float)>();
            int parityX = anchor.x % 2;
            int parityZ = anchor.z % 2;
            for (int z = parityZ; z < map.Size.z; z += 2)
            {
                for (int x = parityX; x < map.Size.x; x += 2)
                {
                    if (blocked[x, z]) continue;
                    float distance = Mathf.Pow(x - anchor.x, 2f) + Mathf.Pow(z - anchor.z, 2f);
                    availableCells.Add((new IntVec3(x, 0, z), distance));
                }
            }

            if (availableCells.Count < colonists.Count) return false;
            availableCells.Sort((a, b) => a.distance.CompareTo(b.distance));
            bestCells = availableCells.Take(colonists.Count).Select(entry => entry.cell).ToList();
            return true;
        }
    }
}
