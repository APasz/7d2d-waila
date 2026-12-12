using System;
using UnityEngine;

namespace Waila;

internal enum EntityGroup
{
    Creatures,
    Players,
    Vehicles,
    Drones,
    Turrets
}

internal static class EntityTargetReader
{
    public static EntityGroup Group(EntityAlive entity) => entity switch
    {
        EntityPlayer _ => EntityGroup.Players,
        EntityVehicle or EntityCar => EntityGroup.Vehicles,
        EntityDrone _ => EntityGroup.Drones,
        EntityTurret _ => EntityGroup.Turrets,
        _ => EntityGroup.Creatures
    };

    public static bool TryRead(EntityPlayerLocal player, HudSettings settings, string tag, Transform? transform,
        float distanceSquared, out TargetSnapshot snapshot)
    {
        snapshot = default;
        if (transform is null || !transform)
            return false;

        Entity? target = GameUtils.GetHitRootEntity(tag, transform);
        if (!target)
        {
            RootTransformRefEntity? root = transform.GetComponent<RootTransformRefEntity>();
            if (root && root.RootTransform)
                target = root.RootTransform.GetComponent<Entity>();
            if (!target)
                target = transform.GetComponentInParent<Entity>();
        }
        return target is EntityAlive living && TryRead(player, settings, living, distanceSquared, out snapshot);
    }

    internal static bool CanRead(EntityPlayerLocal player, HudSettings settings, EntityAlive? target, float distanceSquared)
    {
        if (!settings.EntitiesEnabled || target is null || !target || target == player || player.world == null ||
            target.world != player.world || target.IsMarkedForUnload() || target.IsDead() || target is EntitySupplyCrate)
            return false;
        EntityGroup group = Group(target);
        return settings.Shows(group) && TargetReader.WithinRange(distanceSquared, settings.Distances.Resolve(group, settings.MaxDistance));
    }

    internal static bool TryRead(EntityPlayerLocal player, HudSettings settings, EntityAlive? target,
        float distanceSquared, out TargetSnapshot snapshot)
    {
        snapshot = default;
        if (!CanRead(player, settings, target, distanceSquared))
            return false;
        EntityAlive living = target!;
        TargetHealth health = default;
        if (living is EntityTurret turret)
        {
            if (turret.OriginalItemValue != null)
                health = TargetHealth.FromCurrent(Math.Max(0, turret.Health), turret.OriginalItemValue.MaxUseTimes);
        }
        else if (living is not EntityTrader && living.Stats?.Health != null)
            health = TargetHealth.FromCurrent(Math.Max(0, living.Health), living.GetMaxHealth());

        snapshot = new TargetSnapshot(living, health, distanceSquared, settings.ShowTargetName);
        return true;
    }
}
