using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class HealthColourChecks
{
    public static void Run(HudDefinition definition, Action<bool, string> check)
    {
        HealthColours defaults = definition.Defaults.Colours;
        check(defaults.Equals(HealthColours.Defaults) && defaults.Enabled && defaults.Numbers && defaults.Bar && !defaults.Name && defaults.Steps == 4,
            "Shipped colours enable four damaged-health bands for numbers and bar, with the target name unchanged.");
        CheckBands(defaults, check);
        CheckSettings(definition, check);
        CheckRendering(definition, check);
        CheckBarPrecision(definition, check);
        CheckSteadyPolling(definition, check);
    }

    private static void CheckBands(HealthColours defaults, Action<bool, string> check)
    {
        Color white = new Color(1f, 1f, 1f, 1f);
        check(defaults.Resolve(TargetHealth.FromCurrent(100, 100)) == white && defaults.Resolve(TargetHealth.FromCurrent(150, 100)) == white,
            "Full and buffed-above-maximum health use white.");
        check(defaults.Resolve(TargetHealth.FromCurrent(int.MaxValue - 1, int.MaxValue)) == defaults.High,
            "One missing HP is still damaged even when floating-point ratios would round to full.");
        check(defaults.Resolve(TargetHealth.FromCurrent(0, 100)) == defaults.Low, "Zero health uses the lowest colour without division errors.");
        check(defaults.Resolve(TargetHealth.FromCurrent(0, 1)) == defaults.Low && defaults.Resolve(TargetHealth.FromCurrent(1, 1)) == defaults.Full,
            "Tiny HP maxima still distinguish damaged and full health.");
        foreach (int steps in Enumerable.Range(2, 15))
        {
            HealthColours palette = defaults.With(steps: steps);
            const int maximum = 16000;
            HashSet<Color> colours = new HashSet<Color>();
            for (int band = 0; band < steps; band++)
            {
                int first = (int)Math.Ceiling((double)band * maximum / steps);
                int last = (int)Math.Ceiling((double)(band + 1) * maximum / steps) - 1;
                Color start = palette.Resolve(TargetHealth.FromCurrent(first, maximum));
                Color end = palette.Resolve(TargetHealth.FromCurrent(last, maximum));
                check(start == end, "Each damaged-health band has one stable colour, including both integer boundaries.");
                colours.Add(start);
            }
            check(colours.Count == steps && colours.Contains(palette.High) && colours.Contains(palette.Low) && !colours.Contains(palette.Full),
                "Each step count has that many damaged colours plus a distinct full-health colour.");
        }
        Color lowerMiddle = defaults.Resolve(TargetHealth.FromCurrent(25, 100));
        Color upperMiddle = defaults.Resolve(TargetHealth.FromCurrent(50, 100));
        check(defaults.Resolve(TargetHealth.FromCurrent(24, 100)) == defaults.Low && lowerMiddle != defaults.Low && lowerMiddle != upperMiddle &&
            defaults.Resolve(TargetHealth.FromCurrent(75, 100)) == defaults.High,
            "The default bands begin at 0%, 25%, 50% and 75%, with full white reserved for 100%.");
        check(lowerMiddle.r > lowerMiddle.g && lowerMiddle.g > lowerMiddle.b && upperMiddle.r > upperMiddle.g && upperMiddle.g > upperMiddle.b,
            "Middle bands progress through orange and yellow between red and yellow-green.");
        HealthColours odd = defaults.With(steps: 5);
        check(odd.Resolve(TargetHealth.FromCurrent(50, 100)) == defaults.Middle, "An odd step count includes the configured middle colour exactly.");
    }

    private static void CheckSettings(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings changed = definition.Defaults.With(colours: definition.Defaults.Colours.With(enabled: false, numbers: false, bar: false,
            name: true, steps: 13, full: new Color(0.2f, 0.4f, 0.6f, 1f), high: new Color(1f, 0f, 0f, 1f),
            middle: new Color(0f, 1f, 0f, 1f), low: new Color(0f, 0f, 1f, 1f)));
        XElement xml = changed.ToXml();
        check(HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y).Colours.Equals(changed.Colours) &&
            ReferenceEquals(changed, changed.With(colours: changed.Colours)), "Every colour preference survives saving and no-op edits reuse the snapshot.");
        foreach (string attribute in new[] { "health_colours", "colour_health_numbers", "colour_health_bar", "colour_target_name", "health_colour_steps",
            "health_colour_full", "health_colour_high", "health_colour_middle", "health_colour_low" })
            xml.Attribute(attribute)!.Remove();
        check(HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y, defaults: changed).Colours.Equals(changed.Colours),
            "Preferences predating colours inherit the default colours.");
        xml.SetAttributeValue("colour_health_bar", true);
        check(HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y, defaults: changed).Colours.Bar,
            "Explicit saved colour choices override migration defaults.");
        XElement custom = definition.Defaults.ToXml();
        custom.SetAttributeValue("health_colour_high", "#12aBcD");
        HealthColours customPalette = HudSettings.Read(custom, changed.Anchor, changed.X, changed.Y).Colours;
        check(customPalette.DisplayValue(HudSetting.ColourHigh) == "#12ABCD", "Custom RGB hex colours are preserved and displayed canonically.");
        check(customPalette.Adjust(HudSetting.ColourHigh, Adjustment.Increase).DisplayValue(HudSetting.ColourHigh) == "White" &&
            customPalette.Adjust(HudSetting.ColourHigh, Adjustment.Decrease).DisplayValue(HudSetting.ColourHigh) == "Cyan",
            "Both arrows can move from a custom colour into the preset list predictably.");
        foreach (HudSetting setting in SettingsUi.Rows.Where(row => row.Page == SettingsPage.Colours).Select(row => row.Id))
        {
            HudSettings adjusted = definition.Defaults.Adjust(setting, Adjustment.Increase, definition);
            check(!adjusted.Colours.Equals(definition.Defaults.Colours) && !string.IsNullOrWhiteSpace(adjusted.DisplayValue(setting)),
                "Every colour control updates its own preference and has a readable value.");
        }
        HudSettings maximum = definition.Defaults.With(colours: definition.Defaults.Colours.With(steps: 16));
        HudSettings minimum = definition.Defaults.With(colours: definition.Defaults.Colours.With(steps: 2));
        check(ReferenceEquals(maximum, maximum.Adjust(HudSetting.ColourSteps, Adjustment.Increase, definition)) &&
            ReferenceEquals(minimum, minimum.Adjust(HudSetting.ColourSteps, Adjustment.Decrease, definition)),
            "Step controls clamp at their limits without scheduling unnecessary settings writes.");
        foreach ((string attribute, string value) in new[]
        {
            ("health_colour_steps", "1"), ("health_colour_steps", "17"), ("health_colour_steps", "4.5"),
            ("health_colours", "yes"), ("colour_health_numbers", "yes"), ("colour_health_bar", "yes"), ("colour_target_name", "yes")
        }.Concat(from attribute in new[] { "health_colour_full", "health_colour_high", "health_colour_middle", "health_colour_low" }
                 from value in new[] { "", "#FFF", "FFFFFF", "#GG0000", "#12345678", "# 12345", "#12345 " }
                 select (attribute, value)))
        {
            XElement invalid = definition.Defaults.ToXml();
            invalid.SetAttributeValue(attribute, value);
            bool rejected = false;
            try { HudSettings.Read(invalid, changed.Anchor, changed.X, changed.Y); }
            catch (FormatException) { rejected = true; }
            check(rejected, "Invalid colour values and step counts fail explicitly.");
        }
        foreach (Color invalid in new[] { new Color(float.NaN, 0f, 0f, 1f), new Color(0f, float.PositiveInfinity, 0f, 1f),
            new Color(-0.1f, 0f, 0f, 1f), new Color(1.1f, 0f, 0f, 1f), new Color(1f, 1f, 1f, 0.5f) })
        {
            bool rejected = false;
            try { definition.Defaults.Colours.With(low: invalid); }
            catch (FormatException) { rejected = true; }
            check(rejected, "Invalid programmatic colours cannot enter a settings snapshot.");
        }
        bool invalidDefault = false;
        try { definition.Defaults.With(colours: default(HealthColours)); }
        catch (FormatException) { invalidDefault = true; }
        check(invalidDefault, "An uninitialized palette cannot enter a HUD settings snapshot.");
        string directory = Path.Combine(Path.GetTempPath(), "waila-colour-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(directory, "Settings.xml");
            SettingsStore store = new SettingsStore(path, definition.Defaults);
            store.Update(changed);
            check(store.Save() && new SettingsStore(path, definition.Defaults).Current.Colours.Equals(changed.Colours),
                "Colour preferences persist through the actual settings store.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    private static void CheckRendering(HudDefinition definition, Action<bool, string> check)
    {
        Color originalName = new Color(0.8f, 0.7f, 0.6f, 0.9f);
        Color originalHealth = new Color(0.7f, 0.6f, 0.5f, 0.8f);
        Color originalFill = new Color(0.6f, 0.5f, 0.4f, 0.7f);
        using HudFixture fixture = new HudFixture(definition, originalName, originalHealth, originalFill);
        fixture.Poll();
        check(RgbMatches(fixture.Health.Color, definition.Defaults.Colours.Full) && fixture.Health.Color.a == originalHealth.a &&
            fixture.Fill.Color.a == originalFill.a && fixture.Name.Color == originalName,
            "Full-health HP numbers and bar become white, preserve their opacity and leave the name unchanged.");
        foreach (int damage in new[] { 1, 25, 50, 75, 99, 0 })
        {
            fixture.Focus(new BlockValue(fixture.Block, damage));
            fixture.Poll();
            Color expected = definition.Defaults.Colours.Resolve(TargetHealth.FromDamage(100, damage));
            check(RgbMatches(fixture.Health.Color, expected) && RgbMatches(fixture.Fill.Color, expected),
                "Block damage and repairs update both colours through the full HP range.");
        }
        EntityZombie zombie = new EntityZombie { EntityName = "Named zombie" };
        zombie.Stats!.Health!.Value = 10;
        fixture.Focus(zombie);
        fixture.Poll();
        check(RgbMatches(fixture.Health.Color, definition.Defaults.Colours.Low) && fixture.Name.Text == "Named zombie",
            "Mod-assigned entity names retain their text while HP uses the low-health colour.");
        int colourWrites = fixture.Health.ColourWrites + fixture.Fill.ColourWrites;
        zombie.Stats.Health.Value = 15;
        fixture.Poll();
        check(fixture.Health.ColourWrites + fixture.Fill.ColourWrites == colourWrites && fixture.Health.Text == "15 / 100",
            "HP changes within a band update the numbers without rewriting the colours.");
        zombie.Stats.Health.Value = 100;
        fixture.Poll();
        check(RgbMatches(fixture.Health.Color, definition.Defaults.Colours.Full), "Healing an entity to maximum HP restores full-health white.");
        ModApi.Preferences!.Update(definition.Defaults.With(colours: definition.Defaults.Colours.With(name: true)));
        zombie.Stats.Health.Value = 10;
        fixture.Hud.Update(0f);
        check(RgbMatches(fixture.Name.Color, definition.Defaults.Colours.Low) && fixture.Name.Color.a == originalName.a,
            "Optional target-name colouring applies immediately and preserves name opacity.");
        fixture.Focus(new EntityTrader());
        fixture.Poll();
        check(fixture.Name.Color == originalName && !fixture.Health.IsVisible, "A name-only target restores the native name colour instead of inheriting the last target's HP tint.");
        fixture.Focus(zombie);
        fixture.Poll();
        ModApi.Preferences.Update(definition.Defaults.With(colours: definition.Defaults.Colours.With(enabled: false)));
        fixture.Hud.Update(0f);
        check(fixture.Name.Color == originalName && fixture.Health.Color == originalHealth && fixture.Fill.Color == originalFill,
            "Disabling health colours immediately restores the original custom HUD colours.");
        ModApi.Preferences.Update(definition.Defaults.With(colours: definition.Defaults.Colours.With(numbers: false, bar: false, name: true)));
        fixture.Hud.Update(0f);
        check(fixture.Health.Color == originalHealth && fixture.Fill.Color == originalFill && RgbMatches(fixture.Name.Color, definition.Defaults.Colours.Low),
            "Each HUD element has an independent colour toggle.");
        Color customLow = new Color(0.2f, 0.4f, 0.6f, 1f);
        ModApi.Preferences.Update(definition.Defaults.With(colours: definition.Defaults.Colours.With(low: customLow)));
        fixture.Hud.Update(0f);
        check(RgbMatches(fixture.Health.Color, customLow) && RgbMatches(fixture.Fill.Color, customLow) && fixture.Name.Color == originalName &&
            fixture.Fill.Color.a == originalFill.a,
            "A custom palette edit applies immediately without an HP change and retains layout opacity and disabled-element colours.");
    }

    private static void CheckBarPrecision(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        Block block = new Block(91, "Steel", 10000);
        foreach (int damage in new[] { 0, 1, 2, 10, 499, 1, 0, 10000 })
        {
            fixture.Focus(new BlockValue(block, damage));
            fixture.Fill.isDirty = false;
            fixture.Poll();
            TargetHealth health = TargetHealth.FromDamage(10000, damage);
            check(fixture.Fill.Fill == health.Fill && fixture.Fill.isDirty && RgbMatches(fixture.Fill.Color, definition.Defaults.Colours.Resolve(health)),
                "The bar renders exact small damage and repairs, including fully full and empty endpoints, without the native fill filter.");
        }
        fixture.Fill.isDirty = false;
        fixture.Poll();
        check(!fixture.Fill.isDirty, "An unchanged target does not dirty the fill view again.");
    }

    private static void CheckSteadyPolling(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityZombie zombie = new EntityZombie { EntityName = "Zombie" };
        zombie.Stats!.Health!.Value = 20;
        fixture.Focus(zombie);
        for (int index = 0; index < 128; index++)
            fixture.Poll();
        int writes = fixture.Health.ColourWrites + fixture.Fill.ColourWrites + fixture.Name.ColourWrites;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
            fixture.Poll();
        check(GC.GetAllocatedBytesForCurrentThread() == before && writes == fixture.Health.ColourWrites + fixture.Fill.ColourWrites + fixture.Name.ColourWrites,
            "Steady damaged-health polling allocates nothing and does not rewrite colours.");
    }

    private static bool RgbMatches(Color first, Color second) => first.r == second.r && first.g == second.g && first.b == second.b;
}
