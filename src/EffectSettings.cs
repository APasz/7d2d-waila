using System;
using System.Globalization;
using System.Xml.Linq;

namespace Waila;

internal enum EffectPlacement
{
    Automatic,
    Above,
    Below,
    Left,
    Right,
    Native
}

internal enum EffectAlignment
{
    Automatic,
    Start,
    Center,
    End
}

internal enum EffectFlow
{
    Automatic,
    Right,
    Left,
    Down,
    Up
}

/// <summary>Layout preferences for the native entity effect controls.</summary>
internal readonly struct EffectSettings : IEquatable<EffectSettings>
{
    internal static readonly SettingRange GapRange = new SettingRange(0, 64, 2);
    internal static readonly SettingRange SpacingRange = new SettingRange(0, 24, 2);
    internal static readonly SettingRange LineRange = new SettingRange(0, 16, 1);
    internal static readonly EffectSettings Defaults = new EffectSettings(enabled: true, placement: EffectPlacement.Automatic,
        alignment: EffectAlignment.Automatic, flow: EffectFlow.Automatic, perLine: 0, gap: 8, spacing: 2);

    public bool Enabled { get; }
    public EffectPlacement Placement { get; }
    public EffectAlignment Alignment { get; }
    public EffectFlow Flow { get; }
    public int PerLine { get; }
    public int Gap { get; }
    public int Spacing { get; }

    public EffectSettings(bool enabled, EffectPlacement placement, EffectAlignment alignment, EffectFlow flow, int perLine, int gap, int spacing)
    {
        if (!Enum.IsDefined(typeof(EffectPlacement), placement) || !Enum.IsDefined(typeof(EffectAlignment), alignment) ||
            !Enum.IsDefined(typeof(EffectFlow), flow))
            throw new FormatException("Invalid Waila effect layout choice.");
        Enabled = enabled;
        Placement = placement;
        Alignment = alignment;
        Flow = flow;
        PerLine = (int)LineRange.Validate(perLine, "effects_per_line");
        Gap = (int)GapRange.Validate(gap, "effects_gap");
        Spacing = (int)SpacingRange.Validate(spacing, "effects_spacing");
    }

    internal static EffectSettings Read(XElement root, EffectSettings defaults) => new EffectSettings(
        XmlConfig.ReadBool(root, "show_effects", defaults.Enabled),
        XmlConfig.ReadEnum(root, "effects_placement", defaults.Placement), XmlConfig.ReadEnum(root, "effects_alignment", defaults.Alignment),
        XmlConfig.ReadEnum(root, "effects_flow", defaults.Flow), XmlConfig.ReadInt(root, "effects_per_line", defaults.PerLine),
        XmlConfig.ReadInt(root, "effects_gap", defaults.Gap), XmlConfig.ReadInt(root, "effects_spacing", defaults.Spacing));

    internal void Write(XElement root)
    {
        root.SetAttributeValue("show_effects", Enabled);
        root.SetAttributeValue("effects_placement", Placement);
        root.SetAttributeValue("effects_alignment", Alignment);
        root.SetAttributeValue("effects_flow", Flow);
        root.SetAttributeValue("effects_per_line", PerLine);
        root.SetAttributeValue("effects_gap", Gap);
        root.SetAttributeValue("effects_spacing", Spacing);
    }

    internal EffectSettings Adjust(HudSetting setting, Adjustment direction)
    {
        if (setting < HudSetting.Effects || setting > HudSetting.EffectSpacing)
            throw new ArgumentOutOfRangeException(nameof(setting));
        if (direction is not Adjustment.Decrease and not Adjustment.Increase)
            throw new ArgumentOutOfRangeException(nameof(direction));
        int perLine = setting == HudSetting.EffectsPerLine ? (int)LineRange.Adjust(PerLine, direction) : PerLine;
        int gap = setting == HudSetting.EffectGap ? (int)GapRange.Adjust(Gap, direction) : Gap;
        int spacing = setting == HudSetting.EffectSpacing ? (int)SpacingRange.Adjust(Spacing, direction) : Spacing;
        if (setting >= HudSetting.EffectsPerLine && perLine == PerLine && gap == Gap && spacing == Spacing)
            return this;
        return new EffectSettings(
            setting == HudSetting.Effects ? !Enabled : Enabled,
            setting == HudSetting.EffectPlacement ? HudSettings.Cycle(Placement, direction) : Placement,
            setting == HudSetting.EffectAlignment ? HudSettings.Cycle(Alignment, direction) : Alignment,
            setting == HudSetting.EffectFlow ? HudSettings.Cycle(Flow, direction) : Flow,
            perLine, gap, spacing);
    }

    internal string DisplayValue(HudSetting setting) => setting switch
    {
        HudSetting.Effects => HudSettings.OnOff(Enabled),
        HudSetting.EffectPlacement => Text.Enum(Placement),
        HudSetting.EffectAlignment => Text.Enum(Alignment),
        HudSetting.EffectFlow => Text.Enum(Flow),
        HudSetting.EffectsPerLine => PerLine == 0 ? Text.Enum(EffectPlacement.Automatic) : PerLine.ToString(CultureInfo.InvariantCulture),
        HudSetting.EffectGap => Gap.ToString(CultureInfo.InvariantCulture),
        HudSetting.EffectSpacing => Spacing.ToString(CultureInfo.InvariantCulture),
        _ => throw new ArgumentOutOfRangeException(nameof(setting))
    };

    public bool Equals(EffectSettings other) => Enabled == other.Enabled && Placement == other.Placement && Alignment == other.Alignment &&
        Flow == other.Flow && PerLine == other.PerLine && Gap == other.Gap && Spacing == other.Spacing;
    public override bool Equals(object? obj) => obj is EffectSettings other && Equals(other);
    public override int GetHashCode() => ((int)Placement * 397 ^ (int)Alignment) * 397 ^ (int)Flow ^ PerLine ^ Gap ^ Spacing ^ Enabled.GetHashCode();
}
