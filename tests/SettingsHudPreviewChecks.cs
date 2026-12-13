using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;
using Waila;

internal static class SettingsHudPreviewChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        string directory = Path.Combine(Path.GetTempPath(), "waila-native-preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            CheckAreaLayout(check);
            CheckNotificationLayout(check);
            foreach (UiTheme theme in Enum.GetValues(typeof(UiTheme)))
                CheckCapture(definition, theme, Path.Combine(directory, theme + ".xml"), check);
            CheckCapture(definition, UiTheme.VanillaLegacy, Path.Combine(directory, "no-notification.xml"), check, notificationAvailable: false);
        }
        finally
        {
            ModApi.PreviewOwner = null;
            ModApi.Preferences = null;
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void CheckAreaLayout(Action<bool, string> check)
    {
        XDocument document = XDocument.Parse(@"<windows><window name='windowEntering' anchor='LeftTop' pos='12,-16'>
            <rect pos='-210,-110' rotation='15'><label name='MessageContent' text='{messagename}' width='420' height='100'
            font_size='30' style='outline' on_press='true' tooltip_key='native'/></rect></window></windows>");
        XDocument original = new XDocument(document);
        SettingsHudPreview.Inject(document.Root!, modern: false);
        XElement area = document.Root!.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.AreaId));
        XElement label = area.Descendants("label").Single();
        check(XNode.DeepEquals(original.Root!.Element("window"), document.Root.Element("window")) &&
            (string?)area.Attribute("anchor") == "LeftTop" && (string?)area.Attribute("pos") == "12,-16" &&
            (string?)label.Parent!.Attribute("pos") == "-210,-110" && (int)label.Attribute("width")! == 420 &&
            (int)label.Attribute("font_size")! == 30, "Area/weather samples retain native anchors, hierarchy, bounds and fonts without changing the original.");
        check(!area.DescendantsAndSelf().Attributes().Any(attribute => attribute.Value.IndexOf('{') >= 0 ||
            attribute.Name.LocalName.StartsWith("on_", StringComparison.Ordinal) && attribute.Value == "true") &&
            label.Attribute("tooltip_key") == null, "The native-shaped area example has no gameplay bindings or inputs.");
        XDocument older = XDocument.Parse("<windows><window name='windowEntering'><rect pos='-150,-85'><sprite sprite='menu_empty3px' color='65,65,65,245'/><label name='TextContent' width='290' font_size='42'/></rect></window></windows>");
        SettingsHudPreview.Inject(older.Root!, modern: false);
        check(older.Descendants("label").Any(element => (string?)element.Attribute(Text.LabelAttribute) == "wailaPreviewPlaceholder" &&
            (int?)element.Attribute("font_size") == 42), "Older area banners reuse their native text label rather than modern message dimensions.");
        XElement background = older.Root!.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.AreaId))
            .Descendants("sprite").Single();
        check((string?)background.Attribute("sprite") == "menu_empty3px" && (string?)background.Attribute("color") == "65,65,65,245",
            "The 1.4 area-title sample preserves its native background rather than inventing a message-only layout.");
        XDocument absent = XDocument.Parse("<windows/>");
        SettingsHudPreview.Inject(absent.Root!, modern: false);
        check(!absent.Descendants("label").Any(), "Missing native HUD layouts do not produce invented replacement shapes.");
    }

    private static void CheckNotificationLayout(Action<bool, string> check)
    {
        XDocument document = XDocument.Parse(@"<windows><window name='windowToolbeltTooltip' depth='100' size='660,150'
            pos='0,168' controller='ULM_TooltipWindow,UndeadLegacy'>
            <rect name='content' pos='440,-43' size='860,100' pivot='center' anchor_side='Center'>
            <texture style='ulmTooltip' texture='native-tooltip' pivot='center' on_hover='true'/>
            <label name='message' font_size='32' style='outline' text='{text}' parse_actions='true'/>
            <sprite name='icon' sprite='{icon}'/><button name='gameplayButton'/></rect></window></windows>");
        XElement original = new XElement(document.Root!.Element("window")!);
        SettingsHudPreview.Inject(document.Root, modern: false);
        XElement preview = document.Root.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.NotificationId));
        XElement label = preview.Descendants("label").Single();
        check(XNode.DeepEquals(original, document.Root.Element("window")) && (string?)preview.Attribute("pos") == "0,168" &&
            (string?)preview.Attribute("size") == "660,150" && (string?)label.Parent!.Attribute("pos") == "440,-43" &&
            (string?)label.Parent.Attribute("size") == "860,100" && (string?)label.Parent.Attribute("anchor_side") == "Center" &&
            (string?)preview.Descendants("texture").Single().Attribute("style") == "ulmTooltip" &&
            (string?)preview.Descendants("texture").Single().Attribute("texture") == "native-tooltip" &&
            (int?)label.Attribute("font_size") == 32,
            "Notification samples reuse native background artwork, bounds, placement and fonts without changing the live banner.");
        check((string?)label.Attribute(Text.LabelAttribute) == "wailaPreviewPlaceholder" && label.Attribute("parse_actions") == null &&
            !preview.Descendants("sprite").Any() && !preview.Descendants("button").Any() &&
            !preview.DescendantsAndSelf().Attributes().Any(attribute => attribute.Value.Contains('{') ||
                attribute.Name.LocalName.StartsWith("on_", StringComparison.Ordinal) && attribute.Value == "true"),
            "Notification samples have localized text without dynamic icons, input handlers or gameplay bindings.");
        foreach (bool modern in new[] { false, true })
        {
            XElement popup = CreatePopupLayout(modern);
            XDocument vanilla = new XDocument(new XElement("windows", new XElement(popup)));
            SettingsHudPreview.Inject(vanilla.Root!, modern);
            XElement sample = vanilla.Root!.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.NotificationId));
            XElement text = sample.Element("label")!;
            check(XNode.DeepEquals(popup, vanilla.Root.Element("window")) &&
                (string?)sample.Attribute("anchor") == (modern ? "Bottom" : "CenterBottom") &&
                (string?)sample.Attribute("pos") == "0,100" && (int?)text.Attribute("font_size") == 32 &&
                (string?)text.Attribute("upper_case") == "true" && (string?)text.Attribute("overflow") == "resizefreely" &&
                (string?)text.Attribute("effect") == "outline" && (string?)text.Attribute("pivot") == "bottom" &&
                (string?)text.Attribute(Text.LabelAttribute) == "wailaPreviewPlaceholder" &&
                !sample.DescendantsAndSelf().Attributes().Any(attribute => attribute.Value.Contains('{')),
                "Vanilla and 3.5 notification samples retain their native text-only style, capitalization and bottom placement without fading bindings.");
            vanilla.Root.Add(new XElement(original));
            vanilla.Root.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.NotificationId)).Remove();
            SettingsHudPreview.Inject(vanilla.Root, modern);
            check(vanilla.Root.Elements("window").Single(window => HudDefinition.HasName(window, SettingsHudPreview.NotificationId))
                .Descendants("texture").Any(), "UL's native notification layout takes precedence over the vanilla popup when both exist.");
        }
    }

    private static XElement CreatePopupLayout(bool modern) => XElement.Parse($@"<window name='toolTipPopups' width='100' height='25'
        depth='100' anchor='{(modern ? "Bottom" : "CenterBottom")}' pos='0,100' controller='PopupToolTip'>
        <label name='lblText' pos='0,{{yoffset_secondrow}}' update_position='true' text='{{text}}' color='255,255,255,{{textalpha}}'
        font_size='32' overflow='resizefreely' upper_case='true' parse_actions='true' pivot='bottom' justify='center'
        effect='outline' effect_distance='1,1' effect_color='[black]'/></window>");

    private static void CheckCapture(HudDefinition definition, UiTheme theme, string path, Action<bool, string> check, bool notificationAvailable = true)
    {
        bool ul = theme == UiTheme.UndeadLegacy;
        bool modern = theme == UiTheme.VanillaModern;
        XUi ui = new XUi();
        LocalPlayerUI player = new LocalPlayerUI { xui = ui };
        XUiController live = CreateGroup(ui, player, "toolbelt");
        XUiController compass = CreateGroup(ui, player, "compass");
        XUiController popups = CreateGroup(ui, player, "toolTip");
        XUiV_Window belt = AddWindow(live, "windowToolbelt", ui.GetAnchor(UIAnchor.Side.TopLeft).transform,
            new Vector3(ul ? -120 : -376, ul ? 47 : 84, 0), ul ? "UL native toolbelt" : "Vanilla native toolbelt");
        XUiV_Window stats = AddWindow(live, ul ? "windowHudLeft" : "HUDLeftStatBars", ui.GetAnchor(UIAnchor.Side.TopLeft).transform,
            new Vector3(ul ? 20 : 9, ul ? 62 : 156, 0), ul ? "hud_bar_1 + symbol_bar_hp" : "menu_empty3px + health");
        XUiV_Window ammo = AddWindow(live, ul ? "windowHudRight" : "HUDRightStatBars", ui.GetAnchor(UIAnchor.Side.BottomRight).transform,
            new Vector3(-395, 109, 0), ul ? "ulmHudAmmo" : "ui_game_popup");
        XUiV_Window heading = AddWindow(compass, "windowCompass", ui.GetAnchor(UIAnchor.Side.TopLeft).transform,
            new Vector3(-290, -9, 0), ul ? "ulmCompassWindow" : "native compass");
        XUiV_Window notice = AddWindow(compass, "windowEntering", ui.GetAnchor(UIAnchor.Side.TopLeft).transform,
            new Vector3(0, -85, 0), "native notice");
        XUiV_Label nativeMessage = new XUiV_Label { Text = "An actual storm warning" };
        compass.GetChildById("windowEntering")!.AddView("MessageContent", nativeMessage);
        XUiV_Window? notification = null;
        XUiV_Label notificationMessage = new XUiV_Label { Text = "Actual toolbelt notification" };
        if (notificationAvailable)
        {
            XUiController group = ul ? live : popups;
            string window = ul ? "windowToolbeltTooltip" : "toolTipPopups";
            notification = AddWindow(group, window, ui.GetAnchor(UIAnchor.Side.BottomRight).transform,
                new Vector3(0, ul ? 168 : 100, 0), ul ? "UL native tooltip texture" : "Vanilla outlined uppercase popup");
            group.GetChildById(window)!.AddView(ul ? "message" : "lblText", notificationMessage);
            notification.IsVisible = !ul;
            if (!ul)
                notificationMessage.Color = new Color(1f, 1f, 1f, 0f);
        }
        AddWindow(live, "hiddenNativeWindow", ui.transform, new Vector3(), "hidden").IsVisible = false;
        live.AddController(definition.WindowName, new BlockHud { ViewComponent = new XUiV_Window { ID = definition.WindowName } });
        XDocument document = XDocument.Parse("<windows><window name='ingameMenu'><grid name='buttons'><simplebutton name='btnOptions'/></grid></window><window name='windowEntering'><rect pos='-170,-85'><label name='MessageContent' font_size='28' width='340' height='98'/></rect></window></windows>");
        if (ul)
        {
            document.Descendants("simplebutton").Single().Name = "ulmMenuButton";
            document.Root!.Add(new XElement("window", new XAttribute("name", "windowToolbeltTooltip"),
                new XAttribute("size", "660,150"), new XAttribute("pos", "0,168"),
                new XElement("rect", new XAttribute("size", "860,100"),
                    new XElement("texture", new XAttribute("style", "ulmTooltip")),
                    new XElement("label", new XAttribute("name", "message"), new XAttribute("font_size", 32)))));
        }
        else if (notificationAvailable)
            document.Root!.Add(CreatePopupLayout(modern));
        SettingsUi.Inject(document, definition, "Waila.BlockHud, Waila", modern);
        // Its live controller belongs to the separate toolTip group, constructed above.
        document.Root!.Elements("window").Where(window => HudDefinition.HasName(window, "toolTipPopups")).Remove();
        XUiController root = TestUi.CreateRoot(document, player);
        ModApi.Definition = definition;
        ModApi.ModernAnchors = modern;
        ModApi.Preferences = new SettingsStore(path, definition.Defaults);
        GameObject[] cleanupSnapshots = Array.Empty<GameObject>();
        try
        {
            root.Init();
            SettingsHudPreview context = (SettingsHudPreview)root.GetChildById(SettingsHudPreview.ContextId)!;
            root.OnOpen();
            root.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
            root.Update(0f);
            check(SettingsHudPreview.WindowIds.All(id => !root.GetChildById(id)!.ViewComponent.IsVisible),
                "Native HUD examples stay hidden until a valid capture configures this pause group.");
            root.OnClose();
            SettingsHudPreview.CaptureBeforePause(root.GetChildById("ingameMenu")!);
            check(context.Snapshots.Count == 4 && context.Snapshots.All(snapshot => !snapshot.Root.activeSelf),
                "Opening pause captures native toolbelt, stats, active-item and compass windows while excluding hidden windows and Waila.");
            foreach ((GameObject snapshot, XUiView source) in context.Snapshots)
            {
                Transform clone = snapshot.transform.GetChild(0);
                UIWidget copied = clone.GetComponent<UIWidget>()!;
                UIWidget originalWidget = source.UiTransform.GetComponent<UIWidget>()!;
                check(clone.position == source.UiTransform.position && clone.rotation == source.UiTransform.rotation &&
                    clone.lossyScale == source.UiTransform.lossyScale && copied.Artwork == originalWidget.Artwork &&
                    copied.Colour == originalWidget.Colour && copied.Fill == originalWidget.Fill,
                    "Captured visuals retain each version's actual native artwork, fill, colour, offsets, rotations and scale.");
                check(snapshot.GetComponentsInChildren<Component>(true).All(component => component is Transform or UIWidget or UIPanel) &&
                    source.UiTransform.GetComponent<Collider>()!.enabled && source.UiTransform.GetComponent<UIEventListener>()!.enabled,
                    "Snapshots strip input, layout and gameplay components while leaving original controls enabled.");
            }
            root.OnOpen();
            context.Update(0f);
            check(context.Snapshots.All(snapshot => !snapshot.Root.activeSelf), "The ordinary pause menu keeps HUD snapshots hidden.");
            foreach (XUiV_Window view in new[] { belt, stats, ammo })
                view.IsVisible = false;
            notice.IsVisible = false;
            root.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
            root.Update(0f);
            check(context.Snapshots.Count(snapshot => snapshot.Root.activeSelf) == 3 &&
                !context.Snapshots.Single(snapshot => ReferenceEquals(snapshot.Source, heading)).Root.activeSelf,
                "Settings display the hidden native HUD and avoid duplicating a compass that UL still shows live.");
            heading.IsVisible = false;
            root.Update(0f);
            check(context.Snapshots.All(snapshot => snapshot.Root.activeSelf), "A compass hidden by vanilla menus uses its captured native appearance.");
            XUiV_Window area = root.RequiredView<XUiV_Window>(SettingsHudPreview.AreaId);
            check(area.IsVisible && root.RequiredView<XUiV_Label>("wailaPreviewAreaText").Text == Text.Get("wailaPreviewPlaceholder"),
                "An inactive native area banner leaves the localized area example available.");
            notice.IsVisible = true;
            root.Update(0f);
            check(!area.IsVisible, "An actual visible area banner is not overdrawn by the area example.");
            nativeMessage.Text = string.Empty;
            root.Update(0f);
            check(area.IsVisible, "An empty native banner container does not suppress the area example.");
            SettingsHudPreview notificationPreview = (SettingsHudPreview)root.GetChildById(SettingsHudPreview.NotificationId)!;
            if (notification != null)
            {
                check(notificationPreview.ViewComponent.IsVisible &&
                    root.RequiredView<XUiV_Label>("wailaPreviewNotificationText").Text == Text.Get("wailaPreviewPlaceholder"),
                    "Settings show a localized native-shaped notification even when no notification was active on entering pause.");
                notification.UiTransform.localPosition = new Vector3(14, 272, 0);
                notification.UiTransform.localScale = new Vector3(0.8f, 0.8f, 1f);
                notificationMessage.UiTransform.localPosition = new Vector3(0, 82, 0);
                notificationMessage.UiTransform.localRotation = Quaternion.Euler(0, 0, 5);
                root.Update(0f);
                Transform previewTransform = notificationPreview.ViewComponent.UiTransform;
                Transform sampleText = root.RequiredView<XUiV_Label>("wailaPreviewNotificationText").UiTransform;
                check(ReferenceEquals(previewTransform.parent, notification.UiTransform.parent) &&
                    previewTransform.position == notification.UiTransform.position && previewTransform.rotation == notification.UiTransform.rotation &&
                    previewTransform.lossyScale == notification.UiTransform.lossyScale,
                    "Notification samples follow the real banner's runtime anchor, offsets, rotation and HUD scale even while it is hidden.");
                check(sampleText.localPosition == notificationMessage.UiTransform.localPosition &&
                    sampleText.localRotation == notificationMessage.UiTransform.localRotation &&
                    !ReferenceEquals(sampleText.parent, notificationMessage.UiTransform.parent),
                    "Notification text follows runtime toolbelt-row offsets while staying inside the private sample hierarchy.");
                CheckUnchangedUpdates(notificationPreview, check);
                notification.IsVisible = true;
                notificationMessage.Color = new Color(1f, 1f, 1f, 1f);
                root.Update(0f);
                check(!notificationPreview.ViewComponent.IsVisible, "A live notification suppresses the sample.");
                notificationMessage.Color = new Color(1f, 1f, 1f, 0f);
                root.Update(0f);
                check(notificationPreview.ViewComponent.IsVisible, "A transparent native notification does not hide the sample.");
                notificationMessage.Color = new Color(1f, 1f, 1f, 1f);
                context.Capture();
                root.Update(0f);
                check(context.Snapshots.Any(snapshot => ReferenceEquals(snapshot.Source, notification) && !snapshot.Root.activeSelf) &&
                    !notificationPreview.ViewComponent.IsVisible, "A captured notification is not duplicated while its real text is still visible.");
                notification.IsVisible = !ul;
                notificationMessage.Color = new Color(1f, 1f, 1f, 0f);
                root.Update(0f);
                check(context.Snapshots.Any(snapshot => ReferenceEquals(snapshot.Source, notification) && snapshot.Root.activeSelf) &&
                    !notificationPreview.ViewComponent.IsVisible,
                    "A notification active before pause keeps its captured content when the original hides or fades inside a visible window.");
            }
            else
                check(!notificationPreview.ViewComponent.IsVisible, "Games without a native toolbelt notification window do not show a fabricated banner.");
            CheckUnchangedUpdates(context, check);
            root.RequiredButton(SettingsUi.DoneId).Pressed(-1);
            root.Update(0f);
            check(context.Snapshots.All(snapshot => !snapshot.Root.activeSelf) && !notificationPreview.ViewComponent.IsVisible,
                "Done hides every HUD snapshot and notification sample.");
            root.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
            root.Update(0f);
            GameObject[] previous = context.Snapshots.Select(snapshot => snapshot.Root).ToArray();
            root.OnClose();
            context.Update(0f);
            check(context.Snapshots.Count == 0 && previous.All(snapshot => snapshot.Destroyed && !snapshot.activeSelf),
                "Escape destroys captured visuals and releases references to the old native HUD.");
            if (notification != null)
            {
                context.Capture();
                root.OnOpen();
                root.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
                root.Update(0f);
                check(notificationPreview.ViewComponent.IsVisible, "Reopening without an active notification clears captured-notice suppression.");
                root.OnClose();
            }
            belt.IsVisible = true;
            context.Capture();
            root.OnOpen();
            root.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
            root.Update(0f);
            GameObject captured = context.Snapshots.First().Root;
            player.xui = new XUi();
            context.Update(0f);
            root.Update(0f);
            check(context.Snapshots.Count == 0 && captured.Destroyed &&
                SettingsHudPreview.WindowIds.All(id => !root.GetChildById(id)!.ViewComponent.IsVisible),
                "Replacing the player UI invalidates captured geometry and every banner example without allowing them to reopen.");
            player.xui = ui;
            context.Capture();
            root.Update(0f);
            Transform anchor = belt.UiTransform.parent!;
            int nativeChildren = anchor.childCount - context.Snapshots.Count(snapshot => snapshot.Root.transform.parent == anchor);
            GameObject[] previousCapture = context.Snapshots.Select(snapshot => snapshot.Root).ToArray();
            stats.IsVisible = true;
            stats.UiTransform.gameObject.CloneFailure = new InvalidOperationException("Native snapshot failed.");
            int failures = ModApi.Failures.Count;
            context.Capture();
            root.Update(0f);
            check(context.Snapshots.Count == 0 && previousCapture.All(snapshot => snapshot.Destroyed) &&
                anchor.childCount == nativeChildren &&
                SettingsHudPreview.WindowIds.All(id => !root.GetChildById(id)!.ViewComponent.IsVisible),
                "A partial capture failure destroys old and newly created snapshots and clears both sibling banner examples.");
            stats.UiTransform.gameObject.CloneFailure = null;
            context.Capture();
            root.Update(0f);
            check(ModApi.Failures.Count == failures + 1 && context.Snapshots.Count == 0 &&
                root.RequiredView<XUiView>(SettingsUi.PreviewWindowId).IsVisible,
                "A failed native capture is reported once and leaves Waila's own target preview available.");
            root.Cleanup();
            root = TestUi.CreateRoot(document, player);
            root.Init();
            SettingsHudPreview recovered = (SettingsHudPreview)root.GetChildById(SettingsHudPreview.ContextId)!;
            recovered.Capture();
            cleanupSnapshots = recovered.Snapshots.Select(snapshot => snapshot.Root).ToArray();
            check(cleanupSnapshots.Length > 0, "A rebuilt settings UI can capture normally after an earlier UI session failed.");
        }
        finally
        {
            root.Cleanup();
        }
        check(((SettingsHudPreview)root.GetChildById(SettingsHudPreview.ContextId)!).Snapshots.Count == 0 &&
            cleanupSnapshots.All(snapshot => snapshot.Destroyed && !snapshot.activeInHierarchy &&
                snapshot.transform.GetChild(0).gameObject.Destroyed),
            "Direct UI cleanup destroys cached snapshots without waiting for another frame.");
    }

    private static XUiController CreateGroup(XUi ui, LocalPlayerUI player, string name)
    {
        XUiWindowGroup group = new XUiWindowGroup { ID = name, playerUI = player };
        group.Controller.WindowGroup = group;
        ui.WindowGroups.Add(group);
        return group.Controller;
    }

    private static XUiV_Window AddWindow(XUiController group, string name, Transform anchor, Vector3 position, string artwork)
    {
        XUiV_Window view = new XUiV_Window { ID = name };
        view.UiTransform.Parent = anchor;
        view.UiTransform.localPosition = position;
        view.UiTransform.localRotation = Quaternion.Euler(0, 0, -15);
        view.UiTransform.localScale = new Vector3(1.2f, 0.9f, 1f);
        view.UiTransform.AddComponent(new UIWidget { Artwork = artwork, Fill = 0.73f, Colour = new Color(0.8f, 0.2f, 0.1f, 0.7f) });
        view.UiTransform.AddComponent(new UIPanel());
        view.UiTransform.AddComponent(new Collider());
        view.UiTransform.AddComponent(new UIEventListener());
        view.UiTransform.AddComponent(new UIGrid());
        Transform hidden = new Transform { Parent = view.UiTransform };
        hidden.gameObject.SetActive(false);
        hidden.AddComponent(new UIEventListener());
        group.AddView(name, view);
        return view;
    }

    private static void CheckUnchangedUpdates(SettingsHudPreview context, Action<bool, string> check)
    {
        GameObject[] roots = context.Snapshots.Select(snapshot => snapshot.Root).ToArray();
        int[] writes = roots.Select(root => root.ActivationWrites).ToArray();
        context.Update(0f);
        int visibilityWrites = context.ViewComponent.VisibilityWrites;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int update = 0; update < 128; update++)
            context.Update(0f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0 && context.ViewComponent.VisibilityWrites == visibilityWrites &&
            roots.Select((root, index) => root.ActivationWrites == writes[index]).All(unchanged => unchanged),
            "Unchanged native snapshots allocate nothing and do not rewrite their activation state each frame.");
    }
}
