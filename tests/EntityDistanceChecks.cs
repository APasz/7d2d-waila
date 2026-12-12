using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class EntityDistanceChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        CheckTargeting(definition, check);
        CheckChoices(definition, check);
        CheckPersistence(definition, check);
    }

    private static void CheckTargeting(HudDefinition definition, Action<bool, string> check)
    {
        using HudFixture fixture = new HudFixture(definition);
        foreach ((EntityAlive entity, EntityGroup group) in new (EntityAlive, EntityGroup)[]
        {
            (new EntityZombie(), EntityGroup.Creatures), (new EntityTrader(), EntityGroup.Creatures),
            (new EntityPlayer(), EntityGroup.Players), (new EntityVehicle(), EntityGroup.Vehicles),
            (new EntityCar(), EntityGroup.Vehicles), (new EntityDrone(), EntityGroup.Drones),
            (new EntityTurret { OriginalItemValue = new ItemValue { MaxUseTimes = 500 } }, EntityGroup.Turrets)
        })
        {
            fixture.Focus(entity);
            foreach (float range in new[] { 0.5f, 3f, 12f, 30f })
            {
                HudSettings settings = definition.Defaults.With(distances: definition.Defaults.Distances.With(group, range));
                fixture.Player.HitInfo!.hit.distanceSq = range * range;
                check(TargetReader.TryRead(fixture.Player, settings, out TargetSnapshot snapshot) && ReferenceEquals(snapshot.Entity, entity),
                    "Every entity group includes the exact configured distance, including overrides beyond the global distance.");
                fixture.Player.HitInfo.hit.distanceSq += 0.01f;
                check(!TargetReader.TryRead(fixture.Player, settings, out _),
                    "Every entity group excludes targets just outside its own range.");
                foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
                {
                    fixture.Player.HitInfo.hit.distanceSq = invalid;
                    check(!TargetReader.TryRead(fixture.Player, settings, out _), "Invalid distances remain rejected with category overrides.");
                }
            }
            fixture.Player.HitInfo!.hit.distanceSq = 81f;
            check(!TargetReader.TryRead(fixture.Player, definition.Defaults, out _) &&
                TargetReader.TryRead(fixture.Player, definition.Defaults.With(maxDistance: 9f), out _),
                "Global categories follow later changes to the general distance.");
            HudSettings overridden = definition.Defaults.With(distances: definition.Defaults.Distances.With(group, 12f));
            ModApi.Preferences!.Update(overridden);
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible && fixture.Hud.HasEntityTarget, "A larger category range immediately enables a target beyond the global range.");
            ModApi.Preferences.Update(overridden.With(distances: overridden.Distances.With(group, 3f)));
            fixture.Hud.Update(0f);
            check(!fixture.Content.IsVisible && !fixture.Hud.HasEntityTarget, "Reducing a category range immediately hides and releases its target.");

            HudSettings far = definition.Defaults.With(distances: definition.Defaults.Distances.With(group, 30f));
            HudSettings hidden = far.Adjust(EntityDistances.Categories.Single(category => category.Group == group).Toggle,
                Adjustment.Decrease, definition);
            fixture.Player.HitInfo!.hit.distanceSq = 100f;
            int componentReads = fixture.Player.HitInfo.transform!.ComponentReads;
            check(!TargetReader.TryRead(fixture.Player, hidden, out _) && fixture.Player.HitInfo.transform.ComponentReads == componentReads,
                "A disabled category's saved long range does not cause unnecessary collider lookups.");
            check(hidden.Distances.Override(group) == 30f && TargetReader.TryRead(fixture.Player, far, out _),
                "Re-enabling a category immediately restores its saved long range.");
        }

        EntityDistances shortRanges = default;
        foreach ((EntityGroup group, _, _, _) in EntityDistances.Categories)
            shortRanges = shortRanges.With(group, 3f);
        fixture.Focus(new EntityAlive());
        fixture.Player.HitInfo!.hit.distanceSq = 100f;
        check(!TargetReader.TryRead(fixture.Player, definition.Defaults.With(maxDistance: 30f, showBlocks: false, distances: shortRanges), out _) &&
            fixture.Player.HitInfo.transform!.ComponentReads == 0,
            "An unused global block range does not widen collider searches when all entity ranges are shorter.");
        fixture.Player.HitInfo.hit.distanceSq = 9f;
        check(TargetReader.TryRead(fixture.Player, definition.Defaults.With(maxDistance: 30f, showBlocks: false, distances: shortRanges), out _),
            "A tightened search still includes targets exactly at the longest enabled range.");

        HudSettings playersFar = definition.Defaults.With(distances: definition.Defaults.Distances.With(EntityGroup.Players, 30f));
        fixture.Focus(new EntityAnimal());
        fixture.Player.HitInfo!.hit.distanceSq = 100f;
        check(!TargetReader.TryRead(fixture.Player, playersFar, out _), "A player override does not extend another category's global range.");
        fixture.Focus(new BlockValue(fixture.Block));
        fixture.Player.HitInfo!.hit.distanceSq = 100f;
        int reads = fixture.World.Reads;
        check(!TargetReader.TryRead(fixture.Player, playersFar, out _) && fixture.World.Reads == reads,
            "Long entity ranges do not extend block range or trigger out-of-range world reads.");
        fixture.Focus(new BlockValue(new Block(7, "Terrain", 100, terrain: true)));
        fixture.Player.HitInfo!.hit.distanceSq = 100f;
        check(!TargetReader.TryRead(fixture.Player, playersFar, out _) && fixture.World.Reads == reads,
            "Terrain also keeps the global range without out-of-range world reads.");
        fixture.Focus(new UnreadableHealth());
        fixture.Player.HitInfo!.hit.distanceSq = 100f;
        check(!TargetReader.TryRead(fixture.Player, playersFar, out _), "Category distance filtering precedes Waila's health reads.");

        fixture.Focus(new EntityPlayer());
        fixture.Player.HitInfo!.hit.distanceSq = 100f;
        ModApi.Preferences!.Update(playersFar);
        for (int index = 0; index < 128; index++)
            fixture.Poll();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 1000; index++)
            fixture.Poll();
        check(allocated == GC.GetAllocatedBytesForCurrentThread(), "Steady targeting with category overrides adds no managed allocations.");
    }

    private static void CheckChoices(HudDefinition definition, Action<bool, string> check)
    {
        check(EntityDistances.Categories.Select(category => category.Group).OrderBy(group => group)
            .SequenceEqual(Enum.GetValues(typeof(EntityGroup)).Cast<EntityGroup>().OrderBy(group => group)),
            "Every entity group has exactly one range control and persistence attribute.");
        foreach ((EntityGroup group, HudSetting toggle, HudSetting setting, string attribute) in EntityDistances.Categories)
        {
            HudSettings settings = definition.Defaults;
            check(settings.DisplayValue(setting) == "Global (6 m)", "Every category starts on Global and shows its effective distance.");
            for (float expected = 0.5f; expected <= 30f; expected += 0.5f)
            {
                settings = settings.Adjust(setting, Adjustment.Increase, definition, DistanceStep.Fine);
                check(settings.Distances.Override(group) == expected, "The range control exposes every value in the global range with the same step.");
            }
            settings = settings.Adjust(setting, Adjustment.Increase, definition);
            check(settings.Distances.Override(group) == null && settings.DisplayValue(setting) == "Global (6 m)",
                "Increasing past the maximum returns to Global.");
            settings = settings.Adjust(setting, Adjustment.Decrease, definition);
            check(settings.Distances.Override(group) == 30f, "Decreasing from Global selects the maximum.");
            settings = settings.With(distances: settings.Distances.With(group, 0.5f)).Adjust(setting, Adjustment.Decrease, definition);
            check(settings.Distances.Override(group) == null, "Decreasing past the minimum returns to Global.");
            settings = settings.With(distances: settings.Distances.With(group, 6f));
            check(settings.With(maxDistance: 12f).Distances.Resolve(group, 12f) == 6f &&
                settings.Adjust(toggle, Adjustment.Increase, definition).Distances.Override(group) == 6f &&
                settings.With(showEntities: false).Distances.Override(group) == 6f &&
                ReferenceEquals(settings, settings.With(distances: settings.Distances)),
                "Explicit ranges stay independent of the global value, survive visibility changes, and reuse unchanged snapshots.");
            foreach (DistanceStep step in Enum.GetValues<DistanceStep>())
            {
                HudSettings nearMinimum = settings.With(distances: settings.Distances.With(group, 0.75f))
                    .Adjust(setting, Adjustment.Decrease, definition, step);
                HudSettings nearMaximum = settings.With(distances: settings.Distances.With(group, 29.75f))
                    .Adjust(setting, Adjustment.Increase, definition, step);
                check(nearMinimum.Distances.Override(group) == 0.5f && nearMaximum.Distances.Override(group) == 30f &&
                    nearMinimum.Adjust(setting, Adjustment.Decrease, definition, step).Distances.Override(group) == null &&
                    nearMaximum.Adjust(setting, Adjustment.Increase, definition, step).Distances.Override(group) == null,
                    "Every distance step stops at category endpoints before cycling to Global, including saved fractional ranges.");
                check(settings.With(maxDistance: 0.75f).Adjust(HudSetting.Distance, Adjustment.Decrease, definition, step).MaxDistance == 0.5f &&
                    settings.With(maxDistance: 29.75f).Adjust(HudSetting.Distance, Adjustment.Increase, definition, step).MaxDistance == 30f,
                    "Global distance modifiers clamp at both bounds without wrapping.");
            }
            bool invalidStepRejected = false;
            try { settings.Adjust(setting, Adjustment.Increase, definition, (DistanceStep)999); }
            catch (ArgumentOutOfRangeException) { invalidStepRejected = true; }
            check(invalidStepRejected, "Invalid distance step modes fail explicitly.");
            foreach (string invalid in new[] { "", "global", "0", "0.49", "30.01", "NaN", "Infinity", "1,5", "true" })
            {
                XElement xml = settings.ToXml();
                xml.SetAttributeValue(attribute, invalid);
                bool rejected = false;
                try { HudSettings.Read(xml, settings.Anchor, settings.X, settings.Y); }
                catch (FormatException) { rejected = true; }
                check(rejected, "Invalid category range choices fail explicitly.");
            }
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, 0f, 30.01f })
            {
                bool rejected = false;
                try { settings.Distances.With(group, invalid); }
                catch (FormatException) { rejected = true; }
                check(rejected, "Invalid programmatic overrides cannot enter a settings snapshot.");
            }
        }
    }

    private static void CheckPersistence(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings settings = definition.Defaults;
        float distance = 1f;
        foreach ((EntityGroup group, _, _, _) in EntityDistances.Categories)
            settings = settings.With(distances: settings.Distances.With(group, distance++));
        XElement legacy = settings.ToXml();
        foreach (string attribute in new[] { "creatures_distance", "players_distance", "vehicles_distance", "drones_distance", "turrets_distance" })
            legacy.Attribute(attribute)!.Remove();
        check(HudSettings.Read(legacy, settings.Anchor, settings.X, settings.Y).Distances.Equals(default(EntityDistances)),
            "Preferences from earlier versions keep the global range for all categories without requiring a reset.");
        check(HudSettings.Read(legacy, settings.Anchor, settings.X, settings.Y, defaults: settings).Distances.Equals(settings.Distances),
            "Missing category choices inherit supplied defaults.");
        legacy.SetAttributeValue("players_distance", "Global");
        check(HudSettings.Read(legacy, settings.Anchor, settings.X, settings.Y, defaults: settings).Distances.Players == null,
            "An explicit Global preference overrides a customized default range.");
        string directory = Path.Combine(Path.GetTempPath(), "waila-entity-distance-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(directory, "Settings.xml");
            SettingsStore store = new SettingsStore(path, definition.Defaults);
            store.Update(settings);
            check(store.Save() && XNode.DeepEquals(new SettingsStore(path, definition.Defaults).Current.ToXml(), settings.ToXml()),
                "Independent category distances persist with the rest of the settings.");
            legacy.Save(path);
            SettingsStore migrated = new SettingsStore(path, definition.Defaults);
            check(migrated.Error == null && !migrated.Dirty && migrated.Current.Distances.Equals(default(EntityDistances)),
                "Older saved settings load without rewriting the file or creating a recovery copy.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    private sealed class UnreadableHealth : EntityAlive
    {
        public override int Health => throw new InvalidOperationException("Out-of-range entity HP must not be read.");
    }
}
