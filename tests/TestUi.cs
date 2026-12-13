using System;
using System.Globalization;
using System.Xml.Linq;
using Waila;

internal static class TestUi
{
    internal static XUiController CreateRoot(XDocument document, LocalPlayerUI? playerUi = null)
    {
        XUiWindowGroup group = new XUiWindowGroup { playerUI = playerUi ?? new LocalPlayerUI() };
        XUiController root = group.Controller;
        root.WindowGroup = group;
        foreach (XElement window in document.Root!.Elements("window"))
            root.AddController(window.Attribute("name")!.Value, CreateController(window));
        return root;
    }

    internal static XUiController CreateController(XElement element)
    {
        // Native templates expand to a SimpleButton container with a clickable child.
        // VerifyApi also checks this contract against each installation's templates.
        if (element.Name == "simplebutton" || element.Name == "ulmMenuButton")
            element = new XElement("rect", element.Attributes(),
                new XElement("button", new XAttribute("name", "clickable")),
                new XElement("label", new XAttribute("name", "btnLabel"), new XAttribute("text", (string?)element.Attribute("caption") ?? string.Empty)));
        string? controller = (string?)element.Attribute("controller");
        XUiController result = controller?.StartsWith("Waila.SettingsPanel", StringComparison.Ordinal) == true ? new SettingsPanel()
            : controller?.StartsWith("Waila.SettingsHudPreview", StringComparison.Ordinal) == true ? new SettingsHudPreview()
            : controller?.StartsWith("Waila.BlockHud", StringComparison.Ordinal) == true ? new BlockHud()
            : controller?.StartsWith("Waila.TargetEffects", StringComparison.Ordinal) == true ? new TargetEffects() : new XUiController();
        XUiView view = element.Name.LocalName switch
        {
            "window" => new XUiV_Window { Anchor = (string?)element.Attribute("anchor") ?? string.Empty },
            "label" => new XUiV_Label(),
            "sprite" => new XUiV_Sprite(),
            "button" => new XUiV_Button(),
            "grid" => new XUiV_Grid(),
            _ => new XUiView()
        };
        view.ID = (string?)element.Attribute("name") ?? string.Empty;
        view.Position = ReadPair((string?)element.Attribute("pos") ?? "0,0");
        view.Size = element.Attribute("size") is XAttribute size ? ReadPair(size.Value)
            : new Vector2i((int?)element.Attribute("width") ?? 0, (int?)element.Attribute("height") ?? 0);
        view.IsVisible = (bool?)element.Attribute("visible") ?? true;
        result.ViewComponent = view;
        if (view is XUiV_Label label)
            label.Text = (string?)element.Attribute("text") ?? string.Empty;
        view.ToolTip = (string?)element.Attribute("tooltip") ?? string.Empty;
        foreach (XAttribute attribute in element.Attributes())
            if (attribute.Name.LocalName is Text.LabelAttribute or Text.TooltipAttribute)
                result.CustomAttributes.Add(attribute.Name.LocalName, attribute.Value);
        int unnamed = 0;
        foreach (XElement child in element.Elements())
            result.AddController((string?)child.Attribute("name") ?? "unnamed" + unnamed++, CreateController(child));
        return result;
    }

    private static Vector2i ReadPair(string text)
    {
        string[] parts = text.Split(',');
        return new Vector2i(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }
}
