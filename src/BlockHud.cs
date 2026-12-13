using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace Waila;

public sealed class BlockHud : XUiController
{
    private static readonly FieldInfo? legacyRootNode = typeof(XUiView).GetField("rootNode", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private TargetSnapshot displayedTarget;
    private string? displayedModName;
    private bool refreshName = true;
    private XUiView content = null!;
    private XUiV_Sprite background = null!;
    private XUiV_Label nameLabel = null!;
    private XUiV_Label healthLabel = null!;
    private XUiView bar = null!;
    private XUiV_Sprite fill = null!;
    private XUiV_Window window = null!;
    private Color nameColour;
    private Color healthColour;
    private Color fillColour;
    private HudSettings? appliedSettings;
    private LocalPlayerUI? registeredPlayerUi;
    // Tracking a UI by instance ID avoids retaining its old object tree after replacement.
    private (EntityPlayerLocal? Player, World? World, int? UiId) targetContext;
    private ViewportAnchors viewportAnchors;
    private (float Width, float Height) appliedViewport;
    private bool preview;
    private bool hasTarget;
    private bool failed;
    private float elapsed;
    private float lingerRemaining;
    private int previewStep;
    private bool cyclingPreview;
    private int contentHeight = HudLayout.FullHeight;
    private HudInput input;
    private WeakReference<EntityPlayerLocal>? inputPlayer;
    private WeakReference<World>? inputWorld;
    private (int? PlayerUiId, int? UiId) inputContext;

    internal bool HasEntityTarget => hasTarget && displayedTarget.Entity is not null;
    internal bool HasFocusedEntityTarget => HasEntityTarget && lingerRemaining <= 0f;
    internal Transform ContentTransform => content.UiTransform;
    internal int ContentHeight => contentHeight;

    internal bool HiddenByKeybind => input.Hidden;
    internal bool OwnsNativeDisplay(bool isBlock) => IsOpen && !preview && !failed && ModApi.Definition != null &&
        ModApi.Preferences?.Current is HudSettings settings && settings.Enabled && (isBlock ? settings.ShowBlocks : settings.EntitiesEnabled);
    internal bool ReplacesNativeBar(bool isBlock) => OwnsNativeDisplay(isBlock) &&
        (!HiddenByKeybind || ModApi.Preferences!.Current.ShowNativeBarWhenHidden == false);

    public override void Init()
    {
        base.Init();
        window = ViewComponent as XUiV_Window ?? throw new FormatException("Waila requires a window view.");
        preview = window.ID == SettingsUi.PreviewWindowId;
        content = this.RequiredView<XUiView>(HudDefinition.ContentId);
        background = this.RequiredView<XUiV_Sprite>(HudDefinition.FrameId);
        nameLabel = this.RequiredView<XUiV_Label>(HudDefinition.NameId);
        healthLabel = this.RequiredView<XUiV_Label>(HudDefinition.HealthId);
        bar = this.RequiredView<XUiView>(HudDefinition.BarId);
        fill = this.RequiredView<XUiV_Sprite>(HudDefinition.FillId);
        nameColour = nameLabel.Color;
        healthColour = healthLabel.Color;
        fillColour = fill.Color;
        Localization.LanguageSelected += OnLanguageSelected;
        if (!preview)
            Application.focusChanged += OnFocusChanged;
        content.IsVisible = false;
    }

    public override void OnOpen()
    {
        base.OnOpen();
        input.Suspend();
        elapsed = float.MaxValue;
        // XUi reopens hidden children, so their configured visibility must be applied again.
        displayedTarget = default;
        displayedModName = null;
        refreshName = true;
        hasTarget = false;
        lingerRemaining = 0f;
        content.IsVisible = false;
        if (!preview && !failed)
            RegisterNativeBar(WindowGroup?.playerUI);
    }

    public override void OnClose()
    {
        input.Suspend();
        Hide();
        RegisterNativeBar(null);
        displayedTarget = default;
        base.OnClose();
    }

    public override void Update(float deltaTime)
    {
        base.Update(deltaTime);
        HudDefinition? definition = ModApi.Definition;
        HudSettings? settings = ModApi.Preferences?.Current;
        LocalPlayerUI? playerUi = WindowGroup?.playerUI;
        EntityPlayerLocal? player = playerUi?.entityPlayer;
        XUi? ui = IsOpen && !failed && playerUi ? playerUi!.xui : null;
        int? uiId = ui ? ui!.GetInstanceID() : (int?)null;
        bool ownerChanged = !preview && (!ReferenceEquals(registeredPlayerUi, playerUi) ||
            !ReferenceEquals(targetContext.Player, player) || !ReferenceEquals(targetContext.World, player?.world) ||
            targetContext.UiId != uiId);
        if (IsOpen && !preview && !failed)
            RegisterNativeBar(playerUi);
        if (IsOpen && !preview && !failed && settings != null)
        {
            bool resetInput = settings.Binding.IsBound && (ownerChanged || inputPlayer == null) &&
                UpdateInputContext(playerUi, player, uiId);
            input.Update(settings, settings.Binding.IsBound && definition != null && ui && settings.Enabled &&
                player != null && player.IsAlive() && Application.isFocused && playerUi!.windowManager.IsHUDEnabled() &&
                !playerUi.windowManager.IsModalWindowOpen() && !playerUi.windowManager.IsCursorWindowOpen() &&
                !playerUi.windowManager.IsInputLocked && !playerUi.windowManager.IsInputActive(), resetInput);
        }
        if (!IsOpen || failed || definition == null || settings == null || playerUi == null || !ui || !settings.Enabled ||
            (preview ? !SettingsPanel.OwnsPreview(WindowGroup) : player == null || !player.IsAlive() ||
                input.Hidden || !playerUi.windowManager.IsHUDEnabled() || playerUi.windowManager.IsModalWindowOpen()))
        {
            elapsed = float.MaxValue;
            targetContext = IsOpen && !failed && !preview ? (player, player?.world, uiId) : default;
            viewportAnchors = default;
            Hide();
            return;
        }

        try
        {
            if (ownerChanged)
                Hide();
            bool settingsChanged = !ReferenceEquals(appliedSettings, settings);
            (float Width, float Height) viewport = ReadViewport(ui!, settings.Anchor);
            if (settingsChanged || viewport != appliedViewport)
            {
                ApplyPosition(definition, settings, viewport);
                string anchor = HudDefinition.AnchorName(settings.Anchor, ModApi.ModernAnchors);
                if (window.Anchor != anchor)
                {
                    // Legacy XUi caches its anchor transform even after Anchor is changed.
                    if (!ModApi.ModernAnchors)
                        (legacyRootNode ?? throw new MissingFieldException(typeof(XUiView).FullName, "rootNode")).SetValue(window, null);
                    window.Anchor = anchor;
                }
                appliedSettings = settings;
                appliedViewport = viewport;
            }
            if (settingsChanged || ownerChanged)
            {
                refreshName = true;
                elapsed = float.MaxValue;
            }
            if (!preview)
                targetContext = (player, player!.world, uiId);
            // Native view refreshes can reset transforms, including when visibility changes.
            Vector3 scale = content.UiTransform.localScale;
            if (scale.x != settings.Scale || scale.y != settings.Scale)
                content.UiTransform.localScale = new Vector3(settings.Scale, settings.Scale, 1f);

            if (preview)
            {
                // A paused single-player game supplies a zero game delta; the menu preview still advances.
                UpdatePreview(Time.unscaledDeltaTime, definition, settings, settingsChanged);
                return;
            }

            if (lingerRemaining > 0f)
            {
                lingerRemaining -= deltaTime;
                if (lingerRemaining <= 0f || !EntityTargetReader.CanRead(player!, settings, displayedTarget.Entity, displayedTarget.DistanceSquared))
                    Hide();
            }
            elapsed += deltaTime;
            if (elapsed < settings.UpdateInterval)
                return;
            elapsed = 0f;
            if (!TargetReader.TryRead(player!, settings, out TargetSnapshot next))
            {
                if (!EntityTargetReader.TryRead(player!, settings, displayedTarget.Entity,
                    displayedTarget.DistanceSquared, out next))
                {
                    Hide();
                    return;
                }
                if (lingerRemaining <= 0f)
                    lingerRemaining = LingerDuration(next.DistanceSquared);
            }
            else
                lingerRemaining = 0f;

            bool healthChanged = refreshName || !displayedTarget.Health.Equals(next.Health);
            string? modName = settings.ShowTargetName && (next.Entity is EntityZombie or EntityAnimal) && WindowGroup is XUiWindowGroup owner
                ? ModApi.NamedEntities?.Read(next.Entity, next.NameKey, owner) : null;
            // Hidden names must still track block/entity transitions for effect visibility and entity release.
            bool nameChanged = refreshName || !ReferenceEquals(displayedTarget.Block, next.Block) ||
                !ReferenceEquals(displayedTarget.Entity, next.Entity) || displayedTarget.NameKey != next.NameKey ||
                displayedTarget.EntityClass != next.EntityClass || displayedModName != modName;
            displayedTarget = next;
            if (hasTarget && !nameChanged && !healthChanged)
                return;

            if (nameChanged && settings.ShowTargetName)
                nameLabel.SetTextIfChanged(modName ?? ResolveName(next));

            if (healthChanged)
                UpdateHealth(next.Health, settings);
            ApplyLayout(definition, settings, next.Health.HasHealth, !string.IsNullOrWhiteSpace(nameLabel.Text));
            displayedModName = modName;
            refreshName = false;
            hasTarget = true;
        }
        catch (Exception exception)
        {
            failed = true;
            RegisterNativeBar(null);
            Hide();
            ModApi.ReportFailure("Could not display the focused target. HUD disabled for this UI session.", exception);
        }
    }

    public override void Cleanup()
    {
        Localization.LanguageSelected -= OnLanguageSelected;
        Application.focusChanged -= OnFocusChanged;
        RegisterNativeBar(null);
        Hide();
        displayedTarget = default;
        displayedModName = null;
        inputPlayer = null;
        inputWorld = null;
        inputContext = default;
        input = default;
        base.Cleanup();
    }

    private void OnLanguageSelected(string language) => refreshName = true;

    private void OnFocusChanged(bool focused)
    {
        if (!focused)
            input.Suspend();
    }

    private bool UpdateInputContext(LocalPlayerUI? playerUi, EntityPlayerLocal? player, int? uiId)
    {
        int? playerUiId = playerUi ? playerUi!.GetInstanceID() : (int?)null;
        World? world = player?.world;
        EntityPlayerLocal? previousPlayer = null;
        World? previousWorld = null;
        inputPlayer?.TryGetTarget(out previousPlayer);
        inputWorld?.TryGetTarget(out previousWorld);
        bool changed = inputPlayer != null && (inputContext != (playerUiId, uiId) ||
            !ReferenceEquals(previousPlayer, player) || !ReferenceEquals(previousWorld, world));
        // Weak ownership survives menu closures without retaining a disconnected player or world.
        if (inputPlayer == null)
        {
            inputPlayer = new WeakReference<EntityPlayerLocal>(player!);
            inputWorld = new WeakReference<World>(world!);
        }
        else
        {
            inputPlayer.SetTarget(player!);
            inputWorld!.SetTarget(world!);
        }
        inputContext = (playerUiId, uiId);
        return changed;
    }

    internal static float LingerDuration(float distanceSquared)
    {
        if (distanceSquared < 0f || float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared))
            throw new ArgumentOutOfRangeException(nameof(distanceSquared));
        const float minimumSeconds = 0.5f;
        const float maximumSeconds = 3f;
        SettingRange range = HudSettings.DistanceRange;
        float distance = range.Clamp((float)Math.Sqrt(distanceSquared));
        return minimumSeconds + (maximumSeconds - minimumSeconds) * (distance - range.Minimum) / (range.Maximum - range.Minimum);
    }

    private void RegisterNativeBar(LocalPlayerUI? playerUi)
    {
        if (playerUi == null)
        {
            targetContext = default;
            viewportAnchors = default;
        }
        if (ReferenceEquals(registeredPlayerUi, playerUi))
            return;
        NativeTargetBar.Unregister(registeredPlayerUi, this);
        registeredPlayerUi = playerUi;
        if (playerUi != null)
            NativeTargetBar.Register(playerUi, this);
    }

    private (float Width, float Height) ReadViewport(XUi ui, HudAnchor anchor)
    {
        if (!HudDefinition.UsesViewport(anchor))
        {
            viewportAnchors = default;
            return default;
        }
        (Transform topLeft, Transform bottomRight) = viewportAnchors.Read(ui);
        Vector3 span = window.UiTransform.InverseTransformVector(bottomRight.position - topLeft.position);
        return (span.x, -span.y);
    }

    private static string ResolveName(TargetSnapshot target) => target.Block != null ? BlockTargetReader.ReadName(target.Block) :
        target.Entity is EntityPlayer && !string.IsNullOrEmpty(target.NameKey) ? target.NameKey! :
        ModApi.EntityName(target.Entity ?? throw new InvalidOperationException("The HUD target has no block or entity."));

    private void UpdateHealth(TargetHealth health, HudSettings settings)
    {
        healthLabel.SetTextIfChanged(health.HasHealth && settings.ShowHealthNumbers
            ? health.Current.ToString(CultureInfo.InvariantCulture) + " / " + health.Maximum.ToString(CultureInfo.InvariantCulture)
            : string.Empty);
        float amount = health.Fill;
        if (fill.fillAmount != amount)
        {
            // The native Fill setter drops small changes and can leave a gap at full health.
            fill.fillAmount = amount;
            fill.isDirty = true;
        }
        HealthColours colours = settings.Colours;
        bool coloured = colours.Enabled && health.HasHealth && (colours.Numbers || colours.Bar || colours.Name);
        Color tint = coloured ? colours.Resolve(health) : default;
        Color desiredName = Tint(coloured && colours.Name, tint, nameColour);
        Color desiredHealth = Tint(coloured && colours.Numbers, tint, healthColour);
        Color desiredFill = Tint(coloured && colours.Bar, tint, fillColour);
        if (nameLabel.Color != desiredName)
            nameLabel.Color = desiredName;
        if (healthLabel.Color != desiredHealth)
            healthLabel.Color = desiredHealth;
        if (fill.Color != desiredFill)
            fill.Color = desiredFill;
    }

    private static Color Tint(bool enabled, Color tint, Color original) =>
        enabled ? new Color(tint.r, tint.g, tint.b, original.a) : original;

    private void UpdatePreview(float deltaTime, HudDefinition definition, HudSettings settings, bool settingsChanged)
    {
        if (refreshName)
        {
            nameLabel.SetTextIfChanged(Text.Get("wailaPreview"));
            refreshName = false;
        }
        bool cycle = ModApi.PreviewOwner?.Page == SettingsPage.Colours;
        if (!hasTarget || settingsChanged || cycle != cyclingPreview)
        {
            cyclingPreview = cycle;
            previewStep = 0;
            elapsed = 0f;
        }
        else if (cycle)
        {
            elapsed += deltaTime;
            const float previewInterval = 1.25f;
            if (elapsed < previewInterval)
                return;
            elapsed %= previewInterval;
            previewStep = (previewStep + 1) % (settings.Colours.Steps + 1);
        }
        else
            return;

        const int previewMaximum = 1000;
        int current = cycle ? previewStep == 0 ? previewMaximum :
            (int)(previewMaximum * (settings.Colours.Steps - previewStep + 0.5f) / settings.Colours.Steps) : previewMaximum * 3 / 4;
        UpdateHealth(TargetHealth.FromCurrent(current, previewMaximum), settings);
        ApplyLayout(definition, settings, hasHealth: true, hasName: true);
        hasTarget = true;
    }

    private void ApplyLayout(HudDefinition definition, HudSettings settings, bool hasHealth, bool hasName)
    {
        HudLayout layout = new HudLayout(settings, hasHealth, hasName);
        PlaceElement(nameLabel, layout.NameVisible, layout.NameY);
        PlaceElement(healthLabel, layout.HealthVisible, layout.HealthY);
        PlaceElement(bar, layout.BarVisible, layout.BarY);
        if (contentHeight != layout.Height)
        {
            contentHeight = layout.Height;
            ApplyPosition(definition, settings, appliedViewport);
        }
        Resize(content, layout.Height);
        Resize(background, layout.Height);
        content.IsVisible = layout.Height > 0;
    }

    private void ApplyPosition(HudDefinition definition, HudSettings settings, (float Width, float Height) viewport)
    {
        (int x, int y) = definition.Position(settings, viewport.Width, viewport.Height, contentHeight);
        if (window.Position.x != x || window.Position.y != y)
            window.Position = new Vector2i(x, y);
    }

    private static void PlaceElement(XUiView view, bool visible, int y)
    {
        if (view.IsVisible != visible)
            view.IsVisible = visible;
        if (visible && view.Position.y != y)
            view.Position = new Vector2i(view.Position.x, y);
    }

    private static void Resize(XUiView view, int height)
    {
        if (view.Size.y != height)
            view.Size = new Vector2i(view.Size.x, height);
    }

    private void Hide()
    {
        lingerRemaining = 0f;
        // An entity can retain a world after unloading; only cache it while displayed.
        if (displayedTarget.Entity is not null)
        {
            displayedTarget = default;
            displayedModName = null;
            refreshName = true;
        }
        if (!hasTarget)
            return;

        hasTarget = false;
        content.IsVisible = false;
    }
}
