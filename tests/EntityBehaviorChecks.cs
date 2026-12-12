using System;
using Waila;
using UnityEngine;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class EntityBehaviorChecks
{
    public static void Run(HudDefinition definition, Action<bool, string> check)
    {
        using (HudFixture fixture = new HudFixture(definition))
        {
            EntityAlive first = new ModdedCreature { EntityName = "zombie", entityClass = 42 };
            fixture.Focus(first);
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Name.Text == "Localized zombie" && fixture.Health.Text == "100 / 100",
                "Modded living subclasses show localized names and individual HP.");
            int reads = fixture.World.Reads;
            int writes = fixture.Health.Writes;
            fixture.Poll();
            check(fixture.EntityNameReads == 1 && fixture.Health.Writes == writes && fixture.World.Reads == reads,
                "Unchanged entities do not resolve names, rewrite labels or read blocks.");
            first.Stats!.Health!.Value = 35;
            fixture.Poll();
            check(fixture.Health.Text == "35 / 100" && fixture.Fill.Fill == 0.35f && fixture.EntityNameReads == 1,
                "Live entity damage refreshes without resolving its name again.");
            first.Stats.Health.Value = 85;
            fixture.Poll();
            check(fixture.Health.Text == "85 / 100", "Healing refreshes the same entity.");
            EntityAlive second = new ModdedCreature { EntityName = "zombie", entityClass = 42 };
            second.Stats!.Health!.Value = 55;
            fixture.Focus(second);
            fixture.Poll();
            check(fixture.Health.Text == "55 / 100" && fixture.EntityNameReads == 2,
                "Two entities of the same class have independent health and name caches.");
            second.EntityName = "renamed";
            fixture.Poll();
            check(fixture.Name.Text == "Localized renamed", "Renaming an entity invalidates its name cache.");
            int nameReads = fixture.EntityNameReads;
            Localization.SelectLanguage("fr");
            fixture.Poll();
            check(fixture.EntityNameReads == nameReads + 1, "Language changes invalidate entity names.");
            second.Stats.Health.Max = 50;
            fixture.Poll();
            check(fixture.Health.Text == "55 / 50" && fixture.Fill.Fill == 1f,
                "Health above the base maximum retains its actual value and bounds the fill.");
            fixture.Focus(new EntityTrader { EntityName = "Trader" });
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Name.Text == "Localized Trader" && !fixture.Health.IsVisible && !fixture.Bar.IsVisible,
                "Protected traders show a name without a fabricated damageable HP bar.");
            fixture.Focus(new BlockValue(fixture.Block));
            fixture.Poll();
            check(fixture.Name.Text == "Stone" && fixture.Health.Text == "100 / 100" && fixture.Bar.IsVisible,
                "Switching back from a name-only entity restores block health.");
            EntityPlayer player = new EntityPlayer { PlayerDisplayName = null, EntityName = "playerClass" };
            fixture.Focus(player);
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Name.Text == "Localized playerClass" && ModApi.Failures.Count == 0,
                "A player awaiting persistent-name data uses the native class name safely.");
            player.PlayerDisplayName = "Apasz";
            fixture.Poll();
            check(fixture.Name.Text == "Apasz" && player.DisplayNameReads == 2,
                "An arriving player name refreshes with one native display-name read per poll.");
            fixture.Poll();
            check(player.DisplayNameReads == 3, "An unchanged player name is read once without a second formatting pass.");
            player.PlayerDisplayName = "New name";
            fixture.Poll();
            check(fixture.Name.Text == "New name", "Player display-name changes refresh while focused.");
            fixture.Focus(first);
            fixture.Poll();
            fixture.Player.HitInfo!.bHitValid = false;
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget && !fixture.Hud.HasFocusedEntityTarget,
                "Losing an entity starts its linger without treating it as an aimed target.");
            fixture.Player.HitInfo.bHitValid = true;
            fixture.Poll();
            check(fixture.Content.IsVisible && fixture.Health.Text == "85 / 100", "Reacquiring an entity restores its current information.");
        }

        using (HudFixture fixture = new HudFixture(definition))
        {
            foreach ((EntityAlive entity, EntityGroup group, HudSetting setting) in new (EntityAlive, EntityGroup, HudSetting)[]
            {
                (new ModdedCreature(), EntityGroup.Creatures, HudSetting.Creatures),
                (new EntityPlayer(), EntityGroup.Players, HudSetting.Players),
                (new EntityVehicle(), EntityGroup.Vehicles, HudSetting.Vehicles),
                (new EntityCar(), EntityGroup.Vehicles, HudSetting.Vehicles),
                (new EntityDrone(), EntityGroup.Drones, HudSetting.Drones),
                (new EntityTurret { OriginalItemValue = new ItemValue { MaxUseTimes = 500, UseTimes = 75 } }, EntityGroup.Turrets, HudSetting.Turrets)
            })
            {
                fixture.Focus(entity);
                fixture.Poll();
                check(EntityTargetReader.Group(entity) == group && fixture.Content.IsVisible, $"{group} have a distinct enabled group.");
                ModApi.Preferences!.Update(definition.Defaults.Adjust(setting, Adjustment.Increase, definition));
                fixture.Hud.Update(0f);
                check(!fixture.Content.IsVisible, $"The {group} visibility switch applies immediately.");
                ModApi.Preferences.Update(definition.Defaults);
                fixture.Hud.Update(0f);
                check(fixture.Content.IsVisible, $"Re-enabling {group} polls immediately.");
                entity.Dead = true;
                fixture.Poll();
                check(!fixture.Content.IsVisible, $"Dead {group} are excluded from this release.");
            }
            EntityTurret turret = new EntityTurret { OriginalItemValue = new ItemValue { MaxUseTimes = 700, UseTimes = 125 } };
            turret.Stats!.Health!.Max = 50;
            fixture.Focus(turret);
            fixture.Poll();
            check(fixture.Health.Text == "575 / 700", "Robotic turrets use item condition rather than their unrelated stat maximum.");
            turret.OriginalItemValue.UseTimes = 25;
            fixture.Poll();
            check(fixture.Health.Text == "675 / 700", "Turret repairs refresh durability.");
            turret.OriginalItemValue = null;
            fixture.Poll();
            check(fixture.Content.IsVisible && !fixture.Health.IsVisible, "A turret awaiting item data shows its name safely.");
            EntityDrone drone = new EntityDrone { EntityName = "Drone", Stats = null };
            fixture.Focus(drone);
            fixture.Poll();
            check(fixture.Content.IsVisible && !fixture.Health.IsVisible, "An entity awaiting stats shows only its name.");
            drone.Stats = new EntityStats();
            fixture.Poll();
            check(fixture.Health.IsVisible && fixture.Health.Text == "100 / 100", "Arriving stats refresh without changing targets.");
            ModApi.Preferences!.Update(definition.Defaults.With(showEntities: false));
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible, "The entity master switch hides all groups.");
            fixture.Focus(new BlockValue(fixture.Block));
            fixture.Poll();
            check(fixture.Content.IsVisible, "Disabling entities preserves block targeting.");
            ModApi.Preferences.Update(definition.Defaults.With(showBlocks: false));
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible, "The block switch disables block targeting independently.");
            fixture.Focus(drone);
            fixture.Poll();
            check(fixture.Content.IsVisible, "Disabling blocks preserves entity targeting.");
        }

        CheckInvalidTargets(definition, check);
        CheckBodyTargeting(definition, check);
        CheckPlayerReplacement(definition, check);
        CheckNativeBar(definition, check);
        CheckReleasedTarget(definition, check);
        CheckSteadyPolling(definition, check);
    }

    private static void CheckInvalidTargets(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityAlive entity = new EntityAlive();
        fixture.Focus(entity);
        bool Read() => TargetReader.TryRead(fixture.Player, definition.Defaults, out _);
        check(Read(), "The target reader accepts a valid living target.");
        float limit = definition.Defaults.MaxDistance * definition.Defaults.MaxDistance;
        foreach (float distance in new[] { -1f, float.NaN, float.PositiveInfinity, limit + 1f })
        {
            fixture.Player.HitInfo!.hit.distanceSq = distance;
            check(!Read(), "Invalid and out-of-range entity distances are rejected.");
        }
        fixture.Player.HitInfo!.hit.distanceSq = limit;
        check(Read(), "An entity at the configured distance limit is included.");
        fixture.Player.HitInfo.hit.distanceSq = 0;
        entity.Unloading = true;
        check(!Read(), "Unloading entities are excluded.");
        entity.Unloading = false;
        entity.Destroyed = true;
        check(!Read(), "Destroyed Unity entities are excluded.");
        entity.Destroyed = false;
        entity.world = new World();
        check(!Read(), "Stale entities from another world are excluded.");
        entity.world = fixture.World;
        fixture.Player.HitInfo.transform!.Destroyed = true;
        check(!Read(), "Destroyed hit transforms are excluded.");
        fixture.Player.HitInfo.transform = null;
        check(!Read(), "Missing entity transforms are excluded.");
        fixture.Focus(fixture.Player);
        check(!Read(), "The local player is never their own target.");
        fixture.Focus(new EntityItem(), "Item");
        check(!Read(), "Dropped items are deferred.");
        fixture.Focus(new EntitySupplyCrate());
        check(!Read(), "Supply crates are deferred even though the game derives them from EntityAlive.");
        fixture.Focus(new Entity(), "Other");
        check(!Read(), "Unknown nonliving entity types are excluded.");

        fixture.Focus(entity);
        Transform parent = fixture.Player.HitInfo!.transform!;
        fixture.Player.HitInfo.transform = new Transform { Parent = parent };
        check(Read(), "Body-part colliders resolve their parent entity.");
        Transform child = new Transform();
        child.AddComponent(new RootTransformRefEntity { RootTransform = parent });
        fixture.Player.HitInfo.transform = child;
        fixture.Player.HitInfo.tag = "CustomModCollider";
        check(Read(), "Modded colliders can resolve through the game's root-transform reference.");
        fixture.Player.HitInfo.transform = new Transform { Parent = parent };
        check(Read(), "Unrecognized collider tags can resolve a parent entity without another raycast.");
        foreach (string tag in new[] { "E_BP_Head", "CustomModCollider" })
        {
            fixture.Player.HitInfo.tag = tag;
            Transform collider = new Transform { Parent = parent };
            RootTransformRefEntity root = new RootTransformRefEntity { RootTransform = new Transform() };
            collider.AddComponent(root);
            fixture.Player.HitInfo.transform = collider;
            check(Read(), "A root reference without an entity still permits the hit collider's valid parent entity.");
            root.RootTransform.AddComponent(new EntityAlive { Destroyed = true });
            check(Read(), "A destroyed root entity still permits the hit collider's valid parent entity.");
            root.RootTransform = new Transform();
            root.RootTransform.AddComponent(new EntityAlive { world = new World() });
            check(!Read(), "An available root entity from another world is rejected without substituting the collider's parent.");
        }
        check(fixture.World.Reads == 0, "Entity targeting performs no block reads or world scans.");
    }

    private static void CheckBodyTargeting(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        HudSettings settings = definition.Defaults.With(distances: definition.Defaults.Distances.With(EntityGroup.Players, 30f));
        EntityPlayer target = new EntityPlayer { PlayerDisplayName = "Nearby player" };
        Transform body = new Transform { tag = "E_BP_Body" };
        body.AddComponent(target);
        target.world = fixture.World;
        Physics.Hit = new RaycastHit { transform = body, distance = 9f };
        WorldRayHitInfo nativeHit = fixture.Player.HitInfo!;
        nativeHit.bHitValid = false;
        nativeHit.hit.distanceSq = 0f;
        check(TargetReader.TryRead(fixture.Player, settings, out TargetSnapshot snapshot) && ReferenceEquals(snapshot.Entity, target),
            "A player at 9 m is acquired with a 30 m player range when the native world hit is missing with zero distance.");
        nativeHit.hit.distanceSq = 1f;
        check(TargetReader.TryRead(fixture.Player, settings, out snapshot) && ReferenceEquals(snapshot.Entity, target),
            "A stale distance on an invalid native hit cannot hide a visible player's body.");
        check(!nativeHit.bHitValid && nativeHit.hit.distanceSq == 1f && Physics.Hit.Value.transform == body,
            "Body targeting leaves the game's interaction hit and physics result unchanged.");
        fixture.Player.HitInfo = null;
        check(TargetReader.TryRead(fixture.Player, settings, out _), "Body targeting can acquire a player without an interaction-hit object.");
        fixture.Player.HitInfo = nativeHit;
        ModApi.Preferences!.Update(settings);
        fixture.Poll();
        check(fixture.Content.IsVisible && fixture.Name.Text == "Nearby player" && fixture.Health.Text == "100 / 100",
            "The fallback player target flows through the existing HUD name and health renderer.");
        target.Stats!.Health!.Value = 65;
        fixture.Poll();
        check(fixture.Health.Text == "65 / 100", "A fallback target's changing health refreshes normally.");
        for (int index = 0; index < 128; index++)
            fixture.Poll();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
            fixture.Poll();
        check(allocated == GC.GetAllocatedBytesForCurrentThread(), "Steady body-fallback targeting adds no managed allocations.");
        Physics.Hit = null;
        fixture.Poll();
        check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget && !fixture.Hud.HasFocusedEntityTarget,
            "Losing a body hit starts the same entity linger as a native hit.");
        fixture.Hud.Update(3f);
        check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget, "Expiring the body-hit linger clears and releases the fallback target.");

        foreach (float distance in new[] { 30f, 30.01f, -1f, float.NaN, float.PositiveInfinity })
        {
            Physics.Hit = new RaycastHit { transform = body, distance = distance };
            check(TargetReader.TryRead(fixture.Player, settings, out _) == (distance == 30f),
                "Body hits obey inclusive category distance limits and reject invalid distances.");
        }
        Physics.Hit = new RaycastHit { transform = body, distance = 9f };
        check(!TargetReader.TryRead(fixture.Player, definition.Defaults, out _) &&
            !TargetReader.TryRead(fixture.Player, settings.With(showPlayers: false), out _),
            "Body targeting respects Global inheritance and the player-category visibility switch.");
        fixture.Player.LookRay = new Ray(new Vector3(1200f, 60f, -800f), new Vector3(1f, 0f, 0f));
        Origin.position = new Vector3(1100f, 0f, -900f);
        check(TargetReader.TryRead(fixture.Player, settings, out _) &&
            Math.Abs(Physics.LastRay.origin.x - 100.1f) < 0.0001f && Physics.LastRay.origin.y == 60f && Physics.LastRay.origin.z == 100f &&
            Physics.LastRay.direction == new Vector3(1f, 0f, 0f) &&
            Physics.LastMaximum == 30f && Physics.LastMask == 1 << Constants.cLayerTerrainCollision &&
            Physics.LastTriggers == QueryTriggerInteraction.UseGlobal,
            "The body ray uses the native aim offset, floating origin, category range, body layer and trigger policy.");
        fixture.Player.LookRay = new Ray(default, new Vector3(0f, 0f, 1f));
        Origin.position = default;

        nativeHit.bHitValid = true;
        fixture.Focus(new BlockValue(fixture.Block));
        foreach (float obstacle in new[] { 4f, 9f, 12f })
        {
            nativeHit.hit.distanceSq = obstacle * obstacle;
            bool found = TargetReader.TryRead(fixture.Player, settings, out snapshot);
            check(obstacle == 4f ? found && snapshot.Block == fixture.Block : obstacle == 9f ? !found : found && snapshot.Entity == target,
                "Closer or equal native blocks occlude the body, while a farther block cannot hide a nearer player.");
            check(Physics.LastMaximum == obstacle, "A known foreground hit bounds the body ray instead of searching all 30 metres.");
        }
        nativeHit.hit.distanceSq = 0f;
        int previousCasts = Physics.Casts;
        check(TargetReader.TryRead(fixture.Player, settings, out snapshot) && snapshot.Block == fixture.Block && Physics.Casts == previousCasts,
            "A valid zero-distance foreground hit avoids a body ray that cannot yield a closer target.");
        fixture.Focus(new EntityVehicle(), "E_Vehicle");
        foreach (float obstacle in new[] { 4f, 9f, 12f })
        {
            fixture.Player.HitInfo!.hit.distanceSq = obstacle * obstacle;
            check(TargetReader.TryRead(fixture.Player, settings.With(showVehicles: false), out snapshot) == (obstacle > 9f) &&
                (obstacle <= 9f || snapshot.Entity == target),
                "A vehicle in front still occludes the player even when vehicles are disabled or outside their own range.");
        }
        fixture.Focus(new BlockValue(fixture.Block));
        fixture.Player.HitInfo!.hit.distanceSq = 16f;
        check(!TargetReader.TryRead(fixture.Player, settings.With(showBlocks: false), out _),
            "Disabling blocks does not reveal a player through a closer wall.");
        fixture.Player.HitInfo.hit.distanceSq = 144f;
        check(!TargetReader.TryRead(fixture.Player, settings.With(showPlayers: false, maxDistance: 30f), out _),
            "A hidden player body still occludes a block behind it.");
        fixture.Player.HitInfo.bHitValid = false;
        target.Dead = true;
        check(!TargetReader.TryRead(fixture.Player, settings, out _), "Dead fallback players remain excluded.");
        target.Dead = false;
        target.world = new World();
        check(!TargetReader.TryRead(fixture.Player, settings, out _), "Fallback players from another world remain excluded.");
        target.world = fixture.World;
        target.Unloading = true;
        check(!TargetReader.TryRead(fixture.Player, settings, out _), "Unloading fallback players remain excluded.");
        target.Unloading = false;
        body.Destroyed = true;
        check(!TargetReader.TryRead(fixture.Player, settings, out _), "Destroyed body transforms remain excluded.");
        body.Destroyed = false;
        body.tag = "T_Mesh";
        check(!TargetReader.TryRead(fixture.Player, settings, out _), "Terrain-collision hits without the body tag are not treated as entities.");
        int casts = Physics.Casts;
        check(!TargetReader.TryRead(fixture.Player, settings.With(showEntities: false), out _) && Physics.Casts == casts,
            "Disabling entity targeting performs no body raycast.");
    }

    private static void CheckPlayerReplacement(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        EntityAlive target = new EntityAlive();
        fixture.Focus(target);
        fixture.Poll();
        fixture.Ui.entityPlayer = new EntityPlayerLocal { world = fixture.World };
        fixture.Hud.Update(0f);
        check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget,
            "Replacing a local player immediately releases the previous player's target without waiting for a poll.");
        fixture.Ui.entityPlayer = fixture.Player;
        fixture.Hud.Update(0f);
        check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget,
            "Restoring a local player immediately reads that player's aim result.");
        fixture.Player.world = new World();
        fixture.Hud.Update(0f);
        check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget,
            "Changing worlds on the same local player immediately clears a stale target from the previous world.");
        fixture.Player.world = fixture.World;
        fixture.Hud.Update(0f);
        check(fixture.Content.IsVisible, "Reacquiring the original world polls immediately.");
        foreach (bool close in new[] { false, true })
        {
            (WeakReference player, WeakReference world) = ReleasePlayer(fixture, close);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            check(!player.IsAlive && !world.IsAlive,
                "Missing local players and closed HUDs release their observed player and world references.");
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (WeakReference Player, WeakReference World) ReleasePlayer(HudFixture fixture, bool close)
    {
        World world = new World();
        EntityPlayerLocal player = new EntityPlayerLocal { world = world };
        fixture.Ui.entityPlayer = player;
        fixture.Hud.Update(0f);
        if (close)
        {
            fixture.Hud.OnClose();
            fixture.Hud.Update(0f);
        }
        fixture.Ui.entityPlayer = null;
        if (!close)
            fixture.Hud.Update(0f);
        return (new WeakReference(player), new WeakReference(world));
    }

    private static void CheckNativeBar(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        XUiController native = new XUiController { WindowGroup = new XUiWindowGroup { playerUI = fixture.Ui } };
        check(NativeTargetBar.ShouldSuppress(native, false) && NativeTargetBar.ShouldSuppress(native, true),
            "UL's shared bar remains replaced when a native update switches it from entity to block mode.");
        ModApi.Preferences!.Update(definition.Defaults.With(showBlocks: false));
        check(!NativeTargetBar.ShouldSuppress(native, true) && NativeTargetBar.ShouldSuppress(native, false),
            "Disabling Waila blocks restores the native block bar while entity replacement remains enabled.");
        ModApi.Preferences.Update(definition.Defaults.With(showEntities: false));
        check(NativeTargetBar.ShouldSuppress(native, true) && !NativeTargetBar.ShouldSuppress(native, false),
            "The native block bar remains hidden when Waila blocks are enabled and entities are disabled.");
        ModApi.Preferences.Update(definition.Defaults.With(enabled: false));
        check(!NativeTargetBar.ShouldSuppress(native, true) && !NativeTargetBar.ShouldSuppress(native, false),
            "Disabling Waila restores both modes of UL's shared target bar.");
        ModApi.Preferences.Update(definition.Defaults);
        string value = "native";
        bool result = false;
        check(!NativeTargetBar.BeforeBinding(native, ref value, NativeTargetBar.VisibilityBinding, ref result) && result && value == "false",
            "Only the native name/health container is hidden while Waila replaces it.");
        foreach (string binding in new[] { "isVisible", "name", "fill" })
        {
            value = "native";
            result = false;
            check(NativeTargetBar.BeforeBinding(native, ref value, binding, ref result) && !result && value == "native",
                "Native bindings, including the visibility binding that refreshes status effects, pass through untouched.");
        }
        foreach (HudSettings disabled in new[]
        {
            definition.Defaults.With(enabled: false), definition.Defaults.With(showEntities: false),
            definition.Defaults.With(showCreatures: false, showPlayers: false, showVehicles: false, showDrones: false, showTurrets: false)
        })
        {
            ModApi.Preferences!.Update(disabled);
            check(!NativeTargetBar.ShouldSuppress(native, false), "Disabling Waila's entity display immediately restores UL's native bar.");
            value = "native";
            result = false;
            check(!NativeTargetBar.BeforeBinding(native, ref value, NativeTargetBar.VisibilityBinding, ref result) && result && value == "true",
                "The name/health container is explicitly visible again when Waila's entity display is disabled.");
        }
        ModApi.Preferences!.Update(definition.Defaults);
        XUiController otherUi = new XUiController { WindowGroup = new XUiWindowGroup { playerUI = new LocalPlayerUI() } };
        check(!NativeTargetBar.ShouldSuppress(otherUi, false), "The replacement policy belongs to the owning local player's HUD.");
        LocalPlayerUI replacementUi = new LocalPlayerUI { entityPlayer = fixture.Player };
        fixture.Hud.WindowGroup.playerUI = replacementUi;
        check(!NativeTargetBar.ShouldSuppress(native, false), "A reassigned HUD cannot suppress its previous player's native bar.");
        fixture.Poll();
        otherUi.WindowGroup.playerUI = replacementUi;
        check(NativeTargetBar.ShouldSuppress(otherUi, false), "A reassigned HUD registers its new player UI on the next update.");
        fixture.Hud.WindowGroup.playerUI = fixture.Ui;
        fixture.Poll();
        check(NativeTargetBar.ShouldSuppress(native, false) && !NativeTargetBar.ShouldSuppress(otherUi, false),
            "Moving back releases the replacement UI and restores the owning registration.");
        fixture.Hud.OnClose();
        check(!NativeTargetBar.ShouldSuppress(native, false) && !NativeTargetBar.ShouldSuppress(native, true),
            "Closing Waila restores both native bar modes.");
        fixture.Hud.OnOpen();
        check(NativeTargetBar.ShouldSuppress(native, false), "Reopening Waila registers the native-bar replacement again.");
        fixture.World.ReadFailure = new InvalidOperationException("Read failed");
        fixture.Poll();
        check(!NativeTargetBar.ShouldSuppress(native, false) && !NativeTargetBar.ShouldSuppress(native, true),
            "A failed Waila instance releases both native bar modes automatically.");
        fixture.Hud.Cleanup();
        check(!NativeTargetBar.ShouldSuppress(native, false), "Cleanup removes the owning HUD's replacement registration.");
    }

    private sealed class ModdedCreature : EntityAlive { }

    private static void CheckReleasedTarget(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        WeakReference target = FocusAndUnload(fixture);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        check(!target.IsAlive, "A hidden HUD does not retain an unloaded entity or its world.");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference FocusAndUnload(HudFixture fixture)
    {
        EntityAlive entity = new EntityAlive();
        fixture.Focus(entity);
        fixture.Poll();
        entity.Unloading = true;
        fixture.Poll();
        fixture.Player.HitInfo = null;
        return new WeakReference(entity);
    }

    private static void CheckSteadyPolling(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        foreach (HudAnchor anchor in new[] { definition.Defaults.Anchor, HudAnchor.QuarterBottomQuarterRight })
            foreach (bool entity in new[] { false, true })
            {
                if (entity)
                    fixture.Focus(new EntityAlive());
                else
                    fixture.Focus(new BlockValue(fixture.Block));
                ModApi.Preferences!.Update(definition.PlaceAt(definition.Defaults, anchor));
                for (int index = 0; index < 128; index++)
                    fixture.Poll();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int index = 0; index < 1000; index++)
                    fixture.Poll();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                check(allocated == 0, $"Unchanged {(entity ? "entity" : "block")} polling allocates no managed memory in the headless model ({allocated} bytes).");
            }
    }
}
