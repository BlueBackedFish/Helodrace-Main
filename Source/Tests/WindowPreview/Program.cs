using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using HarmonyLib;
using Helodrace;
using Helodrace.Economy;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using UnityStubs.Gui;
using Verse;

namespace Helodrace.Tests.WindowPreview;

// Program holds game types; loading it has to wait until GameRuntime can resolve the game's assemblies.
internal static class Entry
{
    static int Main(string[] args) => Start(args);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Start(string[] args) => Program.Run(args);
}

// Draws the real intranet and questline windows of the built DLL outside the game, one picture per page and state, and drives
// it with synthetic mouse events. The colony around it (faction, maps, terms, money) is made up here.
//   Helodrace.WindowPreview <repository> <output folder> [ko|en] [name filter]
internal static partial class Program
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static string repository, output, filter;
    static readonly Dictionary<string, string> words = new();
    static readonly Harmony harmony = new("helodrace.tests.windowpreview");
    static readonly Dictionary<string, Texture2D> textures = new();
    static Faction high, colony;
    static Map home, outpost;
    static CompTelegraphTable comp;
    static GameComponent_VesenicaCompanies companies;
    static ThingWithComps table;
    static List<WorldObject> bases = new();
    static string failure, orderFailure;
    static bool locked;
    static int failures;
    static double clock = 100;
    static T New<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    static void Set(object target, string name, object value)
    {
        Type type = target as Type ?? target.GetType();
        for (Type t = type; t != null; t = t.BaseType)
            if (t.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) { field.SetValue(target is Type ? null : target, value); return; }
        throw new MissingFieldException(type.Name, name);
    }
    static object Get(object target, string name)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
            if (t.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) return field.GetValue(target);
        throw new MissingFieldException(name);
    }

    static void Patch(MethodBase method, string prefix)
        => harmony.Patch(method ?? throw new MissingMethodException(prefix), new HarmonyMethod(typeof(Program).GetMethod(prefix, Any)));
    static void Patch(Type type, string name, string prefix, params Type[] args)
        => Patch(args.Length == 0 ? AccessTools.Method(type, name) ?? AccessTools.PropertyGetter(type, name) : AccessTools.Method(type, name, args), prefix);

    // ---- Stand-ins for the parts of the game that need a running colony
    static bool Skip() => false;
    static bool Plain(TaggedString taggedStr, ref string __result) { __result = taggedStr.RawText; return false; }
    static bool One(ref float __result) { __result = 1f; return false; }
    static bool Yes(ref bool __result) { __result = true; return false; }
    static bool LoadTexture(string path, ref Texture2D __result) { __result = Texture("UI/Intranet/" + path); return false; }
    static bool Word(string key, ref TaggedString result, ref bool __result)
    {
        __result = words.TryGetValue(key ?? "", out string text);
        if (!__result) { text = "??" + key; Report("no text for " + key); }
        result = new TaggedString(text.Replace("\\n", "\n"));
        __result = true;
        return false;
    }
    static bool Fill(TaggedString str, List<object> argsObjectsArg, ref TaggedString __result)
    { string text = str.RawText; for (int i = 0; i < argsObjectsArg.Count; i++) text = text.Replace("{" + i + "}", argsObjectsArg[i]?.ToString()); __result = text; return false; }
    static bool Box(Rect rect, Color color) { GuiBackend.Current.FillRect(rect, color); return false; }
    static bool Frame(Rect rect, int thickness)
    {
        var canvas = GuiBackend.Current; Color c = GUI.color;
        canvas.FillRect(new Rect(rect.x, rect.y, thickness, rect.height), c); canvas.FillRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), c);
        canvas.FillRect(new Rect(rect.x + thickness, rect.y, rect.width - thickness * 2, thickness), c); canvas.FillRect(new Rect(rect.x + thickness, rect.yMax - thickness, rect.width - thickness * 2, thickness), c);
        return false;
    }
    static bool Over(Rect rect, ref bool __result) { __result = rect.Contains(Event.current.mousePosition) && !GuiBackend.Current.MouseOutsideHitClip; return false; }
    static bool Provider(ref Faction __result) { __result = high; return false; }
    static bool Failure(ref string __result) { __result = failure; return false; }
    static bool Allowed(ref string __result) { __result = null; return false; }
    static bool OrderCheck(ref string __result) { __result = orderFailure; return false; }
    static bool Money(ref int __result) { __result = 1840; return false; }
    static bool Credit(ref float __result) { __result = 320; return false; }
    static bool Date(ref string __result) { __result = "봄 6일, 5503"; return false; }
    static bool Period(int numTicks, ref string __result) { __result = $"{numTicks / 60000f:0.#}일"; return false; }
    static bool FactionName(Faction __instance, ref string __result) { __result = __instance == high ? "프로비던스 주" : "새벽 정착지"; return false; }
    static bool Goodwill(ref int __result) { __result = 62; return false; }
    static bool ObjectLabel(WorldObject __instance, ref string __result) { int i = bases.IndexOf(__instance); __result = i < 0 ? __instance == outpost.info.parent ? "북쪽 개척지" : "새벽 정착지" : $"전진기지 {(char)('A' + i)}"; return false; }
    static bool Unlocked(ref IReadOnlyList<TelegraphCompany> __result) { __result = locked ? new List<TelegraphCompany>() : TelegraphCompanies.VesenicaCompanies; return false; }
    static bool Bases(ref List<WorldObject> __result) { __result = bases; return false; }
    static bool BaseStatus(WorldObject __0, ref string __result) { __result = bases.IndexOf(__0) == 0 ? "완성" : "건설중: 3.5일 남음"; return false; }
    static bool ShopMaps(ref IEnumerable<Map> __result) { __result = new[] { home, outpost }; return false; }
    static bool Distance(Map map, ref float? __result) { __result = map == home ? 18f : 47f; return false; }
    static bool Cost(TelegraphCompany company, IReadOnlyDictionary<ThingDef, int> lots, ref int __result)
    { var shop = VesenicaCompanyTermsDef.Terms.Shop(company); __result = shop.catalog.Where(i => lots.ContainsKey(i.thing)).Sum(i => Price(i) * lots[i.thing]); return false; }
    static int Price(VesenicaCatalogItem item) => item.price > 0 ? item.price : 24 + item.lot;
    static bool LotPrice(VesenicaCatalogItem item, ref int __result) { __result = Price(item); return false; }
    static bool Icon(Rect rect, ThingDef thingDef) { if (thingDef.uiIcon is { } icon) GuiBackend.Current.DrawTexture(rect, icon, ScaleMode.ScaleToFit, GUI.color); return false; }
    static bool DefLabel(Def __instance, ref TaggedString __result) { __result = __instance.label; return false; }
    static bool Clock(ref double __result) { __result = clock; return false; }

    static void Report(string text) { failures++; Console.WriteLine("FAIL: " + text); }
    static void Check(bool ok, string text) { if (ok) Console.WriteLine("PASS: " + text); else Report(text); }

    static Texture2D Texture(string path)
    {
        if (textures.TryGetValue(path, out var texture)) return texture;
        string file = Path.Combine(repository, "Textures", path + ".png");
        if (!File.Exists(file)) { Report("no texture " + path); return null; }
        return textures[path] = Canvas.Load(file);
    }

    static Texture2D ProductPicture(string defName, string label)
    {
        foreach (string file in Directory.EnumerateFiles(Path.Combine(repository, "Defs"), "*.xml", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            if (!text.Contains($"<defName>{defName}</defName>")) continue;
            XElement def = XDocument.Parse(text).Descendants("defName").First(e => e.Value == defName).Parent;
            string tex = def.Element("uiIconPath")?.Value ?? def.Element("graphicData")?.Element("texPath")?.Value;
            if (tex == null) break;
            foreach (string suffix in new[] { "", "_east", "_south", "_north" })
                if (File.Exists(Path.Combine(repository, "Textures", tex + suffix + ".png"))) return Canvas.Load(Path.Combine(repository, "Textures", tex + suffix + ".png"));
            string folder = Path.Combine(repository, "Textures", tex);
            if (Directory.Exists(folder) && Directory.GetFiles(folder, "*.png").FirstOrDefault() is { } first) return Canvas.Load(first);
        }
        // Base-game art lives inside the game's archives: a crate with the item's first letter stands in for it.
        var picture = new System.Drawing.Bitmap(128, 128);
        using (var g = System.Drawing.Graphics.FromImage(picture))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.FillEllipse(System.Drawing.Brushes.Tan, 14, 14, 100, 100);
            g.DrawString(label[..1], new System.Drawing.Font("Malgun Gothic", 52, System.Drawing.GraphicsUnit.Pixel), System.Drawing.Brushes.SaddleBrown, 32, 24);
        }
        var texture = new Texture2D(128, 128);
        Canvas.Pictures[texture] = picture;
        return texture;
    }

    static VesenicaCompanyTermsDef Terms()
    {
        XElement xml = XDocument.Load(Path.Combine(repository, "Defs/ColdWar/VesenicaIntranet.xml")).Descendants("Helodrace.VesenicaCompanyTermsDef").First();
        var labels = new Dictionary<string, string>
        {
            ["MealSurvivalPack"] = "포장된 생존 식량", ["Apparel_Parka"] = "파카", ["HD_ArmorPlate_SAPI"] = "SAPI 방탄판", ["HD_ArmorPlate_ESAPI"] = "ESAPI 방탄판", ["Cloth"] = "천", ["MedicineIndustrial"] = "의약품",
            ["RawRice"] = "쌀", ["RawPotatoes"] = "감자", ["RawCorn"] = "옥수수", ["RawBerries"] = "베리", ["Milk"] = "우유", ["Pemmican"] = "페미컨", ["Chocolate"] = "초콜릿", ["MealFine"] = "고급 식사", ["Beer"] = "맥주",
            ["HD_AGM114K_Missile"] = "AGM-114K 헬파이어 II 미사일", ["HD_AGM114L_Missile"] = "AGM-114L 롱보우 헬파이어 미사일", ["HD_BGM71E_Round"] = "BGM-71E TOW 2A 미사일", ["HD_BGM71F_Round"] = "BGM-71F TOW 2B 미사일", ["HD_FGM148_Round"] = "FGM-148 재블린 미사일", ["HD_Gun_FGM148_Javelin"] = "FGM-148 재블린 명령발사장치",
            ["HD_MQ1Predator"] = "MQ-1C 그레이 이글", ["HD_CQ10BSnowGoose"] = "CQ-10B 스노우구스"
        };
        VesenicaShopTerms Shop(string name)
        {
            XElement e = xml.Element(name);
            var shop = new VesenicaShopTerms { landingSpots = e.Element("landingSpots") != null, maxLots = (int)e.Element("maxLots"), baseFee = (int)e.Element("baseFee"), feePerTile = (float)e.Element("feePerTile"), leadTicks = (int)e.Element("leadTicks") };
            foreach (XElement li in e.Element("catalog").Elements("li"))
            {
                string defName = li.Element("thing").Value, label = labels[defName];
                ThingDef def = New<ThingDef>();
                def.defName = defName; def.label = label;
                def.description = label + "의 제품 설명이 이 자리에 들어간다. 실제 게임에서는 아이템 설명문을 그대로 보여 주므로 여러 줄이 될 수 있고, 긴 설명은 정해진 영역 안에서 줄을 바꾸거나 스크롤된다.";
                def.uiIcon = ProductPicture(defName, label);
                shop.catalog.Add(new VesenicaCatalogItem { thing = def, lot = (int)li.Element("lot"), price = (int?)li.Element("price") ?? 0 });
            }
            return shop;
        }
        var terms = New<VesenicaCompanyTermsDef>();
        terms.gridCorePortFee = 150; terms.gridCoreMaxPorts = 4; terms.gridCoreBillingTicks = 420000; terms.gridCorePayPerKWh = .15f;
        terms.gridCoreCapWeeklyFee = 60; terms.gridCoreCapKWh = 500; terms.gridCoreDeliveryTicks = 30000;
        terms.forwardDynamics = Shop("forwardDynamics"); terms.halberd = Shop("halberd"); terms.loomwing = Shop("loomwing"); terms.harvestMart = Shop("harvestMart");
        return terms;
    }

    static void Setup(string language)
    {
        string folder = Path.Combine(repository, "Languages", language == "en" ? "English" : "Korean (한국어)", "Keyed");
        foreach (string file in Directory.EnumerateFiles(folder, "*.xml", SearchOption.AllDirectories))
            foreach (XElement e in XDocument.Load(file).Root.Elements()) words[e.Name.LocalName] = e.Value;

        Patch(typeof(Dialog_VesenicaIntranet).Assembly.GetType("Helodrace.IntranetUi"), "Load", nameof(LoadTexture));
        Patch(typeof(Translator), "TryTranslate", nameof(Word), typeof(string), typeof(TaggedString).MakeByRefType());
        Patch(typeof(GrammarResolverSimple), "Formatted", nameof(Fill), typeof(TaggedString), typeof(List<string>), typeof(List<object>));
        Patch(typeof(Verse.Text), "TinyFontSupported", nameof(Yes));
        Patch(typeof(TexUI).TypeInitializer, nameof(Skip));
        Patch(typeof(Prefs), "UIScale", nameof(One));
        Patch(typeof(ColoredText), "Resolve", nameof(Plain));
        Patch(typeof(Widgets), "DrawBoxSolid", nameof(Box));
        Patch(typeof(Widgets), "DrawBox", nameof(Frame));
        Patch(typeof(Verse.Mouse), "IsOver", nameof(Over));
        Patch(typeof(Verse.Sound.MouseoverSounds), "DoRegion", nameof(Skip), typeof(Rect));
        foreach (MethodInfo tip in typeof(TooltipHandler).GetMethods().Where(m => m.Name.StartsWith("TipRegion"))) Patch(tip, nameof(Skip));
        Patch(typeof(Widgets), "ThingIcon", nameof(Icon), typeof(Rect), typeof(ThingDef), typeof(ThingDef), typeof(ThingStyleDef), typeof(float), typeof(Color?), typeof(int?), typeof(float));
        Patch(typeof(Def), "LabelCap", nameof(DefLabel));
        if (AccessTools.DeclaredPropertyGetter(typeof(ThingDef), "LabelCap") is { } own) Patch(own, nameof(DefLabel));
        if (AccessTools.DeclaredPropertyGetter(typeof(BuildableDef), "LabelCap") is { } build) Patch(build, nameof(DefLabel));
        Patch(typeof(Waylith.Time), "RealtimeSinceStartupAsDouble", nameof(Clock));
        Patch(typeof(CompTelegraphTable), "HighProvider", nameof(Provider));
        Patch(typeof(CompTelegraphTable), "ConnectionFailure", nameof(Failure));
        Patch(typeof(CompTelegraphTable), "TransmissionFailure", nameof(Allowed));
        Patch(typeof(Faction), "Name", nameof(FactionName));
        Patch(typeof(Faction), "PlayerGoodwill", nameof(Goodwill));
        Patch(typeof(WorldObject), "LabelCap", nameof(ObjectLabel));
        Patch(typeof(GenDate), "ToStringTicksToPeriod", nameof(Period));
        Type dialog = typeof(Dialog_VesenicaIntranet);
        Patch(dialog, "ColonySthaler", nameof(Money));
        Patch(dialog, "FormatMailDate", nameof(Date));
        Patch(dialog, "UnlockedCompanies", nameof(Unlocked));
        Patch(dialog, "ForwardBaseObjects", nameof(Bases));
        Patch(typeof(Dialog_TelegraphTable), "GetMilitaryCredit", nameof(Credit));
        Patch(typeof(Dialog_TelegraphTable), "GetForwardBaseContractStatus", nameof(BaseStatus));
        Type shops = typeof(GameComponent_VesenicaCompanies);
        Patch(shops, "ShopDestinations", nameof(ShopMaps));
        Patch(shops, "SettlementDistance", nameof(Distance));
        Patch(shops, "GoodsCost", nameof(Cost));
        Patch(typeof(VesenicaShopTerms), "LotPrice", nameof(LotPrice));
        Patch(shops, "OrderFailure", nameof(OrderCheck));
        Patch(shops, "GridCoreSignFailure", nameof(Allowed));
        Patch(shops, "GridCorePortFailure", nameof(Allowed));

        // Game sizes of the three interface fonts.
        float[] sizes = { 12, 14, 21 };
        for (int i = 0; i < 3; i++)
            foreach (GUIStyle style in new[] { Verse.Text.fontStyles[i], Verse.Text.textFieldStyles[i] }) { style.fontSize = (int)sizes[i]; }

        high = New<Faction>(); colony = New<Faction>();
        Map NewMap(int id) { Map map = New<Map>(); map.uniqueID = id; map.info = New<MapInfo>(); map.info.parent = New<Settlement>(); return map; }
        home = NewMap(0); outpost = NewMap(1);
        Game game = New<Game>();
        Current.Game = game;
        Set(game, "maps", new List<Map> { home, outpost });
        game.tickManager = New<TickManager>();
        Set(game.tickManager, "ticksGameInt", 900000);
        World world = New<World>();
        world.factionManager = New<FactionManager>();
        Set(world.factionManager, "ofPlayer", colony);
        Set(game, "worldInt", world);
        companies = new GameComponent_VesenicaCompanies(game);
        game.components = new List<GameComponent> { companies, new GameComponent_CompanyRelations(game) };
        Set(typeof(VesenicaCompanyTermsDef), "cached", Terms());

        table = New<ThingWithComps>();
        comp = New<CompTelegraphTable>();
        comp.parent = table;
        Set(table, "comps", new List<ThingComp> { comp });
        Set(table, "mapIndexOrState", (sbyte)0);
    }

    // ---- Driving the window

    static readonly Vector2 Size = new(1180, 800);

    static void Send(Dialog_VesenicaIntranet window, Canvas canvas, EventType type, Vector2 mouse, int button = 0)
    {
        canvas.Mouse = mouse;
        GuiBackend.Current = canvas;
        AccessTools.Property(typeof(GUIUtility), "NextControlId").SetValue(null, 1000);
        Event.current = new Event { rawType = type, type = type, mousePosition = mouse, button = button };
        window.DoWindowContents(new Rect(0, 0, Size.x, Size.y));
        if (canvas.GroupCount != 0) Report("unbalanced groups after " + type);
        if (!Verse.Text.WordWrap || Verse.Text.Anchor != TextAnchor.UpperLeft) Report("text state left changed after " + type);
    }

    static void Click(Dialog_VesenicaIntranet window, Vector2 at, int button = 0)
    {
        using var canvas = new Canvas(8, 8);
        // Hit tests use the whole window, not the scratch bitmap.
        Set(canvas, "clip", new Rect(0, 0, Size.x, Size.y));
        Send(window, canvas, EventType.MouseDown, at, button);
        Send(window, canvas, EventType.MouseUp, at, button);
    }

    static void Shot(string name, Dialog_VesenicaIntranet window, Vector2? mouse = null, float frames = 40)
    {
        if (filter != null && !name.Contains(filter)) return;
        using (var scratch = new Canvas(8, 8))
        {
            // Lets the animations finish; only the last frame is drawn in full.
            for (int i = 1; i < frames; i++) { clock += 1 / 60d; Send(window, scratch, EventType.Repaint, mouse ?? new Vector2(-50, -50)); }
        }
        var canvas = new Canvas((int)Size.x, (int)Size.y);
        clock += 1 / 60d;
        Send(window, canvas, EventType.Repaint, mouse ?? new Vector2(-50, -50));
        canvas.Save(Path.Combine(output, name + ".png"));
        foreach (string text in canvas.Overflow) Console.WriteLine($"NOTE: {name}: {text.Replace("\n", " ")}");
        canvas.Dispose();
    }

    static object Page(string name) => Enum.Parse(typeof(Dialog_VesenicaIntranet).GetNestedType("IntranetPage", Any), name);
    static void Open(Dialog_VesenicaIntranet window, string page) => AccessTools.Method(typeof(Dialog_VesenicaIntranet), "OpenTab").Invoke(window, new[] { Page(page), true });
    static System.Collections.IList Tabs(Dialog_VesenicaIntranet window) => (System.Collections.IList)Get(window, "tabs");
    static object Tab(Dialog_VesenicaIntranet window) => Get(window, "activeTab");
    static void Scroll(Dialog_VesenicaIntranet window, float y) => Set(Tab(window), "Scroll", new System.Numerics.Vector2(0, y));
    static string Order(Dialog_VesenicaIntranet window) => string.Join(" ", Tabs(window).Cast<object>().Select(t => AccessTools.Property(t.GetType(), "Page").GetValue(t)));
    static Dialog_VesenicaIntranet NewWindow(params string[] pages)
    {
        var window = new Dialog_VesenicaIntranet(table, null);
        foreach (string page in pages) Open(window, page);
        return window;
    }

    static void AddLots(Dialog_VesenicaIntranet window, TelegraphCompany company, params int[] counts)
    {
        var all = (Dictionary<TelegraphCompany, Dictionary<ThingDef, int>>)Get(window, "shopLots");
        var lots = all[company] = new Dictionary<ThingDef, int>();
        var catalog = VesenicaCompanyTermsDef.Terms.Shop(company).catalog;
        for (int i = 0; i < counts.Length; i++) if (counts[i] > 0) lots[catalog[i].thing] = counts[i];
    }

    internal static int Run(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        repository = Path.GetFullPath(args[0]); output = Path.GetFullPath(args[1]); filter = args.Length > 3 ? args[3] : null;
        Directory.CreateDirectory(output);
        using (var first = new Canvas(8, 8)) { GuiBackend.Current = first; Event.current = new Event { type = EventType.Layout }; Setup(args.Length > 2 ? args[2] : "ko"); }

        Pages();
        if (filter == null) Behaviour();
        Questlines();
        Console.WriteLine($"FAILURES: {failures}");
        return failures == 0 ? 0 : 1;
    }

    static void Pages()
    {
        var delivery = new VesenicaDelivery { company = TelegraphCompany.HarvestMart, mapId = 0, arrivalTick = 930000 };
        var deliveries = (List<VesenicaDelivery>)Get(companies, "deliveries");

        var window = NewWindow();
        Shot("01_portal", window, new Vector2(520, 360));
        failure = words["HD_Intranet_NoPower"]; Shot("02_offline", window); failure = null;
        locked = true; Shot("03_portal_locked", window); locked = false;

        companies.AddIntranetEmail("orders@harvestmart.ves", "하베스트마트 식료품", "주문 접수 확인", "주문을 정상 접수했습니다.\n\n• 결제 금액: 120 스탈러\n• 배송지: 새벽 정착지\n• 도착 예정: 1.2일", TelegraphCompany.HarvestMart, VesenicaEmailCategory.Order);
        window = NewWindow("Mail");
        Shot("10_mail_list", window);
        Click(window, new Vector2(360, 200));
        Shot("11_mail_open", window);

        window = NewWindow("Vanguard");
        Shot("20_vanguard_empty", window);
        bases = new List<WorldObject> { New<HelodForwardBase>(), New<HelodForwardBase>() };
        Shot("21_vanguard", window);
        Scroll(window, 400); Shot("22_vanguard_bottom", window);

        window = NewWindow("GridCore");
        Shot("30_gridcore_none", window);
        Set(companies, "gridCorePlan", GridCorePlan.WeeklyCap); Set(companies, "gridCoreNextPlan", GridCorePlan.WeeklyCap);
        Set(companies, "gridCorePeriodUsageWh", 312000f); Set(companies, "gridCorePortsDelivered", 2);
        Shot("31_gridcore_signed", window);
        Scroll(window, 400); Shot("32_gridcore_bottom", window);
        Set(companies, "gridCoreOutstanding", 60); Set(companies, "gridCoreSuspended", true); Set(companies, "gridCoreNextPlan", GridCorePlan.PayAsYouGo);
        Scroll(window, 0); Shot("33_gridcore_overdue", window);

        window = NewWindow("HarvestMart");
        AddLots(window, TelegraphCompany.HarvestMart, 2, 0, 1, 0, 3);
        Shot("40_harvest", window, new Vector2(150, 520));
        deliveries.Add(delivery); orderFailure = words["HD_Shop_OrderPending"];
        Scroll(window, 700); Shot("41_harvest_bottom", window);
        Shot("04_portal_busy", NewWindow());
        deliveries.Clear(); orderFailure = null;

        window = NewWindow("ForwardDynamics");
        AddLots(window, TelegraphCompany.ForwardDynamics, 1, 0, 2);
        Shot("50_forward", window);
        Scroll(window, 700); Shot("51_forward_bottom", window);

        window = NewWindow("Halberd");
        AddLots(window, TelegraphCompany.HalberdAerospace, 2, 0, 1);
        Shot("60_halberd", window);

        window = NewWindow("Loomwing");
        AddLots(window, TelegraphCompany.Loomwing, 1, 0);
        Shot("70_loomwing", window);
        Scroll(window, 420); Shot("71_loomwing_scene", window);
        Scroll(window, 2000); Shot("72_loomwing_order", window);
    }

    static void Behaviour()
    {
        // Portal shortcut follows in the same tab, back returns, a middle click opens a second tab.
        var window = NewWindow();
        Shot("80_before", window);
        Click(window, new Vector2(30, 97));
        Check(Order(window) == "Mail", "a bookmark opens in the same tab: " + Order(window));
        Click(window, new Vector2(23, 61));
        Check(Order(window) == "Portal", "back returns to the portal: " + Order(window));
        Click(window, new Vector2(30, 97), 2);
        Check(Order(window) == "Portal Mail", "a middle click opens a new tab: " + Order(window));

        // Dragging: the grabbed tab stays under the pointer, neighbours make room, release settles into the slot.
        window = NewWindow("Mail", "Vanguard", "HarvestMart");
        Shot("81_tabs", window);
        using (var canvas = new Canvas((int)Size.x, (int)Size.y))
        {
            Send(window, canvas, EventType.MouseDown, new Vector2(60, 22));
            object dragged = Tab(window);
            Check(Order(window).StartsWith("Portal") && Equals(AccessTools.Property(dragged.GetType(), "Page").GetValue(dragged), Page("Portal")), "pressing a tab activates it");
            for (int i = 1; i <= 30; i++)
            {
                var mouse = new Vector2(60 + i * 10, 26);
                Send(window, canvas, EventType.MouseDrag, mouse);
                clock += 1 / 60d;
                Send(window, canvas, EventType.Repaint, mouse);
                float x = (float)Get(dragged, "X");
                if (Math.Abs(x - (mouse.x - 50)) > 0.01f) { Report($"tab at {x}, pointer at {mouse.x}"); break; }
            }
            Check(Math.Abs((float)Get(dragged, "X") - 310) < 0.01f, "the dragged tab followed the pointer all the way");
            Check(Order(window) == "Mail Portal Vanguard HarvestMart", "it took the slot it covers most: " + Order(window));
            canvas.Save(Path.Combine(output, "82_dragging.png"));
            Send(window, canvas, EventType.MouseUp, new Vector2(360, 26));
            Check(GUIUtility.hotControl == 0, "release frees the pointer");
            float before = (float)Get(dragged, "X");
            clock += 1 / 60d; Send(window, canvas, EventType.Repaint, new Vector2(360, 26));
            float after = (float)Get(dragged, "X");
            Check(after < before && after > 242, $"the released tab glides to its slot ({before:0}, {after:0})");
            for (int i = 0; i < 60; i++) { clock += 1 / 60d; Send(window, canvas, EventType.Repaint, new Vector2(360, 26)); }
            Check(Math.Abs((float)Get(dragged, "X") - 242) < 0.01f, "and settles in it");
            // Pointer left the window while dragging: the tab stops at the strip's end.
            Send(window, canvas, EventType.MouseDown, new Vector2(300, 22));
            Send(window, canvas, EventType.MouseDrag, new Vector2(4000, 500));
            Check(Order(window) == "Mail Vanguard HarvestMart Portal" && (float)Get(dragged, "X") <= 706.01f, "dragging past the end keeps the tab on the strip");
            Send(window, canvas, EventType.MouseUp, new Vector2(4000, 500));
        }
        Check(GUIUtility.hotControl == 0 && Get(window, "draggedTab") == null, "release outside the window ends the drag");

        Shot("83_after", window);
        Click(window, new Vector2(10 + 232 - 18, 24));
        Check(Tabs(window).Count == 3, "a tab's close button closes it: " + Order(window));

        // Scrollbar: dragging the thumb scrolls, release outside the window lets go.
        window = NewWindow("ForwardDynamics");
        Shot("87_scroll", window);
        using (var canvas = new Canvas((int)Size.x, (int)Size.y))
        {
            float Position() => ((System.Numerics.Vector2)Get(Tab(window), "Scroll")).Y;
            Send(window, canvas, EventType.MouseDown, new Vector2(1172, 190));
            Check(Position() == 0, "pressing the thumb does not move the page");
            Send(window, canvas, EventType.MouseDrag, new Vector2(1172, 260));
            float moved = Position();
            Send(window, canvas, EventType.MouseDrag, new Vector2(1172, 5000));
            Check(moved > 40 && Position() > moved, $"dragging the thumb scrolls ({moved:0}, {Position():0})");
            Send(window, canvas, EventType.MouseUp, new Vector2(1172, 5000));
            Check(GUIUtility.hotControl == 0, "release outside the window frees the scrollbar");
        }

        // Unread filter: opening one message must not mark the others.
        foreach (var mail in companies.IntranetEmails) mail.read = false;
        window = NewWindow("Mail");
        Shot("84_unread", window);
        Click(window, new Vector2(80, 210));
        Click(window, new Vector2(360, 200));
        Shot("85_unread_open", window);
        Check(companies.UnreadEmailCount == companies.IntranetEmails.Count - 1, $"reading one message under Unread leaves the rest unread: {companies.UnreadEmailCount} of {companies.IntranetEmails.Count}");

        // Adding a product and changing its quantity.
        window = NewWindow("Halberd");
        Shot("86_shop", window);
        Click(window, new Vector2(760, 748));
        var lots = (Dictionary<TelegraphCompany, Dictionary<ThingDef, int>>)Get(window, "shopLots");
        Check(lots[TelegraphCompany.HalberdAerospace].Values.Sum() == 1, "Add puts one lot in the order");
        Click(window, new Vector2(826, 748));
        Check(lots[TelegraphCompany.HalberdAerospace].Values.Sum() == 2, "the stepper adds another");
    }
}
