using System;
using System.Globalization;
using System.Xml.Linq;
using UnityEngine;

namespace Waila;

/// <summary>Stepped health palette and the HUD elements that use it.</summary>
internal readonly struct HealthColours : IEquatable<HealthColours>
{
    internal static readonly SettingRange StepsRange = new SettingRange(2, 16, 1);
    private static readonly Color white = Rgb(255, 255, 255);
    private static readonly Color yellowGreen = Rgb(198, 230, 102);
    private static readonly Color amber = Rgb(255, 190, 64);
    private static readonly Color red = Rgb(240, 77, 64);
    private static readonly (string Key, Color Colour)[] presets =
    {
        ("wailaColourWhite", white), ("wailaColourSilver", Rgb(192, 192, 192)),
        ("wailaColourYellowGreen", yellowGreen), ("wailaColourGreen", Rgb(100, 215, 110)),
        ("wailaColourYellow", Rgb(255, 230, 80)), ("wailaColourAmber", amber),
        ("wailaColourOrange", Rgb(255, 140, 55)), ("wailaColourRed", red),
        ("wailaColourPink", Rgb(255, 120, 180)), ("wailaColourPurple", Rgb(190, 140, 245)),
        ("wailaColourBlue", Rgb(100, 170, 255)), ("wailaColourCyan", Rgb(90, 220, 230))
    };
    internal static readonly HealthColours Defaults = new HealthColours(enabled: true, numbers: true, bar: true, name: false, steps: 4,
        full: white, high: yellowGreen, middle: amber, low: red);

    public bool Enabled { get; }
    public bool Numbers { get; }
    public bool Bar { get; }
    public bool Name { get; }
    public int Steps { get; }
    public Color Full { get; }
    public Color High { get; }
    public Color Middle { get; }
    public Color Low { get; }

    private HealthColours(bool enabled, bool numbers, bool bar, bool name, int steps, Color full, Color high, Color middle, Color low)
    {
        Enabled = enabled;
        Numbers = numbers;
        Bar = bar;
        Name = name;
        Steps = (int)StepsRange.Validate(steps, "health_colour_steps");
        Full = Validate(full);
        High = Validate(high);
        Middle = Validate(middle);
        Low = Validate(low);
    }

    public HealthColours With(bool? enabled = null, bool? numbers = null, bool? bar = null, bool? name = null, int? steps = null,
        Color? full = null, Color? high = null, Color? middle = null, Color? low = null) =>
        new HealthColours(enabled ?? Enabled, numbers ?? Numbers, bar ?? Bar, name ?? Name, steps ?? Steps,
            full ?? Full, high ?? High, middle ?? Middle, low ?? Low);

    public Color Resolve(TargetHealth health)
    {
        if (!health.HasHealth || health.Current >= health.Maximum)
            return Full;
        // Integer division keeps exact band boundaries and a nearly full target out of the full-health colour.
        int band = (int)((long)health.Current * Steps / health.Maximum);
        return BandColour(band);
    }

    internal Color BandColour(int band)
    {
        if (band < 0 || band >= Steps)
            throw new ArgumentOutOfRangeException(nameof(band));
        float position = (float)band / (Steps - 1);
        return position <= 0.5f ? Color.Lerp(Low, Middle, position * 2f) : Color.Lerp(Middle, High, position * 2f - 1f);
    }

    internal static HealthColours Read(XElement root, HealthColours defaults) => new HealthColours(
        XmlConfig.ReadBool(root, "health_colours", defaults.Enabled), XmlConfig.ReadBool(root, "colour_health_numbers", defaults.Numbers),
        XmlConfig.ReadBool(root, "colour_health_bar", defaults.Bar), XmlConfig.ReadBool(root, "colour_target_name", defaults.Name),
        XmlConfig.ReadInt(root, "health_colour_steps", defaults.Steps),
        ReadColour(root, "health_colour_full", defaults.Full), ReadColour(root, "health_colour_high", defaults.High),
        ReadColour(root, "health_colour_middle", defaults.Middle), ReadColour(root, "health_colour_low", defaults.Low));

    private static Color ReadColour(XElement root, string name, Color fallback)
    {
        if (root.Attribute(name) == null)
            return fallback;
        string text = XmlConfig.RequiredAttribute(root, name);
        if (text.Length != 7 || text[0] != '#' || !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
            throw new FormatException($"Waila setting '{name}' must be an RGB colour such as #FFFFFF.");
        return Rgb((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
    }

    internal void Write(XElement root)
    {
        root.SetAttributeValue("health_colours", Enabled);
        root.SetAttributeValue("colour_health_numbers", Numbers);
        root.SetAttributeValue("colour_health_bar", Bar);
        root.SetAttributeValue("colour_target_name", Name);
        root.SetAttributeValue("health_colour_steps", Steps);
        root.SetAttributeValue("health_colour_full", Hex(Full));
        root.SetAttributeValue("health_colour_high", Hex(High));
        root.SetAttributeValue("health_colour_middle", Hex(Middle));
        root.SetAttributeValue("health_colour_low", Hex(Low));
    }

    internal HealthColours Adjust(HudSetting setting, Adjustment direction)
    {
        if (direction is not Adjustment.Decrease and not Adjustment.Increase)
            throw new ArgumentOutOfRangeException(nameof(direction));
        return setting switch
        {
            HudSetting.HealthColours => With(enabled: !Enabled),
            HudSetting.ColourNumbers => With(numbers: !Numbers),
            HudSetting.ColourBar => With(bar: !Bar),
            HudSetting.ColourName => With(name: !Name),
            HudSetting.ColourSteps => With(steps: (int)StepsRange.Adjust(Steps, direction)),
            HudSetting.ColourFull => With(full: Cycle(Full, direction)),
            HudSetting.ColourHigh => With(high: Cycle(High, direction)),
            HudSetting.ColourMiddle => With(middle: Cycle(Middle, direction)),
            HudSetting.ColourLow => With(low: Cycle(Low, direction)),
            _ => throw new ArgumentOutOfRangeException(nameof(setting))
        };
    }

    internal string DisplayValue(HudSetting setting) => setting switch
    {
        HudSetting.HealthColours => HudSettings.OnOff(Enabled),
        HudSetting.ColourNumbers => HudSettings.OnOff(Numbers),
        HudSetting.ColourBar => HudSettings.OnOff(Bar),
        HudSetting.ColourName => HudSettings.OnOff(Name),
        HudSetting.ColourSteps => Steps.ToString(CultureInfo.InvariantCulture),
        _ => ColourName(OptionColour(setting))
    };

    internal Color OptionColour(HudSetting setting) => setting switch
    {
        HudSetting.ColourFull => Full,
        HudSetting.ColourHigh => High,
        HudSetting.ColourMiddle => Middle,
        HudSetting.ColourLow => Low,
        _ => throw new ArgumentOutOfRangeException(nameof(setting))
    };

    private static Color Cycle(Color colour, Adjustment direction)
    {
        for (int index = 0; index < presets.Length; index++)
            if (presets[index].Colour == colour)
                return presets[(index + (int)direction + presets.Length) % presets.Length].Colour;
        return presets[direction == Adjustment.Increase ? 0 : presets.Length - 1].Colour;
    }

    private static string ColourName(Color colour)
    {
        foreach ((string key, Color preset) in presets)
            if (preset == colour)
                return Text.Get(key);
        return Hex(colour);
    }

    private static string Hex(Color colour) => "#" + ((int)Math.Round(colour.r * 255)).ToString("X2", CultureInfo.InvariantCulture) +
        ((int)Math.Round(colour.g * 255)).ToString("X2", CultureInfo.InvariantCulture) + ((int)Math.Round(colour.b * 255)).ToString("X2", CultureInfo.InvariantCulture);

    private static Color Rgb(byte red, byte green, byte blue) => new Color(red / 255f, green / 255f, blue / 255f, 1f);

    private static Color Validate(Color colour)
    {
        if (float.IsNaN(colour.r) || float.IsNaN(colour.g) || float.IsNaN(colour.b) ||
            colour.r < 0f || colour.r > 1f || colour.g < 0f || colour.g > 1f || colour.b < 0f || colour.b > 1f || colour.a != 1f)
            throw new FormatException("Waila health colours require RGB components between 0 and 1, with full opacity.");
        return Rgb((byte)Math.Round(colour.r * 255), (byte)Math.Round(colour.g * 255), (byte)Math.Round(colour.b * 255));
    }

    public bool Equals(HealthColours other) => Enabled == other.Enabled && Numbers == other.Numbers && Bar == other.Bar && Name == other.Name &&
        Steps == other.Steps && Full.Equals(other.Full) && High.Equals(other.High) && Middle.Equals(other.Middle) && Low.Equals(other.Low);
    public override bool Equals(object? obj) => obj is HealthColours other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = Enabled.GetHashCode();
            hash = hash * 397 ^ Numbers.GetHashCode();
            hash = hash * 397 ^ Bar.GetHashCode();
            hash = hash * 397 ^ Name.GetHashCode();
            hash = hash * 397 ^ Steps;
            hash = hash * 397 ^ Full.GetHashCode();
            hash = hash * 397 ^ High.GetHashCode();
            hash = hash * 397 ^ Middle.GetHashCode();
            return hash * 397 ^ Low.GetHashCode();
        }
    }
}
