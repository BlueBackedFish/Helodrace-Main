using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Helodrace;

internal static class BodyMotionTests
{
    public static void Run()
    {
        StillByDefault();
        Combining();
        FacesTheRightWay();
        StaysWithinLimits();
        AimingSettles();
        Beats();
        Rhythm();
        Strikes();
        ShippedValues();
        Console.WriteLine("PASS: body motion (still, combining, facings, limits, aiming, beats, rhythm, strikes, shipped values).");
    }

    private static BodyAnimState Run(BodyProfile target, int ticks, float spasm = 0f, float bend = 0f, int seed = 5)
    {
        var state = new BodyAnimState(seed) { Target = target, Weight = 1f };
        for (int t = 0; t < ticks; t++) state.Advance(t, spasm, bend);
        return state;
    }

    private static void StillByDefault()
    {
        Require(new BodyModifier().Error() == null, "Defaults are valid.");
        foreach (bool moving in new[] { false, true })
        {
            BodyAnimState state = Run(BodyMotion.Combine(new BodyModifier(), null, moving, 1f), 300, 1f);
            foreach (AppendageFacing facing in Enum.GetValues<AppendageFacing>())
                Require(state.Pose(facing).IsStill, "Nothing to show must leave the drawing alone.");
        }
        Require(new BodyModifier { sway = 5f }.Error() != null && new BodyModifier { swaySeconds = 0f }.Error() != null
            && new BodyModifier { shiver = 1f }.Error() != null && new BodyModifier { jerk = -1f }.Error() != null, "Errors are found.");
    }

    private static void Combining()
    {
        var ill = new BodyModifier { bend = 1f, sway = 0.5f, swaySeconds = 5f, stagger = 2f, shiver = 0.004f };
        var drug = new BodyModifier { bend = 0.5f, sway = 1f, swaySeconds = 4f, shiver = 0.002f, jerk = 1f };
        BodyProfile standing = BodyMotion.Combine(ill, drug, false, 1f), swapped = BodyMotion.Combine(drug, ill, false, 1f);
        Require(standing.Equals(swapped), "Order must not matter.");
        Require(standing.Bend == 1.5f && standing.Sway == 1f && standing.SwayHz == 0.25f && standing.Shiver == 0.004f && standing.Jerk == 1f, "The stronger motion shows.");
        BodyProfile walking = BodyMotion.Combine(ill, drug, true, 1f);
        Require(walking.Sway == 2f && walking.SwayHz == BodyMotion.StaggerHz, "Walking staggers.");
        Require(BodyMotion.Combine(ill, drug, true, 0f).Equals(new BodyProfile()), "Zero weight shows nothing.");
        Require(BodyMotion.Combine(ill, null, false, 0.5f).Bend == 0.5f, "Weight scales.");
        Require(BodyMotion.Combine(ill, null, false, 1f, new BodyModifier { bend = 1f, shiver = 0.006f }) is { Bend: 2f, Shiver: 0.006f }, "Work adds to the illness.");
    }

    private static void FacesTheRightWay()
    {
        BodyAnimState state = Run(new BodyProfile { Bend = 2f }, 300);
        BodyPose east = state.Pose(AppendageFacing.East), west = state.Pose(AppendageFacing.West), south = state.Pose(AppendageFacing.South);
        Require(Near(east.Angle, 2f) && Near(west.Angle, -2f), "A bend leans the way the pawn looks.");
        Require(south.Angle == 0f && Near(south.Height, 1f - 2f * BodyMotion.HeightPerDegree), "From the front a bend shortens the body.");
    }

    private static void StaysWithinLimits()
    {
        var worst = new BodyModifier { bend = 3f, sway = 3f, stagger = 3f, shiver = BodyMotion.MaxShiver, jerk = 3f };
        BodyAnimState state = Run(BodyMotion.Combine(worst, worst, true, 1f), 0);
        for (int t = 0; t < 3000; t++)
        {
            state.Advance(t, t % 7 / 3f - 1f, 3f);
            foreach (AppendageFacing facing in Enum.GetValues<AppendageFacing>())
            {
                BodyPose pose = state.Pose(facing);
                Require(MathF.Abs(pose.Angle) <= BodyMotion.MaxDegrees && MathF.Abs(pose.Shift) <= BodyMotion.MaxShiver
                    && pose.Height >= 1f - BodyMotion.MaxDegrees * BodyMotion.HeightPerDegree && pose.Height <= 1f + BodyMotion.MaxDegrees * BodyMotion.HeightPerDegree, "Limits at tick " + t);
            }
        }
    }

    private static void AimingSettles()
    {
        BodyAnimState state = Run(new BodyProfile { Bend = 2f, Sway = 2f, SwayHz = 0.5f, Shiver = 0.01f }, 300, 0f, 3f);
        state.Target = default; state.Weight = 0f;
        for (int t = 300; t < 420; t++) state.Advance(t, 1f, 3f);
        foreach (AppendageFacing facing in Enum.GetValues<AppendageFacing>())
            Require(state.Pose(facing).IsStill, "The body stops while aiming.");
    }

    private static void Beats()
    {
        var cough = new HelodConditionFaceEvent { seconds = 6f, ticks = 90, bend = 3f, beats = 4 };
        Require(cough.Error() == null, "An event may move the body without a face.");
        Require(new HelodConditionFaceEvent { seconds = 6f, ticks = 90 }.Error() != null, "An empty event is an error.");
        int peaks = 0;
        for (int i = 1; i < 999; i++)
            if (cough.BeatAt(i / 1000f) > cough.BeatAt((i - 1) / 1000f) && cough.BeatAt(i / 1000f) >= cough.BeatAt((i + 1) / 1000f)) peaks++;
        Require(peaks == 4, "Four coughs, got " + peaks);
        var nod = new HelodConditionFaceEvent { seconds = 6f, ticks = 90, bend = 2f };
        Require(nod.BeatAt(0.4f) is > 0.4f and < 0.6f && nod.BeatAt(0.8f) == 1f && Near(nod.BeatAt(0.9f), 0.5f), "A nod sinks slowly and catches itself.");
        Require(nod.BeatAt(0f) == 0f && nod.BeatAt(1f) == 0f && nod.BeatAt(-1f) == 0f, "Nothing outside the event.");
        bool started = false; float last = 0f;
        for (int t = 0; t < 720; t++)
        {
            float progress = cough.ProgressAt(t, 9, 0);
            Require(progress >= 0f == cough.ActiveAt(t, 9, 0) && progress < 1f, "Progress and activity agree.");
            if (progress > 0f) { started = true; Require(progress > last || last == 0f || progress < 0.05f, "Progress only rises."); }
            last = MathF.Max(progress, 0f);
        }
        Require(started, "The event happens.");
    }

    // Consecutive ticks must never jump, also where the phases wrap.
    private static void Rhythm()
    {
        var state = new BodyAnimState(5) { Target = new BodyProfile { Sway = 3f, SwayHz = BodyMotion.StaggerHz }, Weight = 1f };
        float previous = 0f, low = 0f, high = 0f;
        for (int t = 0; t < 60 * 400; t++)
        {
            state.Advance(t, 0f, 0f);
            float angle = state.Pose(AppendageFacing.South).Angle;
            if (t > 0) Require(MathF.Abs(angle - previous) < 0.25f, "Jump of " + (angle - previous) + " at tick " + t);
            previous = angle; low = MathF.Min(low, angle); high = MathF.Max(high, angle);
        }
        Require(low < -2.5f && high > 2.5f, "It rocks to both sides.");
        BodyPose paused = state.Pose(AppendageFacing.South);
        state.Advance(60 * 400 - 1, 0f, 0f);
        Require(paused.Angle == state.Pose(AppendageFacing.South).Angle, "A paused tick freezes the body.");
    }

    private static void Strikes()
    {
        var blow = new HelodStrike { back = 2f, bend = 3f, ears = -14f, face = new HelodConditionFace() };
        Require(blow.Error() == null && new HelodStrike { bend = 9f }.Error() != null, "Strike errors.");
        Require(blow.BendAt(0) == 3f && Near(blow.BendAt(-8), -2f) && blow.BendAt(-31) == 0f && blow.BendAt(18) == 0f, "Lean back, hit, recover.");
        Require(blow.EarsAt(-1) == 0f && blow.EarsAt(0) == -14f && blow.FaceAt(-1) == null && blow.FaceAt(0) != null && blow.FaceAt(12) == null, "Ears and eyes answer the hit.");
        var shot = new HelodStrike { back = 0f, bend = -1.6f };
        Require(shot.Error() == null && shot.BendAt(-10) == 0f && shot.BendAt(0) == -1.6f && shot.BendAt(18) == 0f, "A shot kicks back.");
        // One blow every 75 ticks, as the hammer lands them; the drawn body peaks on the hit itself.
        var state = new BodyAnimState(5) { Weight = 1f };
        float previous = 0f;
        for (int t = 0; t < 750; t++)
        {
            int since = t % 75 > 37 ? t % 75 - 75 : t % 75;
            state.Advance(t, 0f, blow.BendAt(since));
            float angle = state.Pose(AppendageFacing.East).Angle;
            if (t > 150) Require(MathF.Abs(angle - previous) <= BodyMotion.MaxBeatStep + 0.001f, "Snap at tick " + t);
            if (t > 150 && since == 0) Require(angle > 2.9f, "The hit is the deepest point, got " + angle);
            previous = angle;
        }
        // A blow cut short by the end of the job eases out.
        state.Advance(750, 0f, 0f);
        Require(MathF.Abs(state.Pose(AppendageFacing.East).Angle - previous) <= BodyMotion.MaxBeatStep + 0.001f, "No snap when the job ends.");
    }

    private static void ShippedValues()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Defs"))) directory = directory.Parent;
        int bodies = 0, moments = 0;
        foreach (string file in new[] { "Defs/Helod/Health/Conditions_Disease.xml", "Defs/Helod/Health/Conditions_BTX.xml", "Defs/Helod/Health/Conditions_Gas.xml", "Defs/Helod/Health/Conditions_Drugs.xml", "Compat/BlancasDrugs/Defs/Conditions_BlancasDrugs.xml", "Defs/Helod/Appearance/WorkMotions_Helod.xml" })
            foreach (XElement def in XDocument.Load(Path.Combine(directory.FullName, file)).Root.Elements())
            {
                string name = def.Element("defName").Value;
                if (def.Element("body") is XElement b)
                {
                    float F(string field, float normal = 0f) => (float?)b.Element(field) ?? normal;
                    var body = new BodyModifier { bend = F("bend"), sway = F("sway"), swaySeconds = F("swaySeconds", 4f), stagger = F("stagger"), shiver = F("shiver"), jerk = F("jerk") };
                    Require(body.Error() == null, name + ": " + body.Error());
                    Require(body.jerk == 0f || def.Element("appendages").Element("spasmSeconds") != null, name + " jerks with spasms it does not have.");
                    bodies++;
                }
                foreach (XElement e in def.Descendants("faceEvents").Elements("li"))
                {
                    var moment = new HelodConditionFaceEvent { seconds = (float)e.Element("seconds"), ticks = (int)e.Element("ticks"), bend = (float?)e.Element("bend") ?? 0f,
                        ears = (float?)e.Element("ears") ?? 0f, beats = (int?)e.Element("beats") ?? 1, face = e.Element("face") == null ? null : new HelodConditionFace() };
                    Require(moment.Error() == null, name + ": " + moment.Error());
                    if (moment.bend != 0f) moments++;
                }
            }
        Require(bodies > 0 && moments > 0, "No body motion in the defs.");
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) <= 1e-3f;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
