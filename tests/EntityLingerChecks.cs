using System;
using System.Runtime.CompilerServices;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class EntityLingerChecks
{
    internal static void Run(HudDefinition defaults, Action<bool, string> check)
    {
        HudDefinition definition = new HudDefinition(defaults.Defaults.With(maxDistance: HudSettings.DistanceRange.Maximum));
        CheckTiming(definition, check);
        CheckLiveReadings(definition, check);
        CheckSettingsChanges(definition, check);
        CheckInvalidation(definition, check);
        CheckUiRecovery(definition, check);
        CheckRetargeting(definition, check);
        CheckLifetime(definition, check);
        CheckOwnerIsolation(definition, check);
    }

    private static void CheckTiming(HudDefinition definition, Action<bool, string> check)
    {
        foreach ((float distance, float seconds) in new[] { (0f, 0.5f), (0.5f, 0.5f), (6f, 0.9661017f),
            (15.25f, 1.75f), (30f, 3f), (31f, 3f) })
            check(Math.Abs(BlockHud.LingerDuration(distance * distance) - seconds) < 0.000001f,
                "Entity linger scales linearly from 0.5 seconds at 0.5 m to 3 seconds at 30 m, with clamped endpoints.");
        foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
        {
            bool rejected = false;
            try { BlockHud.LingerDuration(invalid); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            check(rejected, "Invalid squared distances cannot become linger timers.");
        }
        HudDefinition slow = new HudDefinition(definition.Defaults.With(updateInterval: HudSettings.IntervalRange.Maximum));
        foreach (float distance in new[] { 0.5f, 6f, 15.25f, 30f })
        {
            using HudFixture fixture = new HudFixture(slow);
            FocusAt(fixture, new EntityPlayer(), distance);
            LoseAim(fixture);
            check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget && !fixture.Hud.HasFocusedEntityTarget,
                "A lost target remains visible for its full linger period, even with a slower target refresh interval.");
            fixture.Hud.Update(BlockHud.LingerDuration(distance * distance) - 0.001f);
            check(fixture.Content.IsVisible, "Further missing-target polls do not restart or prematurely end the linger.");
            fixture.Hud.Update(0.002f);
            check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget,
                "Linger expires on time between target polls and releases the entity.");
            fixture.Hud.Update(3f);
            check(!fixture.Content.IsVisible, "An expired target cannot restart its own linger.");
        }
    }

    private static void CheckLiveReadings(HudDefinition definition, Action<bool, string> check)
    {
        foreach (EntityAlive target in new EntityAlive[] { new EntityZombie(), new EntityPlayer(), new EntityVehicle(),
            new EntityCar(), new EntityDrone(), new EntityTurret { OriginalItemValue = new ItemValue { MaxUseTimes = 100 } }, new EntityTrader() })
        {
            using HudFixture fixture = new HudFixture(definition);
            FocusAt(fixture, target, 30f);
            LoseAim(fixture);
            if (target is EntityTurret turret)
                turret.OriginalItemValue!.UseTimes = 30;
            else
                target.Stats!.Health!.Value = 70;
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget && (target is EntityTrader
                ? !fixture.Health.IsVisible : fixture.Health.Text == "70 / 100" && fixture.Fill.Fill == 0.7f),
                "Every entity group retains live health or item condition during lingering; traders remain name-only.");
        }
        using HudFixture playerFixture = new HudFixture(definition);
        EntityPlayer player = new EntityPlayer { PlayerDisplayName = "Before" };
        FocusAt(playerFixture, player, 30f);
        LoseAim(playerFixture);
        player.PlayerDisplayName = "After";
        player.Stats!.Health!.Max = 200;
        playerFixture.Poll();
        check(playerFixture.Name.Text == "After" && playerFixture.Health.Text == "100 / 200",
            "Replicated name and maximum-health changes still refresh a lingering target.");
        ModApi.Preferences!.Update(definition.Defaults.With(showTargetName: false));
        playerFixture.Hud.Update(0f);
        int reads = player.DisplayNameReads;
        playerFixture.Poll();
        check(!playerFixture.Name.IsVisible && player.DisplayNameReads == reads,
            "Hidden names continue to skip their getter while lingering.");
    }

    private static void CheckInvalidation(HudDefinition definition, Action<bool, string> check)
    {
        foreach (Action<HudFixture, EntityPlayer> invalidate in new Action<HudFixture, EntityPlayer>[]
        {
            (_, target) => target.Dead = true,
            (_, target) => target.Unloading = true,
            (_, target) => target.Destroyed = true,
            (_, target) => target.world = new World(),
            (fixture, _) => fixture.Player.world = null,
            (fixture, _) => fixture.Player.world = new World(),
            (fixture, _) => fixture.Ui.entityPlayer = new EntityPlayerLocal { world = fixture.World },
            (fixture, _) => fixture.Hud.WindowGroup.playerUI = new LocalPlayerUI { entityPlayer = fixture.Player },
            (fixture, _) => fixture.Ui.xui = new XUi(),
            (fixture, _) => fixture.Ui.xui = null!,
            (fixture, _) => fixture.Ui.xui.Destroyed = true,
            (fixture, _) => fixture.Ui.Destroyed = true,
            (fixture, _) => fixture.Player.Alive = false,
            (fixture, _) => fixture.Ui.windowManager.HudEnabled = false,
            (fixture, _) => fixture.Ui.windowManager.ModalOpen = true,
            (fixture, _) => fixture.Hud.OnClose(),
            (fixture, _) => fixture.Hud.Cleanup(),
            (_, _) => ModApi.Preferences!.Update(definition.Defaults.With(enabled: false)),
            (_, _) => ModApi.Preferences!.Update(definition.Defaults.With(showEntities: false)),
            (_, _) => ModApi.Preferences!.Update(definition.Defaults.With(showPlayers: false)),
            (_, _) => ModApi.Preferences!.Update(definition.Defaults.With(maxDistance: 20f)),
            (_, _) => ModApi.Preferences!.Update(definition.Defaults.With(distances: definition.Defaults.Distances.With(EntityGroup.Players, 20f)))
        })
        {
            using HudFixture fixture = new HudFixture(definition);
            fixture.Ui.xui = new XUi();
            EntityPlayer target = new EntityPlayer();
            FocusAt(fixture, target, 30f);
            LoseAim(fixture);
            invalidate(fixture, target);
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget && ModApi.Failures.Count == 0,
                "Death, unload, world/player/UI changes, hiding, cleanup and target settings immediately cancel a linger without errors.");
        }
    }

    private static void CheckSettingsChanges(HudDefinition definition, Action<bool, string> check)
    {
        foreach (Func<HudSettings, HudSettings> change in new Func<HudSettings, HudSettings>[]
        {
            settings => settings.With(scale: 1.5f),
            settings => settings.With(showTargetName: false),
            settings => settings.With(updateInterval: HudSettings.IntervalRange.Maximum),
            settings => settings.With(colours: settings.Colours.With(steps: 8))
        })
        {
            using HudFixture fixture = new HudFixture(definition);
            FocusAt(fixture, new EntityPlayer(), 30f);
            LoseAim(fixture);
            fixture.Hud.Update(1f);
            ModApi.Preferences!.Update(change(ModApi.Preferences.Current));
            fixture.Hud.Update(0f);
            fixture.Hud.Update(1.99f);
            check(fixture.Content.IsVisible && !fixture.Hud.HasFocusedEntityTarget,
                "Appearance and polling changes keep the original remaining linger time.");
            fixture.Hud.Update(0.02f);
            check(!fixture.Hud.HasEntityTarget && !fixture.Content.IsVisible,
                "Settings refreshes cannot restart or extend a lingering target's timer.");
        }
        using HudFixture overridden = new HudFixture(definition);
        ModApi.Preferences!.Update(definition.Defaults.With(distances: definition.Defaults.Distances.With(EntityGroup.Players, 30f)));
        FocusAt(overridden, new EntityPlayer(), 30f);
        LoseAim(overridden);
        ModApi.Preferences.Update(ModApi.Preferences.Current.With(maxDistance: 0.5f));
        overridden.Hud.Update(0f);
        check(overridden.Content.IsVisible && overridden.Hud.HasEntityTarget && !overridden.Hud.HasFocusedEntityTarget,
            "Explicit category ranges remain independent of global distance during lingering.");
        overridden.Hud.Update(3.01f);
        check(!overridden.Hud.HasEntityTarget, "An explicit category range does not extend or restart its linger.");
    }

    private static void CheckUiRecovery(HudDefinition definition, Action<bool, string> check)
    {
        foreach (HudAnchor anchor in new[] { HudAnchor.Top, HudAnchor.QuarterTopQuarterLeft })
        {
            HudDefinition positioned = new HudDefinition(definition.Defaults.With(anchor: anchor));
            using HudFixture fixture = new HudFixture(positioned);
            FocusAt(fixture, new EntityPlayer(), 30f);
            LoseAim(fixture);
            fixture.Ui.xui = null!;
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget && ModApi.Failures.Count == 0,
                "Missing UI cancels lingering before viewport access without permanently disabling the HUD.");
            fixture.Ui.xui = new XUi();
            fixture.Focus(new EntityPlayer { PlayerDisplayName = "Replacement UI target" });
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible && fixture.Hud.HasFocusedEntityTarget && fixture.Name.Text == "Replacement UI target" &&
                ModApi.Failures.Count == 0,
                "Restoring the UI immediately acquires a fresh target without inheriting the old linger.");
        }
        using HudFixture destroyed = new HudFixture(definition);
        FocusAt(destroyed, new EntityPlayer(), 30f);
        LoseAim(destroyed);
        destroyed.Ui.Destroyed = true;
        destroyed.Hud.Update(0f);
        destroyed.Hud.Cleanup();
        check(NativeTargetBar.FindHud(destroyed.Hud) is null,
            "Cleanup removes the native-bar registration even when Unity has already destroyed the owning UI.");
    }

    private static void CheckRetargeting(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityPlayer first = new EntityPlayer { PlayerDisplayName = "First" };
        FocusAt(fixture, first, 30f);
        LoseAim(fixture);
        EntityPlayer second = new EntityPlayer { PlayerDisplayName = "Second" };
        FocusAt(fixture, second, 0.5f);
        check(fixture.Name.Text == "Second" && fixture.Hud.HasFocusedEntityTarget, "A new entity replaces a lingering entity immediately on acquisition.");
        LoseAim(fixture);
        fixture.Hud.Update(0.51f);
        check(!fixture.Content.IsVisible, "A replacement uses its own distance and cannot inherit the old target's longer linger.");
        FocusAt(fixture, first, 30f);
        LoseAim(fixture);
        fixture.Hud.Update(2f);
        FocusAt(fixture, first, 30f);
        LoseAim(fixture);
        fixture.Hud.Update(2.9f);
        check(fixture.Content.IsVisible, "Reacquiring the same entity resets its full distance-based linger.");
        fixture.Focus(new BlockValue(fixture.Block));
        fixture.Poll();
        check(fixture.Name.Text == "Stone" && !fixture.Hud.HasEntityTarget, "A block replaces a lingering entity immediately.");
        LoseAim(fixture);
        check(!fixture.Content.IsVisible, "Blocks never linger after aim is lost.");
        FocusAt(fixture, first, 0.5f);
        fixture.Player.HitInfo!.hit.distanceSq = 900f;
        fixture.Poll();
        LoseAim(fixture);
        fixture.Hud.Update(2.9f);
        check(fixture.Content.IsVisible, "Moving an unchanged target farther away extends its next linger using the latest confirmed distance.");
        fixture.Hud.Update(0.11f);
        check(!fixture.Content.IsVisible, "A target's updated far-distance linger still expires without restarting.");
        FocusAt(fixture, first, 30f);
        fixture.Player.HitInfo!.hit.distanceSq = 0.25f;
        fixture.Poll();
        LoseAim(fixture);
        fixture.Hud.Update(0.51f);
        check(!fixture.Content.IsVisible, "Moving an unchanged target closer shortens its next linger using the latest confirmed distance.");
        FocusAt(fixture, first, 0.5f);
        fixture.Player.HitInfo!.hit.distanceSq = 900f;
        fixture.Poll();
        ModApi.Preferences!.Update(definition.Defaults.With(maxDistance: 20f));
        fixture.Player.HitInfo = null;
        fixture.Hud.Update(0f);
        check(!fixture.Content.IsVisible, "The latest hit distance is retained even when health and text did not change.");
    }

    private static void CheckLifetime(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        WeakReference target = FocusAndLose(fixture);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        check(target.IsAlive, "A lingering target remains available for live readings before its timeout.");
        for (int index = 0; index < 128; index++)
            fixture.Hud.Update(0.001f);
        int casts = UnityEngine.Physics.Casts;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
            fixture.Hud.Update(0.001f);
        check(GC.GetAllocatedBytesForCurrentThread() == before && fixture.Content.IsVisible && UnityEngine.Physics.Casts - casts < 20,
            "Lingering allocates no steady-state managed memory and keeps raycasts at the configured polling interval.");
        fixture.Hud.Update(3f);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        check(!target.IsAlive, "An expired linger releases its entity reference for collection.");
        target = FocusAndLose(fixture);
        fixture.Ui.xui = new XUi();
        fixture.Hud.Update(0f);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        check(!target.IsAlive && !fixture.Hud.HasEntityTarget && ModApi.Failures.Count == 0,
            "Replacing the UI releases a lingering entity immediately, without waiting for its timer.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference FocusAndLose(HudFixture fixture)
    {
        EntityPlayer target = new EntityPlayer();
        FocusAt(fixture, target, 30f);
        LoseAim(fixture);
        return new WeakReference(target);
    }

    private static void CheckOwnerIsolation(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture first = new HudFixture(definition);
        using HudFixture second = new HudFixture(definition);
        FocusAt(first, new EntityPlayer(), 30f);
        FocusAt(second, new EntityPlayer(), 0.5f);
        LoseAim(first);
        LoseAim(second);
        first.Hud.Update(0.6f);
        second.Hud.Update(0.6f);
        check(first.Content.IsVisible && first.Hud.HasEntityTarget && !second.Content.IsVisible,
            "Each local player UI owns its own entity and distance-based linger timer.");
        first.Hud.Update(2.41f);
        check(!first.Content.IsVisible && ModApi.Failures.Count == 0, "Expiring one UI's target cannot retain or revive another UI's target.");
    }

    private static void FocusAt(HudFixture fixture, EntityAlive target, float distance)
    {
        fixture.Focus(target);
        fixture.Player.HitInfo!.hit.distanceSq = distance * distance;
        fixture.Poll();
    }

    private static void LoseAim(HudFixture fixture)
    {
        fixture.Player.HitInfo = null;
        fixture.Poll();
    }
}
