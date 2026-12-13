using System;
using System.Linq;
using System.Xml.Linq;

namespace Waila;

internal enum SettingsPage
{
    General,
    Targets,
    Layout,
    Effects,
    Colours,
    Controls
}

internal static class SettingsUi
{
    internal const string PanelWindowId = "wailaSettingsWindow";
    internal const string PreviewWindowId = "wailaSettingsPreview";
    internal const string MenuButtonId = "wailaSettingsButton";
    internal const string DoneId = "wailaSettingsDone";
    internal const string ResetId = "wailaSettingsReset";
    internal const string StatusId = "wailaSettingsStatus";
    internal const string TitleId = "wailaSettingsTitle";
    internal const string PositionGridId = "wailaPositionGrid";
    internal const string PositionMarkerId = "wailaPositionMarker";
    internal const string PositionHintId = "wailaPositionHint";
    internal const string ColourStripId = "wailaColourStrip";
    internal const string FullColourId = "wailaFullColour";
    internal const string BindId = "wailaBind";
    internal const string ClearBindingId = "wailaClearBinding";
    internal const string BindingValueId = "wailaBindingValue";
    internal const int ColourStripWidth = 600;
    internal const int ColourStripHeight = 6;
    internal const int ColourStripGap = 3;
    internal const int FullColourWidth = 24;
    internal static int MaximumColourBands => (int)HealthColours.StepsRange.Maximum;
    internal static string PositionHintText => Text.Get(PositionHintId);
    internal const int PositionGridSide = HudDefinition.PositionGridSide;
    internal const int PositionCellWidth = 80;
    internal const int PositionCellHeight = 40;
    internal const int PositionGridWidth = PositionGridSide * PositionCellWidth;
    internal const int PositionGridHeight = PositionGridSide * PositionCellHeight;

    private static readonly string[] pauseWindowIds = new[] { PanelWindowId, PreviewWindowId }
        .Concat(SettingsHudPreview.WindowIds).ToArray();

    internal static readonly (HudSetting Id, SettingsPage Page)[] Rows =
    {
        (HudSetting.Enabled, SettingsPage.General),
        (HudSetting.TargetName, SettingsPage.General),
        (HudSetting.HealthNumbers, SettingsPage.General),
        (HudSetting.HealthBar, SettingsPage.General),
        (HudSetting.ElementOrder, SettingsPage.General),
        (HudSetting.Distance, SettingsPage.General),
        (HudSetting.Interval, SettingsPage.General),
        (HudSetting.KeyMode, SettingsPage.Controls),
        (HudSetting.HiddenNativeBar, SettingsPage.Controls),
        (HudSetting.HiddenEffects, SettingsPage.Controls),
        (HudSetting.Anchor, SettingsPage.Layout),
        (HudSetting.Horizontal, SettingsPage.Layout),
        (HudSetting.Vertical, SettingsPage.Layout),
        (HudSetting.Scale, SettingsPage.Layout),
        (HudSetting.Blocks, SettingsPage.Targets),
        (HudSetting.Terrain, SettingsPage.Targets),
        (HudSetting.Entities, SettingsPage.Targets),
        (HudSetting.Creatures, SettingsPage.Targets),
        (HudSetting.Players, SettingsPage.Targets),
        (HudSetting.Vehicles, SettingsPage.Targets),
        (HudSetting.Drones, SettingsPage.Targets),
        (HudSetting.Turrets, SettingsPage.Targets),
        (HudSetting.Effects, SettingsPage.Effects),
        (HudSetting.EffectPlacement, SettingsPage.Effects),
        (HudSetting.EffectAlignment, SettingsPage.Effects),
        (HudSetting.EffectFlow, SettingsPage.Effects),
        (HudSetting.EffectsPerLine, SettingsPage.Effects),
        (HudSetting.EffectGap, SettingsPage.Effects),
        (HudSetting.EffectSpacing, SettingsPage.Effects),
        (HudSetting.HealthColours, SettingsPage.Colours),
        (HudSetting.ColourNumbers, SettingsPage.Colours),
        (HudSetting.ColourBar, SettingsPage.Colours),
        (HudSetting.ColourName, SettingsPage.Colours),
        (HudSetting.ColourSteps, SettingsPage.Colours),
        (HudSetting.ColourFull, SettingsPage.Colours),
        (HudSetting.ColourHigh, SettingsPage.Colours),
        (HudSetting.ColourMiddle, SettingsPage.Colours),
        (HudSetting.ColourLow, SettingsPage.Colours)
    };

    internal static readonly HudSetting[] Settings = Rows.Select(row => row.Id)
        .Concat(EntityDistances.Categories.Select(category => category.Distance)).ToArray();

    internal static SettingsPage PageFor(HudSetting setting)
    {
        foreach ((HudSetting id, SettingsPage page) in Rows)
            if (id == setting)
                return page;
        foreach ((_, HudSetting toggle, HudSetting distance, _) in EntityDistances.Categories)
            if (distance == setting)
                return PageFor(toggle);
        throw new ArgumentOutOfRangeException(nameof(setting));
    }

    internal static string PageId(SettingsPage page) => "wailaPage" + page;
    internal static string TabId(SettingsPage page) => "wailaTab" + page;
    internal static string ValueId(HudSetting setting) => "wailaValue" + setting;
    internal static string LabelId(HudSetting setting) => "wailaLabel" + setting;
    internal static string GlobalRangeId(HudSetting setting) => "wailaGlobalRange" + setting;
    internal static string ColourBandId(int band) => "wailaColourBand" + band;
    internal static string PositionButtonId(HudAnchor anchor) => "wailaPosition" + anchor;
    internal static (int X, int Y) PositionPoint(HudAnchor anchor) =>
        (PositionCellWidth / 2 + (int)Math.Round((PositionGridWidth - PositionCellWidth) * HudDefinition.HorizontalPosition(anchor)),
            -PositionCellHeight / 2 - (int)Math.Round((PositionGridHeight - PositionCellHeight) * HudDefinition.VerticalPosition(anchor)));
    internal static string ButtonId(HudSetting setting, Adjustment direction) => "waila" + setting + (direction switch
    {
        Adjustment.Decrease => "Previous",
        Adjustment.Increase => "Next",
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    });

    internal static bool CanAdjust(HudSetting setting, HudSettings settings) => setting switch
    {
        >= HudSetting.Creatures and <= HudSetting.Turrets => settings.ShowEntities,
        >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance => settings.ShowEntities,
        >= HudSetting.EffectPlacement and <= HudSetting.EffectSpacing => settings.Effects.Enabled,
        >= HudSetting.ColourNumbers and <= HudSetting.ColourLow => settings.Colours.Enabled,
        _ => true
    };

    internal static HudSettings ResetPage(HudSettings current, HudSettings defaults, SettingsPage page) => page switch
    {
        SettingsPage.General => current.With(enabled: defaults.Enabled, showTargetName: defaults.ShowTargetName,
            showHealthNumbers: defaults.ShowHealthNumbers, showHealthBar: defaults.ShowHealthBar, elementOrder: defaults.ElementOrder,
            maxDistance: defaults.MaxDistance, updateInterval: defaults.UpdateInterval),
        SettingsPage.Targets => current.With(showBlocks: defaults.ShowBlocks, includeTerrain: defaults.IncludeTerrain,
            showEntities: defaults.ShowEntities, showCreatures: defaults.ShowCreatures, showPlayers: defaults.ShowPlayers,
            showVehicles: defaults.ShowVehicles, showDrones: defaults.ShowDrones, showTurrets: defaults.ShowTurrets, distances: defaults.Distances),
        SettingsPage.Layout => current.With(anchor: defaults.Anchor, x: defaults.X, y: defaults.Y, scale: defaults.Scale),
        SettingsPage.Effects => current.With(effects: defaults.Effects),
        SettingsPage.Colours => current.With(colours: defaults.Colours),
        SettingsPage.Controls => current.With(binding: defaults.Binding, keyMode: defaults.KeyMode,
            showNativeBarWhenHidden: defaults.ShowNativeBarWhenHidden, keepEffectsWhenHidden: defaults.KeepEffectsWhenHidden),
        _ => throw new ArgumentOutOfRangeException(nameof(page))
    };

    public static bool Inject(XDocument document, HudDefinition definition, string hudController, bool modern)
    {
        XElement? root = document.Root;
        if (root?.Name == "windows")
        {
            XElement? menu = root.Elements("window").SingleOrDefault(element => HudDefinition.HasName(element, "ingameMenu"));
            if (menu == null)
                return false;
            XElement grid = menu.Descendants("grid").SingleOrDefault(element => HudDefinition.HasName(element, "buttons"))
                ?? throw new FormatException("Waila could not find the pause menu's button grid.");
            UiTheme theme = NativeUi.Theme(document, modern);
            string panelController = typeof(SettingsPanel).AssemblyQualifiedName!;
            bool panelExists = root.Elements("window").Any(element => HudDefinition.HasName(element, PanelWindowId));
            if (menu.Descendants().Any(element => HudDefinition.HasName(element, MenuButtonId)) && !panelExists)
                throw new FormatException("Waila's settings button name conflicts with an existing pause-menu element.");
            bool changed = HudDefinition.AddWindow(root, CreatePanel(modern, panelController, theme));
            XElement preview = definition.CreateWindow(hudController, modern, preview: true);
            if (theme == UiTheme.UndeadLegacy)
                preview.Add(TargetEffects.CreatePreview());
            changed |= HudDefinition.AddWindow(root, preview);
            changed |= SettingsHudPreview.Inject(root, modern);
            if (!menu.Descendants().Any(element => HudDefinition.HasName(element, MenuButtonId)))
            {
                XElement options = grid.Elements().SingleOrDefault(element => HudDefinition.HasName(element, "btnOptions"))
                    ?? throw new FormatException("Waila could not find the pause menu's Options button.");
                XElement button = new XElement(options);
                button.SetAttributeValue("name", MenuButtonId);
                button.SetAttributeValue("caption", string.Empty);
                button.Attribute("caption_key")?.Remove();
                button.Attribute("text")?.Remove();
                options.AddAfterSelf(button);
                if (grid.Attribute("rows") != null)
                    grid.SetAttributeValue("rows", Math.Max(XmlConfig.ReadInt(grid, "rows"), grid.Elements().Count()));
                changed = true;
            }
            return changed;
        }
        return root?.Name == "xui" && NativeUi.AddWindowReferences(root, "ingameMenu", pauseWindowIds);
    }

    private static XElement CreatePanel(bool modern, string controller, UiTheme theme)
    {
        bool modernStyle = theme == UiTheme.VanillaModern;
        int height = modernStyle ? 640 : 680;
        XElement title = NativeUi.Label(TitleId, string.Empty, 20, modernStyle ? -12 : -10, 600, modernStyle ? 32 : 38, modernStyle ? 28 : 32);
        if (modernStyle)
        {
            title.SetAttributeValue("color", NativeUi.ModernAccentColour);
            title.SetAttributeValue("upper_case", true);
        }
        XElement window = new XElement("window", new XAttribute("name", PanelWindowId), new XAttribute("controller", controller),
            new XAttribute("anchor", HudDefinition.AnchorName(HudAnchor.Right, modern)), new XAttribute("pos", NativeUi.Pair(-664, height / 2)),
            new XAttribute("width", 640), new XAttribute("height", height), new XAttribute("depth", 200),
            new XAttribute("cursor_area", true), new XAttribute("fade_window", false),
            NativeUi.Frame(640, height, modernStyle ? 54 : theme == UiTheme.UndeadLegacy ? 60 : 46, theme), title);
        const int targetLabelWidth = 220;
        const int targetToggleX = 256;
        const int targetToggleWidth = 142;
        const int targetRangeX = 418;
        const int targetRangeWidth = 202;
        SettingsPage[] pages = (SettingsPage[])Enum.GetValues(typeof(SettingsPage));
        int tabWidth = 600 / pages.Length;
        int tabHeight = modernStyle ? 44 : 54;
        XElement tabBar = new XElement("rect", new XAttribute("name", "wailaTabs"), new XAttribute("pos", modernStyle ? "20,-76" : "20,-72"),
            new XAttribute("width", 600), new XAttribute("height", tabHeight));
        if (theme == UiTheme.VanillaLegacy)
            tabBar.Add(NativeUi.Sprite("menu_empty3px", "0,0,0,150", 600, 39));
        else if (theme == UiTheme.VanillaModern)
            tabBar.Add(NativeUi.Sprite("menu_empty", "228,18,21,64", 600, tabHeight),
                NativeUi.Sprite("menu_empty", NativeUi.ModernAccentColour, 600, 1),
                NativeUi.Sprite("menu_empty", NativeUi.ModernAccentColour, 600, 1, 0, 1 - tabHeight));
        window.Add(tabBar);
        foreach (SettingsPage page in pages)
        {
            tabBar.Add(NativeUi.Tab(TabId(page), (int)page * tabWidth, 0, tabWidth - (modernStyle ? 8 : 2), theme));
            XElement content = new XElement("rect", new XAttribute("name", PageId(page)), new XAttribute("visible", false));
            var rows = Rows.Where(row => row.Page == page).ToArray();
            bool targets = page == SettingsPage.Targets;
            bool layout = page == SettingsPage.Layout;
            int labelFont = modernStyle ? 24 : 26;
            if (targets)
                labelFont -= 2;
            int firstRow = targets ? 168 : layout ? 376 : page == SettingsPage.Controls ? 264 : 136;
            const int lastRow = 500;
            int spacing = Math.Min(modernStyle ? 40 : 44, (lastRow - firstRow) / Math.Max(1, rows.Length - 1));
            if (targets)
                content.Add(NativeUi.LocalizedLabel("wailaTargetCategoryHeading", "wailaTargetCategoryHeading", 20, -130, targetLabelWidth, 24, 20, "left"),
                    NativeUi.LocalizedLabel("wailaTargetVisibilityHeading", "wailaTargetVisibilityHeading", targetToggleX, -130, targetToggleWidth, 24, 20, "center"),
                    NativeUi.LocalizedLabel("wailaTargetRangeHeading", "wailaTargetRangeHeading", targetRangeX, -130, targetRangeWidth, 24, 20, "center"));
            if (layout)
                content.Add(NativeUi.Label(PositionHintId, string.Empty, 20, -138, 600, 24, 20, "center"),
                    PositionPicker(theme));
            if (page == SettingsPage.Controls)
                content.Add(NativeUi.LocalizedLabel("wailaBindingLabel", "wailaBindingLabel", 20, -138, 280, 32, labelFont,
                        modernStyle ? "left" : "right"),
                    NativeUi.Label(BindingValueId, string.Empty, 320, -138, 300, 32, 20, "center"),
                    NativeUi.Button(BindId, 320, -184, 140, theme), NativeUi.Button(ClearBindingId, 480, -184, 140, theme),
                    NativeUi.LocalizedLabel("wailaControlsNote", "wailaControlsNote", 20, -414, 600, 110, 18));
            int index = 0;
            foreach ((HudSetting id, _) in rows)
            {
                int y = -firstRow - index++ * spacing;
                if (modernStyle)
                    content.Add(NativeUi.Sprite("menu_empty", "64,64,64,180", 600, 1, 20, y - 36));
                if (id == HudSetting.Anchor)
                    content.Add(Selector(id, y, modern, theme, 20, 600));
                else
                {
                    int indent = targets && id is >= HudSetting.Creatures and <= HudSetting.Turrets ? 16 : 0;
                    content.Add(NativeUi.LocalizedLabel(LabelId(id), LabelId(id), 20 + indent, y - 3,
                            targets ? targetLabelWidth - indent : 280, 32, labelFont,
                            targets || modernStyle ? "left" : "right"),
                        targets ? Selector(id, y, modern, theme, targetToggleX, targetToggleWidth) : Selector(id, y, modern, theme));
                }
                if (targets)
                {
                    HudSetting? distance = null;
                    foreach ((_, HudSetting toggle, HudSetting range, _) in EntityDistances.Categories)
                        if (toggle == id)
                            distance = range;
                    if (distance.HasValue)
                        content.Add(Selector(distance.Value, y, modern, theme, targetRangeX, targetRangeWidth));
                    else if (id is HudSetting.Blocks or HudSetting.Terrain)
                        content.Add(NativeUi.Label(GlobalRangeId(id), string.Empty, targetRangeX, y - 3, targetRangeWidth, 30, modernStyle ? 24 : 26, "center"));
                    else if (id == HudSetting.Entities)
                        content.Add(NativeUi.LocalizedLabel("wailaEntityRanges", "wailaEntityRanges", targetRangeX, y - 3, targetRangeWidth, 30, 20, "center"));
                }
            }
            if (page == SettingsPage.Effects)
                content.Add(NativeUi.LocalizedLabel("wailaEffectsNote", theme == UiTheme.UndeadLegacy ? "wailaEffectsNoteUl" : "wailaEffectsNoteVanilla", 20, modernStyle ? -460 : -490, 600, 56, modernStyle ? 18 : 20));
            if (page == SettingsPage.Colours)
                content.Add(ColourStrip(modernStyle), NativeUi.LocalizedLabel("wailaColoursNote", "wailaColoursNote", 20, modernStyle ? -514 : -550, 600, 18, modernStyle ? 14 : 16));
            window.Add(content);
        }
        int footerWidth = modernStyle ? 200 : 280;
        int footerY = modernStyle ? -552 : -574;
        if (modernStyle)
            window.Add(NativeUi.Sprite("menu_empty", "64,64,64,180", 600, 1, 20, footerY + 12));
        window.Add(NativeUi.Button(ResetId, 20, footerY, footerWidth, theme),
            NativeUi.Button(DoneId, 620 - footerWidth, footerY, footerWidth, theme),
            NativeUi.Label(StatusId, string.Empty, 20, modernStyle ? -604 : -638, 600, modernStyle ? 28 : 38, modernStyle ? 16 : 18));
        return window;
    }

    private static XElement ColourStrip(bool modern)
    {
        XElement strip = new XElement("rect", new XAttribute("name", ColourStripId), new XAttribute("pos", modern ? "20,-500" : "20,-538"),
            new XAttribute("width", ColourStripWidth), new XAttribute("height", ColourStripHeight));
        for (int band = 0; band < MaximumColourBands; band++)
            strip.Add(ColourSample(ColourBandId(band), 1, 0));
        strip.Add(ColourSample(FullColourId, FullColourWidth, ColourStripWidth - FullColourWidth));
        return strip;
    }

    private static XElement ColourSample(string name, int width, int x)
    {
        XElement sprite = NativeUi.Sprite("menu_empty", "255,255,255,166", width, ColourStripHeight, x);
        sprite.SetAttributeValue("name", name);
        sprite.SetAttributeValue("foregroundlayer", true);
        return sprite;
    }

    private static XElement PositionPicker(UiTheme theme)
    {
        XElement grid = new XElement("rect", new XAttribute("name", PositionGridId), new XAttribute("pos", "120,-168"),
            new XAttribute("width", PositionGridWidth), new XAttribute("height", PositionGridHeight),
            NativeUi.Sprite("menu_empty", "0,0,0,115", PositionGridWidth, PositionGridHeight));
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
        {
            (int x, int y) = PositionPoint(anchor);
            XElement button = new XElement("button", new XAttribute("name", PositionButtonId(anchor)),
                new XAttribute("sprite", "menu_empty"), new XAttribute("type", "sliced"),
                new XAttribute("pos", NativeUi.Pair(x, y)), new XAttribute("size", NativeUi.Pair(PositionCellWidth, PositionCellHeight)),
                new XAttribute("pivot", "center"), new XAttribute("depth", 3), new XAttribute("on_press", true),
                new XAttribute("defaultcolor", "255,255,255,16"), new XAttribute("hovercolor", "255,255,255,64"),
                new XAttribute("sound", theme == UiTheme.UndeadLegacy ? "[sfx_btn_basic_1]" : "[paging_click]"));
            if (theme == UiTheme.VanillaModern)
                button.SetAttributeValue("hoverscale", 1f);
            grid.Add(button);
        }
        for (int index = 1; index < PositionGridSide; index++)
        {
            foreach (XElement guide in new[]
            {
                NativeUi.Sprite("menu_empty", "255,255,255,40", PositionGridWidth, 1, 0, -index * PositionCellHeight),
                NativeUi.Sprite("menu_empty", "255,255,255,40", 1, PositionGridHeight, index * PositionCellWidth)
            })
            {
                guide.SetAttributeValue("depth", 4);
                guide.SetAttributeValue("foregroundlayer", true);
                grid.Add(guide);
            }
        }
        (int selectedX, int selectedY) = PositionPoint(HudSettings.Defaults.Anchor);
        const int markerSize = 16;
        XElement marker = NativeUi.Sprite("menu_empty", "255,190,64,255", markerSize, markerSize, selectedX, selectedY);
        marker.SetAttributeValue("name", PositionMarkerId);
        marker.SetAttributeValue("pivot", "center");
        marker.SetAttributeValue("depth", 5);
        marker.SetAttributeValue("foregroundlayer", true);
        grid.Add(marker);
        return grid;
    }

    internal static string HintKey(HudSetting setting) => setting is >= HudSetting.CreaturesDistance and <= HudSetting.TurretsDistance
        ? "wailaHintCategoryDistance" : "wailaHint" + setting;

    private static XElement Selector(HudSetting setting, int y, bool modern, UiTheme theme, int x = 320, int width = 300)
    {
        bool ul = theme == UiTheme.UndeadLegacy;
        bool modernStyle = theme == UiTheme.VanillaModern;
        XElement selector = new XElement("rect", new XAttribute("pos", NativeUi.Pair(x, y)),
            new XAttribute("width", width), new XAttribute("height", 34));
        selector.Add(ul ? new XElement("sprite", new XAttribute("style", "inputOption"),
                new XAttribute("pos", "0,0"), new XAttribute("size", NativeUi.Pair(width, 34)))
            : NativeUi.Sprite("menu_empty", "[black]", width - 72, modernStyle ? 32 : 34, 36));
        if (modernStyle)
            selector.Add(NativeUi.Sprite("menu_empty", "180,180,180,255", width - 72, 1, 36, -31));
        XElement value = NativeUi.Label(ValueId(setting), string.Empty, ul ? 41 : 36, modernStyle ? -2 : -3,
            width - (ul ? 82 : 72), modernStyle ? 28 : 30, setting == HudSetting.KeyMode ? 20 : modernStyle ? 24 : 26, "center");
        selector.Add(value);
        foreach (Adjustment direction in new[] { Adjustment.Decrease, Adjustment.Increase })
        {
            bool previous = direction == Adjustment.Decrease;
            XElement arrow = new XElement("button", new XAttribute("name", ButtonId(setting, direction)),
                new XAttribute("style", ul ? "ulmButton30x30" : "icon30px, press, hover"),
                new XAttribute("pos", NativeUi.Pair(previous ? (ul ? 22 : 17) : width - (ul ? 23 : 17), -17)),
                new XAttribute("sprite", ul ? "ui_btn_30x30_next_n" : modern ? "ui3_symbol_arrow" : "ui_game_symbol_arrow_menu"),
                new XAttribute("pivot", "center"), new XAttribute("tooltip", string.Empty), new XAttribute(Text.TooltipAttribute, HintKey(setting)),
                new XAttribute("disabledcolor", "110,110,110,160"),
                new XAttribute("sound", ul ? previous ? "[sfx_btn_prev]" : "[sfx_btn_next]" : "[paging_click]"));
            if (ul)
            {
                arrow.SetAttributeValue("size", "34,34");
                arrow.SetAttributeValue("hoversprite", "ui_btn_30x30_next_h");
                arrow.SetAttributeValue("disabledsprite", "ui_btn_30x30_next_n");
            }
            else
            {
                arrow.SetAttributeValue("width", modern ? 18 : 30);
                arrow.SetAttributeValue("height", modern ? 18 : 30);
                if (modernStyle)
                {
                    arrow.SetAttributeValue("hoverscale", 1f);
                    arrow.SetAttributeValue("defaultcolor", "[white]");
                    arrow.SetAttributeValue("hovercolor", NativeUi.ModernAccentColour);
                }
            }
            bool pointsRightByDefault = ul || modern;
            if (previous == pointsRightByDefault)
                arrow.SetAttributeValue("flip", "Horizontally");
            selector.Add(arrow);
        }
        return selector;
    }
}
