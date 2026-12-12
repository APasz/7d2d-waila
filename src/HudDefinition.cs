using System;
using System.Linq;
using System.Xml.Linq;

namespace Waila;

internal enum HudAnchor
{
    // Row-major order in the position picker, from top-left to bottom-right.
    TopLeft,
    TopQuarterLeft,
    Top,
    TopQuarterRight,
    TopRight,
    QuarterTopLeft,
    QuarterTopQuarterLeft,
    QuarterTop,
    QuarterTopQuarterRight,
    QuarterTopRight,
    Left,
    QuarterLeft,
    Center,
    QuarterRight,
    Right,
    QuarterBottomLeft,
    QuarterBottomQuarterLeft,
    QuarterBottom,
    QuarterBottomQuarterRight,
    QuarterBottomRight,
    BottomLeft,
    BottomQuarterLeft,
    Bottom,
    BottomQuarterRight,
    BottomRight
}

internal sealed class HudDefinition
{
    internal const int PositionGridSide = 5;
    internal const string ContentId = "wailaContent";
    internal const string FrameId = "wailaFrame";
    internal const string NameId = "wailaName";
    internal const string HealthId = "wailaHealth";
    internal const string BarId = "wailaBar";
    internal const string FillId = "wailaFill";

    public HudSettings Defaults { get; }
    public string WindowName => "wailaBlockHud";
    public int Width => HudLayout.Width;
    public int Height => HudLayout.FullHeight;

    internal HudDefinition(HudSettings? defaults = null) => Defaults = defaults ?? HudSettings.Defaults;

    /// <summary>Injects into a private copy, preserving a host's shared XML even if injection fails.</summary>
    internal XmlFile InjectLocal(XmlFile source, bool modernAnchors, bool replaceNativeBar)
    {
        if (source.XmlDoc.Root?.Name != "windows" && source.XmlDoc.Root?.Name != "xui")
            return source;
        XmlFile local = new XmlFile(source);
        string controller = typeof(BlockHud).AssemblyQualifiedName!;
        bool changed = Inject(local.XmlDoc, controller, modernAnchors);
        changed |= SettingsUi.Inject(local.XmlDoc, this, controller, modernAnchors);
        if (replaceNativeBar)
            changed |= NativeTargetBar.Inject(local.XmlDoc);
        return changed ? local : source;
    }

    /// <summary>Adds the local HUD after server/overhaul XML patches have been applied.</summary>
    public bool Inject(XDocument document, string controllerName, bool modernAnchors = false)
    {
        XElement root = document.Root ?? throw new FormatException("The UI document is empty.");
        if (root.Name == "windows" && root.Elements("window").Any(IsToolbelt))
            return AddWindow(root, CreateWindow(controllerName, modernAnchors));
        return root.Name == "xui" && NativeUi.AddWindowReferences(root, "toolbelt", WindowName);
    }

    internal XElement CreateWindow(string controllerName, bool modernAnchors, bool preview = false)
    {
        HudLayout layout = new HudLayout(Defaults, hasHealth: true, hasName: true);
        const int innerWidth = HudLayout.Width - 2 * HudLayout.HorizontalPadding;
        XElement background = NativeUi.Sprite("menu_empty", "0,0,0,115", Width, Math.Max(1, layout.Height));
        background.SetAttributeValue("name", FrameId);
        background.SetAttributeValue("depth", -10);
        XElement name = NativeUi.Label(NameId, "", HudLayout.HorizontalPadding, layout.NameY,
            innerWidth, HudLayout.NameHeight, 26, "center");
        XElement health = NativeUi.Label(HealthId, "", HudLayout.HorizontalPadding, layout.HealthY,
            innerWidth, HudLayout.HealthHeight, 20, "center");
        health.SetAttributeValue("color", "220,220,220,255");
        XElement barBackground = NativeUi.Sprite("menu_empty", "0,0,0,160", innerWidth, HudLayout.BarHeight);
        barBackground.SetAttributeValue("depth", 1);
        XElement fill = NativeUi.Sprite("menu_empty", "220,220,220,230", innerWidth, HudLayout.BarHeight);
        fill.SetAttributeValue("name", FillId);
        fill.SetAttributeValue("depth", 2);
        fill.SetAttributeValue("type", "filled");
        fill.SetAttributeValue("fill", 0);
        fill.SetAttributeValue("filldirection", "horizontal");
        fill.SetAttributeValue("foregroundlayer", true);
        return new XElement("window", new XAttribute("name", preview ? SettingsUi.PreviewWindowId : WindowName),
            new XAttribute("controller", controllerName), new XAttribute("anchor", AnchorName(Defaults.Anchor, modernAnchors)),
            new XAttribute("pos", NativeUi.Pair(Defaults.X, Defaults.Y)), new XAttribute("width", Width),
            new XAttribute("height", Height), new XAttribute("fade_window", false),
            new XElement("rect", new XAttribute("name", ContentId), new XAttribute("visible", false),
                new XAttribute("width", Width), new XAttribute("height", Height), background, name, health,
                new XElement("rect", new XAttribute("name", BarId),
                    new XAttribute("pos", NativeUi.Pair(HudLayout.HorizontalPadding, layout.BarY)),
                    new XAttribute("width", innerWidth), new XAttribute("height", HudLayout.BarHeight), barBackground, fill)));
    }

    internal static bool AddWindow(XElement root, XElement window)
    {
        string name = XmlConfig.RequiredAttribute(window, "name");
        XElement[] matches = root.Elements("window").Where(element => HasName(element, name)).ToArray();
        if (matches.Length > 1)
            throw new FormatException($"Waila window name '{name}' has multiple definitions.");
        XElement? existing = matches.SingleOrDefault();
        if (existing != null)
        {
            if ((string?)existing.Attribute("name") != name || (string?)existing.Attribute("controller") != (string?)window.Attribute("controller"))
                throw new FormatException($"Waila window name '{name}' conflicts with an existing UI window.");
            return false;
        }
        root.Add(window);
        return true;
    }

    internal static string AnchorName(HudAnchor anchor, bool modern) => (HorizontalAlignment(anchor), VerticalAlignment(anchor)) switch
    {
        (0f, 0f) => modern ? "TopLeft" : "LeftTop",
        (0.5f, 0f) => modern ? "Top" : "CenterTop",
        (1f, 0f) => modern ? "TopRight" : "RightTop",
        (0f, 0.5f) => modern ? "Left" : "LeftCenter",
        (0.5f, 0.5f) => modern ? "Center" : "CenterCenter",
        (1f, 0.5f) => modern ? "Right" : "RightCenter",
        (0f, 1f) => modern ? "BottomLeft" : "LeftBottom",
        (0.5f, 1f) => modern ? "Bottom" : "CenterBottom",
        (1f, 1f) => modern ? "BottomRight" : "RightBottom",
        _ => throw new InvalidOperationException("Unknown Waila HUD anchor.")
    };

    internal static bool UsesViewport(HudAnchor anchor) => HorizontalPosition(anchor) != HorizontalAlignment(anchor) ||
        VerticalPosition(anchor) != VerticalAlignment(anchor);

    internal (int X, int Y) Position(HudSettings settings, float viewportWidth = 0f, float viewportHeight = 0f, int? contentHeight = null)
    {
        if (!(viewportWidth >= 0f && viewportWidth < float.PositiveInfinity && viewportHeight >= 0f && viewportHeight < float.PositiveInfinity) ||
            (UsesViewport(settings.Anchor) && (viewportWidth == 0f || viewportHeight == 0f)))
            throw new ArgumentException("Viewport dimensions must be finite and non-negative; quarter-screen positions require positive dimensions.");
        if (contentHeight is < 0 or > NativeUi.MaximumDimension)
            throw new ArgumentOutOfRangeException(nameof(contentHeight));
        float horizontal = HorizontalAlignment(settings.Anchor);
        float vertical = VerticalAlignment(settings.Anchor);
        return (settings.X + (int)Math.Round(viewportWidth * (HorizontalPosition(settings.Anchor) - horizontal)) -
                (int)Math.Round(Width * (settings.Scale - 1f) * horizontal),
            settings.Y + (int)Math.Round(viewportHeight * (vertical - VerticalPosition(settings.Anchor))) +
                (int)Math.Round(((contentHeight ?? Height) * settings.Scale - Height) * vertical));
    }

    internal HudSettings PlaceAt(HudSettings settings, HudAnchor anchor)
    {
        if (anchor == Defaults.Anchor)
            return settings.With(anchor: anchor, x: Defaults.X, y: Defaults.Y);
        const int margin = 16;
        float horizontal = HorizontalAlignment(anchor);
        float vertical = VerticalAlignment(anchor);
        return settings.With(anchor: anchor, x: (int)HudSettings.PositionRange.Clamp(-Width * horizontal + margin * (1 - 2 * horizontal)),
            y: (int)HudSettings.PositionRange.Clamp(Height * vertical - margin * (1 - 2 * vertical)));
    }

    internal static float HorizontalAlignment(HudAnchor anchor) => Alignment(HorizontalPosition(anchor));

    internal static float VerticalAlignment(HudAnchor anchor) => Alignment(VerticalPosition(anchor));

    private static float Alignment(float position) => position == 0f || position == 1f ? position : 0.5f;

    internal static float HorizontalPosition(HudAnchor anchor) => ScreenPoint(anchor).X;

    internal static float VerticalPosition(HudAnchor anchor) => ScreenPoint(anchor).Y;

    internal static string PositionLabel(HudAnchor anchor) => Text.Enum(anchor);

    private static (float X, float Y) ScreenPoint(HudAnchor anchor)
    {
        int index = (int)anchor;
        if (index < 0 || index >= PositionGridSide * PositionGridSide)
            throw new ArgumentOutOfRangeException(nameof(anchor));
        const float intervals = PositionGridSide - 1;
        return (index % PositionGridSide / intervals, index / PositionGridSide / intervals);
    }

    private static bool IsToolbelt(XElement element) =>
        HasName(element, element.Name == "window" ? "windowToolbelt" : "toolbelt");

    internal static bool HasName(XElement element, string name) =>
        string.Equals((string?)element.Attribute("name"), name, StringComparison.OrdinalIgnoreCase);
}
