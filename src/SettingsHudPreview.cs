using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using UnityEngine;

namespace Waila;

/// <summary>Read-only copies of the rendered native HUD, captured before pausing hides it.</summary>
public sealed class SettingsHudPreview : XUiController
{
    internal const string ContextId = "wailaPreviewNativeHud";
    internal const string AreaId = "wailaPreviewAreaBanner";
    internal const string NotificationId = "wailaPreviewNotificationBanner";
    private const string NotificationTextId = "wailaPreviewNotificationText";
    private const string PlaceholderKey = "wailaPreviewPlaceholder";
    internal static readonly string[] WindowIds = { ContextId, AreaId, NotificationId };
    private static readonly (string Group, string Window, string Message)[] notificationLayouts =
    {
        ("toolbelt", "windowToolbeltTooltip", "message"),
        ("toolTip", "toolTipPopups", "lblText")
    };
    private static readonly string[] inputEvents =
    {
        "on_hover", "on_press", "on_held", "on_doubleclick", "on_scroll", "on_select", "on_drag"
    };

    private readonly List<(GameObject Root, XUiView Source)> snapshots = new List<(GameObject, XUiView)>();
    private int? capturedUi;
    private (XUiV_Label? Message, XUiV_Label? Location) nativeNotice;
    private XUiView? nativeWindow;
    private XUiV_Label? sampleMessage;
    private SettingsHudPreview? areaPreview;
    private SettingsHudPreview? notificationPreview;
    private bool hasCapturedNotice;
    private bool failed;

    internal IReadOnlyList<(GameObject Root, XUiView Source)> Snapshots => snapshots;

    internal static void Install(Harmony harmony)
    {
        MethodInfo open = typeof(XUiC_InGameMenuWindow).GetMethod(nameof(OnOpen), Type.EmptyTypes)
            ?? throw new MissingMethodException(typeof(XUiC_InGameMenuWindow).FullName, nameof(OnOpen));
        harmony.Patch(open, prefix: new HarmonyMethod(typeof(SettingsHudPreview), nameof(CaptureBeforePause)));
    }

    internal static void CaptureBeforePause(XUiController __instance)
    {
        XUiController? owner = __instance.WindowGroup?.Controller;
        (owner?.GetChildById(ContextId) as SettingsHudPreview)?.Capture();
    }

    internal void Capture()
    {
        Clear();
        if (failed)
            return;
        try
        {
            XUi? ui = WindowGroup?.playerUI?.xui;
            if (!ui)
                return;
            capturedUi = ui!.GetInstanceID();
            notificationPreview = WindowGroup!.Controller.GetChildById(NotificationId) as SettingsHudPreview;
            notificationPreview?.FindNotification(ui, capturedUi.Value);
            XUiController? toolbelt = ui.GetWindowGroupById("toolbelt")?.Controller;
            if (toolbelt != null)
                foreach (XUiController window in toolbelt.Children)
                    if (window.ViewComponent is XUiV_Window view && window is not BlockHud &&
                        !ReferenceEquals(view, notificationPreview?.nativeWindow))
                        CaptureWindow(view);
            XUiController? compass = ui.GetWindowGroupById("compass")?.Controller;
            if (compass?.GetChildById("windowCompass")?.ViewComponent is XUiV_Window compassView)
                CaptureWindow(compassView);
            areaPreview = WindowGroup.Controller.GetChildById(AreaId) as SettingsHudPreview;
            if (areaPreview != null)
            {
                XUiController? notice = compass?.GetChildById("windowEntering");
                areaPreview.nativeNotice = (notice?.GetChildById("MessageContent")?.ViewComponent as XUiV_Label,
                    notice?.GetChildById("TextContent")?.ViewComponent as XUiV_Label);
                areaPreview.capturedUi = capturedUi;
            }
            if (notificationPreview != null)
            {
                int count = snapshots.Count;
                if (notificationPreview.nativeWindow is XUiV_Window view && IsVisibleNotice(notificationPreview.nativeNotice.Message))
                    CaptureWindow(view);
                notificationPreview.hasCapturedNotice = snapshots.Count != count;
            }
        }
        catch (Exception exception)
        {
            Clear();
            failed = true;
            ModApi.ReportFailure("Could not capture the native HUD for settings. Waila's target preview remains available.", exception);
        }
    }

    private void FindNotification(XUi ui, int instance)
    {
        Clear();
        capturedUi = instance;
        sampleMessage = GetChildById(NotificationTextId)?.ViewComponent as XUiV_Label;
        foreach ((string group, string window, string message) in notificationLayouts)
        {
            XUiController? notice = ui.GetWindowGroupById(group)?.Controller.GetChildById(window);
            if (notice == null)
                continue;
            nativeWindow = notice.ViewComponent;
            nativeNotice = (notice.GetChildById(message)?.ViewComponent as XUiV_Label, null);
            return;
        }
    }

    private void CaptureWindow(XUiV_Window source)
    {
        Transform transform = source.UiTransform;
        if (!source.IsVisible || !transform || !transform.gameObject.activeInHierarchy)
            return;
        GameObject root = new GameObject("Waila HUD preview: " + source.ID);
        root.SetActive(false);
        snapshots.Add((root, source));
        root.transform.SetParent(transform.parent, false);
        // The inactive parent prevents cloned behaviours from running before nonvisual components are removed.
        GameObject copy = UnityEngine.Object.Instantiate(transform.gameObject, root.transform, false);
        foreach (Component component in copy.GetComponentsInChildren<Component>(true))
        {
            if (component is Transform or UIWidget or UIPanel)
                continue;
            if (component is Collider collider)
                collider.enabled = false;
            if (component is Behaviour behaviour)
                behaviour.enabled = false;
            UnityEngine.Object.Destroy(component);
        }
    }

    public override void OnOpen()
    {
        base.OnOpen();
        ViewComponent.IsVisible = false;
    }

    public override void Update(float deltaTime)
    {
        base.Update(deltaTime);
        XUi? ui = WindowGroup?.playerUI?.xui;
        if (capturedUi.HasValue && (!ui || capturedUi.Value != ui!.GetInstanceID()))
            Clear();
        bool visible = capturedUi.HasValue && IsOpen && SettingsPanel.OwnsPreview(WindowGroup);
        if (IsVisibleNotice(nativeNotice.Message) || IsVisibleNotice(nativeNotice.Location) || hasCapturedNotice)
            visible = false;
        if (ViewComponent.ID == NotificationId)
        {
            visible &= sampleMessage != null && nativeWindow != null && nativeWindow.UiTransform;
            if (visible)
                AlignNotification();
        }
        if (ViewComponent.IsVisible != visible)
            ViewComponent.IsVisible = visible;
        foreach ((GameObject root, XUiView source) in snapshots)
        {
            if (!root)
                continue;
            // UL can leave its real compass visible in menus; show its snapshot only when the original is hidden.
            bool originalVisible = ReferenceEquals(source, notificationPreview?.nativeWindow)
                ? IsVisibleNotice(notificationPreview!.nativeNotice.Message)
                : source.IsVisible && source.UiTransform && source.UiTransform.gameObject.activeInHierarchy;
            bool show = visible && !originalVisible;
            if (root.activeSelf != show)
                root.SetActive(show);
        }
    }

    private static bool IsVisibleNotice(XUiV_Label? label) => label != null && label.IsVisible && label.Color.a > 0f &&
        !string.IsNullOrWhiteSpace(label.Text) && label.UiTransform && label.UiTransform.gameObject.activeInHierarchy;

    private void AlignNotification()
    {
        Transform source = nativeWindow!.UiTransform;
        Transform target = ViewComponent.UiTransform;
        if (target.parent != source.parent)
            target.SetParent(source.parent, false);
        CopyLocalTransform(source, target);
        if (nativeNotice.Message != null && nativeNotice.Message.UiTransform && sampleMessage!.UiTransform)
            CopyLocalTransform(nativeNotice.Message.UiTransform, sampleMessage.UiTransform);
    }

    private static void CopyLocalTransform(Transform source, Transform target)
    {
        if (target.localPosition != source.localPosition)
            target.localPosition = source.localPosition;
        if (target.localRotation != source.localRotation)
            target.localRotation = source.localRotation;
        if (target.localScale != source.localScale)
            target.localScale = source.localScale;
    }

    public override void OnClose()
    {
        Clear();
        base.OnClose();
    }

    public override void Cleanup()
    {
        Clear();
        base.Cleanup();
    }

    private void Clear()
    {
        areaPreview?.Clear();
        notificationPreview?.Clear();
        if (ViewComponent.IsVisible)
            ViewComponent.IsVisible = false;
        foreach ((GameObject root, _) in snapshots)
            if (root)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
        snapshots.Clear();
        capturedUi = null;
        nativeNotice = default;
        nativeWindow = null;
        sampleMessage = null;
        areaPreview = null;
        notificationPreview = null;
        hasCapturedNotice = false;
    }

    internal static bool Inject(XElement root, bool modern)
    {
        XElement context = CreateWindow(ContextId, modern);
        bool changed = HudDefinition.AddWindow(root, context);
        XElement? source = root.Elements("window").SingleOrDefault(element => HudDefinition.HasName(element, "windowEntering"));
        XElement area = CreateSampleWindow(AreaId, source, modern);
        XElement? message = source?.Descendants("label").FirstOrDefault(element => HudDefinition.HasName(element, "MessageContent"))
            ?? source?.Descendants("label").FirstOrDefault(element => HudDefinition.HasName(element, "TextContent"));
        if (source != null && message != null)
            foreach (XElement child in source.Elements())
                if (CopySampleVisual(child, message, "wailaPreviewAreaText") is XElement visual)
                    area.Add(visual);
        changed |= HudDefinition.AddWindow(root, area);
        source = null;
        string? messageId = null;
        foreach ((string _, string window, string label) in notificationLayouts)
        {
            source = root.Elements("window").SingleOrDefault(element => HudDefinition.HasName(element, window));
            if (source == null)
                continue;
            messageId = label;
            break;
        }
        XElement notification = CreateSampleWindow(NotificationId, source, modern);
        message = messageId == null ? null : source?.Descendants("label").FirstOrDefault(element => HudDefinition.HasName(element, messageId));
        if (source != null && message != null)
            foreach (XElement child in source.Elements())
                if (CopySampleVisual(child, message, NotificationTextId) is XElement visual)
                    notification.Add(visual);
        changed |= HudDefinition.AddWindow(root, notification);
        return changed;
    }

    private static XElement CreateSampleWindow(string name, XElement? source, bool modern)
    {
        XElement window = CreateWindow(name, modern);
        if (source == null)
            return window;
        foreach (string attribute in new[] { "pos", "width", "height", "depth" })
            window.Attribute(attribute)?.Remove();
        if (source.Attribute("style") != null && source.Attribute("anchor") == null)
            window.Attribute("anchor")?.Remove();
        CopyAttributes(source, window);
        return window;
    }

    private static XElement CreateSampleLabel(XElement source, string name)
    {
        XElement label = new XElement("label");
        CopyAttributes(source, label);
        label.SetAttributeValue("name", name);
        label.SetAttributeValue("text", string.Empty);
        label.SetAttributeValue(Text.LabelAttribute, PlaceholderKey);
        return label;
    }

    private static XElement? CopySampleVisual(XElement source, XElement message, string sampleTextId)
    {
        if (HudDefinition.HasName(source, "icon") || source.Name.LocalName is not ("rect" or "sprite" or "texture" or "label"))
            return null;
        if (source.Name == "label")
            return ReferenceEquals(source, message) ? CreateSampleLabel(source, sampleTextId) : null;
        XElement target = new XElement(source.Name);
        CopyAttributes(source, target);
        foreach (XElement child in source.Elements())
            if (CopySampleVisual(child, message, sampleTextId) is XElement visual)
                target.Add(visual);
        return target;
    }

    private static XElement CreateWindow(string name, bool modern) => new XElement("window",
        new XAttribute("name", name), new XAttribute("controller", typeof(SettingsHudPreview).AssemblyQualifiedName!),
        new XAttribute("anchor", HudDefinition.AnchorName(HudAnchor.Top, modern)), new XAttribute("pos", "0,0"),
        new XAttribute("width", 1), new XAttribute("height", 1), new XAttribute("depth", -5),
        new XAttribute("visible", false), new XAttribute("cursor_area", false), new XAttribute("fade_window", false));

    private static void CopyAttributes(XElement source, XElement target)
    {
        foreach (XAttribute attribute in source.Attributes())
            if (attribute.Value.IndexOf('{') < 0 && attribute.Name.LocalName is
                "pos" or "width" or "height" or "size" or "depth" or "pivot" or "rotation" or "scale" or "style" or "anchor" or
                "color" or "font_size" or "justify" or "overflow" or "effect" or "effect_color" or "effect_distance" or "upper_case" or
                "anchor_side" or "texture" or "sprite" or "type" or "fillcenter" or "foregroundlayer")
                target.SetAttributeValue(attribute.Name, attribute.Value);
        if (target.Attribute("style") != null)
        {
            foreach (string input in inputEvents)
                target.SetAttributeValue(input, false);
            target.SetAttributeValue("tooltip", string.Empty);
            target.SetAttributeValue("gamepad_selectable", false);
        }
    }
}
