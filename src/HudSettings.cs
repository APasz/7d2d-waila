using System;
using System.Globalization;
using System.Xml.Linq;

namespace Waila;

internal enum Adjustment
{
    Decrease = -1,
    Increase = 1
}

internal enum DistanceStep
{
    Fine,
    Normal,
    Coarse
}

internal enum HudSetting
{
    Enabled,
    Blocks,
    Entities,
    Creatures,
    Players,
    Vehicles,
    Drones,
    Turrets,
    HealthNumbers,
    HealthBar,
    TargetName,
    ElementOrder,
    Terrain,
    Distance,
    Interval,
    Anchor,
    Horizontal,
    Vertical,
    Scale,
    HealthColours,
    ColourNumbers,
    ColourBar,
    ColourName,
    ColourSteps,
    ColourFull,
    ColourHigh,
    ColourMiddle,
    ColourLow,
    Effects,
    EffectPlacement,
    EffectAlignment,
    EffectFlow,
    EffectsPerLine,
    EffectGap,
    EffectSpacing,
    CreaturesDistance,
    PlayersDistance,
    VehiclesDistance,
    DronesDistance,
    TurretsDistance,
    KeyMode,
    HiddenNativeBar,
    HiddenEffects
}

internal enum HudElement
{
    Name,
    Health,
    Bar
}

internal enum HudElementOrder
{
    NameHealthBar,
    NameBarHealth,
    HealthNameBar,
    HealthBarName,
    BarNameHealth,
    BarHealthName
}

internal readonly struct SettingRange
{
    public float Minimum { get; }
    public float Maximum { get; }
    public float Step { get; }

    public SettingRange(float minimum, float maximum, float step)
    {
        Minimum = minimum;
        Maximum = maximum;
        Step = step;
    }

    public float Validate(float value, string name)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < Minimum || value > Maximum)
            throw new FormatException($"Waila setting '{name}' must be between {Minimum.ToString(CultureInfo.InvariantCulture)} and {Maximum.ToString(CultureInfo.InvariantCulture)}.");
        return value;
    }

    public float Adjust(float value, Adjustment direction, int steps = 1)
    {
        if (steps < 1)
            throw new ArgumentOutOfRangeException(nameof(steps));
        return Clamp((float)Math.Round(value + (int)direction * Step * steps, 2));
    }

    public float Clamp(float value) => Math.Max(Minimum, Math.Min(Maximum, value));
}

/// <summary>An immutable snapshot, replaced only when a user changes a setting.</summary>
internal sealed class HudSettings
{
    internal static readonly SettingRange DistanceRange = new SettingRange(0.5f, 30f, 0.5f);
    internal static readonly SettingRange IntervalRange = new SettingRange(0.05f, 1f, 0.05f);
    internal static readonly SettingRange PositionRange = new SettingRange(-4000f, 4000f, 10f);
    internal static readonly SettingRange ScaleRange = new SettingRange(0.5f, 2f, 0.05f);
    internal static HudSettings Defaults { get; } = new HudSettings(
        enabled: true, maxDistance: 6f, updateInterval: 0.1f, showHealthNumbers: true, showHealthBar: true,
        includeTerrain: true, anchor: HudAnchor.Top, x: -HudLayout.Width / 2, y: -140, scale: 1f,
        showBlocks: true, showEntities: true, showCreatures: true, showPlayers: true, showVehicles: true,
        showDrones: true, showTurrets: true, effects: EffectSettings.Defaults, colours: HealthColours.Defaults,
        showTargetName: true, elementOrder: HudElementOrder.NameHealthBar, distances: default(EntityDistances),
        binding: default, keyMode: HudKeyMode.Toggle, showNativeBarWhenHidden: false, keepEffectsWhenHidden: false);

    public bool Enabled { get; }
    internal HudBinding Binding { get; }
    internal HudKeyMode KeyMode { get; }
    internal bool ShowNativeBarWhenHidden { get; }
    internal bool KeepEffectsWhenHidden { get; }
    public float MaxDistance { get; }
    internal float MaximumTargetDistance { get; }
    internal float MaximumEntityDistance { get; }
    public EntityDistances Distances { get; }
    public float UpdateInterval { get; }
    public bool ShowHealthNumbers { get; }
    public bool ShowHealthBar { get; }
    public bool ShowTargetName { get; }
    public HudElementOrder ElementOrder { get; }
    internal (HudElement First, HudElement Second, HudElement Third) Elements => ElementOrder switch
    {
        HudElementOrder.NameHealthBar => (HudElement.Name, HudElement.Health, HudElement.Bar),
        HudElementOrder.NameBarHealth => (HudElement.Name, HudElement.Bar, HudElement.Health),
        HudElementOrder.HealthNameBar => (HudElement.Health, HudElement.Name, HudElement.Bar),
        HudElementOrder.HealthBarName => (HudElement.Health, HudElement.Bar, HudElement.Name),
        HudElementOrder.BarNameHealth => (HudElement.Bar, HudElement.Name, HudElement.Health),
        HudElementOrder.BarHealthName => (HudElement.Bar, HudElement.Health, HudElement.Name),
        _ => throw new InvalidOperationException("Unknown Waila element order.")
    };
    public bool IncludeTerrain { get; }
    public bool ShowBlocks { get; }
    public bool ShowEntities { get; }
    public bool ShowCreatures { get; }
    public bool ShowPlayers { get; }
    public bool ShowVehicles { get; }
    public bool ShowDrones { get; }
    public bool ShowTurrets { get; }
    public bool EntitiesEnabled => ShowEntities && (ShowCreatures || ShowPlayers || ShowVehicles || ShowDrones || ShowTurrets);
    public HudAnchor Anchor { get; }
    public int X { get; }
    public int Y { get; }
    public float Scale { get; }
    public EffectSettings Effects { get; }
    public HealthColours Colours { get; }

    private HudSettings(bool enabled, float maxDistance, float updateInterval, bool showHealthNumbers,
        bool showHealthBar, bool includeTerrain, HudAnchor anchor, int x, int y, float scale,
        bool showBlocks, bool showEntities, bool showCreatures, bool showPlayers, bool showVehicles, bool showDrones, bool showTurrets,
        EffectSettings effects, HealthColours colours, bool showTargetName, HudElementOrder elementOrder, EntityDistances distances,
        HudBinding binding, HudKeyMode keyMode, bool showNativeBarWhenHidden, bool keepEffectsWhenHidden)
    {
        Enabled = enabled;
        Binding = binding;
        if (!Enum.IsDefined(typeof(HudKeyMode), keyMode))
            throw new ArgumentOutOfRangeException(nameof(keyMode));
        KeyMode = keyMode;
        ShowNativeBarWhenHidden = showNativeBarWhenHidden;
        KeepEffectsWhenHidden = keepEffectsWhenHidden;
        MaxDistance = DistanceRange.Validate(maxDistance, "max_distance");
        Distances = distances;
        UpdateInterval = IntervalRange.Validate(updateInterval, "update_interval");
        ShowHealthNumbers = showHealthNumbers;
        ShowHealthBar = showHealthBar;
        ShowTargetName = showTargetName;
        if (!Enum.IsDefined(typeof(HudElementOrder), elementOrder))
            throw new ArgumentOutOfRangeException(nameof(elementOrder));
        ElementOrder = elementOrder;
        IncludeTerrain = includeTerrain;
        ShowBlocks = showBlocks;
        ShowEntities = showEntities;
        ShowCreatures = showCreatures;
        ShowPlayers = showPlayers;
        ShowVehicles = showVehicles;
        ShowDrones = showDrones;
        ShowTurrets = showTurrets;
        if (EntitiesEnabled)
            foreach ((EntityGroup group, _, _, _) in EntityDistances.Categories)
                if (Shows(group))
                    MaximumEntityDistance = Math.Max(MaximumEntityDistance, Distances.Resolve(group, MaxDistance));
        MaximumTargetDistance = ShowBlocks ? Math.Max(MaxDistance, MaximumEntityDistance) : MaximumEntityDistance;
        if (!Enum.IsDefined(typeof(HudAnchor), anchor))
            throw new ArgumentOutOfRangeException(nameof(anchor));
        Anchor = anchor;
        X = (int)PositionRange.Validate(x, "x");
        Y = (int)PositionRange.Validate(y, "y");
        Scale = ScaleRange.Validate(scale, "scale");
        Effects = effects;
        // The default value of this struct has no valid palette.
        HealthColours.StepsRange.Validate(colours.Steps, "health_colour_steps");
        Colours = colours;
    }

    public HudSettings With(bool? enabled = null, float? maxDistance = null, float? updateInterval = null,
        bool? showHealthNumbers = null, bool? showHealthBar = null, bool? includeTerrain = null,
        HudAnchor? anchor = null, int? x = null, int? y = null, float? scale = null,
        bool? showBlocks = null, bool? showEntities = null, bool? showCreatures = null, bool? showPlayers = null,
        bool? showVehicles = null, bool? showDrones = null, bool? showTurrets = null, EffectSettings? effects = null, HealthColours? colours = null,
        bool? showTargetName = null, HudElementOrder? elementOrder = null, EntityDistances? distances = null,
        HudBinding? binding = null, HudKeyMode? keyMode = null, bool? showNativeBarWhenHidden = null, bool? keepEffectsWhenHidden = null)
    {
        if ((enabled == null || enabled == Enabled) && (maxDistance == null || maxDistance == MaxDistance) &&
            (updateInterval == null || updateInterval == UpdateInterval) && (showHealthNumbers == null || showHealthNumbers == ShowHealthNumbers) &&
            (showHealthBar == null || showHealthBar == ShowHealthBar) && (includeTerrain == null || includeTerrain == IncludeTerrain) &&
            (anchor == null || anchor == Anchor) && (x == null || x == X) && (y == null || y == Y) && (scale == null || scale == Scale) &&
            (showBlocks == null || showBlocks == ShowBlocks) && (showEntities == null || showEntities == ShowEntities) &&
            (showCreatures == null || showCreatures == ShowCreatures) && (showPlayers == null || showPlayers == ShowPlayers) &&
            (showVehicles == null || showVehicles == ShowVehicles) && (showDrones == null || showDrones == ShowDrones) && (showTurrets == null || showTurrets == ShowTurrets) &&
            (effects == null || Effects.Equals(effects.Value)) && (colours == null || Colours.Equals(colours.Value)) &&
            (showTargetName == null || showTargetName == ShowTargetName) && (elementOrder == null || elementOrder == ElementOrder) &&
            (distances == null || Distances.Equals(distances.Value)) && (binding == null || Binding.Equals(binding.Value)) &&
            (keyMode == null || keyMode == KeyMode) &&
            (showNativeBarWhenHidden == null || showNativeBarWhenHidden == ShowNativeBarWhenHidden) &&
            (keepEffectsWhenHidden == null || keepEffectsWhenHidden == KeepEffectsWhenHidden))
            return this;
        return new HudSettings(enabled ?? Enabled, maxDistance ?? MaxDistance, updateInterval ?? UpdateInterval,
            showHealthNumbers ?? ShowHealthNumbers, showHealthBar ?? ShowHealthBar, includeTerrain ?? IncludeTerrain,
            anchor ?? Anchor, x ?? X, y ?? Y, scale ?? Scale, showBlocks ?? ShowBlocks, showEntities ?? ShowEntities,
            showCreatures ?? ShowCreatures, showPlayers ?? ShowPlayers, showVehicles ?? ShowVehicles, showDrones ?? ShowDrones, showTurrets ?? ShowTurrets,
            effects ?? Effects, colours ?? Colours, showTargetName ?? ShowTargetName, elementOrder ?? ElementOrder, distances ?? Distances,
            binding ?? Binding, keyMode ?? KeyMode, showNativeBarWhenHidden ?? ShowNativeBarWhenHidden, keepEffectsWhenHidden ?? KeepEffectsWhenHidden);
    }

    public static HudSettings Read(XElement root, HudAnchor anchor, int x, int y, HudSettings? defaults = null)
    {
        HudSettings fallback = defaults ?? Defaults;
        return new HudSettings(XmlConfig.ReadBool(root, "enabled"), XmlConfig.ReadFloat(root, "max_distance"),
            XmlConfig.ReadFloat(root, "update_interval"), XmlConfig.ReadBool(root, "show_health_numbers"),
            XmlConfig.ReadBool(root, "show_health_bar"), XmlConfig.ReadBool(root, "include_terrain"), anchor, x, y,
            XmlConfig.ReadFloat(root, "scale"),
            XmlConfig.ReadBool(root, "show_blocks", fallback.ShowBlocks), XmlConfig.ReadBool(root, "show_entities", fallback.ShowEntities),
            XmlConfig.ReadBool(root, "show_creatures", fallback.ShowCreatures), XmlConfig.ReadBool(root, "show_players", fallback.ShowPlayers),
            XmlConfig.ReadBool(root, "show_vehicles", fallback.ShowVehicles), XmlConfig.ReadBool(root, "show_drones", fallback.ShowDrones),
            XmlConfig.ReadBool(root, "show_turrets", fallback.ShowTurrets), EffectSettings.Read(root, fallback.Effects),
            HealthColours.Read(root, fallback.Colours), XmlConfig.ReadBool(root, "show_target_name", fallback.ShowTargetName),
            XmlConfig.ReadEnum(root, "element_order", fallback.ElementOrder),
            EntityDistances.Read(root, fallback.Distances), HudBinding.Read(root, fallback.Binding), XmlConfig.ReadEnum(root, "hotkey_mode", fallback.KeyMode),
            XmlConfig.ReadBool(root, "hidden_native_bar", fallback.ShowNativeBarWhenHidden),
            XmlConfig.ReadBool(root, "hidden_effects", fallback.KeepEffectsWhenHidden));
    }

    public XElement ToXml()
    {
        XElement root = new XElement("wailaSettings", new XAttribute("version", 1),
            new XAttribute("enabled", Enabled), new XAttribute("max_distance", MaxDistance),
            new XAttribute("update_interval", UpdateInterval), new XAttribute("show_health_numbers", ShowHealthNumbers),
            new XAttribute("show_health_bar", ShowHealthBar), new XAttribute("include_terrain", IncludeTerrain),
            new XAttribute("show_blocks", ShowBlocks), new XAttribute("show_entities", ShowEntities), new XAttribute("show_creatures", ShowCreatures),
            new XAttribute("show_players", ShowPlayers), new XAttribute("show_vehicles", ShowVehicles), new XAttribute("show_drones", ShowDrones), new XAttribute("show_turrets", ShowTurrets),
            new XAttribute("show_target_name", ShowTargetName), new XAttribute("element_order", ElementOrder),
            new XAttribute("anchor", Anchor), new XAttribute("x", X), new XAttribute("y", Y), new XAttribute("scale", Scale));
        Binding.Write(root);
        root.SetAttributeValue("hotkey_mode", KeyMode);
        root.SetAttributeValue("hidden_native_bar", ShowNativeBarWhenHidden);
        root.SetAttributeValue("hidden_effects", KeepEffectsWhenHidden);
        Effects.Write(root);
        Colours.Write(root);
        Distances.Write(root);
        return root;
    }

    public HudSettings Adjust(HudSetting setting, Adjustment direction, HudDefinition definition, DistanceStep distanceStep = DistanceStep.Normal)
    {
        if (direction is not Adjustment.Decrease and not Adjustment.Increase)
            throw new ArgumentOutOfRangeException(nameof(direction));
        return setting switch
        {
            HudSetting.Enabled => With(enabled: !Enabled),
            HudSetting.KeyMode => With(keyMode: Cycle(KeyMode, direction)),
            HudSetting.HiddenNativeBar => With(showNativeBarWhenHidden: !ShowNativeBarWhenHidden),
            HudSetting.HiddenEffects => With(keepEffectsWhenHidden: !KeepEffectsWhenHidden),
            HudSetting.Blocks => With(showBlocks: !ShowBlocks),
            HudSetting.Entities => With(showEntities: !ShowEntities),
            HudSetting.Creatures => With(showCreatures: !ShowCreatures),
            HudSetting.Players => With(showPlayers: !ShowPlayers),
            HudSetting.Vehicles => With(showVehicles: !ShowVehicles),
            HudSetting.Drones => With(showDrones: !ShowDrones),
            HudSetting.Turrets => With(showTurrets: !ShowTurrets),
            HudSetting.HealthNumbers => With(showHealthNumbers: !ShowHealthNumbers),
            HudSetting.HealthBar => With(showHealthBar: !ShowHealthBar),
            HudSetting.TargetName => With(showTargetName: !ShowTargetName),
            HudSetting.ElementOrder => With(elementOrder: Cycle(ElementOrder, direction)),
            HudSetting.Terrain => With(includeTerrain: !IncludeTerrain),
            HudSetting.Distance => With(maxDistance: DistanceRange.Adjust(MaxDistance, direction, DistanceSteps(distanceStep))),
            HudSetting.Interval => With(updateInterval: IntervalRange.Adjust(UpdateInterval, direction)),
            HudSetting.Horizontal => With(x: (int)PositionRange.Adjust(X, direction)),
            HudSetting.Vertical => With(y: (int)PositionRange.Adjust(Y, direction)),
            HudSetting.Scale => With(scale: ScaleRange.Adjust(Scale, direction)),
            HudSetting.Anchor => definition.PlaceAt(this, Cycle(Anchor, direction)),
            >= HudSetting.HealthColours and <= HudSetting.ColourLow => With(colours: Colours.Adjust(setting, direction)),
            >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance => With(distances: Distances.Adjust(setting, direction, distanceStep)),
            _ => With(effects: Effects.Adjust(setting, direction))
        };
    }

    public string DisplayValue(HudSetting setting) => setting switch
    {
        HudSetting.Enabled => OnOff(Enabled),
        HudSetting.KeyMode => Text.Enum(KeyMode),
        HudSetting.HiddenNativeBar => Text.Get(ShowNativeBarWhenHidden ? "wailaHiddenRestore" : "wailaHiddenSuppress"),
        HudSetting.HiddenEffects => Text.Get(KeepEffectsWhenHidden ? "wailaHiddenNative" : "wailaHiddenHide"),
        HudSetting.Blocks => OnOff(ShowBlocks),
        HudSetting.Entities => OnOff(ShowEntities),
        HudSetting.Creatures => OnOff(ShowCreatures),
        HudSetting.Players => OnOff(ShowPlayers),
        HudSetting.Vehicles => OnOff(ShowVehicles),
        HudSetting.Drones => OnOff(ShowDrones),
        HudSetting.Turrets => OnOff(ShowTurrets),
        HudSetting.HealthNumbers => OnOff(ShowHealthNumbers),
        HudSetting.HealthBar => OnOff(ShowHealthBar),
        HudSetting.TargetName => OnOff(ShowTargetName),
        HudSetting.ElementOrder => Text.Format("wailaElementOrder", Text.Enum(Elements.First), Text.Enum(Elements.Second), Text.Enum(Elements.Third)),
        HudSetting.Terrain => OnOff(IncludeTerrain),
        HudSetting.Distance => DistanceLabel(MaxDistance),
        HudSetting.Interval => Text.Format("wailaMilliseconds", (UpdateInterval * 1000).ToString("0", CultureInfo.InvariantCulture)),
        HudSetting.Horizontal => X.ToString(CultureInfo.InvariantCulture),
        HudSetting.Vertical => Y.ToString(CultureInfo.InvariantCulture),
        HudSetting.Scale => Text.Format("wailaPercent", (Scale * 100).ToString("0", CultureInfo.InvariantCulture)),
        HudSetting.Anchor => HudDefinition.PositionLabel(Anchor),
        >= HudSetting.HealthColours and <= HudSetting.ColourLow => Colours.DisplayValue(setting),
        >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance => Distances.DisplayValue(setting, MaxDistance),
        _ => Effects.DisplayValue(setting)
    };

    internal static string DistanceLabel(float distance) => Text.Format("wailaDistance", distance.ToString("0.#", CultureInfo.InvariantCulture));

    internal static string GlobalDistanceLabel(float distance) => Text.Format("wailaGlobalDistance", DistanceLabel(distance));

    internal static int DistanceSteps(DistanceStep step) => step switch
    {
        DistanceStep.Fine => 1,
        DistanceStep.Normal => 2,
        DistanceStep.Coarse => 6,
        _ => throw new ArgumentOutOfRangeException(nameof(step))
    };

    internal static string OnOff(bool value) => Text.Get(value ? "wailaOn" : "wailaOff");


    internal static T Cycle<T>(T value, Adjustment direction) where T : struct, Enum
    {
        T[] choices = (T[])Enum.GetValues(typeof(T));
        int index = Array.IndexOf(choices, value);
        if (index < 0 || direction is not Adjustment.Decrease and not Adjustment.Increase)
            throw new ArgumentException("Invalid Waila setting choice or adjustment.");
        return choices[(index + (int)direction + choices.Length) % choices.Length];
    }

    public bool Shows(EntityGroup group) => group switch
    {
        EntityGroup.Creatures => ShowCreatures,
        EntityGroup.Players => ShowPlayers,
        EntityGroup.Vehicles => ShowVehicles,
        EntityGroup.Drones => ShowDrones,
        EntityGroup.Turrets => ShowTurrets,
        _ => throw new ArgumentOutOfRangeException(nameof(group))
    };
}
