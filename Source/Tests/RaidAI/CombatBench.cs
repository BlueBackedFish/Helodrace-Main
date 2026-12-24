using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using HarmonyLib;
using Helodrace.RaidAI;
using RimWorld;
using Verse;

namespace Helodrace.Tests.RaidAI;

/// <summary>
/// The fast test bench: one game process works through a list of fights (-hdRaidBench=&lt;folder&gt;, cases in its plan.txt).
/// Every case loads a save, either a colony that is then raided or a snapshot out of the middle of an earlier fight,
/// and runs its ticks back to back without waiting for frames; CombatRecorder logs it in the usual files. While a case
/// runs, snapshots are taken at an interval: the game's save, the raid AI state a save leaves out (<see cref="RaidStateDump"/>)
/// and the random state. A snapshot is everything needed to go on with that fight, as it was or with changed code.
/// </summary>
[StaticConstructorOnStartup]
public static class CombatBench
{
    public static bool Enabled { get; }
    private static readonly string root;
    private static readonly Queue<Dictionary<string, string>> plan = new Queue<Dictionary<string, string>>();
    private static Dictionary<string, string> current;
    private static Game before;
    private static CombatRecorder recorder;
    private static bool finished;
    private static ulong random;
    private static int startTick, snapshotEvery, snapshots;
    private static readonly Stopwatch loadClock = new Stopwatch(), runClock = new Stopwatch(), snapshotClock = new Stopwatch();
    private static readonly FieldInfo NextThingId = AccessTools.Field(typeof(UniqueIDsManager), "nextThingID");
    private static readonly StringBuilder trace = new StringBuilder();
    // A frame passes at every tick that is a multiple of this. Frames touch the game too (regions, caches), so they must
    // come at the same ticks in every run and not whenever the machine was quick enough.
    public const int TicksPerFrame = 60;
    private static readonly PropertyInfo RandomProperty = AccessTools.Property(typeof(Rand), "StateCompressed");
    private static ulong RandomState { get => (ulong)RandomProperty.GetValue(null); set => RandomProperty.SetValue(null, value); }

    static CombatBench()
    {
        Enabled = GenCommandLine.TryGetCommandLineArg("hdRaidBench", out root);
        if (!Enabled) return;
        foreach (string line in File.ReadAllLines(Path.Combine(root, "plan.txt")).Where(l => l.Contains('=')))
            plan.Enqueue(line.Split('|').Select(p => p.Split(new[] { '=' }, 2)).ToDictionary(p => p[0], p => p[1]));
        File.WriteAllText(Path.Combine(root, "bench.txt"), "Raid AI bench: " + plan.Count + " cases\n");
        var h = new Harmony("helodrace.tests.raidai.bench");
        h.Patch(AccessTools.Method(typeof(TickManager), nameof(TickManager.TickManagerUpdate)), prefix: new HarmonyMethod(typeof(CombatBench), nameof(NoTicks)));
        // Dust, sparks, fish shadows and sounds draw random numbers only where the camera looks. Off, so that a fight
        // does not depend on the picture.
        var no = new HarmonyMethod(typeof(CombatBench), nameof(NoTicks));
        foreach (MethodInfo m in AccessTools.GetDeclaredMethods(typeof(GenView)).Where(m => m.Name == "ShouldSpawnMotesAt")) h.Patch(m, prefix: no);
        foreach (MethodInfo m in AccessTools.GetDeclaredMethods(typeof(Verse.Sound.SoundStarter)).Where(m => m.Name.StartsWith("PlayOneShot"))) h.Patch(m, prefix: no);
        // Bullets start where the pawn is drawn, which glides after him by the time a frame took: the place he really is at.
        h.Patch(AccessTools.PropertyGetter(typeof(PawnTweener), "TweenedPos"), postfix: new HarmonyMethod(typeof(CombatBench), nameof(RealPlace)));
        // Pawns and bullets out of the camera's sight are updated only every fifteen ticks: all of them as if watched from near.
        h.Patch(AccessTools.Method(typeof(CameraDriver), "InViewOf"), prefix: new HarmonyMethod(typeof(CombatBench), nameof(InView)));
        h.Patch(AccessTools.PropertyGetter(typeof(CameraDriver), "CurrentZoom"), prefix: new HarmonyMethod(typeof(CombatBench), nameof(Near)));
        // Blood on the ground takes thing numbers now and then in one run and not in the next, and changes nothing in a fight.
        foreach (string name in new[] { "DropBloodFilth", "DropBloodSmear" }) h.Patch(AccessTools.Method(typeof(Pawn_HealthTracker), name), prefix: no);
        // Nothing is looked at: pawns and shots are not drawn. Weapon poses are worked out while drawing.
        h.Patch(AccessTools.Method(typeof(DynamicDrawManager), "DrawDynamicThings"), prefix: no);
        h.Patch(AccessTools.Method(typeof(Verse.Sound.SubSustainer), "StartSample"), prefix: no);
        // Null, as when a sound is out of range; the gunshots of graph weapons come this way.
        h.Patch(AccessTools.Method(typeof(Verse.Sound.SampleOneShot), "TryMakeAndPlay"), prefix: no);
        h.Patch(AccessTools.Method(AccessTools.TypeByName("RimWorld.FishShadowComponent") ?? AccessTools.TypeByName("Verse.FishShadowComponent"), "MapComponentTick"), prefix: no);
        // What a load makes up anew (it draws random numbers) comes out the same every time.
        h.Patch(AccessTools.Method(typeof(Game), nameof(Game.LoadGame)), prefix: new HarmonyMethod(typeof(CombatBench), nameof(SeedLoad)));
        if (plan.Any(c => c.ContainsKey("traceRandom") && c["traceRandom"] != "0"))
        {
            h.Patch(AccessTools.Method(typeof(ThingMaker), nameof(ThingMaker.MakeThing)), postfix: new HarmonyMethod(typeof(CombatBench), nameof(Made)));
            foreach (string name in new[] { "Value", "Int" })
                h.Patch(AccessTools.PropertyGetter(typeof(Rand), name), postfix: new HarmonyMethod(typeof(CombatBench), nameof(Drawn)));
        }
        h.Patch(AccessTools.Method(typeof(Root_Entry), nameof(Root_Entry.Update)), postfix: new HarmonyMethod(typeof(CombatBench), nameof(Pump)));
        h.Patch(AccessTools.Method(typeof(Root_Play), nameof(Root_Play.Update)), postfix: new HarmonyMethod(typeof(CombatBench), nameof(Pump)));
    }

    // Who draws random numbers (Start-Bench -TraceRandom): the way to what makes two runs of one fight differ.
    private static readonly StringBuilder draws = new StringBuilder();
    private static readonly StringBuilder pawnTrace = new StringBuilder();
    private static bool drawing;
    private static void Made(Thing __result)
    {
        if (drawing) draws.Append("made ").Append(__result?.ThingID).Append(' ');
        Drawn();
    }

    private static void Drawn()
    {
        if (!drawing) return;
        draws.Append(GenTicks.TicksGame);
        var frames = new StackTrace(2, false).GetFrames();
        for (int i = 0, n = 0; i < frames.Length && n < 7; i++)
        {
            MethodBase m = frames[i].GetMethod();
            if (m == null || m.DeclaringType == typeof(Rand)) continue;
            draws.Append(' ').Append(m.DeclaringType?.Name).Append('.').Append(m.Name);
            n++;
        }
        draws.Append('\n');
    }

    private static readonly MethodInfo TweenedPosRoot = AccessTools.Method(typeof(PawnTweener), "TweenedPosRoot");
    private static void RealPlace(PawnTweener __instance, ref UnityEngine.Vector3 __result) => __result = (UnityEngine.Vector3)TweenedPosRoot.Invoke(__instance, null);

    private static bool InView(ref bool __result) { __result = true; return false; }
    private static bool Near(ref CameraZoomRange __result) { __result = CameraZoomRange.Closest; return false; }

    private static void SeedLoad()
    {
        RandomState = 1u;
        RaidStateDump.ClearStatics();
    }

    private static void TracePawns()
    {
        foreach (Pawn p in Find.CurrentMap.mapPawns.AllPawnsSpawned)
            pawnTrace.Append(GenTicks.TicksGame).Append(' ').Append(p.thingIDNumber).Append(' ').Append(p.Position.x).Append(',').Append(p.Position.z)
                .Append(' ').Append(p.CurJob?.def.defName ?? "-").Append(' ').Append(p.pather.Moving ? p.pather.nextCellCostLeft : -1f)
                .Append(' ').Append(p.stances.curStance.GetType().Name).Append(' ').Append(p.def.defName).Append('\n');
        foreach (Thing t in Find.CurrentMap.listerThings.ThingsInGroup(ThingRequestGroup.Projectile))
            if (t is Projectile shot)
                pawnTrace.Append(GenTicks.TicksGame).Append(' ').Append(t.def.defName).Append(' ').Append(shot.ExactPosition.x).Append(',').Append(shot.ExactPosition.z)
                    .Append(" -> ").Append(shot.usedTarget).Append(" by ").Append(shot.Launcher?.ThingID).Append('\n');
    }

    // The bench alone moves time on.
    private static bool NoTicks() => false;

    public static bool Arg(string name, out string value)
    {
        value = null;
        return current != null && current.TryGetValue(name, out value) && value.Length > 0;
    }

    private static void Log(string line) => File.AppendAllText(Path.Combine(root, "bench.txt"), line + "\n");
    private static string Get(string key) => current.TryGetValue(key, out string v) ? v : "";
    private static int Number(string key) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;

    public static void Pump()
    {
        if (finished || LongEventHandler.AnyEventNowOrWaiting) return;
        try { Step(); }
        catch (Exception e)
        {
            Log("FAIL " + (current == null ? "?" : Get("name")) + ": " + e);
            Verse.Log.Error(e.ToString());
            Next();
        }
    }

    private static void Next() { current = null; recorder = null; }

    private static void Step()
    {
        if (current == null)
        {
            if (plan.Count == 0)
            {
                finished = true;
                Log("COMPLETE");
                Waylith.EngineApplication.Instance.Quit(0);
                return;
            }
            current = plan.Dequeue();
            before = Current.Game;
            Directory.CreateDirectory(Get("hdRaidRecord"));
            loadClock.Restart();
            string save = Get("save");
            if (save.EndsWith(".gz"))
            {
                using (var gz = new GZipStream(File.OpenRead(save), CompressionMode.Decompress))
                using (FileStream target = File.Create(GenFilePaths.FilePathForSavedGame("BenchCase"))) gz.CopyTo(target);
                save = "BenchCase";
            }
            GameDataSaveLoader.LoadGame(save);
            return;
        }
        if (recorder == null)
        {
            if (Current.Game == null || Current.Game == before || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
            {
                if (loadClock.Elapsed.TotalSeconds > 120) throw new InvalidOperationException("the save did not load");
                return;
            }
            loadClock.Stop();
            Begin();
            return;
        }
        Run();
    }

    private static void Begin()
    {
        before = null;
        DebugSettings.enableStoryteller = false;
        startTick = GenTicks.TicksGame;
        snapshotEvery = Number("snapshots");
        snapshots = 0;
        trace.Clear();
        draws.Clear();
        pawnTrace.Clear();
        snapshotClock.Reset();
        runClock.Restart();
        CombatRecorder found = Current.Game.GetComponent<CombatRecorder>();
        // A seed of its own makes another run of the same fight; without one a snapshot goes on with the state it was taken with.
        random = Get("seed").Length > 0 ? (uint)GenText.StableStringHash(Get("seed")) : 1u;
        if (Get("state").Length > 0)
        {
            JsonObject state = JsonNode.Parse(ReadGz(Get("state"))).AsObject();
            string report = RaidStateDump.Restore(state["raidAI"].AsObject(), Find.CurrentMap);
            if (Get("seed").Length == 0) random = ulong.Parse((string)state["random"], CultureInfo.InvariantCulture);
            found.Resume(state["recorder"].AsObject(), GenTicks.TicksGame);
            Log($"{Get("name")}: restored at tick {GenTicks.TicksGame}; {report}");
        }
        recorder = found;
    }

    private static void Run()
    {
        // Drawing a frame uses random numbers too: the fight goes on with the state its last tick left.
        ulong frame = RandomState;
        RandomState = random;
        runClock.Start();
        while (!recorder.Done)
        {
            drawing = Number("traceRandom") > 0 && recorder.Rel >= Number("traceFrom") && recorder.Rel < Number("traceFrom") + Number("traceRandom");
            Find.TickManager.DoSingleTick();
            if (drawing) TracePawns();
            drawing = false;
            // The random state and the next thing's number (a bullet's hit is drawn from its number) after every tick:
            // two runs are the same fight up to the first line that differs.
            trace.Append(recorder.Rel).Append(' ').Append(RandomState).Append(' ').Append(NextThingId.GetValue(Find.UniqueIDsManager)).Append('\n');
            if (snapshotEvery > 0 && recorder.Rel > 0 && recorder.Rel % snapshotEvery == 0 && !recorder.Done)
            {
                random = RandomState;
                Snapshot();
                RandomState = random;
            }
            if (GenTicks.TicksGame % TicksPerFrame == 0) break;
        }
        runClock.Stop();
        random = RandomState;
        RandomState = frame;
        if (!recorder.Done) return;
        File.WriteAllText(Path.Combine(Get("hdRaidRecord"), "random.txt"), trace.ToString());
        if (draws.Length > 0) File.WriteAllText(Path.Combine(Get("hdRaidRecord"), "draws.txt"), draws.ToString());
        if (pawnTrace.Length > 0) File.WriteAllText(Path.Combine(Get("hdRaidRecord"), "pawns.txt"), pawnTrace.ToString());
        int ticks = GenTicks.TicksGame - startTick;
        double run = runClock.Elapsed.TotalSeconds - snapshotClock.Elapsed.TotalSeconds;
        Log(string.Format(CultureInfo.InvariantCulture, "DONE {0}: load {1:0.0}s, {2} ticks in {3:0.0}s ({4:0} ticks/s), {5} snapshots in {6:0.0}s",
            Get("name"), loadClock.Elapsed.TotalSeconds, ticks, run, ticks / Math.Max(0.001, run), snapshots, snapshotClock.Elapsed.TotalSeconds));
        Next();
    }

    // ---- Collecting ----

    private static void Snapshot()
    {
        snapshotClock.Start();
        string folder = Path.Combine(Get("hdRaidRecord"), "snapshots"), name = "t" + recorder.Rel.ToString("00000", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(folder);
        var state = new JsonObject
        {
            ["tick"] = GenTicks.TicksGame,
            ["rel"] = recorder.Rel,
            ["random"] = random.ToString(CultureInfo.InvariantCulture),
            ["recorder"] = recorder.Describe(),
            ["raidAI"] = RaidStateDump.Capture(Find.CurrentMap, out string skipped)
        };
        WriteGz(Path.Combine(folder, name + ".state.gz"), Encoding.UTF8.GetBytes(state.ToJsonString()));
        GameDataSaveLoader.SaveGame("BenchSnapshot");
        string save = GenFilePaths.FilePathForSavedGame("BenchSnapshot");
        WriteGz(Path.Combine(folder, name + ".rws.gz"), File.ReadAllBytes(save));
        if (snapshots++ == 0 && skipped.Length > 0) Log($"{Get("name")}: not in the snapshot: {skipped}");
        snapshotClock.Stop();
    }

    private static void WriteGz(string path, byte[] data)
    {
        using (var gz = new GZipStream(File.Create(path), CompressionLevel.Fastest)) gz.Write(data, 0, data.Length);
    }

    private static string ReadGz(string path)
    {
        using (var reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress), Encoding.UTF8)) return reader.ReadToEnd();
    }
}

/// <summary>
/// The raid AI state a save does not keep, by reflection, so a new field is in the snapshot without a line here: every
/// [Unsaved] field of the forces, units and members with all it holds, and the map's spatial fields. Pawns, things,
/// units and members are written as references and looked up again in the loaded game.
/// </summary>
public static class RaidStateDump
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    // Rebuilt by the game itself, from the unit tree.
    private static readonly HashSet<string> Derived = new HashSet<string> { "RaidForce.units" };

    private sealed class Context
    {
        public Map map;
        public readonly Dictionary<string, Thing> things = new Dictionary<string, Thing>();
        public readonly SortedSet<string> skipped = new SortedSet<string>(StringComparer.Ordinal);
        public int values;
    }

    private static GameComponent_RaidForces Registry => GameComponent_RaidForces.Instance;
    private static IEnumerable<FieldInfo> AllFields(Type t)
    {
        for (; t != null && t != typeof(object); t = t.BaseType)
            foreach (FieldInfo f in t.GetFields(Fields | BindingFlags.DeclaredOnly)) yield return f;
    }
    private static IEnumerable<FieldInfo> Unsaved(Type t) =>
        AllFields(t).Where(f => f.IsDefined(typeof(UnsavedAttribute), false) && !Derived.Contains(t.Name + "." + f.Name));
    private static FieldInfo SpatialFields => typeof(MapComponent_RaidSpatialField).GetField("fields", Fields);
    // The order wild plants and weather visit the cells in; drawn anew after a load.
    private static object CellOrder(Map map) => AccessTools.Field(typeof(Map), "cellsInRandomOrder").GetValue(map);
    private static FieldInfo CellOrderList => AllFields(typeof(MapCellsInRandomOrder)).First(f => f.FieldType == typeof(List<IntVec3>));
    private static FieldInfo SpatialQueue => typeof(MapComponent_RaidSpatialField).GetField("threatQueue", Fields);

    public static JsonObject Capture(Map map, out string skipped)
    {
        var context = new Context { map = map };
        var forces = new JsonArray();
        foreach (RaidForce force in Registry.Forces)
        {
            var units = new JsonArray();
            foreach (RaidUnit unit in force.AllUnits)
            {
                var members = new JsonArray();
                foreach (RaidMember m in unit.members) members.Add((JsonNode)WriteFields(m, Unsaved(typeof(RaidMember)), context));
                JsonObject u = WriteFields(unit, Unsaved(typeof(RaidUnit)), context);
                u["#members"] = members;
                units.Add((JsonNode)u);
            }
            JsonObject f = WriteFields(force, Unsaved(typeof(RaidForce)), context);
            f["#id"] = force.id;
            f["#units"] = units;
            forces.Add((JsonNode)f);
        }
        var result = new JsonObject { ["forces"] = forces };
        result["cellOrder"] = Write(CellOrderList.GetValue(CellOrder(map)), CellOrderList.FieldType, context);
        result["statics"] = WriteStatics(context);
        MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
        if (field != null)
        {
            result["spatial"] = Write(SpatialFields.GetValue(field), SpatialFields.FieldType, context);
            result["threatQueue"] = Write(SpatialQueue.GetValue(field), SpatialQueue.FieldType, context);
        }
        skipped = string.Join(", ", context.skipped);
        return result;
    }

    public static string Restore(JsonObject state, Map map)
    {
        var context = new Context { map = map };
        foreach (Thing t in map.listerThings.AllThings) context.things[t.ThingID] = t;
        int forces = 0;
        foreach (JsonNode node in state["forces"].AsArray())
        {
            JsonObject f = node.AsObject();
            RaidForce force = Registry.Forces.FirstOrDefault(x => x.id == (int)f["#id"]);
            if (force == null) { context.skipped.Add("force " + f["#id"]); continue; }
            forces++;
            foreach (RaidMember m in force.AllMembers) if (m.pawn != null) context.things[m.pawn.ThingID] = m.pawn;
            ReadFields(force, f, Unsaved(typeof(RaidForce)), context);
            List<RaidUnit> units = force.AllUnits.ToList();
            JsonArray saved = f["#units"].AsArray();
            for (int i = 0; i < units.Count && i < saved.Count; i++)
            {
                JsonObject u = saved[i].AsObject();
                ReadFields(units[i], u, Unsaved(typeof(RaidUnit)), context);
                JsonArray members = u["#members"].AsArray();
                for (int k = 0; k < units[i].members.Count && k < members.Count; k++)
                    ReadFields(units[i].members[k], members[k].AsObject(), Unsaved(typeof(RaidMember)), context);
                // Rooms get new numbers on every load.
                StackUpState stack = units[i].StackUp;
                if (stack.targetRoomId >= 0 && stack.interiorCell.IsValid) stack.targetRoomId = stack.interiorCell.GetRoom(map)?.ID ?? -1;
            }
        }
        foreach (FieldInfo f in Statics)
            if (state["statics"][f.DeclaringType.FullName + "|" + f.Name] is JsonNode saved && f.GetValue(null) is IDictionary dictionary)
                Read(saved, f.FieldType, dictionary, context);
        CellOrderList.SetValue(CellOrder(map), Read(state["cellOrder"], CellOrderList.FieldType, null, context));
        MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
        if (field != null && state["spatial"] != null)
        {
            Read(state["spatial"], SpatialFields.FieldType, SpatialFields.GetValue(field), context);
            Read(state["threatQueue"], SpatialQueue.FieldType, SpatialQueue.GetValue(field), context);
        }
        return $"{forces} forces, {context.values} values" + (context.skipped.Count == 0 ? "" : ", not found: " + string.Join(", ", context.skipped));
    }

    private static JsonObject WriteFields(object owner, IEnumerable<FieldInfo> fields, Context c)
    {
        var o = new JsonObject();
        foreach (FieldInfo f in fields) o[f.Name] = Write(f.GetValue(owner), f.FieldType, c, owner.GetType().Name + "." + f.Name);
        return o;
    }

    private static void ReadFields(object owner, JsonObject o, IEnumerable<FieldInfo> fields, Context c)
    {
        foreach (FieldInfo f in fields)
        {
            if (!o.TryGetPropertyValue(f.Name, out JsonNode node)) continue;
            f.SetValue(owner, Read(node, f.FieldType, f.GetValue(owner), c));
        }
    }

    // What the mod remembers of single pawns and things outside the game (static, by thing id) lasts over a load: the next
    // case would start with what the last one left.
    private static readonly List<FieldInfo> Statics = typeof(RaidForce).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters)
        .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        .Where(f => f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(Dictionary<,>)
            && f.FieldType.GetGenericArguments()[0] == typeof(int) && !Drawn(f.FieldType.GetGenericArguments()[1])).ToList();

    private static bool Drawn(Type t) => t == typeof(Graphic) || t.Namespace?.StartsWith("UnityEngine") == true;

    public static void ClearStatics()
    {
        foreach (FieldInfo f in Statics) (f.GetValue(null) as IDictionary)?.Clear();
    }

    private static JsonObject WriteStatics(Context c)
    {
        var o = new JsonObject();
        foreach (FieldInfo f in Statics)
        {
            if (!(f.GetValue(null) is IDictionary { Count: > 0 } map)) continue;
            var own = new Context { map = c.map };
            JsonNode node = Write(map, f.FieldType, own, f.DeclaringType.Name + "." + f.Name);
            // One that holds more than numbers and references stays out whole: half an entry is worse than none.
            if (own.skipped.Count == 0) o[f.DeclaringType.FullName + "|" + f.Name] = node;
            else c.skipped.UnionWith(own.skipped);
        }
        return o;
    }

    private static JsonNode Text(string s) => JsonValue.Create(s);

    private static JsonNode Write(object v, Type type, Context c, string at = "?")
    {
        if (v == null) return null;
        switch (v)
        {
            case string s: return Text(s);
            case bool b: return JsonValue.Create(b);
            case float x: return Text(x.ToString("R", CultureInfo.InvariantCulture));
            case double x: return Text(x.ToString("R", CultureInfo.InvariantCulture));
            case Enum e: return Text(e.ToString());
            case IntVec3 p: return Text(p.x + "," + p.y + "," + p.z);
            case Thing t: return Text(t.ThingID);
            case Faction f: return JsonValue.Create(f.loadID);
            case Def d: return Text(d.defName);
            case RaidMember m: return Text(m.pawn?.ThingID ?? "");
            case RaidForce f: return JsonValue.Create(f.id);
            case RaidUnit u: return Text(u.force.id + "/" + u.force.AllUnits.ToList().IndexOf(u));
        }
        if (type.IsPrimitive) return Text(Convert.ToString(v, CultureInfo.InvariantCulture));
        if (v is Array a && a.GetType().GetElementType().IsPrimitive)
        {
            var bytes = new byte[Buffer.ByteLength(a)];
            Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
            return new JsonObject { ["n"] = a.Length, ["b"] = Convert.ToBase64String(bytes) };
        }
        if (v is IDictionary map)
        {
            Type value = v.GetType().GetGenericArguments()[1];
            var pairs = new JsonArray();
            foreach (DictionaryEntry e in map)
                pairs.Add((JsonNode)new JsonObject { ["k"] = Write(e.Key, e.Key.GetType(), c, at), ["v"] = Write(e.Value, value, c, at) });
            return pairs;
        }
        if (IsCollection(v.GetType(), out Type element))
        {
            var list = new JsonArray();
            foreach (object x in (IEnumerable)v) list.Add(Write(x, element, c, at));
            return list;
        }
        if (Plain(v.GetType())) return WriteFields(v, AllFields(v.GetType()), c);
        c.skipped.Add(at + " (" + v.GetType().Name + ")");
        return null;
    }

    // The mod's own state classes and tuples, but not what belongs to a thing and is saved with it.
    private static bool Plain(Type t) => !typeof(Delegate).IsAssignableFrom(t) && !typeof(ThingComp).IsAssignableFrom(t) && !typeof(Verb).IsAssignableFrom(t)
        && (t.Namespace?.StartsWith("Helodrace") == true || t.FullName.StartsWith("System.ValueTuple`"));

    private static bool IsCollection(Type t, out Type element)
    {
        element = null;
        if (!t.IsGenericType) return false;
        Type g = t.GetGenericTypeDefinition();
        if (g != typeof(List<>) && g != typeof(HashSet<>) && g != typeof(Queue<>)) return false;
        element = t.GetGenericArguments()[0];
        return true;
    }

    private static object Read(JsonNode n, Type type, object existing, Context c)
    {
        if (n == null) return type.IsValueType ? existing : null;
        c.values++;
        if (type == typeof(string)) return (string)n;
        if (type == typeof(bool)) return (bool)n;
        if (type.IsEnum) return Enum.Parse(type, (string)n);
        if (type.IsPrimitive) return Convert.ChangeType((string)n, type, CultureInfo.InvariantCulture);
        if (type == typeof(IntVec3))
        {
            int[] p = ((string)n).Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            return new IntVec3(p[0], p[1], p[2]);
        }
        if (typeof(Thing).IsAssignableFrom(type)) return Find((string)n, c);
        if (type == typeof(Faction)) return Verse.Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.loadID == (int)n);
        if (typeof(Def).IsAssignableFrom(type)) return GenDefDatabase.GetDefSilentFail(type, (string)n, false);
        if (type == typeof(RaidMember)) return Find((string)n, c) is Pawn p2 ? Registry.MemberOf(p2) : null;
        if (type == typeof(RaidForce)) return Registry.Forces.FirstOrDefault(f => f.id == (int)n);
        if (type == typeof(RaidUnit))
        {
            string[] p = ((string)n).Split('/');
            return Registry.Forces.FirstOrDefault(f => f.id.ToString() == p[0])?.AllUnits.ElementAtOrDefault(int.Parse(p[1]));
        }
        if (type.IsArray)
        {
            Array a = Array.CreateInstance(type.GetElementType(), (int)n["n"]);
            byte[] bytes = Convert.FromBase64String((string)n["b"]);
            Buffer.BlockCopy(bytes, 0, a, 0, bytes.Length);
            return a;
        }
        if (typeof(IDictionary).IsAssignableFrom(type))
        {
            var map = (IDictionary)(existing ?? Activator.CreateInstance(type));
            Type[] args = type.GetGenericArguments();
            map.Clear();
            foreach (JsonNode e in n.AsArray())
            {
                object key = Read(e["k"], args[0], null, c);
                if (key != null) map[key] = Read(e["v"], args[1], null, c);
            }
            return map;
        }
        if (IsCollection(type, out Type element))
        {
            object list = existing ?? Activator.CreateInstance(type);
            type.GetMethod("Clear").Invoke(list, null);
            MethodInfo add = type.GetMethod(type.GetGenericTypeDefinition() == typeof(Queue<>) ? "Enqueue" : "Add", new[] { element });
            foreach (JsonNode e in n.AsArray())
            {
                object value = Read(e, element, null, c);
                if (value != null) add.Invoke(list, new[] { value });
            }
            return list;
        }
        // Through the constructor when there is one: a field newer than the snapshot starts as the code has it, not null.
        object target = existing ?? (type.IsValueType || type.GetConstructor(Fields, null, Type.EmptyTypes, null) != null
            ? Activator.CreateInstance(type, true) : RuntimeHelpers.GetUninitializedObject(type));
        ReadFields(target, n.AsObject(), AllFields(type), c);
        return target;
    }

    private static Thing Find(string id, Context c)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (c.things.TryGetValue(id, out Thing t)) return t;
        c.skipped.Add(id);
        return null;
    }
}

public sealed partial class CombatRecorder
{
    public bool Done => complete;
    /// <summary>Ticks since the raid arrived; negative before.</summary>
    public int Rel => raidTick < 0 ? -1 : GenTicks.TicksGame - raidTick;

    /// <summary>What the recorder has to know to go on with this fight after a load.</summary>
    public JsonObject Describe()
    {
        JsonArray Ids(IEnumerable<int> ids) => new JsonArray(ids.Select(i => (JsonNode)JsonValue.Create(i)).ToArray());
        return new JsonObject
        {
            ["raidTick"] = raidTick, ["mode"] = mode, ["scenario"] = scenario, ["strategy"] = strategyUsed,
            ["faction"] = raidFaction.loadID, ["spawn"] = $"{spawnCell.x},{spawnCell.z}",
            ["raiders"] = Ids(raiders.Select(p => p.thingIDNumber)), ["colonists"] = Ids(colonists.Select(p => p.thingIDNumber)),
            ["forces"] = Ids(forces.Select(f => f.id))
        };
    }

    /// <summary>Takes up a fight in the middle: the raid is on the map already.</summary>
    public void Resume(JsonObject state, int tick)
    {
        map = Find.CurrentMap;
        Arg("hdRaidRecord", out outDir);
        ParseArgs();
        started = raided = true;
        loadedTick = tick;
        mode = (string)state["mode"];
        scenario = (string)state["scenario"];
        strategyUsed = (string)state["strategy"];
        raidTick = (int)state["raidTick"];
        endTick = tick + durationTicks;
        raidFaction = Find.FactionManager.AllFactionsListForReading.First(f => f.loadID == (int)state["faction"]);
        int[] spawn = ((string)state["spawn"]).Split(',').Select(int.Parse).ToArray();
        spawnCell = spawn[0] < 0 ? IntVec3.Invalid : new IntVec3(spawn[0], 0, spawn[1]);
        var alive = new Dictionary<int, Pawn>();
        foreach (Pawn p in map.mapPawns.AllPawns) alive[p.thingIDNumber] = p;
        foreach (JsonNode id in state["raiders"].AsArray())
            if (alive.TryGetValue((int)id, out Pawn p) && raiderIds.Add(p.thingIDNumber)) raiders.Add(p);
        foreach (JsonNode id in state["colonists"].AsArray())
            if (alive.TryGetValue((int)id, out Pawn p) && colonistIds.Add(p.thingIDNumber)) colonists.Add(p);
        foreach (Pawn r in raiders) states[r.thingIDNumber] = new PawnState { pawn = r, lastCell = r.Position, stillSince = tick };
        var ids = new HashSet<int>(state["forces"].AsArray().Select(n => (int)n));
        forces.AddRange(Registry.Forces.Where(f => ids.Contains(f.id)));
        scenarioNotes.Add($"- **Resumed** from a snapshot at t+{tick - raidTick} with {raiders.Count} raiders and {colonists.Count} colonists on the map");
        OpenLogs(tick, 0f);
    }
}
