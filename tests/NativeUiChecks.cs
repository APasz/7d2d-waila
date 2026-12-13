using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Waila;

internal static class NativeUiChecks
{
    internal const float MinimumWidgetAlpha = 0.001f;

    internal static void Run(XDocument windows, HudDefinition definition, string gameDirectory, bool modern, Action<bool, string> check)
    {
        string common = Path.Combine(gameDirectory, "Data/Config/XUi_Common");
        List<XDocument> sources = new List<XDocument>
        {
            XDocument.Load(Path.Combine(common, modern ? "templates.xml" : "controls.xml")),
            XDocument.Load(Path.Combine(common, "styles.xml"))
        };
        bool ul = NativeUi.Theme(windows, modern) == UiTheme.UndeadLegacy;
        if (ul)
        {
            common = Path.Combine(gameDirectory, "Mods/UndeadLegacy/Config/XUi_Common");
            sources.Add(XDocument.Load(Path.Combine(common, "controls.xml")));
            sources.Add(XDocument.Load(Path.Combine(common, "styles.xml")));
        }
        XElement[] native = sources.SelectMany(source => source.Descendants()).ToArray();
        XElement[] controls = native.Where(element => element.Parent?.Name == "controls" || element.Parent?.Name == "templates" ||
            (element.Parent?.Name == "append" && (string?)element.Parent.Attribute("xpath") == "/controls")).ToArray();
        HashSet<string> primitives = new HashSet<string>(StringComparer.Ordinal)
        {
            "window", "rect", "sprite", "texture", "label", "button", "grid"
        };
        HashSet<string> templates = new HashSet<string>(StringComparer.Ordinal);
        HashSet<(string Name, string Type)> styles = new HashSet<(string, string)>();
        foreach (XElement element in windows.Descendants().Where(element =>
            HudDefinition.HasName(element, definition.WindowName) || HudDefinition.HasName(element, SettingsUi.PanelWindowId) ||
            HudDefinition.HasName(element, SettingsUi.PreviewWindowId) || HudDefinition.HasName(element, SettingsUi.MenuButtonId) ||
            SettingsHudPreview.WindowIds.Any(id => HudDefinition.HasName(element, id))))
            Visit(element);

        foreach (string name in new[] { "simplebutton" }.Concat(ul ? new[] { "ulmMenuButton" } : Array.Empty<string>()))
        {
            XElement template = controls.Last(element => element.Name == name);
            XElement container = template.Element("rect")!;
            XElement button = container.Descendants("button").Single();
            string? inputId = (string?)button.Attribute("name") ?? native.Where(element => element.Name == "style" &&
                (string?)element.Attribute("name") == (string?)button.Attribute("style") && (string?)element.Attribute("type") == "button")
                .SelectMany(element => element.Elements("style_entry")).Where(entry => (string?)entry.Attribute("name") == "name")
                .Select(entry => (string?)entry.Attribute("value")).LastOrDefault();
            check((string?)container.Attribute("controller") == "SimpleButton" && inputId == "clickable" &&
                container.Descendants("label").Any(label => (string?)label.Attribute("text") == "${caption}"),
                $"{name} must expose the native clickable child and plain-text caption that Waila uses.");
            if (modern)
                check(float.Parse(StyleValue(button, "hoverscale"), CultureInfo.InvariantCulture) == 1f,
                    "Native footer button templates must also override 3.5's growing button style.");
        }
        XElement[] tabs = Enum.GetValues(typeof(SettingsPage)).Cast<SettingsPage>().Select(page => windows.Descendants()
            .Single(element => HudDefinition.HasName(element, SettingsUi.TabId(page)))).ToArray();
        int stride = int.Parse(tabs[1].Attribute("pos")!.Value.Split(',')[0], CultureInfo.InvariantCulture) -
            int.Parse(tabs[0].Attribute("pos")!.Value.Split(',')[0], CultureInfo.InvariantCulture);
        if (ul)
        {
            foreach (XElement tab in tabs)
            {
                int width = XmlConfig.ReadInt(tab, "width");
                XElement input = tab.Element("button")!;
                check(StyleWidth(input) <= width && width <= stride && XmlConfig.ReadInt(tab.Element("label")!, "width") <= width &&
                    (string?)input.Attribute("sprite") == "ui_btn_tab_248" &&
                    (string?)input.Attribute("selectedsprite") == "ui_btn_tab_248_s" &&
                    (string?)input.Attribute("hoversprite") == "ui_btn_tab_248_h",
                    "UL's tabs reuse its native tab states and fit without overlapping adjacent tabs.");
            }
        }
        else if (!modern)
        {
            XDocument menu = XDocument.Load(Path.Combine(gameDirectory, "Data/Config/XUi_Menu/windows.xml"));
            XElement nativeTab = menu.Descendants("window").Single(element => HudDefinition.HasName(element, "optionsVideo"))
                .Descendants("simplebutton").First(element => HudDefinition.HasName(element, "tabButton"));
            XElement template = controls.Last(element => element.Name == "simplebutton");
            check((string?)template.Attribute("enabled_font_color") == "[labelColor]" &&
                (string?)template.Element("rect")!.Attribute("enabled_font_color") is null or "${enabled_font_color}",
                "Native tab templates retain their font colour and pass it to legacy controllers when required.");
            foreach (XElement tab in tabs)
            {
                XElement button = tab.Element("simplebutton")!;
                check(button != null && new[] { "height", "bordercolor", "defaultcolor", "selectedsprite", "selectedcolor", "foregroundlayer" }
                    .All(attribute => (string?)button.Attribute(attribute) == (string?)nativeTab.Attribute(attribute)),
                    "Legacy tabs use the same native template, height, colours and selection style as vanilla Video options.");
                XElement separator = tab.Element("sprite")!;
                check(XmlConfig.ReadInt(tab, "width") == stride && XmlConfig.ReadInt(button!, "width") + XmlConfig.ReadInt(separator, "width") == stride &&
                    (string?)separator.Attribute("color") == "[black]" && (string?)separator.Attribute("pos") == NativeUi.Pair(stride - 2, 0),
                    "Legacy tabs have black separators and fit within adjacent input boundaries.");
            }
        }
        else
        {
            XElement panel = windows.Descendants("window").Single(element => HudDefinition.HasName(element, SettingsUi.PanelWindowId));
            foreach (XElement button in panel.Descendants("button"))
                check(float.Parse(StyleValue(button, "hoverscale"), CultureInfo.InvariantCulture) == 1f,
                    "Modern settings inputs must keep their visual and hit bounds fixed on hover, including inherited native button styles.");
            foreach (XElement tab in tabs)
            {
                XElement input = tab.Element("button")!;
                check(new[] { "defaultcolor", "hovercolor", "selectedcolor" }.All(attribute => Alpha(input, attribute) > MinimumWidgetAlpha),
                    "Modern tab inputs must remain visible to NGUI's alpha-gated mouse hit testing in every state.");
                check(XmlConfig.ReadInt(input, "width") <= stride && (string?)input.Attribute("defaultcolor") == "[white]" &&
                    (string?)input.Attribute("hovercolor") == "[white]" && (string?)input.Attribute("selectedcolor") == "228,18,21,255" &&
                    new[] { "sprite", "hoversprite", "selectedsprite" }.All(attribute => (string?)input.Attribute(attribute) == "ui3_border_fade_U") &&
                    (string?)input.Attribute("fillcenter") == "{% hovered or selected }" && !tab.Elements("sprite").Any(),
                    "Modern tabs share one visible input and native fading underline with white inactive and red selected states.");
                XElement label = tab.Element("label")!;
                int inputTop = -int.Parse(input.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
                int captionTop = -int.Parse(label.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
                check(inputTop >= 0 && inputTop + XmlConfig.ReadInt(input, "height") <= XmlConfig.ReadInt(tab, "height") &&
                    captionTop >= inputTop && captionTop + XmlConfig.ReadInt(label, "height") <= inputTop + XmlConfig.ReadInt(input, "height") &&
                    XmlConfig.ReadInt(label, "width") <= XmlConfig.ReadInt(input, "width") &&
                    XmlConfig.ReadInt(input, "depth") > 0 && XmlConfig.ReadInt(label, "depth") > XmlConfig.ReadInt(input, "depth"),
                    "Modern tab inputs contain their captions, fit the tab strip and draw between the background and text.");
            }
        }
        XElement positionGrid = windows.Descendants("rect").Single(element => HudDefinition.HasName(element, SettingsUi.PositionGridId));
        XElement[] points = positionGrid.Elements("button").ToArray();
        XElement marker = positionGrid.Elements("sprite").Single(element => HudDefinition.HasName(element, SettingsUi.PositionMarkerId));
        check(points.Length == Enum.GetValues(typeof(HudAnchor)).Length && points.Length == SettingsUi.PositionGridSide * SettingsUi.PositionGridSide &&
            (bool?)marker.Attribute("foregroundlayer") == true && XmlConfig.ReadInt(marker, "depth") > points.Max(point => XmlConfig.ReadInt(point, "depth")),
            "The picker has exactly one input per preset and reuses one selection marker.");
        int gridWidth = XmlConfig.ReadInt(positionGrid, "width");
        int gridHeight = XmlConfig.ReadInt(positionGrid, "height");
        HashSet<(int X, int Y)> locations = new HashSet<(int, int)>();
        List<(int Left, int Right, int Top, int Bottom)> cells = new List<(int, int, int, int)>();
        int coveredArea = 0;
        foreach (HudAnchor anchor in Enum.GetValues(typeof(HudAnchor)))
        {
            XElement point = points.Single(element => HudDefinition.HasName(element, SettingsUi.PositionButtonId(anchor)));
            int[] pointPosition = point.Attribute("pos")!.Value.Split(',').Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray();
            int[] size = point.Attribute("size")!.Value.Split(',').Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray();
            check(size[0] * SettingsUi.PositionGridSide == gridWidth && size[1] * SettingsUi.PositionGridSide == gridHeight &&
                locations.Add((pointPosition[0], pointPosition[1])) &&
                pointPosition[0] - size[0] / 2 >= 0 && pointPosition[0] + size[0] / 2 <= gridWidth &&
                pointPosition[1] + size[1] / 2 <= 0 && pointPosition[1] - size[1] / 2 >= -gridHeight &&
                Math.Abs((float)(pointPosition[0] - size[0] / 2) / (gridWidth - size[0]) - HudDefinition.HorizontalPosition(anchor)) < 0.001f &&
                Math.Abs((float)(-pointPosition[1] - size[1] / 2) / (gridHeight - size[1]) - HudDefinition.VerticalPosition(anchor)) < 0.001f &&
                (string?)point.Attribute("pivot") == "center" && (bool?)point.Attribute("on_press") == true &&
                string.IsNullOrEmpty((string?)point.Attribute("tooltip")) && point.Attribute("tooltip_key") == null,
                "Every preset uses a whole grid cell and native press input, with no cursor-following tooltip.");
            int left = pointPosition[0] - size[0] / 2;
            int right = pointPosition[0] + size[0] / 2;
            int top = pointPosition[1] + size[1] / 2;
            int bottom = pointPosition[1] - size[1] / 2;
            check(cells.All(cell => left >= cell.Right || right <= cell.Left || top <= cell.Bottom || bottom >= cell.Top),
                "Adjacent picker inputs share boundaries without overlapping.");
            cells.Add((left, right, top, bottom));
            coveredArea += size[0] * size[1];
        }
        check(coveredArea == gridWidth * gridHeight, "Picker inputs cover the entire grid without gaps.");
        check(positionGrid.Elements().Where(element => element.Name != "button").All(element =>
            !element.Attributes().Any(attribute => attribute.Name.LocalName.StartsWith("on_", StringComparison.Ordinal) && attribute.Value == "true") &&
            element.Attribute("tooltip") == null && element.Attribute("tooltip_key") == null),
            "The selection marker, background and guides cannot intercept cell hover or clicks.");
        XElement layoutPage = positionGrid.Parent!;
        XElement hint = layoutPage.Elements("label").Single(element => HudDefinition.HasName(element, SettingsUi.PositionHintId));
        int gridTop = int.Parse(positionGrid.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
        int hintTop = int.Parse(hint.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
        check(hintTop - XmlConfig.ReadInt(hint, "height") > gridTop && XmlConfig.ReadInt(hint, "width") == 600 &&
            (string?)hint.Attribute("text") == string.Empty,
            "The picker reserves a fixed full-width hint above the grid.");
        XElement positionValue = layoutPage.Elements("rect").Single(element => element.Elements("label")
            .Any(label => HudDefinition.HasName(label, SettingsUi.ValueId(HudSetting.Anchor))));
        int gridBottom = int.Parse(positionGrid.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture) - gridHeight;
        int labelTop = int.Parse(positionValue.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
        check(gridBottom > labelTop && XmlConfig.ReadInt(positionValue, "width") == 600,
            "The full directional name sits below the grid with enough room for compound quarter names.");
        XElement settings = windows.Descendants("window").Single(element => HudDefinition.HasName(element, SettingsUi.PanelWindowId));
        XElement footer = settings.Elements().Single(element => HudDefinition.HasName(element, SettingsUi.ResetId));
        int footerTop = int.Parse(footer.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
        foreach (SettingsPage page in Enum.GetValues(typeof(SettingsPage)))
        {
            XElement content = windows.Descendants("rect").Single(element => HudDefinition.HasName(element, SettingsUi.PageId(page)));
            XElement[] selectors = content.Elements("rect").Where(element => element.Elements("label").Any(label =>
                ((string?)label.Attribute("name"))?.StartsWith("wailaValue", StringComparison.Ordinal) == true)).ToArray();
            for (int index = 0; index < selectors.Length; index++)
            {
                XElement selector = selectors[index];
                int x = int.Parse(selector.Attribute("pos")!.Value.Split(',')[0], CultureInfo.InvariantCulture);
                int y = int.Parse(selector.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
                int width = XmlConfig.ReadInt(selector, "width");
                XElement background = selector.Element("sprite")!;
                int height = ul ? int.Parse(background.Attribute("size")!.Value.Split(',')[1], CultureInfo.InvariantCulture)
                    : XmlConfig.ReadInt(background, "height");
                check(x >= 20 && x + width <= 620 && y - height > footerTop && XmlConfig.ReadInt(selector, "height") >= height,
                    "Settings selectors and native option backgrounds fit inside the panel and leave space before the footer.");
                foreach (XElement arrow in selector.Elements("button"))
                {
                    int[] position = arrow.Attribute("pos")!.Value.Split(',').Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray();
                    int[] dimensions = ul ? arrow.Attribute("size")!.Value.Split(',').Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray()
                        : new[] { XmlConfig.ReadInt(arrow, "width"), XmlConfig.ReadInt(arrow, "height") };
                    check(position[0] - dimensions[0] / 2 >= 0 && position[0] + dimensions[0] / 2 <= width &&
                        position[1] + dimensions[1] / 2 <= 0 && position[1] - dimensions[1] / 2 >= -XmlConfig.ReadInt(selector, "height"),
                        "Native arrow hit areas stay inside their option row, including UL's fixed-size styles.");
                }
                for (int previous = 0; previous < index; previous++)
                {
                    XElement other = selectors[previous];
                    int otherX = int.Parse(other.Attribute("pos")!.Value.Split(',')[0], CultureInfo.InvariantCulture);
                    int otherY = int.Parse(other.Attribute("pos")!.Value.Split(',')[1], CultureInfo.InvariantCulture);
                    check(x >= otherX + XmlConfig.ReadInt(other, "width") || x + width <= otherX ||
                        y - height >= otherY || y <= otherY - XmlConfig.ReadInt(other, "height"),
                        "Settings selectors do not overlap across rows or columns.");
                }
            }
        }

        int StyleWidth(XElement element)
        {
            if (element.Attribute("size") is XAttribute explicitSize)
                return int.Parse(explicitSize.Value.Split(',')[0], CultureInfo.InvariantCulture);
            if (element.Attribute("width") is XAttribute explicitWidth)
                return int.Parse(explicitWidth.Value, CultureInfo.InvariantCulture);
            string style = element.Attribute("style")!.Value;
            string size = native.Last(candidate => candidate.Name == "style" && (string?)candidate.Attribute("name") == style &&
                (string?)candidate.Attribute("type") == element.Name.LocalName).Elements("style_entry")
                .Single(entry => (string?)entry.Attribute("name") == "size").Attribute("value")!.Value;
            return int.Parse(size.Split(',')[0], CultureInfo.InvariantCulture);
        }

        float Alpha(XElement element, string attribute)
        {
            string colour = XmlConfig.RequiredAttribute(element, attribute);
            if (colour.StartsWith("[", StringComparison.Ordinal) && colour.EndsWith("]", StringComparison.Ordinal))
            {
                string key = colour.Substring(1, colour.Length - 2);
                colour = native.Last(entry => entry.Name == "style_entry" && entry.Parent?.Name == "global" &&
                    (string?)entry.Attribute("name") == key).Attribute("value")!.Value;
            }
            string[] channels = colour.Split(',');
            if (channels.Length is not 3 and not 4)
                throw new FormatException("Native input colours must specify RGB or RGBA channels.");
            return channels.Length == 3 ? 1f : byte.Parse(channels[3], CultureInfo.InvariantCulture) / 255f;
        }

        string StyleValue(XElement element, string attribute)
        {
            if (element.Attribute(attribute) is XAttribute explicitValue)
                return explicitValue.Value;
            string[] names = ((string?)element.Attribute("style") ?? string.Empty).Split(',');
            foreach (string name in names.Reverse())
            {
                XElement? entry = native.LastOrDefault(style => style.Name == "style" &&
                    (string?)style.Attribute("type") == element.Name.LocalName && (string?)style.Attribute("name") == name.Trim())?
                    .Elements("style_entry").LastOrDefault(candidate => (string?)candidate.Attribute("name") == attribute);
                if (entry != null)
                    return XmlConfig.RequiredAttribute(entry, "value");
            }
            XElement? fallback = native.LastOrDefault(style => style.Name == "style" && style.Attribute("name") == null &&
                (string?)style.Attribute("type") == element.Name.LocalName)?.Elements("style_entry")
                .LastOrDefault(entry => (string?)entry.Attribute("name") == attribute);
            return fallback != null ? XmlConfig.RequiredAttribute(fallback, "value")
                : throw new FormatException($"Missing native {element.Name} attribute '{attribute}'.");
        }

        void Visit(XElement element)
        {
            string tag = element.Name.LocalName;
            foreach (string style in ((string?)element.Attribute("style") ?? string.Empty).Split(',').Select(value => value.Trim()).Where(value => value.Length > 0))
                if (styles.Add((style, tag)))
                    check(native.Any(candidate => candidate.Name == "style" && (string?)candidate.Attribute("name") == style &&
                        (candidate.Attribute("type") == null || (string?)candidate.Attribute("type") == tag)),
                        $"Missing native {tag} style '{style}' in {gameDirectory}.");
            if (!primitives.Contains(tag))
            {
                XElement? template = controls.LastOrDefault(candidate => candidate.Name == tag);
                check(template != null, $"Missing native control '{tag}' in {gameDirectory}.");
                if (templates.Add(tag))
                    foreach (XElement child in template!.Elements())
                        Visit(child);
            }
            foreach (XElement child in element.Elements())
                Visit(child);
        }
    }
}
