using System;
using System.Xml.Linq;
using UnityEngine;

namespace Waila;

/// <summary>Docks UL's original effect controls without moving their controllers or replacing their bindings.</summary>
public sealed class TargetEffects : XUiController
{
    internal const string PreviewId = "wailaEffectPreview";
    internal const string PreviewGridId = "wailaEffectSamples";
    private const int PreviewCellSize = 58;
    private XUiV_Grid grid = null!;
    private UIGrid nativeGrid = null!;
    private XUiView[] entries = Array.Empty<XUiView>();
    private ViewportAnchors viewportAnchors;
    private Vector3 nativePosition;
    private Vector3 nativeScale;
    private Quaternion nativeRotation;
    private Vector3 gridOrigin;
    private Vector3 gridScale;
    private Quaternion gridRotation;
    private bool nativeGridEnabled;
    private bool docked;
    private bool failed;
    private bool preview;
    private BlockHud? previewHud;

    public override void Init()
    {
        base.Init();
        try
        {
            preview = ViewComponent.ID == PreviewId;
            if (preview)
                previewHud = WindowGroup.Controller.GetChildById(SettingsUi.PreviewWindowId) as BlockHud
                    ?? throw new FormatException("Missing Waila effect preview owner.");
            XUiController controls = GetChildById(preview ? PreviewGridId : "TargetBuffs") ?? throw new FormatException("Missing UL target effects grid.");
            grid = controls.ViewComponent as XUiV_Grid ?? throw new FormatException("Invalid UL target effects grid.");
            nativeGrid = grid.UiTransform.GetComponent<UIGrid>() ?? throw new FormatException("Missing native target effects layout component.");
            if (grid.CellWidth <= 0 || grid.CellHeight <= 0 || controls.Children.Count == 0)
                throw new FormatException("UL target effects require positive cell dimensions.");
            entries = new XUiView[controls.Children.Count];
            for (int index = 0; index < entries.Length; index++)
                entries[index] = controls.Children[index].ViewComponent;
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    public override void Update(float deltaTime)
    {
        base.Update(deltaTime);
        if (failed && preview)
        {
            ViewComponent.IsVisible = false;
            return;
        }
        try
        {
            // XUi requests native grid repositioning every update, even after the component is disabled.
            if (docked)
                nativeGrid.enabled = false;
            BlockHud? hud = preview ? previewHud : NativeTargetBar.FindHud(this);
            HudSettings? settings = ModApi.Preferences?.Current;
            HudDefinition? definition = ModApi.Definition;
            bool active = preview ? hud?.IsOpen == true && SettingsPanel.OwnsPreview(WindowGroup)
                : hud?.OwnsNativeDisplay(false) == true;
            if (!IsOpen || !active || settings == null || definition == null || (preview && (!settings.Enabled || !settings.EntitiesEnabled)))
            {
                Restore(visible: !preview);
                return;
            }
            EffectSettings effects = settings.Effects;
            if (!effects.Enabled)
            {
                Restore(visible: false);
                return;
            }
            if (!preview && hud!.HiddenByKeybind)
            {
                Restore(visible: settings.KeepEffectsWhenHidden);
                return;
            }
            if (failed || effects.Placement == EffectPlacement.Native)
            {
                Restore(visible: !preview);
                return;
            }

            ViewComponent.IsVisible = preview || hud!.HasFocusedEntityTarget;
            if (!ViewComponent.IsVisible)
            {
                viewportAnchors = default;
                return;
            }
            int visible = 0;
            for (int index = 0; index < entries.Length; index++)
                if (entries[index].IsVisible)
                    visible++;
            if (visible == 0)
            {
                viewportAnchors = default;
                return;
            }
            if (!docked)
            {
                Transform transform = ViewComponent.UiTransform;
                nativePosition = transform.localPosition;
                nativeScale = transform.localScale;
                nativeRotation = transform.localRotation;
                gridOrigin = transform.InverseTransformPoint(grid.UiTransform.position);
                Vector3 scale = transform.lossyScale;
                gridScale = Divide(grid.UiTransform.lossyScale, scale);
                gridRotation = Quaternion.Inverse(transform.rotation) * grid.UiTransform.rotation;
                nativeGridEnabled = nativeGrid.enabled;
                docked = true;
                nativeGrid.enabled = false;
            }

            EffectLayout layout = new EffectLayout(definition.Width, hud!.ContentHeight, grid.CellWidth, grid.CellHeight,
                visible, settings.Anchor, effects);
            Transform reference = hud!.ContentTransform;
            (Vector3 upper, Vector3 lower) = ReadViewport(reference);
            const int margin = 8;
            layout = layout.Fit(upper.x + margin, upper.y - margin, lower.x - margin, lower.y + margin);
            Align(reference, layout.Scale);
            int tile = 0;
            for (int index = 0; index < entries.Length; index++)
            {
                XUiView entry = entries[index];
                if (!entry.IsVisible)
                    continue;
                (float x, float y) = layout.Position(tile++);
                Transform transform = entry.UiTransform;
                Vector3 position = new Vector3(x / layout.Scale, y / layout.Scale, transform.localPosition.z);
                if (transform.localPosition != position)
                    transform.localPosition = position;
            }
        }
        catch (Exception exception)
        {
            Fail(exception);
            Restore(visible: !preview);
        }
    }

    public override void OnClose()
    {
        Restore();
        base.OnClose();
    }

    public override void Cleanup()
    {
        Restore();
        entries = Array.Empty<XUiView>();
        previewHud = null;
        base.Cleanup();
    }

    private (Vector3 Upper, Vector3 Lower) ReadViewport(Transform reference)
    {
        (Transform topLeft, Transform bottomRight) = viewportAnchors.Read(WindowGroup?.playerUI?.xui);
        return (reference.InverseTransformPoint(topLeft.position), reference.InverseTransformPoint(bottomRight.position));
    }

    private void Align(Transform reference, float scale)
    {
        Transform transform = ViewComponent.UiTransform;
        Vector3 desired = reference.lossyScale;
        Vector3 parent = transform.parent.lossyScale;
        Vector3 localScale = Divide(new Vector3(desired.x * scale, desired.y * scale, desired.z),
            new Vector3(parent.x * gridScale.x, parent.y * gridScale.y, parent.z * gridScale.z));
        if (transform.localScale != localScale)
            transform.localScale = localScale;
        Quaternion rotation = reference.rotation * Quaternion.Inverse(gridRotation);
        if (transform.rotation != rotation)
            transform.rotation = rotation;
        Vector3 position = reference.position - transform.TransformVector(gridOrigin);
        if (transform.position != position)
            transform.position = position;
    }

    private static Vector3 Divide(Vector3 numerator, Vector3 denominator)
    {
        if (denominator.x == 0 || denominator.y == 0 || denominator.z == 0)
            throw new InvalidOperationException("The native effects transform has zero scale.");
        return new Vector3(numerator.x / denominator.x, numerator.y / denominator.y, numerator.z / denominator.z);
    }

    private void Restore(bool visible = true)
    {
        viewportAnchors = default;
        if (ViewComponent.UiTransform)
            ViewComponent.IsVisible = visible;
        if (!docked)
            return;
        docked = false;
        Transform transform = ViewComponent.UiTransform;
        if (transform)
        {
            transform.localPosition = nativePosition;
            transform.localScale = nativeScale;
            transform.localRotation = nativeRotation;
        }
        if (nativeGrid)
        {
            nativeGrid.enabled = nativeGridEnabled;
            // NGUI can invoke another mod's callback here; teardown must still complete if it fails.
            try { nativeGrid.Reposition(); }
            catch (Exception exception) { Fail(exception); }
        }
    }

    private void Fail(Exception exception)
    {
        if (failed)
            return;
        failed = true;
        ModApi.ReportFailure(preview ? "Could not display the sample target effects." :
            "Could not position target effects. UL's native effect layout remains available.", exception);
    }

    internal static XElement CreatePreview()
    {
        XElement grid = new XElement("grid", new XAttribute("name", PreviewGridId), new XAttribute("rows", 1),
            new XAttribute("cols", 3), new XAttribute("cell_width", PreviewCellSize), new XAttribute("cell_height", PreviewCellSize));
        (string Icon, string Value)[] samples = { ("ui_game_symbol_water", "20"), ("ui_game_symbol_fire", "0:30"), ("ui_game_symbol_water", "75%") };
        for (int index = 0; index < samples.Length; index++)
        {
            XElement icon = NativeUi.Sprite(samples[index].Icon, "[labelColor]", 38, 38, 9, -9);
            icon.SetAttributeValue("type", "simple");
            icon.SetAttributeValue("depth", 4);
            icon.SetAttributeValue("foregroundlayer", true);
            grid.Add(new XElement("rect", new XAttribute("size", NativeUi.Pair(PreviewCellSize, PreviewCellSize)),
                new XElement("texture", new XAttribute("style", "ulmBuff")),
                icon,
                NativeUi.Label("wailaEffectValue" + index, samples[index].Value, 0, -34, 54, 28, 20, "right")));
        }
        return new XElement("rect", new XAttribute("name", PreviewId), new XAttribute("visible", false),
            new XAttribute("controller", NativeTargetBar.EffectsController), grid);
    }
}
