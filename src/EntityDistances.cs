using System;
using System.Xml.Linq;

namespace Waila;

/// <summary>Per-category range overrides. A null range follows the global distance.</summary>
internal readonly struct EntityDistances : IEquatable<EntityDistances>
{
    internal static readonly (EntityGroup Group, HudSetting Toggle, HudSetting Distance, string Attribute)[] Categories =
    {
        (EntityGroup.Creatures, HudSetting.Creatures, HudSetting.CreaturesDistance, "creatures_distance"),
        (EntityGroup.Players, HudSetting.Players, HudSetting.PlayersDistance, "players_distance"),
        (EntityGroup.Vehicles, HudSetting.Vehicles, HudSetting.VehiclesDistance, "vehicles_distance"),
        (EntityGroup.Drones, HudSetting.Drones, HudSetting.DronesDistance, "drones_distance"),
        (EntityGroup.Turrets, HudSetting.Turrets, HudSetting.TurretsDistance, "turrets_distance")
    };
    public float? Creatures { get; }
    public float? Players { get; }
    public float? Vehicles { get; }
    public float? Drones { get; }
    public float? Turrets { get; }

    private EntityDistances(float? creatures, float? players, float? vehicles, float? drones, float? turrets)
    {
        Creatures = creatures;
        Players = players;
        Vehicles = vehicles;
        Drones = drones;
        Turrets = turrets;
    }

    internal float? Override(EntityGroup group) => group switch
    {
        EntityGroup.Creatures => Creatures,
        EntityGroup.Players => Players,
        EntityGroup.Vehicles => Vehicles,
        EntityGroup.Drones => Drones,
        EntityGroup.Turrets => Turrets,
        _ => throw new ArgumentOutOfRangeException(nameof(group))
    };

    internal float Resolve(EntityGroup group, float global) => Override(group) ?? global;

    internal EntityDistances With(EntityGroup group, float? distance)
    {
        // Validate before constructing; the default struct (all Global) is also a valid snapshot.
        _ = Override(group);
        if (distance.HasValue)
            HudSettings.DistanceRange.Validate(distance.Value, "entity distance");
        return new EntityDistances(group == EntityGroup.Creatures ? distance : Creatures,
            group == EntityGroup.Players ? distance : Players, group == EntityGroup.Vehicles ? distance : Vehicles,
            group == EntityGroup.Drones ? distance : Drones, group == EntityGroup.Turrets ? distance : Turrets);
    }

    internal static EntityDistances Read(XElement root, EntityDistances defaults)
    {
        EntityDistances result = defaults;
        foreach ((EntityGroup group, _, _, string attribute) in Categories)
            if (root.Attribute(attribute) is XAttribute value)
                result = result.With(group, value.Value == "Global" ? (float?)null : XmlConfig.ReadFloat(root, attribute));
        return result;
    }

    internal void Write(XElement root)
    {
        foreach ((EntityGroup group, _, _, string attribute) in Categories)
        {
            float? distance = Override(group);
            root.SetAttributeValue(attribute, distance.HasValue ? (object)distance.Value : "Global");
        }
    }

    internal EntityDistances Adjust(HudSetting setting, Adjustment direction, DistanceStep step = DistanceStep.Normal)
    {
        if (direction is not Adjustment.Decrease and not Adjustment.Increase)
            throw new ArgumentOutOfRangeException(nameof(direction));
        EntityGroup group = GroupFor(setting);
        int steps = HudSettings.DistanceSteps(step);
        float? current = Override(group);
        SettingRange range = HudSettings.DistanceRange;
        if (!current.HasValue)
            return With(group, direction == Adjustment.Increase ? range.Minimum : range.Maximum);
        if ((direction == Adjustment.Decrease && current <= range.Minimum) ||
            (direction == Adjustment.Increase && current >= range.Maximum))
            return With(group, null);
        return With(group, range.Adjust(current.Value, direction, steps));
    }

    internal string DisplayValue(HudSetting setting, float global) => Override(GroupFor(setting)) is float distance
        ? HudSettings.DistanceLabel(distance) : HudSettings.GlobalDistanceLabel(global);

    private static EntityGroup GroupFor(HudSetting setting)
    {
        foreach ((EntityGroup group, _, HudSetting distance, _) in Categories)
            if (distance == setting)
                return group;
        throw new ArgumentOutOfRangeException(nameof(setting));
    }

    public bool Equals(EntityDistances other) => Creatures == other.Creatures && Players == other.Players && Vehicles == other.Vehicles &&
        Drones == other.Drones && Turrets == other.Turrets;
    public override bool Equals(object? obj) => obj is EntityDistances other && Equals(other);
    public override int GetHashCode() => unchecked((((Creatures.GetHashCode() * 397 ^ Players.GetHashCode()) * 397 ^
        Vehicles.GetHashCode()) * 397 ^ Drones.GetHashCode()) * 397 ^ Turrets.GetHashCode());
}
