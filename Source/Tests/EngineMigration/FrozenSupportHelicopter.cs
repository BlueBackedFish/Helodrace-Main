// Frozen from 9066b886; original helicopter visual geometry.
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
namespace Helodrace.Tests.Frozen
{
    internal sealed class SupportHelicopterVisual
    {
        private static readonly Material[] BodyMaterials = { AircraftMaterial("DoorOutline"), AircraftMaterial("Base"),
            AircraftMaterial("DoorFront"), AircraftMaterial("WingFly") };
        private static readonly Material[] RotorMaterials = { AircraftMaterial("1Fly"), AircraftMaterial("2Fly"),
            AircraftMaterial("3Fly"), AircraftMaterial("4Fly") };
        private static Material AircraftMaterial(string suffix) => MaterialPool.MatFrom(
            "Effects/Aircraft/MH60M/HD_MH60M_" + suffix, ShaderDatabase.Transparent);
        private enum FlightPhase { Arriving, Loading, LeavingForBase, AtBase, Returning, Unloading, Leaving }
        private FlightPhase phase;
        private int phaseTicks;
        private bool mistDispatch;
        private const int FlightTicks = 240;
        internal SupportHelicopterVisual(int phase, int ticks, bool mist)
        { this.phase = (FlightPhase)phase; phaseTicks = ticks; mistDispatch = mist; }
        internal void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            float progress = Mathf.Clamp01(phaseTicks / (float)(phase == FlightPhase.Arriving && mistDispatch ? FlightTicks * 3 / 4 : FlightTicks));
            bool arriving = phase == FlightPhase.Arriving || phase == FlightPhase.Returning;
            bool leaving = phase == FlightPhase.Leaving || phase == FlightPhase.LeavingForBase;
            float height = arriving ? (1f - Mathf.SmoothStep(0, 1, progress)) : leaving ? Mathf.SmoothStep(0, 1, progress) : 0f;
            drawLoc.z += height * 18f;
            drawLoc.x += arriving ? -height * 12f : height * 12f;
            float doorOffset = (phase == FlightPhase.Loading || phase == FlightPhase.Unloading)
                ? .45f * Mathf.SmoothStep(0f, 1f, phaseTicks / 60f) : 0f;
            for (int i = 0; i < 5; i++)
            {
                Vector3 partPosition = drawLoc;
                partPosition.y = AltitudeLayer.MoteOverhead.AltitudeFor() + i * .01f;
                if (i == 0 || i == 2) partPosition.x -= doorOffset;
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(partPosition, Quaternion.identity,
                    new Vector3(5.2f, 1, 5.2f)), i < 4 ? BodyMaterials[i]
                        : RotorMaterials[Find.TickManager.TicksGame / 2 % 4], 0);
            }
        }
    }
}
