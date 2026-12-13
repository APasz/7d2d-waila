using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using UnityEngine;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class EffectBehaviorChecks
{
    private static readonly (float X, float Y)?[] screenPositions =
    {
        null,
        (0.25f, 0.25f), (0.5f, 0.25f), (0.75f, 0.25f),
        (0.25f, 0.5f), (0.75f, 0.5f),
        (0.25f, 0.75f), (0.5f, 0.75f), (0.75f, 0.75f)
    };

    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        CheckSettings(definition, check);
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
            foreach (float scale in new[] { 0.5f, 1f, 2f })
                foreach (int count in new[] { 1, 7, 16 })
                {
                    HudSettings settings = definition.PlaceAt(definition.Defaults, anchor).With(scale: scale);
                    EffectLayout layout = new EffectLayout(definition.Width, definition.Height, 58, 58, count, anchor, settings.Effects);
                    bool bottom = HudDefinition.VerticalPosition(anchor) > 0.5f;
                    check(bottom ? layout.Y - layout.Height >= 0 : layout.Y <= -definition.Height,
                        "Automatic effects grow away from the HUD and inward at every top, middle and bottom preset.");
                    (int x, int y) = definition.Position(settings, 1920, 1080);
                    float left = -1920 * HudDefinition.HorizontalAlignment(anchor);
                    float top = 1080 * (1 - HudDefinition.VerticalAlignment(anchor));
                    layout = layout.Fit((left - x) / scale + 8, (top - y) / scale - 8,
                        (left + 1920 - x) / scale - 8, (top - 1080 - y) / scale + 8);
                    CheckTiles(layout, count, check);
                }

        foreach (EffectPlacement placement in Enum.GetValues(typeof(EffectPlacement)))
            if (placement != EffectPlacement.Native)
                foreach (EffectFlow flow in Enum.GetValues(typeof(EffectFlow)))
                    foreach (EffectAlignment alignment in Enum.GetValues(typeof(EffectAlignment)))
                        foreach (int perLine in new[] { 0, 1, 4, 16 })
                        {
                            EffectSettings settings = new EffectSettings(true, placement, alignment, flow, perLine, 12, 6);
                            EffectLayout layout = new EffectLayout(360, 64, 58, 58, 16, HudAnchor.BottomRight, settings).Fit(-100, 100, 100, -100);
                            check(layout.X >= -100.001f && layout.Y <= 100.001f && layout.X + layout.Width <= 100.001f &&
                                layout.Y - layout.Height >= -100.001f && layout.Scale > 0,
                                "Every placement, alignment, direction and wrapping choice fits the available viewport.");
                            CheckTiles(layout, 16, check);
                        }
        CheckRuntime(definition, check);
        CheckViewportReplacement(definition, check);
        CheckLingerVisibility(definition, check);
        CheckHotkeyVisibility(definition, check);
        CheckFailedLayoutVisibility(definition, check);
        CheckRestoreFailure(definition, check, effects => effects.OnClose());
        CheckRestoreFailure(definition, check, effects => effects.Cleanup());
        CheckRestoreFailure(definition, check, effects =>
        {
            effects.ViewComponent.UiTransform.Parent!.localScale = new Vector3(0, 0, 0);
            effects.Update(0f);
        });
        EffectLayout nearBottom = new EffectLayout(360, 64, 58, 58, 7, HudAnchor.Top, definition.Defaults.Effects)
            .Fit(-500, 900, 500, -80);
        check(nearBottom.Y - nearBottom.Height >= 0, "Automatic placement flips above a top-anchored HUD moved near the bottom of the screen.");
        EffectLayout nearTop = new EffectLayout(360, 64, 58, 58, 7, HudAnchor.Bottom, definition.Defaults.Effects)
            .Fit(-500, 20, 500, -900);
        check(nearTop.Y <= -64, "Automatic placement flips below a bottom-anchored HUD moved near the top of the screen.");
    }

    private static void CheckTiles(EffectLayout layout, int count, Action<bool, string> check)
    {
        float cell = 58 * layout.Scale;
        bool valid = true;
        for (int index = 0; index < count; index++)
        {
            (float x, float y) = layout.Position(index);
            valid &= x >= layout.X - 0.001f && x + cell <= layout.X + layout.Width + 0.001f &&
                y <= layout.Y + 0.001f && y - cell >= layout.Y - layout.Height - 0.001f;
            for (int previous = 0; previous < index; previous++)
            {
                (float otherX, float otherY) = layout.Position(previous);
                valid &= Math.Abs(x - otherX) >= cell - 0.001f || Math.Abs(y - otherY) >= cell - 0.001f;
            }
        }
        check(valid, "Every effect tile stays inside the group and retains space for its native values/timers without overlapping another tile.");
    }

    private static void CheckSettings(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings changed = definition.Defaults.With(effects: new EffectSettings(false, EffectPlacement.Right, EffectAlignment.End,
            EffectFlow.Up, 4, 24, 6));
        XElement xml = changed.ToXml();
        HudSettings roundTrip = HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y);
        check(roundTrip.Effects.Equals(changed.Effects) && ReferenceEquals(changed, changed.With(effects: changed.Effects)),
            "Effect preferences round-trip and unchanged edits reuse the HUD settings snapshot.");
        foreach (string name in new[] { "show_effects", "effects_placement", "effects_alignment", "effects_flow", "effects_per_line", "effects_gap", "effects_spacing" })
            xml.Attribute(name)!.Remove();
        HudSettings migrated = HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y, defaults: changed);
        check(migrated.Effects.Equals(changed.Effects), "Old saved settings inherit every new effect preference from configured HUD defaults.");
        xml.SetAttributeValue("effects_flow", EffectFlow.Right);
        check(HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y, defaults: changed).Effects.Flow == EffectFlow.Right,
            "An explicit effect preference overrides its migration default.");
        foreach (HudSetting setting in SettingsUi.Rows.Where(row => row.Page == SettingsPage.Effects).Select(row => row.Id))
        {
            check(!string.IsNullOrEmpty(changed.DisplayValue(setting)), "Every effect control has a readable value.");
            HudSettings adjusted = definition.Defaults.Adjust(setting, Adjustment.Increase, definition);
            check(!adjusted.Effects.Equals(definition.Defaults.Effects), "Every effect control updates its own preference.");
        }
        foreach ((string name, string value) in new[]
        {
            ("show_effects", "yes"), ("effects_placement", "0"), ("effects_placement", "above"),
            ("effects_alignment", "Left"), ("effects_flow", "Left, Right"), ("effects_per_line", "17"),
            ("effects_per_line", "1.5"), ("effects_gap", "-1"), ("effects_spacing", "NaN")
        })
        {
            XElement invalid = changed.ToXml();
            invalid.SetAttributeValue(name, value);
            bool rejected = false;
            try { HudSettings.Read(invalid, changed.Anchor, changed.X, changed.Y); }
            catch (FormatException) { rejected = true; }
            check(rejected, "Invalid effect settings fail validation instead of silently changing the layout.");
        }
    }

    private static void CheckRuntime(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        fixture.Focus(new EntityPlayer { EntityName = "Target" });
        fixture.Poll();
        TargetEffects effects = CreateEffects(fixture, out XUiV_Grid grid, out XUiController controls);
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
            foreach (float scale in new[] { 0.5f, 1f, 2f })
                foreach ((float X, float Y)? point in screenPositions)
                {
                    HudSettings settings = definition.PlaceAt(definition.Defaults, anchor).With(scale: scale);
                    if (point.HasValue)
                    {
                        (int presetX, int presetY) = definition.Position(settings, 1920, 1080);
                        int targetX = (int)Math.Round(1920 * (point.Value.X - HudDefinition.HorizontalAlignment(anchor)) - definition.Width * scale / 2);
                        int targetY = (int)Math.Round(1080 * (HudDefinition.VerticalAlignment(anchor) - point.Value.Y) + definition.Height * scale / 2);
                        settings = settings.With(x: settings.X + targetX - presetX, y: settings.Y + targetY - presetY);
                    }
                    ModApi.Preferences!.Update(settings);
                    fixture.Poll();
                    (int x, int y) = definition.Position(settings, 1920, 1080);
                    fixture.Content.UiTransform.localPosition = new Vector3(x + 1920 * (HudDefinition.HorizontalAlignment(anchor) - 0.5f),
                        y + 1080 * (0.5f - HudDefinition.VerticalAlignment(anchor)), 0);
                    if (point.HasValue)
                    {
                        Vector3 center = fixture.Content.UiTransform.TransformPoint(new Vector3(definition.Width / 2f, -definition.Height / 2f, 0));
                        check(Math.Abs(center.x - 1920 * (point.Value.X - 0.5f)) <= 0.5f &&
                            Math.Abs(center.y - 1080 * (0.5f - point.Value.Y)) <= 0.5f,
                            "Manual offsets place the HUD center at each quarter-screen point for every anchor and scale.");
                    }
                    grid.Grid.enabled = true;
                    effects.Update(0f);
                    bool inside = !grid.Grid.enabled && effects.ViewComponent.IsVisible && ModApi.Failures.Count == 0;
                    for (int index = 0; index < 7; index++)
                    {
                        Transform tile = controls.Children[index].ViewComponent.UiTransform;
                        Vector3 top = tile.position;
                        Vector3 bottom = tile.TransformPoint(new Vector3(58, -58, 0));
                        inside &= top.x >= -960 && top.y <= 540 && bottom.x <= 960 && bottom.y >= -540 &&
                            Math.Abs(tile.lossyScale.x - scale) < 0.001f;
                    }
                    check(inside, "Native effect controls follow every HUD anchor, scale and quarter-screen offset despite their original offset, rotation and parent scale.");
                }
        fixture.Focus(new BlockValue(fixture.Block));
        fixture.Poll();
        effects.Update(0f);
        check(!effects.ViewComponent.IsVisible, "Docked entity effects disappear while Waila targets a block.");
        ModApi.Preferences!.Update(definition.Defaults.With(enabled: false));
        effects.Update(0f);
        check(effects.ViewComponent.IsVisible && grid.Grid.enabled && effects.ViewComponent.UiTransform.localPosition == new Vector3(0, 0, 0) &&
            effects.ViewComponent.UiTransform.localScale == new Vector3(1, 1, 1) && grid.Grid.Repositions == 1,
            "Disabling Waila restores the original native transform and grid layout immediately.");
        fixture.Focus(new EntityPlayer { EntityName = "Target" });
        ModApi.Preferences.Update(definition.Defaults);
        fixture.Poll();
        effects.Update(0f);
        check(!grid.Grid.enabled && effects.ViewComponent.IsVisible, "Re-enabling Waila docks the existing native controls again.");
        controls.Children[1].ViewComponent.IsVisible = false;
        effects.Update(0f);
        Vector3 first = controls.Children[0].ViewComponent.UiTransform.position;
        Vector3 third = controls.Children[2].ViewComponent.UiTransform.position;
        check(Math.Abs(third.x - first.x - 60) < 0.001f, "Hidden native effects leave no holes in the docked group.");
        fixture.Content.UiTransform.localPosition = new Vector3(0, 0, 0);
        foreach ((bool showName, bool showNumbers, bool showBar, int height) in new[]
        {
            (false, false, true, 10), (true, false, false, 35), (false, false, false, 0), (true, true, true, 64)
        })
        {
            ModApi.Preferences.Update(definition.Defaults.With(showTargetName: showName, showHealthNumbers: showNumbers, showHealthBar: showBar));
            fixture.Hud.Update(0f);
            effects.Update(0f);
            Vector3 top = fixture.Content.UiTransform.InverseTransformPoint(controls.Children[0].ViewComponent.UiTransform.position);
            check(Math.Abs(top.y + height + definition.Defaults.Effects.Gap) < 0.001f &&
                effects.ViewComponent.IsVisible && ModApi.Failures.Count == 0,
                "Effects dock against the compact HUD height and remain available when every HUD element is disabled.");
        }
        ModApi.Preferences!.Update(definition.PlaceAt(definition.Defaults, HudAnchor.QuarterTopQuarterLeft));
        fixture.Poll();
        for (int index = 0; index < 200; index++)
            effects.Update(0f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
            effects.Update(0f);
        check(GC.GetAllocatedBytesForCurrentThread() == before, "Unchanged docked effects allocate no managed objects in the headless model.");
        ModApi.Preferences.Update(definition.Defaults.With(effects: new EffectSettings(false, EffectPlacement.Automatic, EffectAlignment.Automatic,
            EffectFlow.Automatic, 0, 8, 2)));
        effects.Update(0f);
        check(!effects.ViewComponent.IsVisible && grid.Grid.enabled, "The effect visibility switch hides the whole group and releases the custom grid layout.");
        ModApi.Preferences.Update(definition.Defaults.With(effects: new EffectSettings(true, EffectPlacement.Native, EffectAlignment.Automatic,
            EffectFlow.Automatic, 0, 8, 2)));
        effects.Update(0f);
        check(effects.ViewComponent.IsVisible && grid.Grid.enabled && effects.ViewComponent.UiTransform.localPosition == new Vector3(0, 0, 0),
            "Native placement restores the original group while Waila's name and HP HUD stays enabled.");
        ModApi.Preferences.Update(definition.Defaults);
        effects.Update(0f);
        effects.OnClose();
        check(grid.Grid.enabled && effects.ViewComponent.UiTransform.localPosition == new Vector3(0, 0, 0),
            "Closing the effect controller restores its native transform and grid.");
        effects.OnOpen();
        effects.Update(0f);
        check(!grid.Grid.enabled && effects.ViewComponent.IsVisible, "Reopening resumes docking existing effect controls.");
        effects.ViewComponent.UiTransform.Parent!.localScale = new Vector3(0, 0, 0);
        effects.Update(0f);
        check(grid.Grid.enabled && effects.ViewComponent.IsVisible && ModApi.Failures.Count == 1,
            "A positioning failure restores the native layout and logs a single failure.");
        effects.Update(0f);
        check(ModApi.Failures.Count == 1, "A failed effect controller does not retry or repeat errors every frame.");
        effects.Cleanup();
    }

    private static void CheckRestoreFailure(HudDefinition definition, Action<bool, string> check, Action<TargetEffects> stop)
    {
        using HudFixture fixture = new HudFixture(definition);
        fixture.Focus(new EntityPlayer());
        fixture.Poll();
        TargetEffects effects = CreateEffects(fixture, out XUiV_Grid grid, out _);
        effects.Update(0f);
        grid.Grid.RepositionFailure = new InvalidOperationException("Native grid callback failed");
        stop(effects);
        check(grid.Grid.enabled && effects.ViewComponent.UiTransform.localPosition == new Vector3(0, 0, 0) && ModApi.Failures.Count == 1,
            "A native grid callback failure cannot interrupt effect restoration, closing or cleanup; the grid and transform are released and the error is logged.");
        int repositions = grid.Grid.Repositions;
        effects.Update(0f);
        effects.Cleanup();
        check(grid.Grid.Repositions == repositions && ModApi.Failures.Count == 1,
            "Failed effect restoration does not retry a broken callback or repeat its error during later updates and cleanup.");
    }

    private static void CheckViewportReplacement(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        fixture.Focus(new EntityPlayer());
        fixture.Poll();
        TargetEffects effects = CreateEffects(fixture, out XUiV_Grid grid, out XUiController controls);
        try
        {
            effects.Update(0f);
            fixture.Ui.xui = new XUi(nestedAnchors: true);
            fixture.Ui.xui.SetViewport(320, 240);
            CheckBounds(320, 240);
            LocalPlayerUI replacement = new LocalPlayerUI { entityPlayer = fixture.Player, xui = new XUi(nestedAnchors: true) };
            replacement.xui.SetViewport(480, 320);
            fixture.Hud.WindowGroup.playerUI = replacement;
            fixture.Hud.Update(0f);
            CheckBounds(480, 320);
            replacement.xui.ReplaceAnchor(UIAnchor.Side.TopLeft);
            replacement.xui.ReplaceAnchor(UIAnchor.Side.BottomRight);
            replacement.xui.SetViewport(400, 280);
            CheckBounds(400, 280);
            effects.OnClose();
            effects.OnOpen();
            CheckBounds(400, 280);
            WeakReference previousUi = HideAndReplaceViewport(fixture, effects);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            check(!previousUi.IsAlive, "Hidden effects release a replaced XUi context without waiting for another entity target.");
        }
        finally { effects.Cleanup(); }

        void CheckBounds(int width, int height)
        {
            effects.Update(0f);
            bool inside = effects.ViewComponent.IsVisible && !grid.Grid.enabled && ModApi.Failures.Count == 0;
            foreach (XUiController entry in controls.Children.Where(entry => entry.ViewComponent.IsVisible))
            {
                Transform tile = entry.ViewComponent.UiTransform;
                Vector3 top = tile.position;
                Vector3 bottom = tile.TransformPoint(new Vector3(58, -58, 0));
                inside &= top.x >= -width / 2f + 7.999f && top.y <= height / 2f - 7.999f &&
                    bottom.x <= width / 2f - 7.999f && bottom.y >= -height / 2f + 7.999f;
            }
            check(inside, "Effects follow replaced player UIs, XUi contexts and destroyed/rebuilt anchors, including after reopening.");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference HideAndReplaceViewport(HudFixture fixture, TargetEffects effects)
    {
        LocalPlayerUI playerUi = fixture.Hud.WindowGroup.playerUI!;
        XUi previous = new XUi();
        playerUi.xui = previous;
        effects.Update(0f);
        fixture.Player.HitInfo!.bHitValid = false;
        fixture.Poll();
        playerUi.xui = new XUi();
        effects.Update(0f);
        return new WeakReference(previous);
    }

    private static void CheckLingerVisibility(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        fixture.Focus(new EntityPlayer());
        fixture.Poll();
        TargetEffects effects = CreateEffects(fixture, out _, out _);
        try
        {
            effects.Update(0f);
            fixture.Player.HitInfo!.bHitValid = false;
            fixture.Poll();
            effects.Update(0f);
            check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget && !effects.ViewComponent.IsVisible,
                "A lingering HP panel hides native effect icons that may already belong to a different native target.");
            fixture.Player.HitInfo.bHitValid = true;
            fixture.Poll();
            effects.Update(0f);
            check(fixture.Hud.HasFocusedEntityTarget && effects.ViewComponent.IsVisible,
                "Reacquiring an entity restores docked effects even when its name and health are unchanged.");
        }
        finally { effects.Cleanup(); }
    }

    private static void CheckHotkeyVisibility(HudDefinition definition, Action<bool, string> check)
    {
        HudDefinition bound = new HudDefinition(definition.Defaults.With(binding: new HudBinding(KeyCode.H)));
        using HudFixture fixture = new HudFixture(bound);
        fixture.Focus(new EntityPlayer { EntityName = "Target" });
        fixture.Poll();
        TargetEffects effects = CreateEffects(fixture, out XUiV_Grid grid, out _);
        try
        {
            foreach (bool nativeBar in new[] { false, true })
                foreach (bool keepEffects in new[] { false, true })
                    foreach (EffectPlacement placement in new[] { EffectPlacement.Automatic, EffectPlacement.Native })
                    {
                        HudSettings settings = bound.Defaults.With(showNativeBarWhenHidden: nativeBar, keepEffectsWhenHidden: keepEffects,
                            effects: new EffectSettings(true, placement, EffectAlignment.Automatic, EffectFlow.Automatic, 0, 8, 2));
                        ModApi.Preferences!.Update(settings);
                        fixture.Hud.Update(0f);
                        effects.Update(0f);
                        Input.HeldKeys.Add(KeyCode.H);
                        fixture.Hud.Update(0f);
                        effects.Update(0f);
                        check(!fixture.Content.IsVisible && effects.ViewComponent.IsVisible == keepEffects && grid.Grid.enabled &&
                            fixture.Hud.ReplacesNativeBar(false) == !nativeBar && effects.ViewComponent.UiTransform.localPosition == new Vector3(0, 0, 0),
                            "Each hidden-state bar/effect combination restores native effect geometry and honors independent visibility, including Native placement.");
                        ModApi.Preferences.Update(settings.With(effects: new EffectSettings(false, placement,
                            EffectAlignment.Automatic, EffectFlow.Automatic, 0, 8, 2)));
                        effects.Update(0f);
                        check(!effects.ViewComponent.IsVisible, "Keep native effects cannot override the Effects master switch.");
                        ModApi.Preferences.Update(settings.With(enabled: false));
                        fixture.Hud.Update(0f);
                        effects.Update(0f);
                        check(effects.ViewComponent.IsVisible && grid.Grid.enabled && !fixture.Hud.ReplacesNativeBar(false),
                            "Enabled off always restores native target effects and bar, regardless of hidden-state settings.");
                        ModApi.Preferences.Update(settings);
                        Input.HeldKeys.Clear();
                        fixture.Hud.Update(0f);
                        Input.HeldKeys.Add(KeyCode.H);
                        fixture.Hud.Update(0f);
                        Input.HeldKeys.Clear();
                        fixture.Hud.Update(0f);
                        effects.Update(0f);
                        check(fixture.Content.IsVisible && effects.ViewComponent.IsVisible && grid.Grid.enabled == (placement == EffectPlacement.Native),
                            "Showing Waila again resumes the configured effect placement immediately.");
                    }
        }
        finally
        {
            Input.HeldKeys.Clear();
            effects.Cleanup();
        }
    }

    private static void CheckFailedLayoutVisibility(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings settings = definition.Defaults.With(binding: new HudBinding(KeyCode.H));
        using HudFixture fixture = new HudFixture(new HudDefinition(settings));
        fixture.Focus(new EntityPlayer { EntityName = "Target" });
        fixture.Poll();
        TargetEffects effects = CreateEffects(fixture, out XUiV_Grid grid, out _);
        try
        {
            effects.Update(0f);
            effects.ViewComponent.UiTransform.Parent!.localScale = default;
            effects.Update(0f);
            check(ModApi.Failures.Count == 1 && grid.Grid.enabled && effects.ViewComponent.IsVisible,
                "A layout failure still falls back to visible native effects.");
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            effects.Update(0f);
            check(!effects.ViewComponent.IsVisible, "Hotkey hiding still hides effects after custom docking has failed.");
            ModApi.Preferences!.Update(settings.With(keepEffectsWhenHidden: true));
            effects.Update(0f);
            check(effects.ViewComponent.IsVisible, "The hidden-state Native choice also works after a docking failure.");
            ModApi.Preferences.Update(settings.With(effects: new EffectSettings(false, EffectPlacement.Automatic,
                EffectAlignment.Automatic, EffectFlow.Automatic, 0, 8, 2), keepEffectsWhenHidden: true));
            effects.Update(0f);
            check(!effects.ViewComponent.IsVisible, "Disabling effects remains effective after docking has failed.");
            ModApi.Preferences.Update(settings.With(enabled: false));
            effects.Update(0f);
            check(effects.ViewComponent.IsVisible && ModApi.Failures.Count == 1,
                "Disabling Waila restores native effects after a failure without repeated errors.");
        }
        finally
        {
            Input.HeldKeys.Clear();
            effects.Cleanup();
        }
    }

    private static TargetEffects CreateEffects(HudFixture fixture, out XUiV_Grid grid, out XUiController controls)
    {
        TargetEffects effects = new TargetEffects { WindowGroup = fixture.Hud.WindowGroup, ViewComponent = new XUiView() };
        effects.ViewComponent.UiTransform.Parent = new Transform { localPosition = new Vector3(350, -100, 0), localScale = new Vector3(0.75f, 0.75f, 1) };
        XUiController branch = new XUiController { ViewComponent = new XUiView() };
        effects.AddController("nativeBranch", branch);
        branch.ViewComponent.UiTransform.localPosition = new Vector3(22, -35, 0);
        branch.ViewComponent.UiTransform.localRotation = Quaternion.Euler(0, 0, 180);
        grid = new XUiV_Grid();
        controls = new XUiController { ViewComponent = grid };
        branch.AddController("TargetBuffs", controls);
        grid.UiTransform.localRotation = Quaternion.Euler(0, 0, 180);
        for (int index = 0; index < 16; index++)
            controls.AddView("slot" + index, new XUiView { IsVisible = index < 7 });
        effects.Init();
        effects.OnOpen();
        for (int index = 0; index < controls.Children.Count; index++)
            controls.Children[index].ViewComponent.IsVisible = index < 7;
        return effects;
    }
}
