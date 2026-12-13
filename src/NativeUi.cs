using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;

namespace Waila;

internal enum UiTheme
{
    VanillaLegacy,
    VanillaModern,
    UndeadLegacy
}

/// <summary>Per-controller native viewport anchors, refreshed when their UI or transforms are replaced.</summary>
internal struct ViewportAnchors
{
    private XUi? owner;
    private Transform? topLeft;
    private Transform? bottomRight;

    internal (Transform TopLeft, Transform BottomRight) Read(XUi? ui)
    {
        if (ui == null)
            throw new FormatException("Missing Waila player UI.");
        if (!ReferenceEquals(owner, ui) || !topLeft || !bottomRight)
        {
            // The native registry works across UI generations, independently of transform names and hierarchy.
            UIAnchor upper = ui.GetAnchor(UIAnchor.Side.TopLeft);
            UIAnchor lower = ui.GetAnchor(UIAnchor.Side.BottomRight);
            if (!upper || !lower)
                throw new FormatException("Waila could not find the UI viewport anchors.");
            topLeft = upper.transform;
            bottomRight = lower.transform;
            owner = ui;
        }
        return (topLeft!, bottomRight!);
    }
}

internal static class NativeUi
{
    internal const int MaximumDimension = 4000;
    internal const string ModernAccentColour = "228,18,21,255";

    internal static UiTheme Theme(XDocument document, bool modern) => document.Descendants("ulmMenuButton").Any()
        ? UiTheme.UndeadLegacy : modern ? UiTheme.VanillaModern : UiTheme.VanillaLegacy;

    internal static bool AddWindowReferences(XElement root, string groupName, params string[] names)
    {
        bool changed = false;
        foreach (XElement group in root.Elements("window_group").Concat(root.Elements("ruleset").Elements("window_group"))
            .Where(element => HudDefinition.HasName(element, groupName)))
            foreach (string name in names)
                if (!group.Elements("window").Any(element => HudDefinition.HasName(element, name)))
                {
                    group.Add(new XElement("window", new XAttribute("name", name)));
                    changed = true;
                }
        return changed;
    }

    internal static XElement Frame(int width, int height, int headerHeight, UiTheme theme)
    {
        ValidateFrame(width, height, headerHeight);
        XElement frame = new XElement("rect", new XAttribute("width", width), new XAttribute("height", height));
        if (theme == UiTheme.UndeadLegacy)
        {
            frame.Add(new XElement("ulmBackground", new XAttribute("pos", "0,0"), new XAttribute("size", Pair(width, height))),
                Sprite("ui_fill", "255,255,255,32", width, headerHeight),
                Sprite("ui_fill", "255,255,255,48", width, 1, 0, -headerHeight));
        }
        else if (theme == UiTheme.VanillaModern)
        {
            frame.Add(new XElement("boxbg", new XAttribute("backcolor", "16,16,16,244"),
                    new XAttribute("bordersprite", "menu_empty2px"), new XAttribute("bordercolor", "[darkGrey]")),
                new XElement("rect", new XAttribute("width", width), new XAttribute("height", headerHeight),
                    new XElement("boxbg", new XAttribute("backcolor", "[black]"),
                        new XAttribute("bordersprite", "menu_empty2px"), new XAttribute("bordercolor", ModernAccentColour))));
        }
        else
        {
            frame.Add(Sprite("menu_empty3px", "[black]", width, height),
                Sprite("ui_game_panel_header", "[mediumGrey]", width - 6, headerHeight - 3, 3, -3),
                Sprite("menu_empty", "[mediumGrey]", width - 6, height - headerHeight - 3, 3, -headerHeight));
        }
        return frame;
    }

    internal static void ValidateFrame(int width, int height, int headerHeight)
    {
        ValidateSize(width, height);
        if (width <= 6 || headerHeight <= 3 || height <= headerHeight + 3)
            throw new FormatException("Waila's menu frame must leave room for its header and three-unit border.");
    }

    internal static void ValidateSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > MaximumDimension || height > MaximumDimension)
            throw new FormatException("Waila UI width and height must be between 1 and 4000.");
    }

    internal static XElement Label(string name, string text, int x, int y, int width, int height, int font, string justify = "left") =>
        new XElement("label", new XAttribute("name", name), new XAttribute("text", text), new XAttribute("pos", Pair(x, y)),
            new XAttribute("width", width), new XAttribute("height", height), new XAttribute("font_size", font),
            new XAttribute("depth", 5), new XAttribute("color", "[labelColor]"), new XAttribute("effect", "outline"),
            new XAttribute("effect_color", "[black]"), new XAttribute("effect_distance", "1,1"),
            new XAttribute("justify", justify), new XAttribute("overflow", "ShrinkContent"));

    internal static XElement LocalizedLabel(string name, string key, int x, int y, int width, int height, int font, string justify = "left")
    {
        XElement label = Label(name, string.Empty, x, y, width, height, font, justify);
        label.SetAttributeValue(Text.LabelAttribute, key);
        return label;
    }

    internal static XElement Button(string name, int x, int y, int width, UiTheme theme)
    {
        if (theme == UiTheme.VanillaModern)
            return new XElement("simplebutton", new XAttribute("name", name), new XAttribute("caption", string.Empty),
                new XAttribute("pos", Pair(x, y)), new XAttribute("width", width), new XAttribute("height", 40),
                new XAttribute("font_size", 24), new XAttribute("upper_case", true),
                new XAttribute("defaultcolor", "[black]"), new XAttribute("hovercolor", "[darkGrey]"),
                new XAttribute("hoversprite", "menu_empty"), new XAttribute("bordercolor", "[white]"));
        int font = width < 140 ? 20 : 30;
        if (theme != UiTheme.UndeadLegacy)
            return new XElement("simplebutton", new XAttribute("name", name), new XAttribute("caption", string.Empty),
                new XAttribute("pos", Pair(x, y)), new XAttribute("width", width), new XAttribute("height", 48),
                new XAttribute("font_size", font), new XAttribute("upper_case", true));

        string center = Pair(width / 2, -24);
        // UL's styles have fixed sizes; narrower tabs require explicit size overrides.
        string style = width < 240 ? "ulmButton_2x4n" : "ulmButton_2x5";
        XElement label = Label("btnLabel", string.Empty, width / 2, -24, Math.Min(230, width - 16), 40, font, "center");
        label.SetAttributeValue("pivot", "center");
        XElement button = new XElement("rect", new XAttribute("name", name), new XAttribute("controller", "SimpleButton"),
            new XAttribute("pos", Pair(x, y)), new XAttribute("width", width), new XAttribute("height", 48),
            new XAttribute("enabled_font_color", "[labelColor]"), new XAttribute("disabled_font_color", "[disabledLabelColor]"),
            new XElement("sprite", new XAttribute("style", style), new XAttribute("pos", center)),
            new XElement("button", new XAttribute("name", "clickable"), new XAttribute("style", style),
                new XAttribute("pos", center), new XAttribute("sound", "[sfx_btn_basic_1]")), label);
        if (width < 185)
        {
            button.Element("button")!.SetAttributeValue("size", Pair(width, 66));
            button.Element("sprite")!.SetAttributeValue("size", Pair(width + 8, 74));
        }
        return button;
    }

    internal static XElement Tab(string name, int x, int y, int width, UiTheme theme)
    {
        if (theme == UiTheme.VanillaLegacy)
            return new XElement("rect", new XAttribute("name", name), new XAttribute("pos", Pair(x, y)),
                new XAttribute("width", width + 2), new XAttribute("height", 39),
                new XElement("simplebutton", new XAttribute("name", "tabButton"), new XAttribute("pos", "0,-2"),
                    new XAttribute("depth", 2), new XAttribute("width", width), new XAttribute("height", 36),
                    new XAttribute("font_size", width < 110 ? 20 : 26), new XAttribute("caption", string.Empty),
                    new XAttribute("bordercolor", "[transparent]"), new XAttribute("defaultcolor", "[darkGrey]"),
                    new XAttribute("selectedsprite", "menu_empty"), new XAttribute("selectedcolor", "[mediumGrey]"),
                    new XAttribute("foregroundlayer", false)),
                Sprite("menu_empty2px", "[black]", 2, 37, width));

        bool ul = theme == UiTheme.UndeadLegacy;
        int height = ul ? 54 : 44;
        XElement label = Label("btnLabel", string.Empty, 0, ul ? -15 : -5, width, ul ? 32 : 26, ul && width >= 110 ? 22 : 20, "center");
        label.SetAttributeValue("upper_case", true);
        XElement input = new XElement("button", new XAttribute("name", "clickable"),
            new XAttribute("width", width), new XAttribute("height", height), new XAttribute("type", "sliced"),
            new XAttribute("on_press", true), new XAttribute("foregroundlayer", false));
        if (ul)
        {
            input.SetAttributeValue("style", "buttonTab");
            input.SetAttributeValue("pos", "0,0");
            input.SetAttributeValue("sprite", "ui_btn_tab_248");
            input.SetAttributeValue("selectedsprite", "ui_btn_tab_248_s");
            input.SetAttributeValue("hoversprite", "ui_btn_tab_248_h");
        }
        else
        {
            // NGUI excludes zero-alpha widgets from hit testing, so the border is also the input.
            const string borderSprite = "ui3_border_fade_U";
            input.SetAttributeValue("pos", "0,-1");
            input.SetAttributeValue("height", 36);
            input.SetAttributeValue("depth", 1);
            input.SetAttributeValue("hoverscale", 1f);
            input.SetAttributeValue("sprite", borderSprite);
            input.SetAttributeValue("selectedsprite", borderSprite);
            input.SetAttributeValue("hoversprite", borderSprite);
            input.SetAttributeValue("defaultcolor", "[white]");
            input.SetAttributeValue("hovercolor", "[white]");
            input.SetAttributeValue("selectedcolor", ModernAccentColour);
            input.SetAttributeValue("fillcenter", "{% hovered or selected }");
            input.SetAttributeValue("foregroundlayer", true);
            input.SetAttributeValue("sound", "[paging_click]");
        }
        return new XElement("rect", new XAttribute("name", name), new XAttribute("controller", "SimpleButton"),
            new XAttribute("pos", Pair(x, y)), new XAttribute("width", width), new XAttribute("height", height),
            new XAttribute("enabled_font_color", "[labelColor]"), new XAttribute("disabled_font_color", "[disabledLabelColor]"), input, label);
    }

    internal static XElement Sprite(string sprite, string color, int width, int height, int x = 0, int y = 0) =>
        new XElement("sprite", new XAttribute("sprite", sprite), new XAttribute("type", "sliced"),
            new XAttribute("color", color), new XAttribute("pos", Pair(x, y)),
            new XAttribute("width", width), new XAttribute("height", height));

    internal static string Pair(int x, int y) => x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture);
}
