using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace
{
    // The radio a support request goes out on: a worn SCR-300 or a fixed station
    // (radio or telegraph table). Both feed the same request menu.
    public sealed class SupportRadioSource
    {
        public readonly Pawn Operator;
        public readonly CompTelegraphTable Station;

        public SupportRadioSource(Pawn radioOperator) { Operator = radioOperator; }
        public SupportRadioSource(CompTelegraphTable station) { Station = station; }

        public Map HomeMap => Operator != null
            ? (Operator.Spawned ? Operator.Map : null)
            : (Station.parent.Spawned ? Station.parent.Map : null);

        public string ConnectionFailure
        {
            get
            {
                Map home = HomeMap;
                if (home == null) return "HD_SupportRadio_NotDeployed".Translate().ToString();
                if (Operator == null) return Station.ConnectionFailure;
                return SCR300RadioUtility.IsBlackout(home) ? "HD_SCR300_SolarFlare".Translate().ToString() : null;
            }
        }

        // A station can only raise the bases of providers it serves (LOW, and Vesenica once the intranet is open).
        public bool Reaches(HelodForwardBase forwardBase) => Station == null || Station.Serves(forwardBase.Faction);

        // A station relays to any loaded map with colonists on it; a worn radio
        // reaches only the operator's own map.
        public List<Map> TargetMaps()
        {
            List<Map> maps = new List<Map>();
            Map home = HomeMap;
            if (home == null) return maps;
            maps.Add(home);
            if (Station != null)
                maps.AddRange(Find.Maps.Where(map => map != home && map.mapPawns.FreeColonistsSpawnedCount > 0));
            return maps;
        }
    }

    // Identifies one menu entry so the radio can repeat it.
    public sealed class SupportRequest : IExposable
    {
        public HelodForwardBase forwardBase;
        public int mapId = -1;
        public HelodForwardBaseService service;
        public string variant = "";
        // The picked way of carrying the request out (CAS guidance), empty when the entry has no choices.
        public string choice = "";
        public string label = "";

        public SupportRequest() { }

        public SupportRequest(HelodForwardBase forwardBase, Map map, HelodForwardBaseService service, string variant)
        {
            this.forwardBase = forwardBase;
            mapId = map.uniqueID;
            this.service = service;
            this.variant = variant ?? "";
        }

        public bool Matches(SupportRequest other) => other != null && other.forwardBase == forwardBase
            && other.mapId == mapId && other.service == service && other.variant == variant;

        public void ExposeData()
        {
            Scribe_References.Look(ref forwardBase, "forwardBase");
            Scribe_Values.Look(ref mapId, "mapId", -1);
            Scribe_Values.Look(ref service, "service");
            Scribe_Values.Look(ref variant, "variant", "");
            Scribe_Values.Look(ref choice, "choice", "");
            Scribe_Values.Look(ref label, "label", "");
        }
    }

    // One way of carrying out an entry, picked inside the entry (CAS guidance).
    public sealed class SupportChoice
    {
        public string Key;
        public string Label;
        public UnityEngine.Texture2D Icon;
        public string Disabled;
        public Action Execute;
    }

    public sealed class SupportOption
    {
        public SupportRequest Request;
        public Map Map;
        public HelodForwardBase Base;
        public string Label;
        public string Status;
        public string BaseDisabled;
        public string Tooltip;
        public Action BaseExecute;
        public UnityEngine.Texture2D Icon;
        public List<SupportChoice> Choices;
        public string ChoiceKey;

        public SupportCategory Category => SupportRadioMenu.CategoryOf(Request.service);

        public SupportChoice SelectedChoice => Choices == null || Choices.Count == 0 ? null
            : Choices.FirstOrDefault(c => c.Key == ChoiceKey) ?? Choices[0];

        public string Disabled => BaseDisabled ?? SelectedChoice?.Disabled;

        public Action Execute => Choices == null ? BaseExecute : SelectedChoice?.Execute;

        // Remembers the picked choice per entry kind, not per base or map.
        public string ChoiceMemoryKey => Request.service + "/" + Request.variant;

        public string FullLabel(bool showBase, bool showMap, bool showReason = true, bool showChoice = true)
        {
            string text = (showBase ? Base.LabelCap + ": " : "") + Label;
            if (showChoice && SelectedChoice != null) text += " — " + SelectedChoice.Label;
            if (showMap) text += " → " + Map.Parent?.LabelCap;
            if (!Status.NullOrEmpty()) text += " [" + Status + "]";
            return Disabled == null || !showReason ? text : text + " (" + Disabled + ")";
        }
    }

    public static class SupportRadioMenu
    {
        private static readonly Dictionary<HelodForwardBaseService, List<ThingDef>> shellCache =
            new Dictionary<HelodForwardBaseService, List<ThingDef>>();

        private static readonly HelodCasGuidanceMode[] GuidanceModes =
            { HelodCasGuidanceMode.TalkOn, HelodCasGuidanceMode.Flare, HelodCasGuidanceMode.Laser };

        public static IEnumerable<Gizmo> Gizmos(SupportRadioSource source, UnityEngine.Texture2D icon,
            SupportRequest last, Action<SupportRequest> remember)
        {
            Command_Action call = new Command_Action
            {
                defaultLabel = "HD_SupportRadio_Call_Label".Translate(),
                defaultDesc = "HD_SupportRadio_Call_Desc".Translate(),
                icon = icon,
                action = () => OpenMenu(source, remember)
            };
            string failure = source.ConnectionFailure;
            if (failure != null) call.Disable(failure);
            else if (!AnyServiceInRange(source)) call.Disable("HD_SupportRadio_NoneInRange".Translate());
            yield return call;

            if (last == null) yield break;
            SupportOption match = FindOption(source, last);
            Command_Action repeat = new Command_Action
            {
                defaultLabel = "HD_SupportRadio_Repeat_Label".Translate(),
                defaultDesc = "HD_SupportRadio_Repeat_Desc".Translate(last.label),
                icon = TexCommand.Attack,
                action = () =>
                {
                    SupportOption current = FindOption(source, last);
                    if (current?.Execute == null || current.Disabled != null)
                    {
                        Messages.Message(current?.Disabled ?? "HD_SupportRadio_RepeatUnavailable".Translate().ToString(),
                            MessageTypeDefOf.RejectInput);
                        return;
                    }
                    Run(current, remember);
                }
            };
            if (match == null) repeat.Disable("HD_SupportRadio_RepeatUnavailable".Translate());
            else if (match.Disabled != null) repeat.Disable(match.Disabled);
            yield return repeat;
        }

        public static SupportCategory CategoryOf(HelodForwardBaseService service)
        {
            switch (service)
            {
                case HelodForwardBaseService.InfantryMortarSupport:
                case HelodForwardBaseService.Artillery105mmSupport:
                case HelodForwardBaseService.Artillery155mmSupport:
                case HelodForwardBaseService.HimarsSupport:
                case HelodForwardBaseService.HimarsAtacmsSupport:
                case HelodForwardBaseService.HimarsChemicalSupport:
                    return SupportCategory.Artillery;
                case HelodForwardBaseService.InfantrySniperSupport:
                    return SupportCategory.Sniper;
                case HelodForwardBaseService.CloseAirSupport:
                    return SupportCategory.CloseAir;
                case HelodForwardBaseService.HelicopterQRF:
                case HelodForwardBaseService.HelicopterMedevac:
                    return SupportCategory.Helicopter;
                case HelodForwardBaseService.W48Support:
                    return SupportCategory.Strategic;
                default:
                    return SupportCategory.Logistics;
            }
        }

        public static void OpenWindow(SupportRadioSource source, Action<SupportRequest> remember,
            SupportCategory? tab = null)
        {
            Find.WindowStack.TryRemove(typeof(Dialog_SupportRequest));
            Find.WindowStack.Add(new Dialog_SupportRequest(source, remember, tab));
        }

        private static void OpenMenu(SupportRadioSource source, Action<SupportRequest> remember)
        {
            if (Options(source).Count == 0)
            {
                Messages.Message("HD_SupportRadio_NoneInRange".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            OpenWindow(source, remember);
        }

        // A preset is not bound to a map: it calls for the map the remembered one
        // was on when this radio can still reach it, otherwise the radio's own map.
        public static SupportOption FindPresetOption(SupportRadioSource source, SupportRequest preset)
        {
            HelodForwardBase forwardBase = preset.forwardBase;
            List<Map> maps = source.TargetMaps();
            if (maps.Count == 0 || forwardBase == null || forwardBase.Destroyed || !source.Reaches(forwardBase)
                || forwardBase.ContractServices?.Contains(preset.service) != true) return null;
            Map map = maps.FirstOrDefault(m => m.uniqueID == preset.mapId) ?? maps[0];
            List<SupportOption> options = new List<SupportOption>();
            AddServiceOptions(source, map, map == maps[0], forwardBase, preset.service, options);
            SupportOption option = options.FirstOrDefault(o => o.Request.forwardBase == preset.forwardBase
                && o.Request.variant == preset.variant);
            if (option != null) option.ChoiceKey = preset.choice;
            return option;
        }

        public static void Run(SupportOption option, Action<SupportRequest> remember)
        {
            option.Request.choice = option.SelectedChoice?.Key ?? "";
            option.Request.label = option.FullLabel(false, false, false);
            remember?.Invoke(option.Request);
            option.Execute();
        }

        private static IEnumerable<HelodForwardBase> Bases(SupportRadioSource source)
            => Find.WorldObjects.AllWorldObjects.OfType<HelodForwardBase>()
                .Where(b => !b.Destroyed && b.ContractServices != null && source.Reaches(b));

        private static bool AnyServiceInRange(SupportRadioSource source)
        {
            List<Map> maps = source.TargetMaps();
            return Bases(source).Any(b => b.ContractServices.Any(service => b.HasService(service)
                && maps.Any(map => InRange(map, b, service))));
        }

        public static List<SupportOption> Options(SupportRadioSource source)
        {
            List<SupportOption> result = new List<SupportOption>();
            List<Map> maps = source.TargetMaps();
            foreach (Map map in maps)
                foreach (HelodForwardBase forwardBase in Bases(source))
                    foreach (HelodForwardBaseService service in forwardBase.ContractServices.Distinct().OrderBy(s => (int)s))
                        AddServiceOptions(source, map, map == maps[0], forwardBase, service, result);
            GameComponent_SupportPresets presets = GameComponent_SupportPresets.Current;
            foreach (SupportOption option in result)
                if (option.Choices != null) option.ChoiceKey = presets?.ChoiceFor(option);
            return result;
        }

        // Rebuilds only the entries of the remembered service so the repeat
        // gizmo stays cheap to draw.
        private static SupportOption FindOption(SupportRadioSource source, SupportRequest request)
        {
            HelodForwardBase forwardBase = request.forwardBase;
            List<Map> maps = source.TargetMaps();
            Map map = maps.FirstOrDefault(m => m.uniqueID == request.mapId);
            if (map == null || forwardBase == null || forwardBase.Destroyed || !source.Reaches(forwardBase)
                || forwardBase.ContractServices?.Contains(request.service) != true) return null;
            List<SupportOption> options = new List<SupportOption>();
            AddServiceOptions(source, map, map == maps[0], forwardBase, request.service, options);
            SupportOption option = options.FirstOrDefault(o => o.Request.Matches(request));
            if (option != null) option.ChoiceKey = request.choice;
            return option;
        }

        private static bool InRange(Map map, HelodForwardBase forwardBase, HelodForwardBaseService service)
        {
            int mapTile = map.Tile >= 0 ? map.Tile : map.Parent?.Tile ?? -1;
            return mapTile >= 0 && forwardBase.Tile >= 0
                && Find.WorldGrid.ApproxDistanceInTiles(forwardBase.Tile, mapTile)
                    <= HelodForwardBaseServiceUtility.SupportRange(service);
        }

        private static string Rejection(SupportRadioSource source, HelodForwardBase forwardBase,
            HelodForwardBaseService service, bool needsCapacity = true)
        {
            string failure = source.ConnectionFailure
                ?? source.Station?.TransmissionFailure(forwardBase.Faction);
            if (failure != null) return failure;
            return needsCapacity && !forwardBase.HasServiceCapacity(service)
                ? "HD_SupportRadio_NoUsesLeft".Translate().ToString() : null;
        }

        private static string ServiceLabel(HelodForwardBaseService service)
            => ("HD_TelegraphTable_ForwardBase_Service_" + service).Translate().ToString();

        private static List<ThingDef> Shells(HelodForwardBaseService service)
        {
            if (!shellCache.TryGetValue(service, out List<ThingDef> shells))
            {
                shells = HelodForwardBaseServiceUtility.AvailableSupportShells(service);
                shellCache[service] = shells;
            }
            return shells;
        }

        private static void AddServiceOptions(SupportRadioSource source, Map map, bool homeMap,
            HelodForwardBase forwardBase, HelodForwardBaseService service, List<SupportOption> result)
        {
            if (!forwardBase.HasService(service) || !InRange(map, forwardBase, service)) return;
            Pawn op = source.Operator;
            CompTelegraphTable station = source.Station;
            string useStatus = forwardBase.ServiceUseSummary(service, HelodForwardBaseServiceUtility.ServiceUseCost(service));

            SupportOption Add(string variant, string label, string status, string disabled, string tooltip, Action execute)
            {
                SupportOption option = new SupportOption
                {
                    Request = new SupportRequest(forwardBase, map, service, variant),
                    Map = map,
                    Base = forwardBase,
                    Label = label,
                    Status = status,
                    BaseDisabled = disabled,
                    Tooltip = tooltip,
                    BaseExecute = execute,
                    Icon = SupportIcons.Service(service)
                };
                result.Add(option);
                return option;
            }

            switch (service)
            {
                case HelodForwardBaseService.InfantryMortarSupport:
                case HelodForwardBaseService.Artillery105mmSupport:
                case HelodForwardBaseService.Artillery155mmSupport:
                {
                    string rejection = Rejection(source, forwardBase, service);
                    HelodForwardBaseServiceUtility.FirePlan(service, forwardBase, out int volleys, out int perVolley);
                    int shellCount = volleys * perVolley;
                    foreach (ThingDef shell in Shells(service))
                    {
                        ThingDef localShell = shell;
                        string status = forwardBase.ServiceUseSummary(service,
                            HelodForwardBaseServiceUtility.MortarCallCost(shell, shellCount));
                        SupportOption option = Add(shell.defName, ServiceLabel(service) + ": " + shell.LabelCap, status, rejection,
                            "HD_MortarSupport_AmmoPrompt".Translate(shell.LabelCap, HelodMortarSupportUtility.ScatterRadius,
                                perVolley, volleys, status).ToString(),
                            () => HelodMortarSupportUtility.BeginTargeting(map, forwardBase, localShell, station, op, service));
                        option.Icon = SupportIcons.ThingIcon(shell) ?? option.Icon;
                    }
                    break;
                }
                case HelodForwardBaseService.InfantrySniperSupport:
                    AddSniperOptions(source, map, forwardBase, useStatus, Add);
                    break;
                case HelodForwardBaseService.CloseAirSupport:
                    AddCasOptions(source, map, forwardBase, useStatus, Add);
                    break;
                case HelodForwardBaseService.W48Support:
                    AddW48Options(source, map, homeMap, forwardBase, useStatus, Add);
                    break;
                case HelodForwardBaseService.HimarsSupport:
                case HelodForwardBaseService.HimarsAtacmsSupport:
                case HelodForwardBaseService.HimarsChemicalSupport:
                    AddHimarsOptions(source, map, forwardBase, service, Add);
                    break;
                case HelodForwardBaseService.HelicopterQRF:
                    Add("", ServiceLabel(service), useStatus, Rejection(source, forwardBase, service),
                        "HD_Heli_SelectDZ".Translate().ToString(),
                        () => HelodHelicopterSupport.Request(map, forwardBase, op, station, service, new List<Pawn>()));
                    break;
                case HelodForwardBaseService.HelicopterMedevac:
                {
                    List<Pawn> patients = HelodHelicopterSupport.MedevacPatients(map);
                    string rejection = Rejection(source, forwardBase, service)
                        ?? (patients.Count == 0 ? "HD_SupportRadio_NoCasualties".Translate().ToString() : null);
                    Add("", ServiceLabel(service),
                        useStatus + ", " + "HD_SupportRadio_Patients".Translate(patients.Count), rejection,
                        "HD_SupportRadio_MedevacPatients".Translate(
                            string.Join(", ", patients.Select(p => p.LabelShortCap))).ToString(),
                        () => HelodHelicopterSupport.Request(map, forwardBase, op, station, service,
                            HelodHelicopterSupport.MedevacPatients(map)));
                    break;
                }
                default:
                    Add("", ServiceLabel(service), useStatus, Rejection(source, forwardBase, service),
                        (op != null ? "HD_SupportRadio_DropAtOperator" : "HD_SupportRadio_DropAtCell").Translate().ToString(),
                        () => Dispatch(map, forwardBase, service, op, station));
                    break;
            }
        }

        private static void Dispatch(Map map, HelodForwardBase forwardBase, HelodForwardBaseService service,
            Pawn op, CompTelegraphTable station)
        {
            if (op != null)
            {
                HelodForwardBaseDispatchUtility.TryDispatch(service, map, forwardBase, op.Position, op, null);
                return;
            }
            Current.Game.CurrentMap = map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                validator = t => t.Cell.InBounds(map) && t.Cell.Standable(map) && !t.Cell.Fogged(map)
            }, target => HelodForwardBaseDispatchUtility.TryDispatch(service, map, forwardBase, target.Cell, null, station));
        }

        private static void AddSniperOptions(SupportRadioSource source, Map map, HelodForwardBase forwardBase,
            string useStatus, Func<string, string, string, string, string, Action, SupportOption> add)
        {
            Pawn op = source.Operator;
            CompTelegraphTable station = source.Station;
            MapComponent_HelodSniperSupport support = map.GetComponent<MapComponent_HelodSniperSupport>();
            HelodSniperSupportSession session = support.GetSession(forwardBase);
            int now = Find.TickManager.TicksGame;
            string rejection = Rejection(source, forwardBase, HelodForwardBaseService.InfantrySniperSupport)
                ?? HelodSniperSupportUtility.RequestRejection(map, forwardBase, station, op)
                ?? (support.HasActiveStrike(forwardBase) ? "HD_SniperSupport_Busy".Translate().ToString() : null);
            if (session?.CanRequestShot(now) == true)
            {
                string status = "HD_SupportRadio_SniperStatus".Translate(
                    HelodSniperSupportUtility.DirectionLabel(session.Direction), session.RemainingActions,
                    HelodSniperSupportSession.MaxActions, session.RemainingTicks(now).ToStringTicksToPeriod()).ToString();
                foreach (HelodSniperSupportMode mode in new[] { HelodSniperSupportMode.Suppress, HelodSniperSupportMode.Kill })
                {
                    HelodSniperSupportMode localMode = mode;
                    add("Shot_" + mode, ("HD_SniperSupport_" + mode).Translate().ToString(), status, rejection,
                        "HD_SniperSupport_TargetHint".Translate().ToString(),
                        () => HelodSniperSupportUtility.BeginTargeting(map, localMode, forwardBase, station, op));
                }
                return;
            }
            string tooltip = "HD_SniperSupport_SetupDesc".Translate(HelodSniperSupportSession.DurationTicks / 2500,
                HelodSniperSupportSession.MaxActions).ToString();
            foreach (HelodSniperSupportDirection direction in Enum.GetValues(typeof(HelodSniperSupportDirection)))
            {
                HelodSniperSupportDirection localDirection = direction;
                add("Deploy_" + direction, "HD_SupportRadio_SniperDeploy".Translate(
                        HelodSniperSupportUtility.DirectionLabel(direction)).ToString(), useStatus, rejection, tooltip,
                    () =>
                    {
                        if (support.TryRequestSupport(forwardBase, localDirection, station, op))
                            Messages.Message("HD_SniperSupport_Ready".Translate(
                                HelodSniperSupportUtility.DirectionLabel(localDirection)), MessageTypeDefOf.PositiveEvent);
                    });
            }
        }

        private static void AddCasOptions(SupportRadioSource source, Map map, HelodForwardBase forwardBase,
            string useStatus, Func<string, string, string, string, string, Action, SupportOption> add)
        {
            // Every aircraft the base may send gets its own entries, so new airframes show up on their own.
            foreach (HelodCasAircraftKind aircraft in Enum.GetValues(typeof(HelodCasAircraftKind)))
            {
                if (HelodCasSupportUtility.IsAircraftAllowed(forwardBase, aircraft))
                    AddCasAircraftOptions(source, map, forwardBase, aircraft, useStatus, add);
            }
        }

        private static void AddCasAircraftOptions(SupportRadioSource source, Map map, HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraft, string useStatus,
            Func<string, string, string, string, string, Action, SupportOption> add)
        {
            const HelodForwardBaseService service = HelodForwardBaseService.CloseAirSupport;
            Pawn op = source.Operator;
            string aircraftLabel = HelodCasSupportUtility.AircraftLabel(aircraft);
            UnityEngine.Texture2D aircraftIcon = SupportIcons.Aircraft(aircraft);
            if (op == null)
            {
                add("Flight_" + aircraft, "HD_CAS_Control_RequestAircraft".Translate(aircraftLabel).ToString(), useStatus,
                    "HD_SupportRadio_CasNeedsOperator".Translate().ToString(), null, null).Icon = aircraftIcon;
                return;
            }
            MapComponent_HelodCasSupport support = map.GetComponent<MapComponent_HelodCasSupport>();
            support.GetPlaytimeStatus(forwardBase, aircraft, out _, out int playtime, out _);
            string rejection = Rejection(source, forwardBase, service);
            if (playtime <= 0)
            {
                add("Flight_" + aircraft, "HD_CAS_Control_RequestAircraft".Translate(aircraftLabel).ToString(), useStatus,
                    rejection ?? (support.CanRequestFlight(forwardBase, aircraft) ? null
                        : "HD_SupportRadio_CasBusy".Translate().ToString()),
                    FlightTooltip(aircraft, aircraftLabel),
                    () =>
                    {
                        if (support.TryRequestFlight(forwardBase, aircraft, Find.TickManager.TicksGame))
                            Messages.Message("HD_CAS_FlightRequestedAircraft".Translate(forwardBase.LabelCap, aircraftLabel),
                                op, MessageTypeDefOf.PositiveEvent);
                    }).Icon = aircraftIcon;
                return;
            }

            if (rejection == null && support.HasActiveStrike(op))
                rejection = "HD_CAS_Control_MissionActive".Translate().ToString();
            int now = Find.TickManager.TicksGame;
            string playtimeStatus = "HD_SupportRadio_CasPlaytime".Translate(
                support.PlaytimeTicksRemaining(forwardBase, aircraft, now).ToStringTicksToPeriod(true, true, false)).ToString();
            int relief = support.ReliefTicksRemaining(forwardBase, aircraft, now);
            if (relief >= 0)
                playtimeStatus += ", " + "HD_SupportRadio_CasRelief".Translate(relief.ToStringTicksToPeriod(true, true, false));
            string noFlare = CasFlareTargetUtility.ActiveFlares(map).Any() ? null
                : "HD_CAS_NoActiveFlare".Translate().ToString();
            string noLaser = LaserDesignation.AnySpot(map, op.Faction) ? null
                : "HD_CAS_LaserUnavailable".Translate().ToString();
            foreach (HelodCasAttackKind attack in Enum.GetValues(typeof(HelodCasAttackKind)))
            {
                if (!HelodCasSupportUtility.SupportsAttack(aircraft, attack)) continue;
                int munitionCount = attack == HelodCasAttackKind.Strafing || attack == HelodCasAttackKind.AGR20A
                    ? 1 : HelodCasSupportUtility.MunitionCount(attack);
                bool hasAmmo = support.HasAmmoForAttack(forwardBase, aircraft, attack, munitionCount, out _);
                string attackRejection = rejection
                    ?? (hasAmmo ? null : "HD_SupportRadio_CasNoAmmo".Translate().ToString());
                string status = "HD_SupportRadio_CasAmmo".Translate(
                    support.GetAmmoRemaining(forwardBase, aircraft, attack)) + ", " + playtimeStatus;
                string description = (attack == HelodCasAttackKind.Bombing ? "HD_CAS_Control_BombingDesc"
                    : aircraft == HelodCasAircraftKind.P47 ? "HD_CAS_Control_StrafingDesc"
                    : aircraft == HelodCasAircraftKind.MH60M ? "HD_CAS_Desc_MH60M_" + attack
                    : "HD_CAS_Desc_" + attack).Translate().ToString()
                    + "\n\n" + "HD_CAS_AutoNote".Translate(
                        HelodCasEngagementTargeting.EngagementRadius.ToString("F0"));
                HelodCasAttackKind localAttack = attack;
                SupportOption option = add(aircraft + "_" + attack,
                    aircraftLabel + " " + ("HD_CAS_Attack_" + attack).Translate(),
                    status, attackRejection, description, null);
                option.Icon = aircraftIcon;
                option.Choices = GuidanceModes.Select(guidance => new SupportChoice
                {
                    Key = guidance.ToString(),
                    Label = ("HD_CAS_Guidance_" + guidance).Translate().ToString(),
                    Icon = SupportIcons.Guidance(guidance),
                    Disabled = guidance == HelodCasGuidanceMode.Flare ? noFlare
                        : guidance == HelodCasGuidanceMode.Laser ? noLaser : null,
                    Execute = () => BeginCas(map, forwardBase, op, guidance, localAttack, aircraft)
                }).ToList();
            }
        }

        private static string FlightTooltip(HelodCasAircraftKind aircraft, string aircraftLabel)
        {
            if (!HelodCasSupportUtility.TimeOnlyPlaytime(aircraft))
                return "HD_CAS_Control_PlaytimeTooltipAircraft".Translate(aircraftLabel).ToString();
            int playtimeTicks = HelodCasSupportUtility.Playtime(aircraft) * HelodCasSupportUtility.PlaytimeDecayTicks;
            return "HD_CAS_Control_LoiterTooltipAircraft".Translate(aircraftLabel, playtimeTicks.ToStringTicksToPeriod(),
                HelodCasSupportUtility.ReliefDelayTicks(aircraft).ToStringTicksToPeriod()).ToString();
        }

        private static void BeginCas(Map map, HelodForwardBase forwardBase, Pawn op,
            HelodCasGuidanceMode guidance, HelodCasAttackKind attack, HelodCasAircraftKind aircraft)
        {
            switch (guidance)
            {
                case HelodCasGuidanceMode.Flare:
                    HelodCasSupportUtility.BeginFlareTargeting(map, forwardBase, op, attack, aircraft);
                    break;
                case HelodCasGuidanceMode.Laser:
                    HelodCasSupportUtility.BeginLaserTargeting(map, forwardBase, op, attack, aircraft);
                    break;
                default:
                    HelodCasSupportUtility.BeginTalkOnTargeting(map, forwardBase, op, attack, aircraft);
                    break;
            }
        }

        // One entry per munition; the choice inside it is how many rounds the launchers fire. Each launcher reloads on
        // its own, so the loaded ones can still fire while others reload: counts beyond their pods are greyed out.
        private static void AddHimarsOptions(SupportRadioSource source, Map map, HelodForwardBase forwardBase,
            HelodForwardBaseService service,
            Func<string, string, string, string, string, Action, SupportOption> add)
        {
            Pawn op = source.Operator;
            CompTelegraphTable station = source.Station;
            string rejection = Rejection(source, forwardBase, service);
            int launchers = HelodForwardBaseServiceUtility.HimarsLaunchers(forwardBase.BaseKind);
            int ready = forwardBase.HimarsLaunchersReady;
            string readiness = "HD_Himars_LaunchersReadyShort".Translate(ready, launchers).ToString();
            foreach (HimarsMunitionDef munition in HimarsMunitionDef.For(service))
            {
                HimarsMunitionDef local = munition;
                int most = launchers * munition.roundsPerPod;
                string status = forwardBase.ServiceUseSummary(service, munition.costPerRound * munition.roundsPerPod)
                    + ", " + readiness;
                SupportOption option = add(munition.defName, ServiceLabel(service) + ": " + munition.LabelCap, status,
                    rejection,
                    "HD_Himars_Prompt".Translate(munition.LabelCap, munition.description, munition.roundsPerPod,
                        launchers, most, status).ToString()
                        + "\n\n" + (munition.guided ? "HD_Himars_GuidedNote" : "HD_Himars_UnguidedNote").Translate(),
                    null);
                option.Icon = SupportIcons.ThingIcon(munition.projectile) ?? option.Icon;
                option.Choices = HelodHimarsSupportUtility.RoundChoices(most).Select(rounds => new SupportChoice
                {
                    Key = rounds.ToString(),
                    Label = "HD_Himars_Rounds".Translate(rounds,
                        HelodHimarsSupportUtility.LaunchersFor(rounds, munition.roundsPerPod)).ToString(),
                    Disabled = HelodHimarsSupportUtility.Unavailable(map, forwardBase, service, local, rounds),
                    Execute = () => HelodHimarsSupportUtility.BeginTargeting(map, forwardBase, service, local, rounds,
                        station, op)
                }).ToList();
            }
        }

        private static void AddW48Options(SupportRadioSource source, Map map, bool homeMap,
            HelodForwardBase forwardBase, string useStatus, Func<string, string, string, string, string, Action, SupportOption> add)
        {
            const HelodForwardBaseService service = HelodForwardBaseService.W48Support;
            Pawn op = source.Operator;
            CompTelegraphTable station = source.Station;
            int now = Find.TickManager.TicksGame;
            if (forwardBase.HasPendingW48Order)
            {
                // A pending order is already bound to its target; list it once.
                if (!homeMap) return;
                if (forwardBase.W48AwaitingAuthorization)
                {
                    add("Authorize", "HD_SupportRadio_W48Authorize".Translate().ToString(),
                        "HD_W48_Status_AwaitingAuthorization".Translate(
                            (forwardBase.W48AuthorizationExpiryTick - now).ToStringTicksToPeriod()).ToString(),
                        Rejection(source, forwardBase, service, false),
                        "HD_W48_FinalAuthorizationPrompt".Translate().ToString(),
                        () => ConfirmW48(source, forwardBase));
                    return;
                }
                add("Request", ServiceLabel(service),
                    "HD_W48_Status_Delivering".Translate(
                        Math.Max(0, forwardBase.W48DeliveryTick - now).ToStringTicksToPeriod()).ToString(),
                    "HD_W48_NotReady".Translate().ToString(), null, null);
                return;
            }
            add("Request", ServiceLabel(service), useStatus,
                Rejection(source, forwardBase, service)
                    ?? (HelodW48SupportUtility.CanRequest(map, forwardBase) ? null : "HD_W48_Unavailable".Translate().ToString()),
                "HD_W48_RequestPrompt".Translate(HelodForwardBase.W48DeliveryHours,
                    HelodForwardBase.W48AuthorizationHours).ToString(),
                () => HelodW48SupportUtility.BeginRequestTargeting(map, forwardBase, station, op));
        }

        // Nuclear release keeps its own confirmation.
        private static void ConfirmW48(SupportRadioSource source, HelodForwardBase forwardBase)
        {
            Find.WindowStack.Add(new Dialog_MessageBox(
                "HD_W48_FinalAuthorizationPrompt".Translate(),
                "HD_W48_Authorize".Translate(),
                () =>
                {
                    string failure = Rejection(source, forwardBase, HelodForwardBaseService.W48Support, false);
                    if (failure != null)
                    {
                        Messages.Message(failure, MessageTypeDefOf.RejectInput);
                        return;
                    }
                    if (forwardBase.TryAuthorizeW48(out string reason))
                        Messages.Message("HD_W48_Launched".Translate(), forwardBase, MessageTypeDefOf.ThreatBig);
                    else
                        Messages.Message(reason, MessageTypeDefOf.RejectInput);
                },
                "CancelButton".Translate(),
                null));
        }
    }
}
