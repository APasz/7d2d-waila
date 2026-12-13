using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Waila;

internal static class SettingsBehaviorChecks
{
    private const int PrimaryClick = -1;
    private const int SecondaryClick = -2;
    public static void Run(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings defaults = definition.Defaults;
        CheckPageResets(definition, check);
        check(SettingsUi.Settings.OrderBy(id => id).SequenceEqual(Enum.GetValues(typeof(HudSetting)).Cast<HudSetting>().OrderBy(id => id)),
            "The settings UI exposes every option exactly once.");
        HudSettings changed = defaults.With(enabled: false, showHealthBar: false, showHealthNumbers: false,
            includeTerrain: false, maxDistance: 12.5f, updateInterval: 0.25f, anchor: HudAnchor.BottomRight,
            x: -450, y: 150, scale: 1.5f, showBlocks: false, showEntities: false, showCreatures: false,
            showPlayers: false, showVehicles: false, showDrones: false, showTurrets: false);
        check(defaults.Enabled && !changed.Enabled && changed.Scale == 1.5f, "Settings changes leave the previous snapshot intact.");
        check(XNode.DeepEquals(changed.ToXml(), HudSettings.Read(changed.ToXml(), changed.Anchor, changed.X, changed.Y).ToXml()),
            "All settings survive an XML round trip.");
        XElement legacySettings = changed.ToXml();
        foreach (XAttribute attribute in legacySettings.Attributes().Where(attribute => attribute.Name.LocalName.StartsWith("show_", StringComparison.Ordinal) &&
            attribute.Name != "show_health_numbers" && attribute.Name != "show_health_bar").ToArray())
            attribute.Remove();
        HudSettings migrated = HudSettings.Read(legacySettings, changed.Anchor, changed.X, changed.Y);
        check(migrated.EntitiesEnabled && migrated.ShowBlocks && migrated.ShowCreatures && migrated.ShowPlayers &&
            migrated.ShowVehicles && migrated.ShowDrones && migrated.ShowTurrets && migrated.Scale == changed.Scale && !migrated.ShowHealthBar,
            "Old preferences enable the new target groups while retaining existing choices.");
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, 0.49f, 2.01f })
        {
            bool rejected = false;
            try { defaults.With(scale: invalid); }
            catch (FormatException) { rejected = true; }
            check(rejected, "Invalid HUD scales are rejected.");
        }
        check(defaults.With(maxDistance: HudSettings.DistanceRange.Maximum).Adjust(HudSetting.Distance, Adjustment.Increase, definition).MaxDistance == HudSettings.DistanceRange.Maximum,
            "Controls stop at their upper limit.");
        check(defaults.With(updateInterval: HudSettings.IntervalRange.Minimum).Adjust(HudSetting.Interval, Adjustment.Decrease, definition).UpdateInterval == HudSettings.IntervalRange.Minimum,
            "Controls stop at their lower limit.");
        check(defaults.Adjust(HudSetting.HealthNumbers, Adjustment.Increase, definition).ShowHealthNumbers == !defaults.ShowHealthNumbers,
            "Boolean controls toggle a real boolean value.");
        HudSettings maximumRange = defaults.With(maxDistance: HudSettings.DistanceRange.Maximum);
        check(ReferenceEquals(maximumRange, maximumRange.Adjust(HudSetting.Distance, Adjustment.Increase, definition)) &&
            ReferenceEquals(defaults, defaults.With()), "Unchanged edits reuse their settings snapshot.");
        HudSettings placement = defaults;
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
        {
            placement = definition.PlaceAt(defaults, anchor);
            check(placement.Anchor == anchor && !string.IsNullOrWhiteSpace(placement.DisplayValue(HudSetting.Anchor)),
                "Each anchor has a valid preset and a readable name.");
        }
        check(definition.PlaceAt(defaults, HudAnchor.BottomRight).Adjust(HudSetting.Anchor, Adjustment.Increase, definition).Anchor == HudAnchor.TopLeft,
            "Anchor controls wrap at the end of the list.");
        (int x, int y) = definition.Position(defaults.With(scale: 2f));
        check(x == defaults.X - definition.Width / 2 && y == defaults.Y, "Scaling a top-center HUD preserves its center alignment.");

        string directory = Path.Combine(Path.GetTempPath(), "waila-settings-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "preferences", "Settings.xml");
            SettingsStore preferences = new SettingsStore(path, defaults);
            check(ReferenceEquals(preferences.Current, defaults) && !preferences.Dirty && !File.Exists(path),
                "A first run uses built-in without writing a file.");
            preferences.Update(defaults.With());
            check(!preferences.Dirty && preferences.Save() && !File.Exists(path), "An unchanged edit does not schedule a settings write.");
            preferences.Update(changed);
            check(preferences.Save() && File.Exists(path) && !File.Exists(path + ".tmp") && !preferences.Dirty,
                "Saving creates the settings directory and completes the temporary-file replacement.");
            check(XNode.DeepEquals(new SettingsStore(path, defaults).Current.ToXml(), changed.ToXml()),
                "Preferences reload independently of the current built-in defaults.");
            legacySettings.Save(path);
            SettingsStore legacyStore = new SettingsStore(path, defaults);
            check(legacyStore.Error == null && legacyStore.Current.EntitiesEnabled && !legacyStore.Current.ShowHealthBar && !legacyStore.Dirty,
                "Loading old preferences needs no reset, recovery copy or unsolicited write.");
            HudSettings targetDefaults = defaults.With(showBlocks: false, showEntities: false, showCreatures: false,
                showPlayers: false, showVehicles: false, showDrones: false, showTurrets: false);
            SettingsStore configuredMigration = new SettingsStore(path, targetDefaults);
            check(!configuredMigration.Current.ShowBlocks && !configuredMigration.Current.ShowEntities &&
                !configuredMigration.Current.ShowCreatures && !configuredMigration.Current.ShowPlayers && !configuredMigration.Current.ShowVehicles &&
                !configuredMigration.Current.ShowDrones && !configuredMigration.Current.ShowTurrets && configuredMigration.Error == null,
                "New target flags missing from old preferences inherit customized built-in defaults.");
            legacySettings.SetAttributeValue("show_drones", true);
            legacySettings.Save(path);
            SettingsStore explicitMigration = new SettingsStore(path, targetDefaults);
            check(explicitMigration.Current.ShowDrones && !explicitMigration.Current.ShowEntities && !explicitMigration.Current.ShowHealthBar,
                "An explicit saved target choice overrides migration defaults while other preferences are retained.");
            legacySettings.Attribute("show_drones")!.Remove();
            preferences.Update(defaults);
            check(preferences.Save() && XNode.DeepEquals(new SettingsStore(path, changed).Current.ToXml(), defaults.ToXml()),
                "A second save atomically replaces existing preferences.");
            string foreignTemporary = path + ".tmp";
            File.WriteAllText(foreignTemporary, "another writer");
            preferences.Update(changed);
            check(preferences.Save() && File.ReadAllText(foreignTemporary) == "another writer",
                "Saving never overwrites or removes another writer's temporary file.");
            File.Delete(foreignTemporary);

            File.WriteAllText(path, "invalid XML");
            SettingsStore invalid = new SettingsStore(path, defaults);
            check(invalid.Error != null && ReferenceEquals(invalid.Current, defaults) && File.ReadAllText(path) == "invalid XML",
                "Invalid saved settings report an error and preserve the original file.");
            invalid.Update(changed);
            check(invalid.Save() && File.ReadAllText(path + ".invalid") == "invalid XML" && invalid.Error == null,
                "Replacing invalid settings retains a recovery copy.");
            File.WriteAllText(path, "invalid again");
            SettingsStore resetInvalid = new SettingsStore(path, defaults);
            resetInvalid.Update(defaults);
            check(resetInvalid.Dirty && resetInvalid.Save() && resetInvalid.Error == null &&
                XNode.DeepEquals(new SettingsStore(path, changed).Current.ToXml(), defaults.ToXml()) && File.ReadAllText(path + ".invalid") == "invalid XML" &&
                Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "Settings.xml.invalid.*").Any(backup => File.ReadAllText(backup) == "invalid again"),
                "Resetting an invalid file saves the defaults and preserves an earlier recovery copy.");

            string blocked = Path.Combine(directory, "blocked");
            File.WriteAllText(blocked, "keep");
            SettingsStore unwritable = new SettingsStore(Path.Combine(blocked, "Settings.xml"), defaults);
            unwritable.Update(changed);
            check(!unwritable.Save() && unwritable.Dirty && unwritable.Error != null && File.ReadAllText(blocked) == "keep",
                "Save failures retain the active settings, report the problem, and preserve existing data.");
            string occupiedPath = Path.Combine(directory, "occupied.xml");
            Directory.CreateDirectory(occupiedPath);
            SettingsStore failedReplacement = new SettingsStore(occupiedPath, defaults);
            check(failedReplacement.Error != null, "A directory at the settings path reports a load error instead of silently acting like a missing file.");
            failedReplacement.Update(changed);
            check(!failedReplacement.Save() && failedReplacement.Dirty && Directory.Exists(occupiedPath) &&
                !Directory.EnumerateFiles(directory, "*.tmp").Any(), "A failed replacement cleans up its own temporary file and preserves the destination.");
            Directory.Delete(occupiedPath);
            check(failedReplacement.Save() && failedReplacement.Error == null &&
                XNode.DeepEquals(new SettingsStore(occupiedPath, defaults).Current.ToXml(), changed.ToXml()),
                "A failed save can be retried without losing the session preferences.");

            CheckMenu(definition, path, modern: false, UiTheme.VanillaLegacy, check);
            CheckMenu(definition, path, modern: true, UiTheme.VanillaModern, check);
            CheckMenu(definition, path, modern: false, UiTheme.UndeadLegacy, check);
        }
        finally
        {
            ModApi.Definition = null;
            ModApi.Preferences = null;
            ModApi.PreviewOwner = null;
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void CheckMenu(HudDefinition definition, string path, bool modern, UiTheme theme, Action<bool, string> check)
    {
        bool ul = theme == UiTheme.UndeadLegacy;
        XDocument document = XDocument.Parse("<windows><window name='windowToolbelt'/><window name='ingameMenu'><grid name='buttons' cell_width='300' cell_height='70' rows='1'/></window></windows>");
        XElement options = new XElement(ul ? "ulmMenuButton" : "simplebutton", new XAttribute("name", "btnOptions"),
            new XAttribute(ul ? "text" : "caption_key", "xuiMenuOptions"), new XAttribute("font_size", 30));
        document.Descendants("grid").Single().Add(options);
        XElement originalOptions = new XElement(options);
        definition.Inject(document, "Waila.BlockHud, Waila", modern);
        SettingsUi.Inject(document, definition, "Waila.BlockHud, Waila", modern);
        XDocument once = new XDocument(document);
        check(!SettingsUi.Inject(document, definition, "Waila.BlockHud, Waila", modern) && XNode.DeepEquals(once, document),
            "Settings injection is idempotent.");
        XElement injectedButton = document.Descendants().Single(element => HudDefinition.HasName(element, SettingsUi.MenuButtonId));
        check(XNode.DeepEquals(options, originalOptions) && injectedButton.Name == options.Name &&
            (string?)injectedButton.Attribute("caption") == string.Empty && injectedButton.Attribute(ul ? "text" : "caption_key") == null &&
            (string?)injectedButton.Attribute("font_size") == "30",
            "The pause button inherits the native Options control with a literal caption supplied after parsing, preserving the original control.");
        XElement[] frames = document.Descendants("sprite").Where(element => HudDefinition.HasName(element, HudDefinition.FrameId)).ToArray();
        check(frames.Length == 2 && XNode.DeepEquals(frames[0], frames[1]) &&
            frames.All(frame => !frame.Descendants().Any(element => element.Name == "ulmBackground" || element.Name == "boxbg" || element.Name == "headerbg")),
            "The block HUD and preview share the lightweight HUD background without menu chrome.");
        XElement settings = document.Root!.Elements("window").Single(element => HudDefinition.HasName(element, SettingsUi.PanelWindowId));
        check(settings.Descendants("ulmBackground").Any() == ul && settings.Descendants("boxbg").Any() == modern,
            "The settings panel retains its native menu frame independently of the HUD.");
        if (modern)
        {
            XElement title = settings.Elements("label").Single(element => HudDefinition.HasName(element, SettingsUi.TitleId));
            check(settings.Descendants("boxbg").Any(element => (string?)element.Attribute("backcolor") == "16,16,16,244") &&
                !settings.Descendants("headerbg").Any() && (bool?)title.Attribute("upper_case") == true &&
                (string?)title.Attribute("color") == NativeUi.ModernAccentColour,
                "The 3.5 panel uses a dark dialog body and red header rather than the legacy grey menu chrome.");
            check(settings.Descendants("label").Where(element => ((string?)element.Attribute("name"))?
                .StartsWith("wailaLabel", StringComparison.Ordinal) == true).All(element => (string?)element.Attribute("justify") == "left"),
                "Modern option captions align on the left like vanilla Options rows.");
            foreach (string id in new[] { SettingsUi.ResetId, SettingsUi.DoneId })
            {
                XElement button = settings.Elements("simplebutton").Single(element => HudDefinition.HasName(element, id));
                int top = -int.Parse(button.Attribute("pos")!.Value.Split(',')[1], System.Globalization.CultureInfo.InvariantCulture);
                check((string?)button.Attribute("defaultcolor") == "[black]" && (string?)button.Attribute("bordercolor") == "[white]" &&
                    top + XmlConfig.ReadInt(button, "height") < XmlConfig.ReadInt(settings, "height"),
                    "Modern footer buttons use black fills and white outlines and fit inside the shorter panel.");
            }
        }
        check(document.Descendants("button").Where(element => ((string?)element.Attribute("name"))?.StartsWith("waila", StringComparison.Ordinal) == true &&
            (element.Attribute("name")!.Value.EndsWith("Previous", StringComparison.Ordinal) || element.Attribute("name")!.Value.EndsWith("Next", StringComparison.Ordinal)))
            .All(button => (string?)button.Attribute("sprite") == (ul ? "ui_btn_30x30_next_n" : modern ? "ui3_symbol_arrow" : "ui_game_symbol_arrow_menu")),
            "Settings use the active UI generation's native arrow sprites.");
        XElement buttons = document.Descendants("grid").Single(element => HudDefinition.HasName(element, "buttons"));
        check(buttons.Elements().Last().Attribute("name")!.Value == SettingsUi.MenuButtonId && (int)buttons.Attribute("rows")! == 2,
            "The pause button follows Options and fits in the grid.");
        if (!modern && !ul)
            CheckPreviewOwnership(document, definition, path, check);
        XDocument groups = XDocument.Parse("<xui><ruleset><window_group name='ingameMenu'><window name='ingameMenu'/></window_group></ruleset><window_group name='ingameMenu'><window name='ingameMenu'/></window_group></xui>");
        SettingsUi.Inject(groups, definition, "Waila.BlockHud, Waila", false);
        SettingsUi.Inject(groups, definition, "Waila.BlockHud, Waila", false);
        check(groups.Descendants("window_group").All(group => group.Elements("window").Count() == 3 + SettingsHudPreview.WindowIds.Length),
            "Both UI generations attach settings and preview exactly once.");

        XUiController root = TestUi.CreateRoot(document, new LocalPlayerUI { xui = new XUi(nestedAnchors: modern) });
        ModApi.Definition = definition;
        ModApi.ModernAnchors = modern;
        ModApi.Preferences = new SettingsStore(path, definition.Defaults);
        ModApi.Preferences.Update(definition.Defaults);
        root.Init();
        root.OnOpen();
        XUiController panel = root.GetChildById(SettingsUi.PanelWindowId)!;
        XUiController preview = root.GetChildById(SettingsUi.PreviewWindowId)!;
        XUiController menuButton = root.RequiredButton(SettingsUi.MenuButtonId);
        XUiView menu = root.GetChildById("ingameMenu")!.ViewComponent;
        XUiView content = preview.GetChildById(HudDefinition.ContentId)!.ViewComponent;
        XUiV_Label health = (XUiV_Label)preview.GetChildById(HudDefinition.HealthId)!.ViewComponent;
        try
        {
            preview.Update(0f);
            check(!panel.ViewComponent.IsVisible && !content.IsVisible, "Opening the pause menu keeps settings and preview hidden.");
            root.GetChildById(SettingsUi.MenuButtonId)!.Pressed(PrimaryClick);
            check(!panel.ViewComponent.IsVisible, "Native button containers do not receive the clickable child's input.");
            menuButton.Pressed(SecondaryClick);
            check(!panel.ViewComponent.IsVisible, "Right-clicks do not change settings or open the panel.");
            menuButton.Pressed(0);
            check(!panel.ViewComponent.IsVisible, "XUi does not treat Unity's zero mouse-button index as a primary click.");
            menuButton.Pressed(PrimaryClick);
            preview.Update(0f);
            check(panel.ViewComponent.IsVisible && !menu.IsVisible && content.IsVisible && health.Text == "750 / 1000",
                "The settings button opens a live preview even without a player or an open toolbelt.");
            int failures = ModApi.Failures.Count;
            ModApi.Preferences!.Update(definition.PlaceAt(definition.Defaults, HudAnchor.QuarterTopQuarterLeft));
            preview.Update(0f);
            check(content.IsVisible && ModApi.Failures.Count == failures,
                "A quarter-screen preview uses native anchors even when they are nested or use different transform names.");
            ModApi.Preferences.Update(definition.Defaults);
            preview.Update(0f);
            CheckPositionPicker(root, definition, path, check);
            ModApi.Preferences.Update(definition.Defaults);
            panel.RequiredButton(SettingsUi.ResetId).Pressed(PrimaryClick);
            CheckMenuControls((SettingsPanel)panel, check);
            BindingCaptureChecks.Run((SettingsPanel)panel, check);
            CheckUnchangedInputs((SettingsPanel)panel, check);
            CheckInactiveInputs((SettingsPanel)panel, check);
            XUiView generalPage = panel.RequiredView<XUiView>(SettingsUi.PageId(SettingsPage.General));
            XUiView targetPage = panel.RequiredView<XUiView>(SettingsUi.PageId(SettingsPage.Targets));
            check(generalPage.IsVisible && !targetPage.IsVisible, "Settings initially show only the General page.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Targets)).Pressed(PrimaryClick);
            check(!generalPage.IsVisible && targetPage.IsVisible, "The Targets tab shows its own controls.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.Drones, Adjustment.Increase))!.Pressed(PrimaryClick);
            check(!ModApi.Preferences!.Current.ShowDrones, "Entity visibility switches work through the settings panel.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.DronesDistance, Adjustment.Decrease))!.Pressed(PrimaryClick);
            check(ModApi.Preferences.Current.Distances.Drones == 30f && !ModApi.Preferences.Current.ShowDrones &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.DronesDistance)).Text == "30 m",
                "The third-column range control can change a hidden category without changing its visibility.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.DronesDistance, Adjustment.Increase))!.Pressed(PrimaryClick);
            check(ModApi.Preferences.Current.Distances.Drones == null &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.DronesDistance)).Text == "Global (6 m)",
                "A category's range selector cycles back to Global through the settings panel.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Effects)).Pressed(PrimaryClick);
            check(panel.RequiredView<XUiView>(SettingsUi.PageId(SettingsPage.Effects)).IsVisible && !generalPage.IsVisible && !targetPage.IsVisible,
                "The Effects tab has its own controls and hides both other pages.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.EffectPlacement, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.EffectFlow, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.EffectFlow, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            preview.Update(0f);
            check(ModApi.Preferences.Current.Effects.Placement == EffectPlacement.Above && ModApi.Preferences.Current.Effects.Flow == EffectFlow.Left,
                "Effect placement and icon direction work through the settings panel.");
            XUiController? samples = preview.GetChildById(TargetEffects.PreviewId);
            if (ul)
            {
                XUiController tiles = samples!.GetChildById(TargetEffects.PreviewGridId)!;
                check(samples.ViewComponent.IsVisible && tiles.Children[0].ViewComponent.UiTransform.localPosition.x >
                    tiles.Children[1].ViewComponent.UiTransform.localPosition.x,
                    "UL's sample effect tiles immediately preview placement and reversed order without a world or entity.");
            }
            else
                check(samples == null, "Vanilla menus do not invent a target-effect preview for an unavailable native panel.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Colours)).Pressed(PrimaryClick);
            preview.Update(0f);
            check(panel.RequiredView<XUiView>(SettingsUi.PageId(SettingsPage.Colours)).IsVisible && !generalPage.IsVisible && !targetPage.IsVisible &&
                !panel.RequiredView<XUiView>(SettingsUi.PageId(SettingsPage.Effects)).IsVisible && health.Text == "1000 / 1000" && health.Color == ModApi.Preferences.Current.Colours.Full,
                "The Colours page starts the palette preview at full-health white and hides every other page.");
            UnityEngine.Time.unscaledDeltaTime = 1.25f;
            foreach (int current in new[] { 875, 625, 375, 125, 1000 })
            {
                preview.Update(0f);
                check(health.Text == current + " / 1000" && health.Color == ModApi.Preferences.Current.Colours.Resolve(TargetHealth.FromCurrent(current, 1000)),
                    "The palette preview cycles through all damaged bands and full health even while game time is paused.");
            }
            UnityEngine.Time.unscaledDeltaTime = 0f;
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.ColourSteps, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.ColourHigh, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            check(ModApi.Preferences.Current.Colours.Steps == 5 && health.Text == "1000 / 1000" &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.ColourHigh)).Color == ModApi.Preferences.Current.Colours.High,
                "Colour controls update their settings, tint their colour samples, and reset the preview immediately.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
            check(generalPage.IsVisible && !targetPage.IsVisible && !ModApi.Preferences.Current.ShowDrones,
                "Switching pages preserves edits and hides the previous page.");
            preview.Update(0f);
            int writes = health.Writes;
            preview.Update(0f);
            check(health.Writes == writes, "An unchanged preview does not rewrite health text every frame.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.HealthNumbers, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            check(!health.IsVisible, "Settings changes immediately refresh preview visibility.");
            XUiView name = preview.RequiredView<XUiV_Label>(HudDefinition.NameId);
            XUiView bar = preview.RequiredView<XUiView>(HudDefinition.BarId);
            XUiView background = preview.RequiredView<XUiV_Sprite>(HudDefinition.FrameId);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.ElementOrder, Adjustment.Decrease))!.Pressed(PrimaryClick);
            preview.Update(0f);
            check(bar.Position.y == -4 && name.Position.y == -9 && background.Size.y == 40 &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.ElementOrder)).Text == "Bar > HP > Name",
                "The order control rearranges the preview immediately and omits its hidden HP row.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.TargetName, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            check(!name.IsVisible && bar.IsVisible && background.Size.y == 10 && content.IsVisible,
                "The preview shrinks to the bar when the name and numbers are disabled.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.HealthBar, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            preview.Update(0f);
            check(!content.IsVisible && background.Size.y == 0 && (!ul || samples!.ViewComponent.IsVisible),
                "An empty preview has no background while UL can still preview effects on their own.");
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.HealthBar, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.TargetName, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.ElementOrder, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.Scale, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            check(content.UiTransform.localScale.x == 1.05f, "HUD size changes apply to the preview.");
            content.UiTransform.localScale = new UnityEngine.Vector3(1f, 1f, 1f);
            preview.Update(0f);
            check(content.UiTransform.localScale.x == 1.05f, "A native view refresh cannot discard the configured scale.");
            for (int step = 0; step < 2; step++)
            {
                UnityEngine.Transform cachedAnchor = new UnityEngine.Transform();
                preview.ViewComponent.rootNode = cachedAnchor;
                string previousAnchor = ((XUiV_Window)preview.ViewComponent).Anchor;
                panel.GetChildById(SettingsUi.ButtonId(HudSetting.Anchor, Adjustment.Increase))!.Pressed(PrimaryClick);
                preview.Update(0f);
                string selectedAnchor = HudDefinition.AnchorName(ModApi.Preferences.Current.Anchor, modern);
                check(((XUiV_Window)preview.ViewComponent).Anchor == selectedAnchor &&
                    (modern || previousAnchor == selectedAnchor ? ReferenceEquals(preview.ViewComponent.rootNode, cachedAnchor) : preview.ViewComponent.rootNode == null),
                    "Live placement invalidates the cached legacy anchor only when the underlying native anchor changes.");
            }
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.Enabled, Adjustment.Increase))!.Pressed(PrimaryClick);
            preview.Update(0f);
            check(!content.IsVisible && panel.ViewComponent.IsVisible, "Disabling the HUD leaves its settings accessible.");
            panel.RequiredButton(SettingsUi.ResetId).Pressed(PrimaryClick);
            preview.Update(0f);
            check(ModApi.Preferences.Current.Enabled && content.IsVisible && health.IsVisible &&
                !ModApi.Preferences.Current.ShowDrones && ModApi.Preferences.Current.Colours.Steps == 5,
                "Reset Page restores General immediately and preserves changes to other pages.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!.Hovered(true);
            panel.RequiredButton(SettingsUi.DoneId).Pressed(PrimaryClick);
            preview.Update(0f);
            check(!panel.ViewComponent.IsVisible && menu.IsVisible && !content.IsVisible && !ModApi.Preferences.Dirty && menuButton.FocusSelections == 1,
                "Done saves preferences, hides the preview, and restores the pause menu and navigation focus.");
            HudSettings closedSettings = ModApi.Preferences.Current;
            panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!.Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!.Hovered(true);
            check(ReferenceEquals(closedSettings, ModApi.Preferences.Current) &&
                panel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == SettingsUi.PositionHintText,
                "Done clears the picker hint and closed pickers ignore stale click and hover input.");
            menuButton.Pressed(PrimaryClick);
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Targets)).Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.Terrain, Adjustment.Increase))!.Pressed(PrimaryClick);
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
            panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!.Hovered(true);
            root.OnClose();
            check(ModApi.PreviewOwner == null && !ModApi.Preferences.Dirty &&
                panel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == SettingsUi.PositionHintText,
                "Closing the pause group saves preferences, clears its hint and releases the preview owner.");
            menuButton.Pressed(PrimaryClick);
            check(!panel.ViewComponent.IsVisible && ModApi.PreviewOwner == null,
                "Late input from a closed pause group cannot reopen settings or claim the preview.");
            root.OnOpen();
            check(!panel.ViewComponent.IsVisible && menu.IsVisible, "Reopening the pause menu starts with its normal contents.");
            menuButton.Pressed(PrimaryClick);
            check(generalPage.IsVisible && !targetPage.IsVisible, "Reopening settings restores one General page after native child visibility resets.");
            panel.RequiredButton(SettingsUi.DoneId).Pressed(PrimaryClick);
        }
        finally
        {
            UnityEngine.Time.unscaledDeltaTime = 0f;
            root.Cleanup();
        }
        menuButton.Pressed(PrimaryClick);
        check(!panel.ViewComponent.IsVisible && Localization.Subscribers == 0,
            "Destroyed settings and preview controllers release their event subscriptions.");
        HudSettings afterCleanup = ModApi.Preferences!.Current;
        XUiController cleanedPosition = panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.BottomRight))!;
        cleanedPosition.Pressed(PrimaryClick);
        cleanedPosition.Hovered(true);
        check(ReferenceEquals(afterCleanup, ModApi.Preferences.Current) && cleanedPosition.HoverSubscribers == 0 &&
            panel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == SettingsUi.PositionHintText,
            "Position buttons release their click and hover handlers during cleanup.");
        foreach (string missing in new[] { SettingsUi.MenuButtonId, SettingsUi.ResetId, SettingsUi.ValueId(HudSetting.Scale),
            SettingsUi.TabId(SettingsPage.Targets), SettingsUi.PageId(SettingsPage.General), SettingsUi.PositionMarkerId,
            SettingsUi.PositionHintId, SettingsUi.PositionButtonId(HudAnchor.BottomRight) })
        {
            XDocument brokenUi = new XDocument(document);
            brokenUi.Descendants().Single(element => HudDefinition.HasName(element, missing)).Remove();
            XUiController brokenRoot = TestUi.CreateRoot(brokenUi);
            bool rejected = false;
            try { brokenRoot.Init(); }
            catch (FormatException) { rejected = true; }
            finally { brokenRoot.Cleanup(); }
            check(rejected && Localization.Subscribers == 0, "Partial settings initialization cleans up safely without leaking HUD subscriptions.");
        }
        CheckInvalidReset(document, definition, path, check);
    }

    private static void CheckInvalidReset(XDocument document, HudDefinition definition, string path, Action<bool, string> check)
    {
        SettingsStore? previous = ModApi.Preferences;
        string recoveryPath = path + ".recovery-" + Guid.NewGuid().ToString("N");
        const string invalid = "invalid settings XML";
        File.WriteAllText(recoveryPath, invalid);
        SettingsStore preferences = new SettingsStore(recoveryPath, definition.Defaults);
        ModApi.Preferences = preferences;
        XUiController root = TestUi.CreateRoot(document);
        try
        {
            root.Init();
            root.OnOpen();
            root.RequiredButton(SettingsUi.MenuButtonId).Pressed(PrimaryClick);
            root.RequiredButton(SettingsUi.ResetId).Pressed(PrimaryClick);
            check(ReferenceEquals(preferences.Current, definition.Defaults) && preferences.Dirty,
                "Resetting unchanged defaults after a load failure still schedules recovery of the invalid saved file.");
            root.RequiredButton(SettingsUi.DoneId).Pressed(PrimaryClick);
            check(!preferences.Dirty && preferences.Error == null && File.ReadAllText(recoveryPath + ".invalid") == invalid &&
                XNode.DeepEquals(new SettingsStore(recoveryPath, definition.Defaults).Current.ToXml(), definition.Defaults.ToXml()),
                "Done saves the recovered defaults and preserves the invalid file after an unchanged page reset.");
        }
        finally
        {
            root.Cleanup();
            ModApi.Preferences = previous;
        }
    }

    private static void CheckPageResets(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings defaults = definition.Defaults;
        HudSettings changed = defaults;
        foreach (HudSetting setting in SettingsUi.Settings)
            changed = changed.Adjust(setting, Adjustment.Increase, definition);
        foreach (SettingsPage page in Enum.GetValues<SettingsPage>())
        {
            HudSettings reset = SettingsUi.ResetPage(changed, defaults, page);
            foreach (HudSetting setting in SettingsUi.Settings)
            {
                if (setting is >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance)
                    continue;
                SettingsPage owner = SettingsUi.Rows.Single(row => row.Id == setting).Page;
                check(reset.DisplayValue(setting) == (owner == page ? defaults : changed).DisplayValue(setting),
                    "Reset Page restores every setting owned by that page and preserves every other setting.");
            }
            check(reset.Distances.Equals((page == SettingsPage.Targets ? defaults : changed).Distances),
                "Resetting Targets restores all inherited ranges; other page resets preserve their overrides.");
            check(ReferenceEquals(reset, SettingsUi.ResetPage(reset, defaults, page)),
                "Resetting an unchanged page reuses its snapshot.");
        }
        HudSettings customDefaults = defaults.With(x: 123, y: -456, scale: 1.3f,
            distances: defaults.Distances.With(EntityGroup.Players, 17.5f));
        check(SettingsUi.ResetPage(changed, customDefaults, SettingsPage.Layout).X == 123 &&
            SettingsUi.ResetPage(changed, customDefaults, SettingsPage.Targets).Distances.Players == 17.5f,
            "Page resets honour the loaded definition's defaults.");
        bool rejected = false;
        try { SettingsUi.ResetPage(changed, defaults, (SettingsPage)999); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        check(rejected, "Unknown reset pages fail explicitly.");
    }

    private static void CheckMenuControls(SettingsPanel panel, Action<bool, string> check)
    {
        SettingsStore preferences = ModApi.Preferences!;
        HudSettings original = preferences.Current;
        foreach (SettingsPage page in Enum.GetValues<SettingsPage>())
        {
            foreach (SettingsPage candidate in Enum.GetValues<SettingsPage>())
                panel.GetChildById(SettingsUi.TabId(candidate))!.IsDirty = false;
            SettingsPage previous = panel.Page;
            panel.RequiredButton(SettingsUi.TabId(page)).Pressed(PrimaryClick);
            check(Enum.GetValues<SettingsPage>().All(candidate =>
                ((XUiV_Button)panel.RequiredButton(SettingsUi.TabId(candidate)).ViewComponent).Selected == (candidate == page)),
                "Only the active tab uses its selected native sprite.");
            check(Enum.GetValues<SettingsPage>().All(candidate => panel.GetChildById(SettingsUi.TabId(candidate))!.IsDirty ==
                (previous != page && (candidate == previous || candidate == page))),
                "Changing pages refreshes both affected tab bindings, including selection changed without hovering the old tab.");
            foreach (SettingsPage candidate in Enum.GetValues<SettingsPage>())
                panel.GetChildById(SettingsUi.TabId(candidate))!.IsDirty = false;
            panel.RequiredButton(SettingsUi.TabId(page)).Pressed(PrimaryClick);
            check(Enum.GetValues<SettingsPage>().All(candidate => !panel.GetChildById(SettingsUi.TabId(candidate))!.IsDirty),
                "Selecting the active page does not dirty unchanged tab bindings.");
        }
        foreach ((HudSetting master, HudSetting child) in new[]
        {
            (HudSetting.Entities, HudSetting.PlayersDistance),
            (HudSetting.Effects, HudSetting.EffectSpacing),
            (HudSetting.HealthColours, HudSetting.ColourHigh)
        })
        {
            panel.RequiredButton(SettingsUi.TabId(SettingsUi.PageFor(master))).Pressed(PrimaryClick);
            XUiController control = panel.GetChildById(SettingsUi.ButtonId(child, Adjustment.Increase))!;
            XUiV_Label value = panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(child));
            UnityEngine.Color enabledColour = value.Color;
            panel.GetChildById(SettingsUi.ButtonId(master, Adjustment.Increase))!.Pressed(PrimaryClick);
            HudSettings disabled = preferences.Current;
            control.Pressed(PrimaryClick);
            check(!control.ViewComponent.Enabled && value.Color != enabledColour && ReferenceEquals(disabled, preferences.Current),
                "Dependent controls dim and reject stale native input while their master is off.");
            if (master == HudSetting.Entities)
                check(EntityDistances.Categories.All(category =>
                    !panel.GetChildById(SettingsUi.ButtonId(category.Toggle, Adjustment.Increase))!.ViewComponent.Enabled),
                    "All child category switches disable with the entity master.");
            if (master == HudSetting.HealthColours)
                check(panel.RequiredView<XUiV_Sprite>(SettingsUi.ColourBandId(0)).Color.a == 0.2f &&
                    panel.RequiredView<XUiV_Sprite>(SettingsUi.FullColourId).Color.a == 0.2f,
                    "Disabling health colours also dims both portions of the colour strip.");
            panel.GetChildById(SettingsUi.ButtonId(master, Adjustment.Increase))!.Pressed(PrimaryClick);
            check(control.ViewComponent.Enabled && value.Color == enabledColour &&
                XNode.DeepEquals(original.ToXml(), preferences.Current.ToXml()),
                "Re-enabling a master restores its controls and all remembered values.");
        }
        foreach (UnityEngine.KeyCode? modifier in new UnityEngine.KeyCode?[]
        {
            null, UnityEngine.KeyCode.LeftControl, UnityEngine.KeyCode.RightControl,
            UnityEngine.KeyCode.LeftShift, UnityEngine.KeyCode.RightShift
        })
        {
            float increment = modifier is UnityEngine.KeyCode.LeftControl or UnityEngine.KeyCode.RightControl ? 0.5f
                : modifier.HasValue ? 3f : 1f;
            preferences.Update(original.With(maxDistance: 10f, distances: original.Distances.With(EntityGroup.Players, 10f)));
            try
            {
                if (modifier.HasValue)
                    UnityEngine.Input.HeldKeys.Add(modifier.Value);
                foreach ((HudSetting setting, Adjustment direction) in new[]
                {
                    (HudSetting.Distance, Adjustment.Increase), (HudSetting.PlayersDistance, Adjustment.Decrease)
                })
                {
                    panel.RequiredButton(SettingsUi.TabId(SettingsUi.PageFor(setting))).Pressed(PrimaryClick);
                    panel.GetChildById(SettingsUi.ButtonId(setting, direction))!.Pressed(PrimaryClick);
                }
                check(preferences.Current.MaxDistance == 10f + increment && preferences.Current.Distances.Players == 10f - increment,
                    "Both global and category arrows use 1 m clicks, 0.5 m Ctrl clicks and 3 m Shift clicks with either modifier key.");
                check(panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.CreaturesDistance)).Text ==
                    panel.RequiredView<XUiV_Label>(SettingsUi.GlobalRangeId(HudSetting.Blocks)).Text &&
                    panel.RequiredView<XUiV_Label>(SettingsUi.GlobalRangeId(HudSetting.Terrain)).Text ==
                    HudSettings.GlobalDistanceLabel(preferences.Current.MaxDistance),
                    "All inherited ranges refresh together when the global distance changes.");
            }
            finally { UnityEngine.Input.HeldKeys.Clear(); }
        }
        try
        {
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
            preferences.Update(original.With(maxDistance: 10f));
            UnityEngine.Input.HeldKeys.UnionWith(new[] { UnityEngine.KeyCode.LeftControl, UnityEngine.KeyCode.RightShift });
            panel.GetChildById(SettingsUi.ButtonId(HudSetting.Distance, Adjustment.Increase))!.Pressed(PrimaryClick);
            check(preferences.Current.MaxDistance == 10.5f, "Ctrl's fine adjustment takes priority over Shift.");
        }
        finally { UnityEngine.Input.HeldKeys.Clear(); }
        for (int steps = (int)HealthColours.StepsRange.Minimum; steps <= SettingsUi.MaximumColourBands; steps++)
        {
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Colours)).Pressed(PrimaryClick);
            panel.RequiredButton(SettingsUi.ResetId).Pressed(PrimaryClick);
            Adjustment direction = steps < original.Colours.Steps ? Adjustment.Decrease : Adjustment.Increase;
            for (int bandCount = original.Colours.Steps; bandCount != steps; bandCount += (int)direction)
                panel.GetChildById(SettingsUi.ButtonId(HudSetting.ColourSteps, direction))!.Pressed(PrimaryClick);
            int previousRight = -1;
            for (int band = 0; band < SettingsUi.MaximumColourBands; band++)
            {
                XUiV_Sprite sample = panel.RequiredView<XUiV_Sprite>(SettingsUi.ColourBandId(band));
                check(sample.IsVisible == (band < steps), "The segmented strip shows exactly the configured number of damage bands.");
                if (band >= steps)
                    continue;
                TargetHealth health = TargetHealth.FromCurrent(band, steps);
                UnityEngine.Color expected = preferences.Current.Colours.Resolve(health);
                check(sample.Color.r == expected.r && sample.Color.g == expected.g && sample.Color.b == expected.b &&
                    sample.Color.a == 0.65f && sample.Position.x > previousRight && sample.Size.x > 0,
                    "Strip segments use the real health palette, subtle opacity and separate non-overlapping bounds.");
                previousRight = sample.Position.x + sample.Size.x;
            }
            XUiV_Sprite full = panel.RequiredView<XUiV_Sprite>(SettingsUi.FullColourId);
            check(previousRight < full.Position.x && full.Position.x + full.Size.x == SettingsUi.ColourStripWidth,
                "Full health has its own separated sample and the strip stays inside the panel.");
        }
        preferences.Update(original);
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
        panel.RequiredButton(SettingsUi.ResetId).Pressed(PrimaryClick);
    }

    private static void CheckUnchangedInputs(SettingsPanel panel, Action<bool, string> check)
    {
        SettingsStore preferences = ModApi.Preferences!;
        HudSettings original = preferences.Current;
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
        check(preferences.Save(), "Prepare saved settings for unchanged tab input checks.");
        CheckUnchanged(panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)), "the active settings tab");
        preferences.Update(original.With(maxDistance: HudSettings.DistanceRange.Maximum));
        panel.GetChildById(SettingsUi.ButtonId(HudSetting.Distance, Adjustment.Decrease))!.Pressed(PrimaryClick);
        XUiController increase = panel.GetChildById(SettingsUi.ButtonId(HudSetting.Distance, Adjustment.Increase))!;
        increase.Pressed(PrimaryClick);
        check(preferences.Save(), "Prepare saved settings for unchanged-input checks.");
        CheckUnchanged(increase, "distance at its upper bound");
        XUiController reset = panel.RequiredButton(SettingsUi.ResetId);
        reset.Pressed(PrimaryClick);
        check(preferences.Save(), "Prepare a reset page for unchanged-input checks.");
        CheckUnchanged(reset, "an unchanged page reset");
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
        XUiController position = panel.GetChildById(SettingsUi.PositionButtonId(original.Anchor))!;
        position.Pressed(PrimaryClick);
        check(preferences.Save(), "Prepare the selected preset for unchanged-input checks.");
        CheckUnchanged(position, "the selected position preset");
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.Effects)).Pressed(PrimaryClick);
        foreach ((HudSetting setting, SettingRange range) in new[]
        {
            (HudSetting.EffectsPerLine, EffectSettings.LineRange),
            (HudSetting.EffectGap, EffectSettings.GapRange),
            (HudSetting.EffectSpacing, EffectSettings.SpacingRange)
        })
            foreach (Adjustment direction in Enum.GetValues<Adjustment>())
            {
                int bound = (int)(direction == Adjustment.Increase ? range.Maximum : range.Minimum);
                EffectSettings effects = original.Effects;
                preferences.Update(original.With(effects: new EffectSettings(true, effects.Placement, effects.Alignment, effects.Flow,
                    setting == HudSetting.EffectsPerLine ? bound : effects.PerLine,
                    setting == HudSetting.EffectGap ? bound : effects.Gap,
                    setting == HudSetting.EffectSpacing ? bound : effects.Spacing)));
                check(preferences.Save(), "Prepare bounded effect settings for unchanged-input checks.");
                CheckUnchanged(panel.GetChildById(SettingsUi.ButtonId(setting, direction))!, $"{setting} at its {direction} bound");
            }
        preferences.Update(original);
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);

        void CheckUnchanged(XUiController input, string description)
        {
            HudSettings before = preferences.Current;
            for (int index = 0; index < 128; index++)
                input.Pressed(PrimaryClick);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1000; index++)
                input.Pressed(PrimaryClick);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            check(allocated == 0 && ReferenceEquals(before, preferences.Current) && !preferences.Dirty,
                $"Repeated input for {description} must preserve the snapshot and saved state without allocating; allocated {allocated} bytes.");
        }
    }

    private static void CheckInactiveInputs(SettingsPanel panel, Action<bool, string> check)
    {
        SettingsStore preferences = ModApi.Preferences!;
        HudSettings original = preferences.Current;
        foreach (SettingsPage page in Enum.GetValues<SettingsPage>())
        {
            panel.RequiredButton(SettingsUi.TabId(page)).Pressed(PrimaryClick);
            foreach (HudSetting setting in SettingsUi.Settings)
            {
                SettingsPage owner = setting is >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance
                    ? SettingsPage.Targets : SettingsUi.Rows.Single(row => row.Id == setting).Page;
                if (page == owner)
                    continue;
                foreach (Adjustment direction in Enum.GetValues<Adjustment>())
                {
                    panel.GetChildById(SettingsUi.ButtonId(setting, direction))!.Pressed(PrimaryClick);
                    check(ReferenceEquals(original, preferences.Current),
                        "Late input from a hidden settings page cannot change preferences.");
                }
            }
        }
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
    }

    private static void CheckPositionPicker(XUiController root, HudDefinition definition, string path, Action<bool, string> check)
    {
        SettingsPanel panel = (SettingsPanel)root.GetChildById(SettingsUi.PanelWindowId)!;
        BlockHud preview = (BlockHud)root.GetChildById(SettingsUi.PreviewWindowId)!;
        XUiV_Sprite marker = panel.RequiredView<XUiV_Sprite>(SettingsUi.PositionMarkerId);
        XUiV_Label hint = panel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId);
        Vector2i hintPosition = hint.Position;
        SettingsStore preferences = ModApi.Preferences!;
        HudSettings original = preferences.Current;
        XUiController point = panel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.BottomRight))!;
        point.Pressed(PrimaryClick);
        point.Hovered(true);
        check(ReferenceEquals(original, preferences.Current) && hint.Text == SettingsUi.PositionHintText,
            "A hidden Layout page cannot apply a preset or change its hint.");
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
        check(Enum.GetValues(typeof(SettingsPage)).Cast<SettingsPage>().All(page =>
            panel.RequiredView<XUiView>(SettingsUi.PageId(page)).IsVisible == (page == SettingsPage.Layout)),
            "The Layout tab shows only its own grid and controls.");
        point.Pressed(SecondaryClick);
        point.Pressed(0);
        check(ReferenceEquals(original, preferences.Current), "Only native primary input selects a position.");
        byte[] saved = File.ReadAllBytes(path);
        int failures = ModApi.Failures.Count;
        HudSettings customized = original.With(x: 123, y: -321, scale: 1.25f, maxDistance: 9.5f,
            distances: original.Distances.With(EntityGroup.Players, 12f));
        XUiController? previousHover = null;
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
        {
            preferences.Update(customized);
            XUiController cell = panel.GetChildById(SettingsUi.PositionButtonId(anchor))!;
            Vector2i selectedPosition = marker.Position;
            cell.Hovered(true);
            int hintWrites = hint.Writes;
            cell.Hovered(true);
            previousHover?.Hovered(false);
            string description = HudDefinition.PositionLabel(anchor) + ". Resets both offsets.";
            check(hint.Text == description && hint.Writes == hintWrites && hint.Position == hintPosition && marker.Position == selectedPosition &&
                ReferenceEquals(customized, preferences.Current),
                "Cell hints stay fixed without selecting or rewriting on repeated hover; a late exit from the previous cell cannot clear them.");
            cell.Pressed(PrimaryClick);
            check(hint.Text == description, "Selecting a hovered cell keeps its hint readable.");
            previousHover = cell;
            HudSettings expected = definition.PlaceAt(customized, anchor);
            check(XNode.DeepEquals(preferences.Current.ToXml(), expected.ToXml()),
                "Every grid point selects its preset and resets offsets while preserving unrelated settings.");
            (int x, int y) = SettingsUi.PositionPoint(anchor);
            check(marker.Position == new Vector2i(x, y) && marker.IsVisible &&
                panel.RequiredView<XUiV_Label>(SettingsUi.ValueId(HudSetting.Anchor)).Text == HudDefinition.PositionLabel(anchor),
                "The highlight and directional label follow every clicked point.");
            preview.Update(0f);
            (int windowX, int windowY) = definition.Position(expected, 1920, 1080, preview.ContentHeight);
            check(preview.RequiredView<XUiView>(HudDefinition.ContentId).IsVisible &&
                preview.ViewComponent.Position == new Vector2i(windowX, windowY) && ModApi.Failures.Count == failures,
                "Clicking any grid point immediately repositions the preview without a live player or world.");
        }
        previousHover!.Hovered(false);
        check(hint.Text == SettingsUi.PositionHintText, "Leaving the grid restores its instruction.");
        int writes = marker.PositionWrites;
        panel.GetChildById(SettingsUi.ButtonId(HudSetting.Horizontal, Adjustment.Increase))!.Pressed(PrimaryClick);
        check(marker.PositionWrites == writes && preferences.Current.Anchor == HudAnchor.BottomRight,
            "Fine offsets retain the selected preset and do not rewrite the marker's geometry.");
        point.Pressed(PrimaryClick);
        check(preferences.Current.X == definition.PlaceAt(customized, HudAnchor.BottomRight).X,
            "Clicking the selected point resets its fine offsets again.");
        panel.GetChildById(SettingsUi.ButtonId(HudSetting.Anchor, Adjustment.Increase))!.Pressed(PrimaryClick);
        (int firstX, int firstY) = SettingsUi.PositionPoint(HudAnchor.TopLeft);
        check(preferences.Current.Anchor == HudAnchor.TopLeft && marker.Position == new Vector2i(firstX, firstY),
            "Position arrows remain available and keep the grid highlight synchronized.");
        check(saved.SequenceEqual(File.ReadAllBytes(path)) && preferences.Dirty,
            "Grid clicks apply locally without eager writes; the existing Done/Escape path saves them.");
        panel.RequiredButton(SettingsUi.ResetId).Pressed(PrimaryClick);
        (int defaultX, int defaultY) = SettingsUi.PositionPoint(definition.Defaults.Anchor);
        check(preferences.Current.Anchor == definition.Defaults.Anchor && preferences.Current.X == definition.Defaults.X &&
            preferences.Current.Y == definition.Defaults.Y && preferences.Current.Scale == definition.Defaults.Scale &&
            preferences.Current.MaxDistance == customized.MaxDistance && preferences.Current.Distances.Equals(customized.Distances) &&
            marker.Position == new Vector2i(defaultX, defaultY),
            "Reset Page restores the default placement and highlight while preserving range settings.");
        point.Hovered(true);
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
        check(hint.Text == SettingsUi.PositionHintText, "Switching pages clears the picker hint even without a hover-exit event.");
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
        check(hint.Text == SettingsUi.PositionHintText, "Returning to Layout cannot show a stale cell hint.");
        panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(PrimaryClick);
        preview.Update(0f);
    }

    private static void CheckPreviewOwnership(XDocument document, HudDefinition definition, string path, Action<bool, string> check)
    {
        CheckPreviewOwnership(document, definition, path, closeBeforeCleanup: true, check);
        CheckPreviewOwnership(document, definition, path, closeBeforeCleanup: false, check);
    }

    private static void CheckPreviewOwnership(XDocument document, HudDefinition definition, string path, bool closeBeforeCleanup, Action<bool, string> check)
    {
        LocalPlayerUI playerUi = new LocalPlayerUI();
        XUiController oldRoot = TestUi.CreateRoot(document, playerUi);
        XUiController newRoot = TestUi.CreateRoot(document, playerUi);
        ModApi.Definition = definition;
        ModApi.Preferences = new SettingsStore(path, definition.Defaults);
        ModApi.Preferences.Update(definition.Defaults);
        bool oldCleanedUp = false;
        try
        {
            oldRoot.Init();
            oldRoot.OnOpen();
            oldRoot.RequiredButton(SettingsUi.MenuButtonId).Pressed(PrimaryClick);
            SettingsPanel oldPanel = (SettingsPanel)oldRoot.GetChildById(SettingsUi.PanelWindowId)!;
            oldPanel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
            oldPanel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!.Hovered(true);
            string oldHint = oldPanel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text;
            XUiController oldPreview = oldRoot.GetChildById(SettingsUi.PreviewWindowId)!;
            oldPreview.Update(0f);
            check(oldPreview.RequiredView<XUiView>(HudDefinition.ContentId).IsVisible, "The original settings panel owns its preview.");
            newRoot.Init();
            newRoot.OnOpen();
            newRoot.RequiredButton(SettingsUi.MenuButtonId).Pressed(PrimaryClick);
            XUiController newPreview = newRoot.GetChildById(SettingsUi.PreviewWindowId)!;
            oldPreview.Update(0f);
            newPreview.Update(0f);
            check(!oldPreview.RequiredView<XUiView>(HudDefinition.ContentId).IsVisible && newPreview.RequiredView<XUiView>(HudDefinition.ContentId).IsVisible,
                "Replacement settings using the same player UI display only their own preview.");
            SettingsPanel newPanel = (SettingsPanel)newRoot.GetChildById(SettingsUi.PanelWindowId)!;
            newPanel.GetChildById(SettingsUi.ButtonId(HudSetting.Distance, Adjustment.Increase))!.Pressed(PrimaryClick);
            newPanel.RequiredButton(SettingsUi.TabId(SettingsPage.Layout)).Pressed(PrimaryClick);
            newPanel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.BottomRight))!.Pressed(PrimaryClick);
            newPanel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.BottomRight))!.Hovered(true);
            string newHint = newPanel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text;
            oldPanel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.BottomRight))!.Hovered(true);
            oldPanel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!.Hovered(false);
            check(oldPanel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == oldHint &&
                newPanel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == newHint,
                "A superseded panel ignores hover input and cannot change the replacement's hint.");
            HudSettings edited = ModApi.Preferences.Current;
            byte[] saved = File.ReadAllBytes(path);
            foreach (XUiController staleInput in new[]
            {
                oldPanel.GetChildById(SettingsUi.PositionButtonId(HudAnchor.TopLeft))!,
                oldPanel.GetChildById(SettingsUi.ButtonId(HudSetting.Scale, Adjustment.Increase))!,
                oldPanel.RequiredButton(SettingsUi.ResetId),
                oldPanel.RequiredButton(SettingsUi.DoneId)
            })
            {
                staleInput.Pressed(PrimaryClick);
                check(ReferenceEquals(edited, ModApi.Preferences.Current) && ReferenceEquals(ModApi.PreviewOwner, newPanel) &&
                    ModApi.Preferences.Dirty && saved.SequenceEqual(File.ReadAllBytes(path)),
                    "A superseded panel cannot apply stale grid/arrow input, reset settings, save edits or dismiss its replacement.");
            }
            oldPanel.RequiredButton(SettingsUi.TabId(SettingsPage.Colours)).Pressed(PrimaryClick);
            check(oldPanel.Page == SettingsPage.Layout, "A superseded panel ignores stale tab input.");
            if (closeBeforeCleanup)
            {
                oldRoot.OnClose();
                oldRoot.RequiredButton(SettingsUi.MenuButtonId).Pressed(PrimaryClick);
                check(ReferenceEquals(ModApi.PreviewOwner, newPanel),
                    "A closed predecessor's menu button cannot steal the replacement's preview.");
            }
            oldRoot.Cleanup();
            oldCleanedUp = true;
            newPreview.Update(0f);
            check(newPreview.RequiredView<XUiView>(HudDefinition.ContentId).IsVisible &&
                ReferenceEquals(ModApi.PreviewOwner, newPanel) && ModApi.Preferences.Dirty && saved.SequenceEqual(File.ReadAllBytes(path)),
                "Closing or cleaning up an old settings panel cannot save the replacement's edits or clear its preview owner.");
            check(newPanel.RequiredView<XUiV_Label>(SettingsUi.PositionHintId).Text == newHint,
                "Old-panel teardown cannot clear the replacement's hint.");
            newPanel.RequiredButton(SettingsUi.DoneId).Pressed(PrimaryClick);
            check(!ModApi.Preferences.Dirty && ModApi.PreviewOwner == null &&
                XNode.DeepEquals(new SettingsStore(path, definition.Defaults).Current.ToXml(), edited.ToXml()),
                "The replacement panel still saves its own changes normally.");
        }
        finally
        {
            if (!oldCleanedUp)
                oldRoot.Cleanup();
            newRoot.Cleanup();
        }
        check(ModApi.PreviewOwner == null && Localization.Subscribers == 0,
            "Replacement settings clean up both preview ownership and language subscriptions.");
    }

}
