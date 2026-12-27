using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using HarmonyLib;
using Helodrace.Foundation.Letterbox;
using Helodrace.Tests.WindowPreview;
using RimWorld;
using UnityEngine;
using UnityStubs.Gui;
using Verse;
using Bitmap = System.Drawing.Bitmap;

namespace Helodrace.Tests.LetterboxPreview;

// Program holds game types; loading it has to wait until GameRuntime can resolve the game's assemblies.
internal static class Entry
{
    static int Main(string[] args) => Start(args);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Start(string[] args) => Program.Run(args);
}

// Runs the real letterbox window of the built DLL on the real scene defs outside the game: pictures at several screen sizes, and the
// course of a scene (choices, skipping, queueing, game speed). Pawn portraits need the game's renderer, so stand-ins are put together
// here from the mod's own body, clothing and weapon pictures, in the portrait camera's frame.
// Terrain and things of the base game come from an unpacked copy of its art source (HELOD_VANILLA_ART: a folder of PNGs laid out like Textures).
//   Helodrace.LetterboxPreview <repository> <output folder> [ko|en] [name filter, or "motion" for a run of frames of each scene]
internal static class Program
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static string repository, output, language, filter;
    static readonly string vanilla = Environment.GetEnvironmentVariable("HELOD_VANILLA_ART");
    static readonly Dictionary<string, XmlElement> gameDefs = new();
    static readonly Dictionary<string, string> words = new();
    static readonly Harmony harmony = new("helodrace.tests.letterboxpreview");
    static readonly Dictionary<string, Texture2D> textures = new();
    static readonly Dictionary<(string, int), RenderTexture> portraits = new();
    static readonly Dictionary<Pawn, (string name, string[] worn, string hair, System.Drawing.Color hairColor, string weapon)> people = new();
    static readonly Dictionary<ThingWithComps, string> weapons = new();
    static readonly Dictionary<Pawn, ThingWithComps> guns = new();
    static readonly WindowStack stack = new();
    static double clock = 100;
    static int failures;

    static T New<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    static void Check(bool ok, string text) { if (!ok) failures++; Console.WriteLine((ok ? "PASS: " : "FAIL: ") + text); }
    static void Set(object target, string name, object value)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
            if (t.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) { field.SetValue(target, value); return; }
        throw new MissingFieldException(name);
    }
    static void Patch(MethodBase method, string prefix)
        => harmony.Patch(method ?? throw new MissingMethodException(prefix), new HarmonyMethod(typeof(Program).GetMethod(prefix, Any)));
    static void Patch(Type type, string name, string prefix, params Type[] args)
        => Patch(args.Length == 0 ? AccessTools.Method(type, name) ?? AccessTools.PropertyGetter(type, name) : AccessTools.Method(type, name, args), prefix);

    // ---- Stand-ins for the running game
    static bool Skip() => false;
    static bool One(ref float __result) { __result = 1f; return false; }
    static bool Yes(ref bool __result) { __result = true; return false; }
    static bool No(ref bool __result) { __result = false; return false; }
    static bool Stack(ref WindowStack __result) { __result = stack; return false; }
    static bool Clock(ref double __result) { __result = clock; return false; }
    static bool Plain(TaggedString taggedStr, ref string __result) { __result = taggedStr.RawText; return false; }
    static bool Box(Rect rect, Color color) { GuiBackend.Current.FillRect(rect, color); return false; }
    static bool Over(Rect rect, ref bool __result) { __result = rect.Contains(Event.current.mousePosition); return false; }
    static bool Word(string key, ref TaggedString result, ref bool __result)
    {
        if (!words.TryGetValue(key ?? "", out string text)) Check(false, "text for " + (text = "??" + key));
        result = new TaggedString(text);
        __result = true;
        return false;
    }
    static bool Fill(TaggedString str, ref TaggedString __result) { __result = str; return false; }
    static bool PawnName(Entity __instance, ref string __result) { __result = people[(Pawn)__instance].name; return false; }
    static bool Weapon(Pawn_EquipmentTracker __instance, ref ThingWithComps __result) { guns.TryGetValue(__instance.pawn, out __result); return false; }
    static bool WeaponIcon(Thing thing, ref Texture __result, ref Vector2 iconProportions, ref Color color, ref float scale, ref float angle, ref Material material)
    {
        __result = Load("Weapons/ModularGraph/" + weapons[(ThingWithComps)thing]);
        iconProportions = Vector2.one; color = Color.white; scale = 1f; angle = 0f; material = null;
        return false;
    }
    static bool Portrait(Pawn pawn, Vector2 size, Rot4 rotation, ref RenderTexture __result)
    {
        var key = (people[pawn].name, rotation.AsInt);
        if (!portraits.TryGetValue(key, out __result))
        {
            portraits[key] = __result = New<RenderTexture>();
            Canvas.Pictures[__result] = Dress(pawn, rotation, 1024);
        }
        return false;
    }

    static Texture2D Load(string path)
    {
        if (textures.TryGetValue(path, out var texture)) return texture;
        string file = new[] { Path.Combine(repository, "Textures"), vanilla }.Where(folder => folder != null).Select(folder => Path.Combine(folder, path + ".png")).FirstOrDefault(File.Exists);
        Check(file != null, "texture " + path);
        textures[path] = texture = New<Texture2D>();
        Canvas.Pictures[texture] = file == null ? new Bitmap(4, 4) : new Bitmap(file);
        return texture;
    }

    // Layers of a Helod in the game's order: 1.2 cells wide, the head 0.265 cells above the body, in a frame of 2 cells.
    static Bitmap Dress(Pawn pawn, Rot4 facing, int size)
    {
        var (_, worn, hair, hairColor, _) = people[pawn];
        string view = facing == Rot4.South ? "south" : facing == Rot4.North ? "north" : "east";
        var picture = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = System.Drawing.Graphics.FromImage(picture);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        float quad = size * 0.6f, head = size * 0.265f / 2f;
        void Lay(string path, float up, System.Drawing.Color? tint = null)
        {
            string file = Path.Combine(repository, "Textures/Helod", path + "_" + view + ".png");
            if (!File.Exists(file)) return;
            using var layer = new Bitmap(file);
            using var attributes = new ImageAttributes();
            if (tint is { } c) attributes.SetColorMatrix(new ColorMatrix { Matrix00 = c.R / 255f, Matrix11 = c.G / 255f, Matrix22 = c.B / 255f });
            var at = new System.Drawing.Rectangle((int)((size - quad) / 2), (int)((size - quad) / 2 - up), (int)quad, (int)quad);
            g.DrawImage(layer, at, 0, 0, layer.Width, layer.Height, System.Drawing.GraphicsUnit.Pixel, attributes);
        }
        Lay("Tails/HelodTail", 0, hairColor);
        Lay("Bodies/Naked_Female", 0);
        foreach (string item in worn.Where(w => !w.StartsWith("^"))) Lay("Apparel/" + item, 0);
        Lay("Heads/Female/HelodHead000000", head);
        Lay("Ears/Left/Ear1Left", head, hairColor);
        Lay("Ears/Right/Ear1Right", head, hairColor);
        Lay("Hair/Female/" + hair, head, hairColor);
        foreach (string item in worn.Where(w => w.StartsWith("^"))) Lay("Apparel/" + item[1..], head);
        if (facing == Rot4.West) picture.RotateFlip(System.Drawing.RotateFlipType.RotateNoneFlipX);
        return picture;
    }

    static Pawn Person(string ko, string en, string hair, int hairColor, string weapon, params string[] worn)
    {
        Pawn pawn = New<Pawn>();
        pawn.thingIDNumber = people.Count + 1;
        pawn.def = New<ThingDef>();
        pawn.def.race = New<RaceProperties>();
        pawn.def.race.intelligence = Intelligence.Humanlike;
        pawn.equipment = New<Pawn_EquipmentTracker>();
        pawn.equipment.pawn = pawn;
        if (weapon != null)
        {
            ThingWithComps gun = New<ThingWithComps>();
            gun.def = New<ThingDef>();
            weapons[gun] = weapon;
            guns[pawn] = gun;
        }
        people[pawn] = (language == "ko" ? ko : en, worn, hair, System.Drawing.Color.FromArgb(hairColor >> 16 & 255, hairColor >> 8 & 255, hairColor & 255), weapon);
        return pawn;
    }

    // ---- Real defs and texts
    static XmlElement GameDef(string name)
    {
        if (gameDefs.Count == 0)
            foreach (string file in Directory.GetFiles(Path.Combine(GameFolder, "Data/Core/Defs"), "*.xml", SearchOption.AllDirectories).Where(f => f.Contains("ThingDefs") || f.Contains("TerrainDefs")))
            {
                var xml = new XmlDocument();
                xml.Load(file);
                foreach (XmlElement e in xml.DocumentElement.ChildNodes.OfType<XmlElement>()) if (e["defName"] is { } n) gameDefs[n.InnerText] = e;
            }
        bool found = gameDefs.TryGetValue(name, out var def);
        Check(found, "the base game has " + name);
        return def;
    }
    static string GameFolder => Path.GetDirectoryName(typeof(Pawn).Assembly.Location);
    static TerrainDef Terrain(string name)
    {
        XmlElement xml = GameDef(name);
        var def = New<TerrainDef>();
        def.defName = name; def.texturePath = xml["texturePath"].InnerText; def.color = xml["color"] is { } c ? ParseHelper.FromString<Color>(c.InnerText) : Color.white;
        return def;
    }
    static ThingDef Thing(string name)
    {
        XmlElement xml = GameDef(name);
        var def = New<ThingDef>();
        def.defName = name;
        if (xml["graphicData"] is { } g)
        {
            def.graphicData = new GraphicData { texPath = g["texPath"].InnerText, graphicClass = GenTypes.GetTypeInAnyAssembly("Verse." + (g["graphicClass"]?.InnerText ?? "Graphic_Random")) };
            if (g["drawSize"] is { } size) def.graphicData.drawSize = ParseHelper.FromString<Vector2>(size.InnerText);
            if (g["color"] is { } color) def.graphicData.color = ParseHelper.FromString<Color>(color.InnerText);
            if (g["linkType"] is { } link) def.graphicData.linkType = Enum.Parse<LinkDrawerType>(link.InnerText);
        }
        if (xml["stuffProps"]?["color"] is { } stuff) { def.stuffProps = New<StuffProperties>(); def.stuffProps.color = ParseHelper.FromString<Color>(stuff.InnerText); }
        if (xml["plant"] is { } plant)
        {
            def.plant = New<PlantProperties>();
            def.plant.visualSizeRange = plant["visualSizeRange"] is { } range ? FloatRange.FromString(range.InnerText) : new FloatRange(0.9f, 1.1f);
        }
        return def;
    }
    static Dictionary<string, LetterboxSceneDef> Scenes()
    {
        var xml = new XmlDocument();
        xml.Load(Path.Combine(repository, "Defs/Foundation/LetterboxScenes.xml"));
        var korean = new XmlDocument();
        korean.Load(Path.Combine(repository, "Languages/Korean (한국어)/DefInjected/Helodrace.Foundation.Letterbox.LetterboxSceneDef/LetterboxScenes.xml"));
        var injected = korean.DocumentElement.ChildNodes.OfType<XmlElement>().ToDictionary(e => e.Name, e => e.InnerText);
        var scenes = new Dictionary<string, LetterboxSceneDef>();
        foreach (XmlElement node in xml.DocumentElement.ChildNodes.OfType<XmlElement>().Where(e => e.Name != "SoundDef"))
        {
            var def = DirectXmlToObject.ObjectFromXml<LetterboxSceneDef>(node, false);
            scenes[def.defName] = def;
            // The game fills in references between defs only once all are loaded.
            var ground = node["ground"].ChildNodes.OfType<XmlElement>().ToArray();
            for (int i = 0; i < ground.Length; i++) def.ground[i].terrain = Terrain(ground[i]["terrain"].InnerText);
            var props = node["props"].ChildNodes.OfType<XmlElement>().ToArray();
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i]["def"] is { } thing) def.props[i].def = Thing(thing.InnerText);
                if (props[i]["stuff"] is { } stuff) def.props[i].stuff = Thing(stuff.InnerText);
            }
            string[] errors = def.ConfigErrors().ToArray();
            Check(errors.Length == 0, def.defName + " has no config errors " + string.Join("; ", errors));
            Check(injected.Remove(def.defName + ".label"), def.defName + " label is translated");
            for (int i = 0; i < def.lines.Count; i++)
            {
                bool found = injected.Remove($"{def.defName}.lines.{i}.text", out string text);
                Check(found, $"{def.defName} line {i} is translated");
                if (found && language == "ko") def.lines[i].text = text;
            }
        }
        Check(injected.Count == 0, "no translation is left over " + string.Join(", ", injected.Keys));
        return scenes;
    }

    static void Words()
    {
        Dictionary<string, string> Read(string folder)
        {
            var xml = new XmlDocument();
            xml.Load(Path.Combine(repository, "Languages", folder, "Keyed/Letterbox.xml"));
            return xml.DocumentElement.ChildNodes.OfType<XmlElement>().ToDictionary(e => e.Name, e => e.InnerText);
        }
        var en = Read("English"); var ko = Read("Korean (한국어)");
        Check(en.Keys.ToHashSet().SetEquals(ko.Keys), "both languages have the same keys");
        foreach (var pair in language == "ko" ? ko : en) words[pair.Key] = pair.Value;
    }

    // ---- Driving the window
    static Window_Letterbox Open(LetterboxRequest request) { LetterboxScenes.Open(request); return stack.WindowOfType<Window_Letterbox>(); }

    static void Send(Window window, Canvas canvas, EventType type, Vector2 mouse, KeyCode key = KeyCode.None)
    {
        canvas.Mouse = mouse;
        GuiBackend.Current = canvas;
        AccessTools.Property(typeof(GUIUtility), "NextControlId").SetValue(null, 1000);
        Event.current = new Event { rawType = type, type = type, mousePosition = mouse, button = 0, keyCode = key };
        window.DoWindowContents(new Rect(0, 0, window.windowRect.width, window.windowRect.height));
        if (canvas.GroupCount != 0) Check(false, "unbalanced groups after " + type);
        if (GUI.color != Color.white || GUI.matrix != Matrix4x4.identity || !Verse.Text.WordWrap || Verse.Text.Anchor != TextAnchor.UpperLeft) Check(false, "GUI state left changed after " + type);
    }

    static void Run(Window window, float seconds)
    {
        for (float t = 0; t < seconds && stack.IsOpen(window); t += 0.05f) { clock += 0.05; window.WindowUpdate(); }
    }

    static void Press(Window window, KeyCode key) { using var canvas = new Canvas(8, 8); Send(window, canvas, EventType.KeyDown, default, key); }
    static void Click(Window window, float x, float y)
    {
        using var canvas = new Canvas((int)window.windowRect.width, (int)window.windowRect.height);
        Send(window, canvas, EventType.MouseDown, new Vector2(x, y));
        Send(window, canvas, EventType.MouseUp, new Vector2(x, y));
    }

    static void Shot(string name, LetterboxRequest request, int width, int height, float at, Vector2? mouse = null)
    {
        if (filter != null && !name.Contains(filter)) return;
        UI.screenWidth = width; UI.screenHeight = height;
        Window window = Open(request);
        Run(window, at);
        if (stack.IsOpen(window))
        {
            // Over this stands in for the map.
            var canvas = new Canvas(width, height);
            Send(window, canvas, EventType.Repaint, mouse ?? new Vector2(-50, -50));
            canvas.Save(Path.Combine(output, name + ".png"));
            foreach (string text in canvas.Overflow) Check(false, name + " text runs out of its box: " + text);
            canvas.Dispose();
        }
        else Check(false, name + " was closed before its picture");
        stack.TryRemove(window, false);
    }

    internal static int Run(string[] args)
    {
        repository = args[0]; output = args[1]; language = args.Length > 2 ? args[2] : "ko"; filter = args.Length > 3 ? args[3] : null;
        Directory.CreateDirectory(output);
        Setup();
        Words();
        var scenes = Scenes();
        LetterboxSceneDef heli = scenes["HD_Letterbox_Helicopter"], car = scenes["HD_Letterbox_Vehicle"], standoff = scenes["HD_Letterbox_Standoff"];

        string[] soldier = { "HD_UCPPants/HD_UCPPants_Female", "HD_UCPBlouse/HD_UCPBlouse_Female", "HD_IOTVGen4Assault/HD_IOTVGen4Assault_Female", "^HD_FASTMT/HD_FASTMT" };
        string[] light = { "HD_UCPPants/HD_UCPPants_Female", "HD_ACSUpper/HD_ACSUpper_Female", "HD_IOTVGen4Assault/HD_IOTVGen4Assault_Female" };
        string[] rancher = { "HD_WildWestMaleCasual/HD_WildWestMaleCasual_Female", "HD_WildWestLeatherVest/HD_WildWestLeatherVest_Female", "^HD_CowboyHat/HD_CowboyHat" };
        string[] casual = { "HD_WildWestFemaleCasual/HD_WildWestFemaleCasual_Female" };
        Pawn a = Person("한나", "Hanna", "Hair3", 0x8a5a3a, "AR15/HDG_AR15_M16A4_Assembled", soldier), b = Person("도리스", "Doris", "Hair5", 0xc9b28a, "AR15/HDG_AR15_M27IAR_Assembled", soldier),
            d = Person("세라", "Sera", "Hair2", 0xa8a29a, "AR15/HDG_AR15_M16A4_Assembled", light),
            f = Person("보르", "Bor", "Hair4", 0x4a3a30, "AR15/HDG_AR15_M16A1_Assembled", rancher), h = Person("이다", "Ida", "Hair6", 0xb07a4a, null, casual);
        LetterboxRequest Heli() => new LetterboxRequest(heli).CastAnyone(new[] { a, b, d });
        LetterboxRequest Car() => new LetterboxRequest(car).CastAnyone(new[] { d, a, b });
        LetterboxRequest Plain() => new LetterboxRequest(standoff).Cast("lead", a).Cast("squad", b, d).Cast("subject", f, h);
        LetterboxRequest Asked() => Plain()
            .Say("lead", words["HD_Letterbox_Debug_Demand"], new LetterboxChoice { id = "talk", label = words["HD_Letterbox_Debug_Talk"] }, new LetterboxChoice { id = "warn", label = words["HD_Letterbox_Debug_Warn"] },
                new LetterboxChoice { id = "leave", label = words["HD_Letterbox_Debug_Leave"], disabledReason = words["HD_Letterbox_Debug_LeaveBlocked"] })
            .Say("subject", words["HD_Letterbox_Debug_Answer"]);

        if (filter == "motion")
        {
            foreach (var (name, request) in new (string, Func<LetterboxRequest>)[] { ("helicopter", Heli), ("vehicle", Car), ("standoff", Asked) })
                for (int i = 0; i < 40; i++) Shot($"motion_{name}_{i:00}", request(), 960, 540, 0.1f * i + 0.05f);
            return failures == 0 ? 0 : 1;
        }
        Shot("helicopter_1920x1080", Heli(), 1920, 1080, 3f);
        Shot("helicopter_later_1920x1080", Heli(), 1920, 1080, 3.6f);
        Shot("vehicle_1920x1080", Car(), 1920, 1080, 3f);
        Shot("vehicle_later_1920x1080", Car(), 1920, 1080, 4.2f);
        Shot("standoff_1920x1080", Plain(), 1920, 1080, 3f);
        Shot("choices_1920x1080", Asked(), 1920, 1080, 3f, new Vector2(960, 860));
        Shot("opening_1_1280x720", Heli(), 1280, 720, 0.35f);
        Shot("opening_2_1280x720", Heli(), 1280, 720, 0.85f);
        // An ultrawide screen, 4:3, and 1920x1080 at interface scale 2.
        Shot("wide_3440x1440", Car(), 3440, 1440, 3f);
        Shot("old_1024x768", Plain(), 1024, 768, 3f);
        Shot("scale2_960x540", Asked(), 960, 540, 3f);
        if (filter == null) Course(standoff, Plain, Asked, a);
        Console.WriteLine(failures == 0 ? "all passed" : failures + " failed");
        return failures == 0 ? 0 : 1;
    }

    // ---- The course of a scene
    static void Course(LetterboxSceneDef sample, Func<LetterboxRequest> plain, Func<LetterboxRequest> asked, Pawn a)
    {
        UI.screenWidth = 1280; UI.screenHeight = 720;
        TickManager ticks = Find.TickManager;
        var told = new List<LetterboxResult>();
        LetterboxRequest Told(LetterboxRequest request) { request.OnFinished = told.Add; return request; }
        LetterboxResult Last() => told.Count == 0 ? null : told[^1];

        Set(ticks, "curTimeSpeed", TimeSpeed.Fast);
        Window w = Open(Told(plain()));
        Check(LetterboxScenes.IsOpen && stack.WindowsForcePause, "the scene stops the game");
        Run(w, 60);
        Check(!LetterboxScenes.IsOpen && told.Count == 1 && Last().End == LetterboxEnd.Completed, "a scene without questions ends by itself and reports once");
        Check(!stack.WindowsForcePause && ticks.CurTimeSpeed == TimeSpeed.Fast, "the game runs on at its old speed");

        w = Open(Told(plain())); Run(w, 0.3f); w.OnCancelKeyPressed(); Run(w, 2);
        Check(told.Count == 2 && Last().End == LetterboxEnd.Skipped, "Esc skips the scene, even while it opens");

        w = Open(Told(plain())); Run(w, 2); Click(w, 1240, 46); Run(w, 2);
        Check(told.Count == 3 && Last().End == LetterboxEnd.Skipped, "the skip button skips");

        w = Open(Told(plain())); Run(w, 1.5f); for (int i = 0; i < sample.lines.Count + 1; i++) Press(w, KeyCode.Space); Run(w, 2);
        Check(told.Count == 4 && Last().End == LetterboxEnd.Completed, "Space goes through the captions to the end");

        LetterboxRequest running = Told(asked()); running.PauseGame = false;
        w = Open(running);
        Check(!stack.WindowsForcePause, "the game runs on when asked to");
        Run(w, 60);
        Check(LetterboxScenes.IsOpen, "a question waits for its answer");
        w.OnCancelKeyPressed(); Press(w, KeyCode.Space); Run(w, 3);
        Check(LetterboxScenes.IsOpen, "a question cannot be skipped");
        Press(w, KeyCode.Alpha3); Run(w, 3);
        Check(LetterboxScenes.IsOpen, "a barred choice cannot be taken");
        Press(w, KeyCode.Alpha2); Run(w, 60);
        Check(told.Count == 5 && Last().End == LetterboxEnd.Completed && Last().LastChoice == "warn" && Last().Choices.Count == 1, "the choice is reported");

        w = Open(Told(asked())); Run(w, 2);
        for (int y = 300; y < 640 && told.Count == 5; y += 10) { Click(w, 640, y); Run(w, 0.05f); if (Traversed(w).Count > 0) break; }
        Check(Traversed(w).SequenceEqual(new[] { "talk" }), "a click takes the choice under the pointer");
        stack.TryRemove(w, false);
        Check(told.Count == 6 && Last().End == LetterboxEnd.Closed && Last().LastChoice == "talk", "a window closed from outside still reports");

        LetterboxRequest strict = Told(plain()); strict.Skippable = false;
        w = Open(strict); Run(w, 2); w.OnCancelKeyPressed(); Press(w, KeyCode.Space); Click(w, 1240, 46); Run(w, 2);
        Check(LetterboxScenes.IsOpen && told.Count == 6, "a scene that must be seen cannot be skipped");
        LetterboxScenes.Open(Told(asked()));
        LetterboxScenes.Close(); Run(w, 2);
        Check(told.Count == 7 && Last().End == LetterboxEnd.Closed && LetterboxScenes.IsOpen, "code closes the scene and the next in line opens");
        Window next = stack.WindowOfType<Window_Letterbox>();
        Check(next != w && stack.WindowsForcePause, "the next scene stops the game again");
        stack.TryRemove(next, false);
        Check(!LetterboxScenes.IsOpen && ticks.CurTimeSpeed == TimeSpeed.Fast, "after the last scene the speed is back");

        var branching = new LetterboxRequest(sample) { Lines = new List<LetterboxLine>
        {
            new() { speaker = "lead", text = "1", choices = { new LetterboxChoice { id = "out", label = "out", next = LetterboxLine.End }, new LetterboxChoice { id = "on", label = "on", next = "b" } } },
            new() { speaker = "squad", text = "nobody plays this" }, new() { id = "a", text = "2", next = LetterboxLine.End }, new() { id = "b", text = "3", next = "a" },
        } }.Cast("lead", a, a);
        branching.OnFinished = told.Add;
        w = Open(branching); Run(w, 2); Press(w, KeyCode.Alpha2);
        Check((int)Get(w, "line") == 2 && ((List<LetterboxLine>)Get(w, "lines")).Count == 3, "a choice jumps to its line, and lines of missing speakers are left out");
        Check(((Pawn[])Get(w, "filled")).Count(p => p == a) == 1, "nobody appears twice");
        Run(w, 60);
        Check(told.Count == 9 && Last().End == LetterboxEnd.Completed, "the branch runs to its end");
    }

    static object Get(object target, string name) => target.GetType().GetField(name, Any).GetValue(target);
    static List<string> Traversed(Window w) => (List<string>)Get(w, "chosen");

    static void Setup()
    {
        Patch(typeof(Helodrace.HelodRace).Assembly.GetType("Helodrace.IntranetUi"), "Load", nameof(NoPicture));
        // Not ContentFinder itself: the runtime inlines that generic method sooner or later, past the patch.
        Type scenery = typeof(LetterboxScenes).Assembly.GetType("Helodrace.Foundation.Letterbox.LetterboxScenery");
        Patch(scenery, "Picture", nameof(Picture));
        Patch(scenery, "Folder", nameof(Pictures));
        Patch(typeof(Find), "WindowStack", nameof(Stack));
        Patch(typeof(Waylith.Time), "RealtimeSinceStartupAsDouble", nameof(Clock));
        Patch(typeof(Translator), "TryTranslate", nameof(Word), typeof(string), typeof(TaggedString).MakeByRefType());
        Patch(typeof(GrammarResolverSimple), "Formatted", nameof(Fill), typeof(TaggedString), typeof(List<string>), typeof(List<object>));
        Patch(typeof(Verse.Text), "TinyFontSupported", nameof(Yes));
        Patch(typeof(TexUI).TypeInitializer, nameof(Skip));
        Patch(typeof(Prefs), "UIScale", nameof(One));
        Patch(typeof(Prefs), "LogVerbose", nameof(No));
        Patch(typeof(Prefs), "ScreenShakeIntensity", nameof(One));
        Patch(typeof(ColoredText), "Resolve", nameof(Plain));
        Patch(typeof(Widgets), "DrawBoxSolid", nameof(Box));
        Patch(typeof(Verse.Mouse), "IsOver", nameof(Over));
        Patch(typeof(Verse.Sound.MouseoverSounds), "DoRegion", nameof(Skip), typeof(Rect));
        foreach (MethodInfo tip in typeof(TooltipHandler).GetMethods().Where(m => m.Name.StartsWith("TipRegion"))) Patch(tip, nameof(Skip));
        Patch(typeof(Verse.Sound.SoundStarter), "PlayOneShotOnCamera", nameof(Skip));
        Patch(AccessTools.PropertyGetter(typeof(Entity), "LabelShortCap"), nameof(PawnName));
        Patch(typeof(Pawn_EquipmentTracker), "Primary", nameof(Weapon));
        Patch(typeof(ThingDef), "IsRangedWeapon", nameof(Yes));
        Patch(typeof(PortraitsCache), "Get", nameof(Portrait));
        Patch(typeof(Widgets).GetMethods(Any).Single(m => m.Name == "GetIconFor" && m.GetParameters()[0].ParameterType == typeof(Thing)), nameof(WeaponIcon));

        float[] sizes = { 12, 14, 21 };
        for (int i = 0; i < 3; i++) Verse.Text.fontStyles[i].fontSize = (int)sizes[i];
        Game game = New<Game>();
        Current.Game = game;
        game.tickManager = New<TickManager>();
    }

    static bool NoPicture(ref Texture2D __result) { __result = null; return false; }
    static bool Picture(string path, ref Texture2D __result) { __result = Load(path); return false; }
    static bool Pictures(string path, ref Texture2D[] __result)
    {
        string folder = Path.Combine(vanilla ?? "", path);
        string[] files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png") : Array.Empty<string>();
        Check(files.Length > 0, "pictures in " + path);
        __result = files.Select(file => Load(path + "/" + Path.GetFileNameWithoutExtension(file))).ToArray();
        return false;
    }
}
