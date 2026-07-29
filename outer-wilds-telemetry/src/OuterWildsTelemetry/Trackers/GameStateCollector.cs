using OuterWildsTelemetry.Configuration;
using OuterWildsTelemetry.State;
using UnityEngine;

namespace OuterWildsTelemetry.Trackers;

internal sealed class GameStateCollector
{
    private static readonly object ReflectionCacheGate = new object();
    private static readonly Dictionary<string, System.Reflection.FieldInfo>
        FieldCache = new Dictionary<string, System.Reflection.FieldInfo>();
    private static readonly Dictionary<string, System.Reflection.PropertyInfo>
        PropertyCache = new Dictionary<string, System.Reflection.PropertyInfo>();
    private readonly TelemetryConfig _config;
    private readonly StableLookTargetFilter _lookTargetFilter =
        new StableLookTargetFilter();
    private OWScene _scene = OWScene.TitleScreen;
    private PlayerResources _playerResources;
    private ShipDamageController _shipDamage;
    private ShipCockpitController _shipCockpit;
    private ShipResources _shipResources;
    private CharacterDialogueTree[] _dialogueTrees = Array.Empty<CharacterDialogueTree>();
    private AstroObject[] _astroObjects = Array.Empty<AstroObject>();
    private DreamArrivalPoint[] _dreamArrivalPoints = Array.Empty<DreamArrivalPoint>();
    private DreamCampfire[] _dreamCampfires = Array.Empty<DreamCampfire>();
    private DreamWorldController _dreamWorldController;

    public GameStateCollector(TelemetryConfig config)
    {
        _config = config;
    }

    public void InitializeScene(OWScene scene)
    {
        _scene = scene;
        _playerResources = null;
        _shipDamage = null;
        _shipCockpit = null;
        _shipResources = null;
        _dialogueTrees = Array.Empty<CharacterDialogueTree>();
        _astroObjects = Array.Empty<AstroObject>();
        _dreamArrivalPoints = Array.Empty<DreamArrivalPoint>();
        _dreamCampfires = Array.Empty<DreamCampfire>();
        _dreamWorldController = null;
        _lookTargetFilter.Reset();

        if (scene != OWScene.SolarSystem && scene != OWScene.EyeOfTheUniverse)
        {
            return;
        }

        _playerResources = UnityEngine.Object.FindObjectOfType<PlayerResources>();
        _shipDamage = UnityEngine.Object.FindObjectOfType<ShipDamageController>();
        _shipCockpit = UnityEngine.Object.FindObjectOfType<ShipCockpitController>();
        _shipResources = UnityEngine.Object.FindObjectOfType<ShipResources>();
        _dialogueTrees = UnityEngine.Object.FindObjectsOfType<CharacterDialogueTree>();
        _astroObjects = UnityEngine.Object.FindObjectsOfType<AstroObject>();
        _dreamArrivalPoints = UnityEngine.Object.FindObjectsOfType<DreamArrivalPoint>();
        _dreamCampfires = UnityEngine.Object.FindObjectsOfType<DreamCampfire>();
        _dreamWorldController = UnityEngine.Object.FindObjectOfType<DreamWorldController>();
    }

    public GameStateSnapshot Collect(long sequence)
    {
        var now = DateTime.UtcNow;
        var playerTransform = Safe(() => Locator.GetPlayerTransform());
        var playerBody = Safe(() => Locator.GetPlayerBody());
        var playerController = Safe(() => Locator.GetPlayerController());
        var deathManager = Safe(() => Locator.GetDeathManager());
        var shipTransform = Safe(() => Locator.GetShipTransform());
        var shipBody = Safe(() => Locator.GetShipBody());

        if (_shipDamage == null && shipTransform != null)
        {
            _shipDamage = shipTransform.GetComponent<ShipDamageController>()
                ?? shipTransform.GetComponentInChildren<ShipDamageController>();
        }
        if (_shipResources == null && shipTransform != null)
        {
            _shipResources = shipTransform.GetComponent<ShipResources>()
                ?? shipTransform.GetComponentInChildren<ShipResources>();
        }

        var location = CollectLocation(playerTransform);
        var loopElapsed = IsPlayableScene()
            ? SafeNullable(() => (double)TimeLoop.GetSecondsElapsed())
            : null;

        return new GameStateSnapshot
        {
            Sequence = sequence,
            TimestampUtc = now,
            LoopElapsedSeconds = loopElapsed,
            Game = new GameSnapshot
            {
                Scene = _scene.ToString(),
                Paused = SafeNullable(() => OWTime.IsPaused()),
                InputMode = Safe(() => OWInput.GetInputMode().ToString()),
            },
            Loop = CollectLoop(),
            Location = location,
            Player = CollectPlayer(
                playerTransform,
                playerBody,
                playerController,
                deathManager),
            Ship = CollectShip(playerTransform, shipTransform, shipBody),
            Tools = CollectTools(),
            Interaction = CollectInteraction(),
        };
    }

    private LoopSnapshot CollectLoop()
    {
        if (!IsPlayableScene())
        {
            return new LoopSnapshot();
        }

        var music = Safe(() => Locator.GetGlobalMusicController());
        var sun = Safe(() => Locator.GetSunController());
        return new LoopSnapshot
        {
            Number = SafeNullable(() => TimeLoop.GetLoopCount()),
            ElapsedSeconds = SafeNullable(() => (double)TimeLoop.GetSecondsElapsed()),
            RemainingSeconds = SafeNullable(() => (double)TimeLoop.GetSecondsRemaining()),
            TimeScale = SafeNullable(() => (double)OWTime.GetTimeScale()),
            EndTimesStarted = music == null
                ? null
                : SafeNullable(() => music.IsEndTimesPlaying()),
            SupernovaStarted = sun == null
                ? null
                : SafeNullable(() => sun.HasSupernovaStarted()),
        };
    }

    private LocationSnapshot CollectLocation(Transform playerTransform)
    {
        if (playerTransform == null)
        {
            return new LocationSnapshot
            {
                InDreamWorld = _config.TrackDreamWorld
                    ? SafeNullable(() => PlayerState.InDreamWorld())
                    : null,
            };
        }

        var detector = Safe(() => Locator.GetPlayerSectorDetector());
        var sectors = ReflectionValue<List<Sector>>(detector, "_sectorList")?
            .Where(item => item != null)
            .Distinct()
            .OrderBy(GetSectorDepth)
            .ToList()
            ?? new List<Sector>();
        var namedSectors = sectors
            .Select(item => new
            {
                Sector = item,
                Name = ReadableNames.Sector(item),
            })
            .Where(item => IsUsefulSectorName(item.Name))
            .ToList();
        var mostSpecific = namedSectors
            .OrderByDescending(item => GetSectorDepth(item.Sector))
            .ThenBy(item => Vector3.Distance(
                item.Sector.transform.position,
                playerTransform.position))
            .Select(item => item.Sector)
            .FirstOrDefault();
        var astro = FindAstroObject(mostSpecific)
            ?? FindClosestAstroObject(playerTransform.position);
        var readableSectors = namedSectors
            .Select(item => item.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var worldPosition = _config.IncludeWorldPosition
            ? Vector(playerTransform.position)
            : null;
        var relative = _config.IncludeRelativePosition && astro != null
            ? Vector(astro.transform.InverseTransformPoint(playerTransform.position))
            : null;
        var inDreamWorld = _config.TrackDreamWorld
            ? SafeNullable(() => PlayerState.InDreamWorld())
            : null;
        var area = ResolveArea(
            playerTransform,
            astro,
            inDreamWorld == true,
            sectors.Count == 0);
        var dreamEntryArea = inDreamWorld == true
            ? ResolveDreamEntryArea()
            : null;

        return new LocationSnapshot
        {
            AstroObject = ReadableNames.Astro(astro),
            Sectors = readableSectors,
            Sector = mostSpecific == null
                ? null
                : ReadableNames.Sector(mostSpecific.GetRootSector()),
            Subsector = mostSpecific == null || GetSectorDepth(mostSpecific) == 0
                ? null
                : ReadableNames.Sector(mostSpecific),
            Area = area?.Name,
            AreaBasis = area?.Basis,
            DreamEntryArea = dreamEntryArea,
            InsideInterior = mostSpecific == null
                ? SafeNullable(() => PlayerState.IsInsideShip())
                : GetSectorDepth(mostSpecific) > 0
                    || Safe(() => PlayerState.IsInsideShip()),
            InSpace = sectors.Count == 0,
            InDarkBramble = astro == null
                ? null
                : SafeNullable(
                    () => astro.GetAstroObjectName() == AstroObject.Name.DarkBramble),
            OnQuantumMoon = astro == null
                ? null
                : SafeNullable(
                    () => astro.GetAstroObjectName() == AstroObject.Name.QuantumMoon),
            AboardStranger = astro == null
                ? null
                : SafeNullable(
                    () => astro.GetAstroObjectName() == AstroObject.Name.RingWorld),
            InDreamWorld = inDreamWorld,
            WorldPosition = worldPosition,
            RelativePosition = relative,
        };
    }

    private AreaReading ResolveArea(
        Transform playerTransform,
        AstroObject astro,
        bool inDreamWorld,
        bool inSpace)
    {
        EnsureLocationAnchors();
        if (inDreamWorld)
        {
            var arrival = Closest(
                _dreamArrivalPoints,
                playerTransform.position,
                item => item.transform.position);
            arrival ??= ReflectionValue<DreamArrivalPoint>(
                _dreamWorldController,
                "_dreamArrivalPoint");
            var name = arrival == null
                ? null
                : DreamAreaName(
                    SafeNullable(() => arrival.GetLocation())
                        ?? DreamArrivalPoint.Location.Undefined);
            return string.IsNullOrWhiteSpace(name)
                ? null
                : new AreaReading(name, "nearest dream district anchor; approximate");
        }

        if (astro == null
            || inSpace
            || astro.GetAstroObjectName() != AstroObject.Name.RingWorld)
        {
            return null;
        }

        var campfire = Closest(
            _dreamCampfires,
            playerTransform.position,
            item => item.transform.position);
        var physicalName = campfire == null
            ? null
            : StrangerAreaName(
                SafeNullable(() => campfire.GetLocation())
                    ?? DreamArrivalPoint.Location.Undefined);
        return string.IsNullOrWhiteSpace(physicalName)
            ? null
            : new AreaReading(
                physicalName,
                "nearest Stranger district anchor; approximate");
    }

    private string ResolveDreamEntryArea()
    {
        EnsureLocationAnchors();
        var campfire = Safe(() => _dreamWorldController?.GetDreamCampfire());
        return campfire == null
            ? null
            : StrangerAreaName(
                SafeNullable(() => campfire.GetLocation())
                    ?? DreamArrivalPoint.Location.Undefined);
    }

    private void EnsureLocationAnchors()
    {
        if (_dreamArrivalPoints.Length == 0)
        {
            _dreamArrivalPoints =
                UnityEngine.Object.FindObjectsOfType<DreamArrivalPoint>();
        }
        if (_dreamCampfires.Length == 0)
        {
            _dreamCampfires = UnityEngine.Object.FindObjectsOfType<DreamCampfire>();
        }
        if (_dreamWorldController == null)
        {
            _dreamWorldController =
                UnityEngine.Object.FindObjectOfType<DreamWorldController>();
        }
    }

    private static string StrangerAreaName(DreamArrivalPoint.Location location) =>
        location switch
        {
            DreamArrivalPoint.Location.Zone1 => "River Lowlands",
            DreamArrivalPoint.Location.Zone2 => "Cinder Isles",
            DreamArrivalPoint.Location.Zone3 => "Hidden Gorge",
            DreamArrivalPoint.Location.Zone4 => "Reservoir",
            _ => null,
        };

    private static string DreamAreaName(DreamArrivalPoint.Location location)
    {
        var origin = StrangerAreaName(location);
        return origin == null
            ? null
            : $"Dream region linked to {origin}";
    }

    private static T Closest<T>(
        IEnumerable<T> values,
        Vector3 position,
        Func<T, Vector3> getPosition)
        where T : UnityEngine.Object =>
        values
            .Where(item => item != null)
            .OrderBy(item => Vector3.Distance(position, getPosition(item)))
            .FirstOrDefault();

    private sealed class AreaReading
    {
        public AreaReading(string name, string basis)
        {
            Name = name;
            Basis = basis;
        }

        public string Name { get; }
        public string Basis { get; }
    }

    private PlayerSnapshot CollectPlayer(
        Transform playerTransform,
        OWRigidbody playerBody,
        PlayerCharacterController playerController,
        DeathManager deathManager)
    {
        var camera = Safe(() => Locator.GetActiveCamera());
        var dead = deathManager == null
            ? SafeNullable(() => PlayerState.IsDead())
            : SafeNullable(() => deathManager.IsPlayerDead());
        return new PlayerSnapshot
        {
            Alive = dead.HasValue ? !dead.Value : (bool?)null,
            DeathType = deathManager == null
                ? null
                : Safe(() => deathManager.GetDeathType().ToString()),
            WearingSuit = SafeNullable(() => PlayerState.IsWearingSuit()),
            InsideShip = SafeNullable(() => PlayerState.IsInsideShip()),
            SeatedAtControls = SafeNullable(() => PlayerState.AtFlightConsole()),
            Underwater = _playerResources == null
                ? SafeNullable(() => PlayerState.IsCameraUnderwater())
                : SafeNullable(() => _playerResources.IsUnderwater()),
            InZeroGravity = SafeNullable(() => PlayerState.InZeroG()),
            Suffocating = _playerResources == null
                ? null
                : SafeNullable(() => _playerResources.IsSuffocating()),
            OxygenPercent = _playerResources == null
                ? null
                : Percent(() => _playerResources.GetOxygenFraction()),
            FuelPercent = _playerResources == null
                ? null
                : Percent(() => _playerResources.GetFuelFraction()),
            HealthPercent = _playerResources == null
                ? null
                : Percent(() => _playerResources.GetHealthFraction()),
            Velocity = playerBody == null ? null : Safe(() => Vector(playerBody.GetVelocity())),
            Acceleration = playerBody == null
                ? null
                : Safe(() => Vector(playerBody.GetAcceleration())),
            RotationEuler = playerTransform == null
                ? null
                : Vector(playerTransform.rotation.eulerAngles),
            CameraForward = camera == null ? null : Vector(camera.transform.forward),
            FlashlightOn = SafeNullable(() => PlayerState.IsFlashlightOn()),
        };
    }

    private ShipSnapshot CollectShip(
        Transform playerTransform,
        Transform shipTransform,
        OWRigidbody shipBody)
    {
        if (shipTransform == null)
        {
            return new ShipSnapshot { Available = false };
        }

        var damaged = ReflectionValue<ShipComponent[]>(
                _shipDamage,
                "_shipComponents")?
            .Where(item => item != null && item.isDamaged)
            .Select(item => ReadableNames.Humanize(item.componentName.ToString()))
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList()
            ?? new List<string>();
        var autopilot = Safe(() => shipTransform.GetComponent<Autopilot>());
        var referenceFrame = Safe(() => Locator.GetReferenceFrame(false));
        return new ShipSnapshot
        {
            Available = true,
            DistanceFromPlayer = playerTransform == null
                ? null
                : (double?)Vector3.Distance(
                    playerTransform.position,
                    shipTransform.position),
            Velocity = shipBody == null ? null : Safe(() => Vector(shipBody.GetVelocity())),
            Damaged = _shipDamage == null
                ? null
                : SafeNullable(() => _shipDamage.IsDamaged()),
            Destroyed = _shipDamage == null
                ? null
                : SafeNullable(() => _shipDamage.IsDestroyed()),
            HullBreached = _shipDamage == null
                ? null
                : SafeNullable(() => _shipDamage.IsHullBreached()),
            ReactorCritical = _shipDamage == null
                ? null
                : SafeNullable(() => _shipDamage.IsReactorCritical()),
            AutopilotActive = autopilot == null
                ? null
                : SafeNullable(() =>
                    autopilot.IsFlyingToDestination()
                    || autopilot.IsMatchingVelocity()
                    || autopilot.IsLiningUpDestination()
                    || autopilot.IsApproachingDestination()),
            AutopilotTarget = referenceFrame == null
                ? null
                : Safe(() => referenceFrame.GetHUDDisplayName()),
            LandingMode = _shipCockpit == null
                ? null
                : SafeNullable(() => _shipCockpit.InLandingMode()),
            OxygenPercent = _shipResources == null
                ? null
                : Percent(() => _shipResources.GetFractionalOxygen()),
            FuelPercent = _shipResources == null
                ? null
                : Percent(() => _shipResources.GetFractionalFuel()),
            DamagedComponents = damaged,
        };
    }

    private ToolSnapshot CollectTools()
    {
        var swapper = Safe(() => Locator.GetToolModeSwapper());
        if (swapper == null)
        {
            return new ToolSnapshot();
        }

        var item = Safe(() => swapper.GetItemCarryTool()?.GetHeldItem());
        var signalscope = _config.TrackSignals
            ? Safe(() => swapper.GetSignalScope())
            : null;
        var signal = signalscope == null
            ? null
            : Safe(() => signalscope.GetStrongestSignal());
        var probe = _config.TrackProbe ? Safe(() => Locator.GetProbe()) : null;
        return new ToolSnapshot
        {
            ActiveTool = ReadableNames.Humanize(
                Safe(() => swapper.GetToolMode().ToString())),
            ToolRaised = !string.Equals(
                Safe(() => swapper.GetToolMode().ToString()),
                "None",
                StringComparison.OrdinalIgnoreCase),
            HeldItem = item == null
                ? null
                : Safe(() => item.GetDisplayName())
                    ?? ReadableNames.ObjectName(item.gameObject),
            SignalscopeFrequency = signalscope == null
                ? null
                : Safe(() => AudioSignal.FrequencyToString(
                    signalscope.GetFrequencyFilter(),
                    false)),
            SignalTarget = signal == null
                ? null
                : ReadableNames.Humanize(
                    Safe(() => AudioSignal.SignalNameToString(signal.GetName()))),
            ProbeLaunched = probe == null ? null : SafeNullable(() => probe.IsLaunched()),
            ProbePosition = probe == null || !Safe(() => probe.IsLaunched())
                ? null
                : Safe(() => Vector(probe.GetOWRigidbody().GetPosition())),
        };
    }

    private InteractionSnapshot CollectInteraction()
    {
        CharacterDialogueTree activeDialogue = null;
        if (_dialogueTrees != null)
        {
            activeDialogue = _dialogueTrees.FirstOrDefault(
                item => item != null && Safe(() => item.InConversation()));
        }

        var dialogueBox = ReflectionValue<object>(
            activeDialogue,
            "_currentDialogueBox");
        var reading = _config.TrackLookTarget
            ? _lookTargetFilter.Observe(
                RaycastLookTarget(),
                Time.realtimeSinceStartup,
                _config.LookTargetStableMilliseconds)
            : null;
        return new InteractionSnapshot
        {
            DialogueActive = SafeNullable(() => PlayerState.InConversation()),
            ConversationPartner = activeDialogue == null
                ? null
                : TextMember(dialogueBox, "_nameTextField")
                    ?? ReadableNames.ObjectName(activeDialogue.gameObject),
            DialogueText = _config.TrackDialogueText
                ? TextMember(dialogueBox, "_mainTextField")
                : null,
            LookTargetType = reading?.Category,
            LookTargetName = reading?.Name,
            LookTargetDistance = reading?.Distance,
            InteractionPrompt = reading?.Prompt,
        };
    }

    private LookTargetReading RaycastLookTarget()
    {
        var camera = Safe(() => Locator.GetActiveCamera());
        if (camera == null
            || !Physics.Raycast(
                camera.transform.position,
                camera.transform.forward,
                out var hit,
                25f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Collide)
            || hit.collider == null)
        {
            return null;
        }

        var gameObject = hit.collider.gameObject;
        var prompt = CurrentInteractionPrompt(gameObject);
        var category = InteractionSemantics.Category(prompt)
            ?? Classify(gameObject, prompt);
        var name = LookTargetName(gameObject, category);
        var semanticName = InteractionSemantics.Name(prompt);
        if (!string.IsNullOrWhiteSpace(semanticName)
            && (string.IsNullOrWhiteSpace(name)
                || InteractionSemantics.IsGenericObjectName(name)))
        {
            name = semanticName;
        }

        if ((string.Equals(
                category,
                "UNKNOWN_INTERACTABLE",
                StringComparison.Ordinal)
                && string.IsNullOrWhiteSpace(prompt))
            || (string.IsNullOrWhiteSpace(name)
                && string.IsNullOrWhiteSpace(prompt)))
        {
            return null;
        }

        return new LookTargetReading
        {
            Category = category,
            Name = name ?? prompt ?? ReadableNames.Humanize(category),
            Distance = hit.distance,
            Prompt = prompt,
        };
    }

    private static string LookTargetName(GameObject gameObject, string category)
    {
        var dialogue = gameObject.GetComponentInParent<CharacterDialogueTree>();
        if (dialogue != null)
        {
            return ReadableNames.Humanize(
                    ReflectionValue<string>(dialogue, "_characterName"))
                ?? MeaningfulParentName(dialogue.gameObject);
        }

        var item = gameObject.GetComponentInParent<OWItem>();
        if (item != null)
        {
            return Safe(() => item.GetDisplayName())
                ?? MeaningfulParentName(item.gameObject);
        }

        var component = gameObject.GetComponentInParent<ShipComponent>();
        if (component != null)
        {
            return ReadableNames.Humanize(component.componentName.ToString());
        }

        var signal = gameObject.GetComponentInParent<AudioSignal>();
        if (signal != null)
        {
            return ReadableNames.Humanize(
                Safe(() => AudioSignal.SignalNameToString(signal.GetName())));
        }

        return MeaningfulParentName(gameObject);
    }

    private static string CurrentInteractionPrompt(GameObject gameObject)
    {
        var volume = gameObject.GetComponentInParent<SingleInteractionVolume>();
        var volumePrompt = ReflectionValue<ScreenPrompt>(
                volume,
                "_screenPrompt")
            ?? ReflectionValue<ScreenPrompt>(
                volume,
                "_noCommandIconPrompt");
        if (volumePrompt != null && Safe(() => volumePrompt.IsVisible()))
        {
            var text = InteractionSemantics.CleanPrompt(
                Safe(() => volumePrompt.GetText()));
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        var manager = Safe(() => Locator.GetPromptManager());
        if (manager == null || !Safe(() => manager.IsCenterPromptDisplayed()))
        {
            return null;
        }

        return InteractionSemantics.CleanPrompt(
            Safe(
                () => ReflectionValue<ScreenPrompt>(
                    manager,
                    "_activeCenterPrompt")?.GetText()));
    }

    private static string MeaningfulParentName(GameObject gameObject)
    {
        var current = gameObject?.transform;
        for (var depth = 0; current != null && depth < 8; depth++, current = current.parent)
        {
            var name = ReadableNames.ObjectName(current.gameObject);
            if (IsUsefulObjectName(name))
            {
                return name;
            }
        }

        return null;
    }

    private static string Classify(GameObject gameObject, string prompt)
    {
        if (gameObject.GetComponentInParent<CharacterDialogueTree>() != null)
        {
            return "NPC";
        }

        if (gameObject.GetComponentInParent<NomaiText>() != null)
        {
            return "NOMAI_TEXT";
        }

        if (gameObject.GetComponentInParent<ShipComponent>() != null)
        {
            return "SHIP_COMPONENT";
        }

        if (gameObject.GetComponentInParent<OWItem>() != null)
        {
            var type = gameObject.GetComponentInParent<OWItem>().GetItemType();
            return ReadableNames.Humanize(type.ToString())
                ?.ToUpperInvariant()
                .Replace(' ', '_')
                ?? "PICKUP_ITEM";
        }

        if (gameObject.GetComponentInParent<AudioSignal>() != null)
        {
            return "SIGNAL_SOURCE";
        }

        var componentNames = gameObject
            .GetComponentsInParent<Component>()
            .Select(item => item.GetType().Name)
            .ToArray();
        if (componentNames.Any(item => item.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            return "DOOR";
        }

        if (componentNames.Any(item =>
            item.IndexOf("Interact", StringComparison.OrdinalIgnoreCase) >= 0
            || item.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0
            || item.IndexOf("Interface", StringComparison.OrdinalIgnoreCase) >= 0
            || item.IndexOf("Button", StringComparison.OrdinalIgnoreCase) >= 0
            || item.IndexOf("ControlPanel", StringComparison.OrdinalIgnoreCase) >= 0)
            || !string.IsNullOrWhiteSpace(prompt))
        {
            return "CONTROL";
        }

        var nearbyComponentNames = gameObject
            .GetComponents<Component>()
            .Concat(gameObject.transform.parent == null
                ? Array.Empty<Component>()
                : gameObject.transform.parent.gameObject.GetComponents<Component>())
            .Select(item => item.GetType().Name)
            .ToArray();
        if (nearbyComponentNames.Any(item =>
            item.IndexOf("Hazard", StringComparison.OrdinalIgnoreCase) >= 0
            || item.IndexOf("Damage", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            return "HAZARD";
        }

        return "UNKNOWN_INTERACTABLE";
    }

    private static bool IsUsefulSectorName(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && !string.Equals(name, "Unnamed", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(name, "None", StringComparison.OrdinalIgnoreCase);

    private static bool IsUsefulObjectName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var normalized = name.ToLowerInvariant();
        return !normalized.Contains("collider")
            && !normalized.Contains("batched mesh")
            && !normalized.Contains("batched group")
            && !normalized.Contains("trigger")
            && !normalized.Contains("collision")
            && !normalized.Contains("interact receiver")
            && !normalized.Contains("interact volume")
            && !normalized.EndsWith(" volume")
            && !normalized.StartsWith("rf volume")
            && !normalized.Equals("mesh")
            && !normalized.Equals("geometry")
            && !normalized.StartsWith("sector ");
    }

    private static AstroObject FindAstroObject(Sector sector)
    {
        var current = sector;
        while (current != null)
        {
            var body = current.GetOWRigidbody();
            if (body != null)
            {
                var astro = body.GetComponent<AstroObject>()
                    ?? body.GetComponentInParent<AstroObject>();
                if (astro != null)
                {
                    return astro;
                }
            }

            current = current.GetParentSector();
        }

        return null;
    }

    private AstroObject FindClosestAstroObject(Vector3 playerPosition) =>
        _astroObjects
            .Where(item => item != null)
            .OrderBy(item => Vector3.Distance(
                playerPosition,
                item.transform.position))
            .FirstOrDefault();

    private static int GetSectorDepth(Sector sector)
    {
        var depth = 0;
        var current = sector;
        while (current?.GetParentSector() != null && depth < 32)
        {
            depth++;
            current = current.GetParentSector();
        }

        return depth;
    }

    private bool IsPlayableScene() =>
        _scene == OWScene.SolarSystem || _scene == OWScene.EyeOfTheUniverse;

    private static VectorSnapshot Vector(Vector3 value) =>
        new VectorSnapshot { X = value.x, Y = value.y, Z = value.z };

    private static double? Percent(Func<float> getter)
    {
        try
        {
            return Math.Max(0, Math.Min(100, getter() * 100d));
        }
        catch
        {
            return null;
        }
    }

    private static T Safe<T>(Func<T> getter)
        where T : class
    {
        try
        {
            return getter();
        }
        catch
        {
            return null;
        }
    }

    private static string Safe(Func<string> getter)
    {
        try
        {
            return getter();
        }
        catch
        {
            return null;
        }
    }

    private static bool Safe(Func<bool> getter)
    {
        try
        {
            return getter();
        }
        catch
        {
            return false;
        }
    }

    private static T ReflectionValue<T>(object instance, string fieldName)
        where T : class
    {
        if (instance == null)
        {
            return null;
        }

        try
        {
            var type = instance.GetType();
            var key = type.AssemblyQualifiedName + ":" + fieldName;
            System.Reflection.FieldInfo field;
            lock (ReflectionCacheGate)
            {
                if (!FieldCache.TryGetValue(key, out field))
                {
                    var current = type;
                    while (current != null && field == null)
                    {
                        field = current.GetField(
                            fieldName,
                            System.Reflection.BindingFlags.Instance
                            | System.Reflection.BindingFlags.Public
                            | System.Reflection.BindingFlags.NonPublic
                            | System.Reflection.BindingFlags.DeclaredOnly);
                        current = current.BaseType;
                    }

                    FieldCache[key] = field;
                }
            }
            return field?.GetValue(instance) as T;
        }
        catch
        {
            return null;
        }
    }

    private static string TextMember(object instance, string fieldName)
    {
        var textObject = ReflectionValue<object>(instance, fieldName);
        if (textObject == null)
        {
            return null;
        }

        try
        {
            var type = textObject.GetType();
            var key = type.AssemblyQualifiedName + ":text";
            System.Reflection.PropertyInfo property;
            lock (ReflectionCacheGate)
            {
                if (!PropertyCache.TryGetValue(key, out property))
                {
                    property = type.GetProperty("text");
                    PropertyCache[key] = property;
                }
            }
            return property?.GetValue(textObject) as string;
        }
        catch
        {
            return null;
        }
    }

    private static T? SafeNullable<T>(Func<T> getter)
        where T : struct
    {
        try
        {
            return getter();
        }
        catch
        {
            return null;
        }
    }
}
