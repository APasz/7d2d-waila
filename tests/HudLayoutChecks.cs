using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class HudLayoutChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        (HudElementOrder Order, HudElement[] Elements)[] orders =
        {
            (HudElementOrder.NameHealthBar, new[] { HudElement.Name, HudElement.Health, HudElement.Bar }),
            (HudElementOrder.NameBarHealth, new[] { HudElement.Name, HudElement.Bar, HudElement.Health }),
            (HudElementOrder.HealthNameBar, new[] { HudElement.Health, HudElement.Name, HudElement.Bar }),
            (HudElementOrder.HealthBarName, new[] { HudElement.Health, HudElement.Bar, HudElement.Name }),
            (HudElementOrder.BarNameHealth, new[] { HudElement.Bar, HudElement.Name, HudElement.Health }),
            (HudElementOrder.BarHealthName, new[] { HudElement.Bar, HudElement.Health, HudElement.Name })
        };
        int[] heights = { 0, 35, 29, 59, 10, 40, 34, 64 };
        using HudFixture fixture = new HudFixture(definition);
        (HudElement Element, XUiView View, int Mask)[] views =
        {
            (HudElement.Name, fixture.Name, 1), (HudElement.Health, fixture.Health, 2), (HudElement.Bar, fixture.Bar, 4)
        };
        foreach ((HudElementOrder order, HudElement[] elements) in orders)
            foreach (bool hasName in new[] { true, false })
                foreach (bool hasHealth in new[] { true, false })
                {
                    fixture.Block.Name = hasName ? "Stone" : "";
                    fixture.Block.Maximum = hasHealth ? 100 : 0;
                    Localization.SelectLanguage("layout-test");
                    for (int mask = 0; mask < heights.Length; mask++)
                    {
                        HudSettings settings = definition.Defaults.With(elementOrder: order, showTargetName: (mask & 1) != 0,
                            showHealthNumbers: (mask & 2) != 0, showHealthBar: (mask & 4) != 0);
                        ModApi.Preferences!.Update(settings);
                        fixture.Poll();
                        int visibleMask = mask & (hasName ? 7 : 6) & (hasHealth ? 7 : 1);
                        check(views.All(entry => entry.View.IsVisible == ((visibleMask & entry.Mask) != 0)) &&
                            fixture.Content.IsVisible == (visibleMask != 0),
                            "Hidden settings, missing names and unavailable HP omit their elements and hide an empty HUD.");
                        check(fixture.Hud.ContentHeight == heights[visibleMask] && fixture.Content.Size.y == heights[visibleMask] &&
                            fixture.Background.Size == new Vector2i(360, heights[visibleMask]),
                            "The content and background shrink to the visible elements, including a ten-unit bar-only HUD.");
                        (HudElement Element, XUiView View, int Mask)[] visible = views.Where(entry => entry.View.IsVisible)
                            .OrderByDescending(entry => entry.View.Position.y).ToArray();
                        check(visible.Select(entry => entry.Element).SequenceEqual(elements.Where(element =>
                            views.Single(entry => entry.Element == element).View.IsVisible)),
                            "All six element orders survive omission of any combination of hidden or unavailable elements.");
                        if (visible.Length == 0)
                            continue;
                        check(visible[0].View.Position.y == -4 &&
                            -visible.Last().View.Position.y + visible.Last().View.Size.y + 3 == fixture.Background.Size.y &&
                            visible.Zip(visible.Skip(1), (first, second) =>
                                first.View.Position.y - first.View.Size.y - second.View.Position.y == 2).All(gap => gap),
                            "Visible rows retain compact padding and spacing without blank slots or overlapping.");
                    }
                }

        fixture.Block.Name = "Stone";
        fixture.Block.Maximum = 100;
        ModApi.Preferences!.Update(definition.Defaults);
        foreach (string blank in new[] { " ", "\t" })
        {
            fixture.Block.Name = blank;
            Localization.SelectLanguage("layout-test");
            fixture.Poll();
            check(!fixture.Name.IsVisible && fixture.Background.Size.y == 34,
                "Whitespace-only names do not leave an empty name row in the HUD background.");
        }
        fixture.Block.Name = "Stone";
        Localization.SelectLanguage("layout-test");
        ModApi.Preferences!.Update(definition.Defaults.With(showTargetName: false, showHealthNumbers: false));
        fixture.Poll();
        int positionWrites = views.Sum(entry => entry.View.PositionWrites);
        int backgroundWrites = fixture.Background.SizeWrites;
        fixture.World.SetBlock(fixture.Position, new BlockValue(fixture.Block, 25));
        fixture.Poll();
        check(fixture.Fill.Fill == 0.75f && positionWrites == views.Sum(entry => entry.View.PositionWrites) &&
            fixture.Background.SizeWrites == backgroundWrites,
            "Damage refreshes the bar without rewriting unchanged layout geometry.");
        fixture.Hud.OnClose();
        fixture.Hud.OnOpen();
        fixture.Hud.Update(0f);
        check(!fixture.Name.IsVisible && !fixture.Health.IsVisible && fixture.Bar.IsVisible && fixture.Background.Size.y == 10,
            "Reopening native UI children restores the compact bar-only layout.");
        CheckAnchors(definition, fixture, check);
        CheckPreferences(definition, check);
    }

    private static void CheckAnchors(HudDefinition definition, HudFixture fixture, Action<bool, string> check)
    {
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
            foreach (float scale in new[] { 0.5f, 1f, 2f })
            {
                HudSettings settings = definition.PlaceAt(definition.Defaults, anchor).With(scale: scale,
                    showTargetName: false, showHealthNumbers: false);
                ModApi.Preferences!.Update(settings);
                fixture.Hud.Update(0f);
                (int fullX, int fullY) = definition.Position(settings, 1920, 1080);
                Vector2i actual = fixture.Hud.ViewComponent.Position;
                float alignment = HudDefinition.VerticalAlignment(anchor);
                check(actual.x == fullX && Math.Abs(actual.y - fullY + (64 - 10) * scale * alignment) <= 0.5f,
                    "Shrinking preserves every preset's top, center or bottom alignment at all supported scales.");
                ModApi.Preferences.Update(settings.With(showTargetName: true, showHealthNumbers: true));
                fixture.Hud.Update(0f);
                check(fixture.Hud.ViewComponent.Position == new Vector2i(fullX, fullY) && fixture.Background.Size.y == 64,
                    "Showing the omitted elements restores full size and the original anchor position immediately.");
            }
    }

    private static void CheckPreferences(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings settings = definition.Defaults.With(showTargetName: false, elementOrder: HudElementOrder.BarNameHealth);
        XElement old = settings.ToXml();
        old.Attribute("show_target_name")!.Remove();
        old.Attribute("element_order")!.Remove();
        HudSettings migrated = HudSettings.Read(old, settings.Anchor, settings.X, settings.Y);
        check(migrated.ShowTargetName && migrated.ElementOrder == HudElementOrder.NameHealthBar &&
            migrated.X == settings.X && migrated.Y == settings.Y,
            "Existing preferences keep their offsets and inherit the original name/HP/bar ordering with the name shown.");
        check(settings.Adjust(HudSetting.TargetName, Adjustment.Increase, definition).ShowTargetName &&
            settings.Adjust(HudSetting.ElementOrder, Adjustment.Increase, definition).ElementOrder == HudElementOrder.BarHealthName &&
            definition.Defaults.Adjust(HudSetting.ElementOrder, Adjustment.Decrease, definition).ElementOrder == HudElementOrder.BarHealthName,
            "Name visibility toggles and the order selector cycles in either direction.");
        string directory = Path.Combine(Path.GetTempPath(), "waila-layout-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(directory, "Settings.xml");
            SettingsStore store = new SettingsStore(path, definition.Defaults);
            store.Update(settings);
            check(store.Save() && XNode.DeepEquals(new SettingsStore(path, definition.Defaults).Current.ToXml(), settings.ToXml()),
                "The new name visibility and ordering choices persist alongside all existing preferences.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }
}
