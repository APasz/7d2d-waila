using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class PositionChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        HudAnchor[] anchors = (HudAnchor[])Enum.GetValues(typeof(HudAnchor));
        string[,] names =
        {
            { "Top Left", "Top Left ¼", "Top Centre", "Top Right ¾", "Top Right" },
            { "Upper ¼ Left", "Upper ¼ Left ¼", "Upper ¼ Centre", "Upper ¼ Right ¾", "Upper ¼ Right" },
            { "Centre Left", "Centre Left ¼", "Centre", "Centre Right ¾", "Centre Right" },
            { "Lower ¾ Left", "Lower ¾ Left ¼", "Lower ¾ Centre", "Lower ¾ Right ¾", "Lower ¾ Right" },
            { "Bottom Left", "Bottom Left ¼", "Bottom Centre", "Bottom Right ¾", "Bottom Right" }
        };
        HashSet<(float X, float Y)> points = new HashSet<(float, float)>();
        foreach (HudAnchor anchor in anchors)
        {
            float horizontal = HudDefinition.HorizontalPosition(anchor);
            float vertical = HudDefinition.VerticalPosition(anchor);
            points.Add((horizontal, vertical));
            HudSettings preset = definition.PlaceAt(definition.Defaults, anchor);
            check(preset.DisplayValue(HudSetting.Anchor) == names[(int)(vertical * 4), (int)(horizontal * 4)],
                "Every preset has the directional name and quarter fractions for its actual grid point.");
            check(HudSettings.Read(preset.ToXml(), anchor, preset.X, preset.Y).Anchor == anchor,
                "Every position preset round-trips through saved settings without changing the format.");
            foreach ((int width, int height) in new[] { (1280, 720), (1920, 1080), (3440, 1440) })
                foreach (float scale in new[] { 0.5f, 1f, 2f })
                {
                    HudSettings settings = preset.With(scale: scale);
                    (int x, int y) = definition.Position(settings, width, height);
                    float centerX = x + width * HudDefinition.HorizontalAlignment(anchor) + definition.Width * scale / 2;
                    float centerY = height * HudDefinition.VerticalAlignment(anchor) - y + definition.Height * scale / 2;
                    check((horizontal == 0f || horizontal == 1f || Math.Abs(centerX - width * horizontal) <= 0.5f) &&
                        (vertical == 0f || vertical == 1f || anchor == definition.Defaults.Anchor || Math.Abs(centerY - height * vertical) <= 0.5f),
                        "Interior presets center the HUD on their viewport fraction at every size and scale.");
                }
        }
        (float X, float Y)[] expectedPoints = (from x in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f }
            from y in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f } select (x, y)).ToArray();
        check(anchors.Length == expectedPoints.Length && points.SetEquals(expectedPoints),
            "The preset selector covers every point in the five-by-five screen grid exactly once.");
        CheckQuarter(definition, HudAnchor.QuarterTopQuarterLeft, 0.25f, 0.25f, "Center", "CenterCenter", check);
        CheckQuarter(definition, HudAnchor.QuarterBottomQuarterRight, 0.75f, 0.75f, "Center", "CenterCenter", check);
        CheckQuarter(definition, HudAnchor.TopQuarterRight, 0.75f, 0f, "Top", "CenterTop", check);
        CheckQuarter(definition, HudAnchor.QuarterBottomLeft, 0f, 0.75f, "Left", "LeftCenter", check);
        CheckRuntime(definition, check);
    }

    private static void CheckQuarter(HudDefinition definition, HudAnchor anchor, float horizontal, float vertical,
        string modern, string legacy, Action<bool, string> check)
    {
        HudSettings settings = definition.PlaceAt(definition.Defaults, anchor);
        check(HudDefinition.HorizontalPosition(anchor) == horizontal && HudDefinition.VerticalPosition(anchor) == vertical &&
            HudDefinition.AnchorName(anchor, true) == modern && HudDefinition.AnchorName(anchor, false) == legacy &&
            !settings.DisplayValue(HudSetting.Anchor).Contains("%"),
            "Quarter presets have the expected screen coordinates, readable labels and supported native anchors.");
        foreach ((float width, float height) in new[] { (0f, 0f), (float.NaN, 1080f), (1920f, float.PositiveInfinity), (-1f, 1080f) })
        {
            bool rejected = false;
            try { definition.Position(settings, width, height); }
            catch (ArgumentException) { rejected = true; }
            check(rejected, "Quarter presets reject unavailable or invalid viewport dimensions.");
        }
    }

    private static void CheckRuntime(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        fixture.Ui.xui = new XUi(nestedAnchors: true);
        HudSettings settings = definition.PlaceAt(definition.Defaults, HudAnchor.QuarterTopQuarterLeft);
        ModApi.Preferences!.Update(settings);
        fixture.Hud.Update(0f);
        XUiV_Window window = (XUiV_Window)fixture.Hud.ViewComponent;
        check(window.Position == new Vector2i(-660, 302) && fixture.Content.IsVisible,
            "The quarter-top-left preset places the HUD center at 25% of both axes even with nested native anchors.");
        int reads = fixture.World.Reads;
        fixture.Ui.xui.SetViewport(2560, 1440);
        fixture.Hud.Update(0f);
        check(window.Position == new Vector2i(-820, 392) && fixture.World.Reads == reads,
            "Viewport resizing immediately repositions a quarter preset without another target read.");
        ModApi.Preferences.Update(settings.With(x: settings.X + 10, y: settings.Y - 20, scale: 2f));
        fixture.Hud.Update(0f);
        check(window.Position == new Vector2i(-990, 404),
            "Fine offsets and HUD scaling preserve the quarter position's center alignment.");
        fixture.Ui.xui = new XUi();
        ModApi.Preferences.Update(settings);
        fixture.Hud.Update(0f);
        check(window.Position == new Vector2i(-660, 302), "Replacing the UI releases the old viewport and uses the new one.");
        window.UiTransform.Parent = new Transform { localScale = new Vector3(0.75f, 0.75f, 1f) };
        fixture.Hud.Update(0f);
        check(window.Position == new Vector2i(-820, 392),
            "Quarter placement measures viewport dimensions in native window units, including the game's UI scale.");
        string directory = Path.Combine(Path.GetTempPath(), "waila-position-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(directory, "Settings.xml");
            SettingsStore store = new SettingsStore(path, definition.Defaults);
            store.Update(settings);
            check(store.Save() && new SettingsStore(path, definition.Defaults).Current.Anchor == settings.Anchor,
                "Quarter presets persist through the settings store.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }
}
