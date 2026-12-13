using System;
using System.Collections.Generic;
using UnityEngine;

namespace Waila;

public sealed class SettingsPanel : XUiController
{
    private readonly Dictionary<XUiController, (HudSetting Setting, Adjustment Direction, SettingsPage Page)> actions =
        new Dictionary<XUiController, (HudSetting, Adjustment, SettingsPage)>();
    private readonly Dictionary<HudSetting, (XUiV_Label View, Color Colour)> values = new Dictionary<HudSetting, (XUiV_Label, Color)>();
    private readonly Dictionary<HudSetting, (XUiV_Label View, Color Colour)> labels = new Dictionary<HudSetting, (XUiV_Label, Color)>();
    private readonly Dictionary<XUiController, (SettingsPage Page, XUiController Container)> tabs =
        new Dictionary<XUiController, (SettingsPage, XUiController)>();
    private readonly Dictionary<SettingsPage, XUiView> pages = new Dictionary<SettingsPage, XUiView>();
    private readonly Dictionary<XUiController, HudAnchor> positions = new Dictionary<XUiController, HudAnchor>();
    private readonly XUiV_Sprite[] colourBands = new XUiV_Sprite[SettingsUi.MaximumColourBands];
    private readonly XUiV_Label[] globalRanges = new XUiV_Label[2];
    private XUiV_Sprite positionMarker = null!;
    private XUiV_Label positionHint = null!;
    private XUiController? hoveredPosition;
    private XUiV_Label title = null!;
    private XUiController menuButton = null!;
    private XUiController doneButton = null!;
    private XUiController resetButton = null!;
    private XUiView menu = null!;
    private XUiV_Label status = null!;
    private XUiV_Sprite fullColour = null!;
    private bool opened;
    private bool IsEditing => opened && ReferenceEquals(ModApi.PreviewOwner, this);
    internal SettingsPage Page { get; private set; }

    internal static bool OwnsPreview(XUiWindowGroup? group) => group != null &&
        ModApi.PreviewOwner is SettingsPanel owner && owner.IsOpen && owner.IsEditing && ReferenceEquals(owner.WindowGroup, group);

    public override void Init()
    {
        base.Init();
        XUiController owner = WindowGroup.Controller;
        menuButton = owner.RequiredButton(SettingsUi.MenuButtonId);
        menu = owner.RequiredView<XUiView>("ingameMenu");
        doneButton = this.RequiredButton(SettingsUi.DoneId);
        resetButton = this.RequiredButton(SettingsUi.ResetId);
        status = this.RequiredView<XUiV_Label>(SettingsUi.StatusId);
        title = this.RequiredView<XUiV_Label>(SettingsUi.TitleId);
        positionMarker = this.RequiredView<XUiV_Sprite>(SettingsUi.PositionMarkerId);
        positionHint = this.RequiredView<XUiV_Label>(SettingsUi.PositionHintId);
        foreach (SettingsPage page in Enum.GetValues(typeof(SettingsPage)))
        {
            pages.Add(page, this.RequiredView<XUiView>(SettingsUi.PageId(page)));
            XUiController tab = this.RequiredButton(SettingsUi.TabId(page));
            if (tab.ViewComponent is not XUiV_Button)
                throw new FormatException($"Invalid Waila tab input for '{page}'.");
            tabs.Add(tab, (page, GetChildById(SettingsUi.TabId(page))!));
        }
        foreach (HudSetting id in SettingsUi.Settings)
        {
            SettingsPage page = SettingsUi.PageFor(id);
            XUiV_Label value = this.RequiredView<XUiV_Label>(SettingsUi.ValueId(id));
            values.Add(id, (value, value.Color));
            foreach (Adjustment direction in new[] { Adjustment.Decrease, Adjustment.Increase })
            {
                XUiController button = GetChildById(SettingsUi.ButtonId(id, direction))
                    ?? throw new FormatException($"Missing Waila settings button for '{id}'.");
                actions.Add(button, (id, direction, page));
            }
        }
        foreach ((HudSetting id, _) in SettingsUi.Rows)
        {
            if (id == HudSetting.Anchor)
                continue;
            XUiV_Label label = this.RequiredView<XUiV_Label>(SettingsUi.LabelId(id));
            labels.Add(id, (label, label.Color));
        }
        for (int band = 0; band < colourBands.Length; band++)
            colourBands[band] = this.RequiredView<XUiV_Sprite>(SettingsUi.ColourBandId(band));
        fullColour = this.RequiredView<XUiV_Sprite>(SettingsUi.FullColourId);
        globalRanges[0] = this.RequiredView<XUiV_Label>(SettingsUi.GlobalRangeId(HudSetting.Blocks));
        globalRanges[1] = this.RequiredView<XUiV_Label>(SettingsUi.GlobalRangeId(HudSetting.Terrain));
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
            positions.Add(GetChildById(SettingsUi.PositionButtonId(anchor))
                ?? throw new FormatException($"Missing Waila position button for '{anchor}'."), anchor);
        foreach (XUiController button in actions.Keys)
            button.OnPress += Adjust;
        foreach (XUiController button in tabs.Keys)
            button.OnPress += SwitchPage;
        foreach (XUiController button in positions.Keys)
        {
            button.OnPress += SelectPosition;
            button.OnHover += HoverPosition;
        }
        menuButton.OnPress += OpenSettings;
        doneButton.OnPress += Done;
        resetButton.OnPress += Reset;
        Localization.LanguageSelected += OnLanguageSelected;
    }

    public override void OnOpen()
    {
        base.OnOpen();
        RefreshText();
        ViewComponent.IsVisible = false;
    }

    public override void OnClose()
    {
        if (IsEditing)
            ModApi.Preferences?.Save();
        EndPreview();
        base.OnClose();
    }

    public override void Cleanup()
    {
        Localization.LanguageSelected -= OnLanguageSelected;
        if (IsEditing)
            ModApi.Preferences?.Save();
        EndPreview();
        foreach (XUiController button in actions.Keys)
            button.OnPress -= Adjust;
        foreach (XUiController button in tabs.Keys)
            button.OnPress -= SwitchPage;
        foreach (XUiController button in positions.Keys)
        {
            button.OnPress -= SelectPosition;
            button.OnHover -= HoverPosition;
        }
        if (menuButton != null)
            menuButton.OnPress -= OpenSettings;
        if (doneButton != null)
            doneButton.OnPress -= Done;
        if (resetButton != null)
            resetButton.OnPress -= Reset;
        actions.Clear();
        values.Clear();
        labels.Clear();
        tabs.Clear();
        pages.Clear();
        positions.Clear();
        base.Cleanup();
    }

    private void OpenSettings(XUiController sender, int _)
    {
        if (!IsOpen || ModApi.Preferences == null)
            return;
        opened = true;
        menu.IsVisible = false;
        ViewComponent.IsVisible = true;
        ModApi.PreviewOwner = this;
        ShowPage(SettingsPage.General);
        RefreshText();
        doneButton.SelectCursorElement(true, false);
    }

    private void SwitchPage(XUiController sender, int _)
    {
        if (!IsEditing)
            return;
        SettingsPage selected = tabs[sender].Page;
        if (selected != Page)
            ShowPage(selected);
    }

    private void ShowPage(SettingsPage selected)
    {
        ClearPositionHint();
        Page = selected;
        foreach (KeyValuePair<SettingsPage, XUiView> page in pages)
            page.Value.IsVisible = page.Key == selected;
        foreach (KeyValuePair<XUiController, (SettingsPage Page, XUiController Container)> tab in tabs)
        {
            XUiV_Button input = (XUiV_Button)tab.Key.ViewComponent;
            bool active = tab.Value.Page == selected;
            if (input.Selected == active)
                continue;
            input.Selected = active;
            tab.Value.Container.IsDirty = true;
        }
        RefreshTitle();
    }

    private void OnLanguageSelected(string language) => RefreshText();

    private void RefreshTitle() => title.SetTextIfChanged(Text.Format("wailaPageTitle", Text.Get(SettingsUi.TabId(Page))));

    private void RefreshText()
    {
        Text.Refresh(WindowGroup.Controller);
        if (ModApi.Preferences != null)
            RefreshValues();
        if (IsEditing)
            RefreshTitle();
        RefreshPositionHint();
    }

    private void Adjust(XUiController sender, int _)
    {
        if (!IsEditing || ModApi.Preferences == null || ModApi.Definition == null)
            return;
        (HudSetting setting, Adjustment direction, SettingsPage page) = actions[sender];
        if (page != Page || !SettingsUi.CanAdjust(setting, ModApi.Preferences.Current))
            return;
        DistanceStep step = DistanceStep.Normal;
        if (setting == HudSetting.Distance || setting is >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance)
        {
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                step = DistanceStep.Fine;
            else if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                step = DistanceStep.Coarse;
        }
        ApplySettings(ModApi.Preferences.Current.Adjust(setting, direction, ModApi.Definition, step));
    }

    private void Reset(XUiController sender, int _)
    {
        if (!IsEditing || ModApi.Preferences == null || ModApi.Definition == null)
            return;
        ApplySettings(SettingsUi.ResetPage(ModApi.Preferences.Current, ModApi.Definition.Defaults, Page));
    }

    private void SelectPosition(XUiController sender, int _)
    {
        if (!IsEditing || Page != SettingsPage.Layout || ModApi.Preferences == null || ModApi.Definition == null)
            return;
        ApplySettings(ModApi.Definition.PlaceAt(ModApi.Preferences.Current, positions[sender]));
    }

    private void ApplySettings(HudSettings settings)
    {
        SettingsStore preferences = ModApi.Preferences ?? throw new InvalidOperationException("Waila settings are not initialized.");
        HudSettings previous = preferences.Current;
        // Updating even an unchanged snapshot lets an explicit reset recover an invalid saved file.
        preferences.Update(settings);
        if (!ReferenceEquals(previous, preferences.Current))
            RefreshValues();
    }

    private void HoverPosition(XUiController sender, bool isOver)
    {
        if (!IsEditing || Page != SettingsPage.Layout)
            return;
        if (isOver)
        {
            if (ReferenceEquals(hoveredPosition, sender))
                return;
            hoveredPosition = sender;
            RefreshPositionHint();
        }
        else if (ReferenceEquals(hoveredPosition, sender))
            ClearPositionHint();
    }

    private void ClearPositionHint()
    {
        hoveredPosition = null;
        RefreshPositionHint();
    }

    private void RefreshPositionHint()
    {
        if (positionHint != null)
            positionHint.SetTextIfChanged(hoveredPosition == null ? SettingsUi.PositionHintText :
                Text.Format("wailaPositionHintSelected", HudDefinition.PositionLabel(positions[hoveredPosition])));
    }

    private void Done(XUiController sender, int _)
    {
        if (!IsEditing || ModApi.Preferences == null)
            return;
        if (!ModApi.Preferences.Save())
        {
            RefreshValues();
            return;
        }
        EndPreview();
        ViewComponent.IsVisible = false;
        menu.IsVisible = true;
        menuButton.SelectCursorElement(true, false);
    }

    private void EndPreview()
    {
        ClearPositionHint();
        opened = false;
        if (ReferenceEquals(ModApi.PreviewOwner, this))
            ModApi.PreviewOwner = null;
    }

    private void RefreshValues()
    {
        SettingsStore preferences = ModApi.Preferences ?? throw new InvalidOperationException("Waila settings are not initialized.");
        HudSettings current = preferences.Current;
        foreach (var value in values)
        {
            value.Value.View.SetTextIfChanged(current.DisplayValue(value.Key));
            Color colour = value.Key is >= HudSetting.ColourFull and <= HudSetting.ColourLow
                ? current.Colours.OptionColour(value.Key) : value.Value.Colour;
            SetColour(value.Value.View, SettingsUi.CanAdjust(value.Key, current) ? colour : Dimmed(colour));
        }
        foreach (var label in labels)
            SetColour(label.Value.View, SettingsUi.CanAdjust(label.Key, current) ? label.Value.Colour : Dimmed(label.Value.Colour));
        foreach (var action in actions)
            action.Key.ViewComponent.Enabled = SettingsUi.CanAdjust(action.Value.Setting, current);
        string global = HudSettings.GlobalDistanceLabel(current.MaxDistance);
        foreach (XUiV_Label range in globalRanges)
            range.SetTextIfChanged(global);
        RefreshColourStrip(current.Colours);
        (int x, int y) = SettingsUi.PositionPoint(preferences.Current.Anchor);
        if (positionMarker.Position.x != x || positionMarker.Position.y != y)
            positionMarker.Position = new Vector2i(x, y);
        status.SetTextIfChanged(preferences.Error ?? Text.Get(SettingsUi.StatusId));
    }

    private void RefreshColourStrip(HealthColours colours)
    {
        int damagedWidth = SettingsUi.ColourStripWidth - SettingsUi.FullColourWidth - SettingsUi.ColourStripGap;
        for (int band = 0; band < colourBands.Length; band++)
        {
            XUiV_Sprite sample = colourBands[band];
            sample.IsVisible = band < colours.Steps;
            if (band >= colours.Steps)
                continue;
            int left = band * (damagedWidth + SettingsUi.ColourStripGap) / colours.Steps;
            int right = (band + 1) * (damagedWidth + SettingsUi.ColourStripGap) / colours.Steps - SettingsUi.ColourStripGap;
            Vector2i position = new Vector2i(left, 0);
            Vector2i size = new Vector2i(right - left, SettingsUi.ColourStripHeight);
            if (sample.Position.x != position.x || sample.Position.y != position.y)
                sample.Position = position;
            if (sample.Size.x != size.x || sample.Size.y != size.y)
                sample.Size = size;
            Color colour = SampleColour(colours.BandColour(band), colours.Enabled);
            if (sample.Color != colour)
                sample.Color = colour;
        }
        Color full = SampleColour(colours.Full, colours.Enabled);
        if (fullColour.Color != full)
            fullColour.Color = full;
    }

    private static Color SampleColour(Color colour, bool enabled) => new Color(colour.r, colour.g, colour.b, enabled ? 0.65f : 0.2f);

    private static Color Dimmed(Color colour) => new Color(colour.r * 0.45f, colour.g * 0.45f, colour.b * 0.45f, colour.a);

    private static void SetColour(XUiV_Label label, Color colour)
    {
        if (label.Color != colour)
            label.Color = colour;
    }
}
