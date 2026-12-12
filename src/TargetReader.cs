using System;
using UnityEngine;

namespace Waila;

internal readonly struct TargetSnapshot
{
    public Block? Block { get; }
    public EntityAlive? Entity { get; }
    public TargetHealth Health { get; }
    public string? NameKey { get; }
    public int EntityClass { get; }
    public float DistanceSquared { get; }

    public TargetSnapshot(BlockValue value, float distanceSquared)
    {
        Block = value.Block;
        Entity = null;
        Health = TargetHealth.FromDamage(value.Block.GetShownMaxDamage(), value.damage);
        NameKey = null;
        EntityClass = 0;
        DistanceSquared = distanceSquared;
    }

    public TargetSnapshot(EntityAlive entity, TargetHealth health, float distanceSquared, bool readName)
    {
        Block = null;
        Entity = entity;
        Health = health;
        NameKey = !readName ? null : entity is EntityPlayer player ? player.PlayerDisplayName : entity.EntityName;
        EntityClass = entity.entityClass;
        DistanceSquared = distanceSquared;
    }
}

internal static class TargetReader
{
    private const string BodyTag = "E_BP_Body";
    private const float AimOriginOffset = 0.1f;

    public static bool TryRead(EntityPlayerLocal player, HudSettings settings, out TargetSnapshot snapshot)
    {
        snapshot = default;
        World? world = player.world;
        if (world == null)
            return false;

        WorldRayHitInfo? hit = player.HitInfo;
        bool hasHit = hit != null && hit.bHitValid && !string.IsNullOrEmpty(hit.tag);
        if (hasHit && (hit!.hit.distanceSq < 0f || float.IsNaN(hit.hit.distanceSq) || float.IsInfinity(hit.hit.distanceSq)))
            return false;

        // The native body-ray merge can discard a player when the world hit is missing or stale.
        if (settings.EntitiesEnabled && TryReadBodyHit(player, settings.MaximumEntityDistance, hasHit ? hit : null, out RaycastHit bodyHit))
            return EntityTargetReader.TryRead(player, settings, BodyTag, bodyHit.transform,
                bodyHit.distance * bodyHit.distance, out snapshot);

        if (!hasHit || !WithinRange(hit!.hit.distanceSq, settings.MaximumTargetDistance))
            return false;
        if (GameUtils.IsBlockOrTerrain(hit.tag))
        {
            if (!settings.ShowBlocks || !WithinRange(hit.hit.distanceSq, settings.MaxDistance) || !BlockTargetReader.TryRead(world, hit, settings.IncludeTerrain, out BlockValue value))
                return false;
            snapshot = new TargetSnapshot(value, hit.hit.distanceSq);
            return true;
        }
        return settings.EntitiesEnabled && EntityTargetReader.TryRead(player, settings, hit.tag, hit.transform,
            hit.hit.distanceSq, out snapshot);
    }

    private static bool TryReadBodyHit(EntityPlayerLocal player, float maximum, WorldRayHitInfo? nativeHit, out RaycastHit hit)
    {
        // Nothing beyond the foreground hit can become the target, even if its category is hidden.
        if (nativeHit != null)
            maximum = Math.Min(maximum, (float)Math.Sqrt(nativeHit.hit.distanceSq));
        if (maximum <= 0f)
        {
            hit = default;
            return false;
        }
        Ray look = player.GetLookRay();
        // Match the native interaction ray's offset and convert world coordinates to Unity's floating origin.
        Ray ray = new Ray(look.origin + look.direction * AimOriginOffset - Origin.position, look.direction);
        if (!Physics.Raycast(ray, out hit, maximum, 1 << Constants.cLayerTerrainCollision, QueryTriggerInteraction.UseGlobal) ||
            !hit.transform || !hit.transform.CompareTag(BodyTag))
            return false;
        float distanceSquared = hit.distance * hit.distance;
        return hit.distance >= 0f && WithinRange(distanceSquared, maximum) &&
            (nativeHit == null || distanceSquared < nativeHit.hit.distanceSq);
    }

    internal static bool WithinRange(float distanceSquared, float maximum) =>
        distanceSquared >= 0f && distanceSquared <= maximum * maximum;
}
