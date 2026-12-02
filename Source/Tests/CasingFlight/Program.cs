using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using Helodrace.ModernWar.ModularGraph;

// Fired-case path of the AR-15 graph rifles, from the part defs: checks it, and writes sample paths
// (rifle aimed east, unmirrored; ground coordinates in cells) for ArtSource/AR15Vector/render_casing_flight.py.
//
//     dotnet run --project Source/Tests/CasingFlight -- <output.csv>
internal static class Program
{
    private static int failures;

    private static int Main(string[] args)
    {
        string repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../.."));
        while (!File.Exists(Path.Combine(repo, "AGENTS.md"))) repo = Path.GetDirectoryName(repo);
        XDocument parts = XDocument.Load(Path.Combine(repo, "Defs/ModernWar/ModularGraph/GraphParts_AR15.xml"));
        XDocument frames = XDocument.Load(Path.Combine(repo, "Defs/ModernWar/ModularGraph/GraphWeapons_AR15.xml"));
        Vector2 casePixels = PngSize(Path.Combine(repo, "Textures/Weapons/ModularGraph/AR15/HDG_AR15_Case_556.png"));
        Vector2 roundPixels = PngSize(Path.Combine(repo, "Textures/Weapons/ModularGraph/AR15/HDG_AR15_Round_M855A1.png"));
        Check(casePixels.Y == roundPixels.Y && casePixels.X < roundPixels.X, $"Case image {casePixels} is the case part of the round image {roundPixels}");

        var output = new List<string> { "upper,seed,t,x,y,yaw,inReceiver,landed,deflected" };
        foreach ((string upper, string frame) in new[] { ("HDG_AR15_Upper_M4A1", "HDG_Frame_AR15_M4A1"), ("HDG_AR15_Upper_M16A1", "HDG_Frame_AR15_M16A1") })
        {
            XElement part = parts.Descendants("defName").First(e => e.Value == upper).Parent;
            Vector2 chamber = Point(part.Element("chamberRound").Value);
            Vector2? deflector = part.Element("caseDeflector") == null ? (Vector2?)null : Point(part.Element("caseDeflector").Value);
            XElement frameDef = frames.Descendants("defName").FirstOrDefault(e => e.Value == frame)?.Parent;
            float rpm = float.Parse(frameDef?.Element("roundsPerMinute")?.Value ?? "800", CultureInfo.InvariantCulture);
            const float CellsPerPixel = GraphWeaponWorldRenderer.CellsPerPixel;
            Vector2 center = chamber + casePixels * 0.5f;
            var setup = new GraphCasingFlight.Setup
            {
                chamberCenter = new Vector2(center.X, -center.Y) * CellsPerPixel,   // canvas y runs down, north runs up
                bore = Vector2.UnitX,
                bodyAngle = 0f,
                caseLength = casePixels.X * CellsPerPixel,
                carrierTravel = 190f * CellsPerPixel,
                cycleSeconds = 60f / rpm,
                deflector = deflector == null ? (float?)null : (deflector.Value.X - chamber.X) * CellsPerPixel,
            };
            int deflected = 0;
            float meanForward = 0f, meanRight = 0f, meanRest = 0f;
            const int Runs = 200;
            for (int seed = 0; seed < Runs; seed++)
            {
                var flight = new GraphCasingFlight(setup, new Random(seed));
                GraphCasingFlight.Sample first = flight.At(0f), last = flight.At(flight.RestAt + 1f);
                if (seed == 0)
                    Check(Vector2.Distance(first.position, setup.chamberCenter) < 1e-5f && first.yaw == 0f && first.inReceiver,
                        $"{upper}: the case starts at the chamber, along the bore, inside the receiver");
                if (flight.Deflected) deflected++;
                Vector2 rest = last.position - setup.chamberCenter + new Vector2(0f, GraphCasingFlight.GunHeight);
                meanForward += rest.X / Runs;
                meanRight += -rest.Y / Runs;
                meanRest += flight.RestAt / Runs;
                if (seed < 6)
                    for (float t = 0f; t <= flight.RestAt + 0.0001f; t += t < 0.08f ? 0.001f : 0.01f)
                    {
                        GraphCasingFlight.Sample s = flight.At(t);
                        output.Add(string.Join(",", upper, seed, F(t), F(s.position.X), F(s.position.Y), F(s.yaw), s.inReceiver ? 1 : 0, s.landed ? 1 : 0, flight.Deflected ? 1 : 0));
                    }
            }
            Console.WriteLine($"{upper}: deflected {deflected}/{Runs}, rest {meanForward:+0.00;-0.00} cells along the bore and {meanRight:0.00} to the right of the chamber, still after {meanRest:0.00} s");
            if (deflector != null)
            {
                Check(deflected > Runs * 0.8f, $"{upper}: most cases strike the deflector ({deflected}/{Runs})");
                Check(meanForward > -0.6f, $"{upper}: deflected cases do not carry far behind the shooter ({meanForward:0.00})");
            }
            else
            {
                Check(deflected == 0, $"{upper}: without a deflector no case bounces off one");
                Check(meanForward < -0.5f, $"{upper}: without a deflector the case keeps its rearward throw ({meanForward:0.00})");
            }
            Check(meanRight > 0.6f && meanRight < 2.5f, $"{upper}: cases land to the rifle's right, not exaggerated ({meanRight:0.00} cells)");
        }
        if (args.Length > 0) File.WriteAllLines(args[0], output);
        Console.WriteLine(failures == 0 ? "PASS" : $"FAIL ({failures})");
        return failures == 0 ? 0 : 1;
    }

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
        if (!ok) failures++;
    }

    private static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

    private static Vector2 Point(string text)
    {
        string[] p = text.Split(',');
        return new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture));
    }

    private static Vector2 PngSize(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        return new Vector2(b[16] << 24 | b[17] << 16 | b[18] << 8 | b[19], b[20] << 24 | b[21] << 16 | b[22] << 8 | b[23]);
    }
}
