using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Helodrace.Future;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;
using Verse.Sound;

namespace Helodrace.Tests.ModularGraph;

// LANCE LRA-7: its own lore-based shot (single measurement, coupling, plasma channel, impact)
// instead of the cartridge model. The defs carry no recorded sound or vanilla flash, the synth
// is calibrated against the vanilla rifle level, the frames generate, and a pawn's live bursts
// play the sound and draw each phase (screenshots are taken with the game paused on the phase).
public sealed partial class Checks
{
    IEnumerable<int> LanceChecks(Map map, IntVec3 spot)
    {
        ThingDef gun = Def<ThingDef>("HD_Gun_LANCE_LRA7_Weapon");
        ThingDef shotDef = Def<ThingDef>("HD_LANCE_LRA7_Beam");
        LanceLra7ProjectileExtension extension = shotDef.GetModExtension<LanceLra7ProjectileExtension>();
        LanceLra7ShotModel model = extension.Model(shotDef);
        Check(gun.Verbs.Count == 2 && gun.Verbs.All(v => v.defaultProjectile == shotDef && v.soundCast == null && v.soundCastTail == null && v.muzzleFlashScale == 0f),
            "LRA-7 verbs carry no recorded cast sound or vanilla muzzle flash");
        Check(!gun.HasModExtension<ProceduralGunfireExtension>() && DefDatabase<ThingDef>.GetNamedSilentFail("HD_LANCE_LRA7_BeamEffect") == null
              && DefDatabase<SoundDef>.GetNamedSilentFail("HD_LRA7Beep") == null && DefDatabase<SoundDef>.GetNamedSilentFail("HD_LANCEGen2") == null,
            "LRA-7 is outside the cartridge model and the old beam Thing and recorded clips are gone");
        Check(Math.Abs(model.VelocityMs - 149896f) < 5f && Math.Abs(model.couplingSeconds - 0.036f) < 1e-5f && Math.Abs(model.EnergyAt(50f) - (11f + 0.36f * 50f) / 11f) < 1e-4f,
            $"Shot model: {model.VelocityMs / 1000f:0.0} km/s (0.0005c), coupling {model.couplingSeconds * 1000f:0} ms, energy x{model.EnergyAt(50f):0.00} after 50 cells (follows damage)");

        // Synthesis per distance bucket.
        int rate = LanceLra7Synth.SampleRate;
        float release = LanceLra7Synth.ReleaseAt(model);
        var rows = new List<(string, float[])>();
        var loud = new Dictionary<float, float>();
        var tails = new Dictionary<float, float>();
        float gain = LanceLra7Synth.MasterGain(model);
        foreach (float bucket in LanceLra7Synth.Buckets)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            float[] pcm = LanceLra7Synth.Render(model, bucket, 0);
            watch.Stop();
            float peak = 20f * MathF.Log10(pcm.Max(Math.Abs));
            loud[bucket] = LanceLra7Synth.ReleaseLoudnessDb(model, pcm);
            // Crackle timing: centroid of the bright energy (first difference: the crackles are
            // bright, the rumble low-passed) over the 80 ms after release, before the first echo.
            double moment = 0, total = 0;
            for (int i = (int)(release * rate) + 1; i < Math.Min(pcm.Length, (int)((release + 0.08f) * rate)); i++)
            {
                double d = pcm[i] - pcm[i - 1];
                moment += d * d * (i / (double)rate - release);
                total += d * d;
            }
            float last = release + (float)(moment / Math.Max(1e-12, total));
            tails[bucket] = last - release;
            Write($"  lance {bucket:0} cells: release 50 ms {loud[bucket]:0.0} dB, peak {peak:0.0} dBFS, crackle centroid {tails[bucket] * 1000f:0} ms after release, rendered in {watch.Elapsed.TotalMilliseconds:0} ms");
            Check(peak < -0.5f, $"LRA-7 {bucket:0}-cell shot does not clip ({peak:0.0} dBFS)");
            rows.Add(("lance-" + bucket, pcm));
            GunshotReview.WriteWav(Path.Combine(output, $"lance-{bucket:0}.wav"), pcm);
        }
        GunshotReview.WriteSheet(Path.Combine(output, "lance-spectrograms.png"), rows);
        Write("SHEET: lance-spectrograms.png (rows: 6, 12, 24, 48 cells)");
        Check(Math.Abs(loud[LanceLra7Synth.ReferenceBucket] - GraphGunshotSynth.ReferenceLoudnessDb) < 0.3f,
            $"The 24-cell shot is mastered to the vanilla rifle level: {loud[LanceLra7Synth.ReferenceBucket]:0.0} dB against {GraphGunshotSynth.ReferenceLoudnessDb:0.0} dB (gain x{gain:0.00})");
        Check(tails[48f] > tails[6f] + 0.01f && tails[24f] > tails[6f], $"A longer channel's crackle arrives later (sound of the far channel takes path/c): centroid 6 cells {tails[6f] * 1000f:0} ms, 24 cells {tails[24f] * 1000f:0} ms, 48 cells {tails[48f] * 1000f:0} ms");

        // Before release: one measurement tick, then a coupling tone rising with 1/R.
        float[] raw = LanceLra7Synth.RenderRaw(model, 24f, 0);
        float tick = Rms(raw, (int)(0.002f * rate), (int)(0.0034f * rate)), gap = Rms(raw, (int)(0.0036f * rate), (int)(0.0058f * rate));
        Check(tick > gap * 5f, $"A single measurement tick precedes the coupling ({tick / Math.Max(1e-6f, gap):0} x the gap after it)");
        int c0 = (int)(LanceLra7Synth.CouplingStart * rate), c1 = (int)(release * rate) - 1, span = (int)(0.008f * rate);
        float early = Crossings(raw, c0 + (int)(0.002f * rate), span) / 0.008f / 2f, late = Crossings(raw, c1 - span, span) / 0.008f / 2f;
        float earlyLevel = Rms(raw, c0 + (int)(0.002f * rate), c0 + (int)(0.002f * rate) + span), lateLevel = Rms(raw, c1 - span, c1);
        Check(late > early * 2.5f && lateLevel > earlyLevel * 4f,
            $"Coupling tone rises as R closes: about {early:0} Hz to {late:0} Hz, {20f * MathF.Log10(lateLevel / earlyLevel):0} dB louder into release");

        // Frames.
        SaveLanceSheet();
        var frameWatch = System.Diagnostics.Stopwatch.StartNew();
        int before = LanceLra7Fx.Generated;
        bool materials = LanceLra7Fx.EmitterMaterial(0, 0) != null && LanceLra7Fx.ChannelMaterial(0, 0, LanceLra7Fx.Levels - 1) != null && LanceLra7Fx.ImpactMaterial(0, 0) != null;
        frameWatch.Stop();
        Check(materials && LanceLra7Fx.Generated - before == 3 && LanceLra7Fx.EmitterMaterial(0, 0) == LanceLra7Fx.EmitterMaterial(0, 0) && LanceLra7Fx.Generated - before == 3,
            $"LRA-7 frames generate on first use and are cached (3 frames in {frameWatch.Elapsed.TotalMilliseconds:0} ms)");

        // Live fire from a pawn: a short shot and a long one.
        var effects = map.GetComponent<MapComponent_LanceLra7Effects>();
        Check(effects != null, "LRA-7 map effect component exists");
        foreach (IntVec3 c in CellRect.FromLimits(spot.x - 4, spot.z - 2, spot.x + 44, spot.z + 2))
        {
            if (!c.InBounds(map)) continue;
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable) t.Destroy();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null); map.fogGrid.Unfog(c);
        }
        foreach ((int range, string tag, float zoom) in new[] { (14, "short", 5f), (40, "long", 13f) })
        {
            var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false, mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            pawn.equipment.DestroyAllEquipment();
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(gun));
            GenSpawn.Spawn(pawn, spot + new IntVec3(-3, 0, 0), map, Rot4.East);
            pawn.drafter.Drafted = true;
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.BlocksGranite), pawn.Position + new IntVec3(range, 0, 0), map);
            Find.CameraDriver.SetRootPosAndSize((pawn.Position + new IntVec3(range / 2, 0, 0)).ToVector3Shifted(), zoom);
            yield return 30;
            Verb verb = pawn.equipment.PrimaryEq.PrimaryVerb;
            Check(verb.TryStartCastOn(new LocalTargetInfo(wall)), $"lance {tag}: the LRA-7 starts a burst at a wall {range} cells away");
            int shots = effects.Shots, played = LanceLra7Synth.Played;
            bool coupling = false, channel = false, impact = false, heard = false;
            int peakQuads = 0;
            Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log), false);
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            for (int frame = 0; frame < 900 && !(coupling && channel && impact && effects.Shots - shots >= 5 && effects.ActiveEmitters + effects.ActiveChannels + effects.ActiveImpacts == 0); frame++)
            {
                yield return 0;
                if (Find.SoundRoot.oneShotManager.PlayingOneShots.Any(o => o.subDef?.parentDef?.defName == "HD_LanceLra7Shot")) heard = true;
                peakQuads = Math.Max(peakQuads, effects.ChannelQuads);
                string phase = null;
                if (!coupling && effects.ActiveEmitters > 0 && effects.ActiveChannels == 0) { coupling = true; phase = "coupling"; }
                else if (!channel && effects.ActiveChannels > 0 && effects.ChannelQuads > 0) { channel = true; phase = "channel"; }
                else if (channel && !impact && effects.ActiveImpacts > 0 && effects.ActiveEmitters == 0) { impact = true; phase = "impact"; }
                if (phase == null) continue;
                // The effects run on game time, so pausing holds the phase on screen.
                Find.TickManager.Pause();
                yield return 2;
                Shot($"lance-{tag}-{phase}.png");
                yield return 2;
                Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            }
            Find.TickManager.Pause();
            Check(effects.Shots - shots >= 5 && heard && LanceLra7Synth.Played - played >= 5,
                $"lance {tag}: {effects.Shots - shots} shots play the synthesized shot ({LanceLra7Synth.Played - played} one-shots)");
            Check(coupling && channel && impact,
                $"lance {tag}: coupling, plasma channel ({peakQuads} quads) and impact are drawn");
            pawn.Destroy();
            if (!wall.Destroyed) wall.Destroy();
            yield return 5;
        }
        Write($"  lance clips generated: {LanceLra7Synth.Generated}, frames generated: {LanceLra7Fx.Generated}");
    }

    void SaveLanceSheet()
    {
        // Rows over dark ground (additive): emitter frames, channel frames, impact frames, two variants.
        int ew = LanceLra7Fx.EmitterWidth, eh = LanceLra7Fx.EmitterHeight;
        int cw = LanceLra7Fx.ChannelLength * 2, ch = LanceLra7Fx.ChannelHeight, isz = LanceLra7Fx.ImpactSize;
        int width = Math.Max(ew * LanceLra7Fx.EmitterFrames, Math.Max(cw * LanceLra7Fx.ChannelFrames, isz * LanceLra7Fx.ImpactFrames));
        int rowHeight = eh + ch + isz + 8;
        int height = rowHeight * LanceLra7Fx.Variants;
        var sheet = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++) { sheet[i * 4] = 30; sheet[i * 4 + 1] = 30; sheet[i * 4 + 2] = 34; sheet[i * 4 + 3] = 255; }
        for (int v = 0; v < LanceLra7Fx.Variants; v++)
        {
            int top = v * rowHeight;
            for (int f = 0; f < LanceLra7Fx.EmitterFrames; f++) Blit(sheet, width, LanceLra7Fx.RenderEmitter(v, f), ew, eh, f * ew, top, true, 30);
            for (int f = 0; f < LanceLra7Fx.ChannelFrames; f++)
            {
                // Two tiles side by side show the strip joins seamlessly.
                var strip = LanceLra7Fx.RenderChannel(v, f);
                Blit(sheet, width, strip, LanceLra7Fx.ChannelLength, ch, f * cw, top + eh + 4, true, 30);
                Blit(sheet, width, strip, LanceLra7Fx.ChannelLength, ch, f * cw + LanceLra7Fx.ChannelLength, top + eh + 4, true, 30);
            }
            for (int f = 0; f < LanceLra7Fx.ImpactFrames; f++) Blit(sheet, width, LanceLra7Fx.RenderImpact(v, f), isz, isz, f * isz, top + eh + ch + 8, true, 30);
        }
        Png.Write(Path.Combine(output, "lance-frames.png"), sheet, width, height);
        Write("SHEET: lance-frames.png (per variant: emitter coupling+release, channel x2 tiles, impact)");
    }

    static float Rms(float[] x, int a, int b)
    {
        double sum = 0;
        int n = 0;
        for (int i = Math.Max(0, a); i < Math.Min(x.Length, b); i++, n++) sum += x[i] * x[i];
        return (float)Math.Sqrt(sum / Math.Max(1, n));
    }

    static int Crossings(float[] x, int a, int n)
    {
        int count = 0;
        for (int i = a + 1; i < a + n && i < x.Length; i++) if ((x[i - 1] < 0f) != (x[i] < 0f)) count++;
        return count;
    }
}
