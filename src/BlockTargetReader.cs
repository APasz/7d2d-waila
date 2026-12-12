using System;

namespace Waila;

internal static class BlockTargetReader
{
    internal static string ReadName(Block block)
    {
        string name = ModApi.BlockName(block);
        // Some world blocks retain prefab-editor labels: "= Name = Random Helper".
        int separator = name.Length > 0 && name[0] is '=' or '＝' ? name.LastIndexOf(name[0]) : -1;
        if (separator <= 1 || separator == name.Length - 1)
            return name;
        string label = name.Substring(1, separator - 1).Trim();
        return label.Length > 0 ? label : name;
    }

    /// <summary>Reads a validated block hit from the loaded world, including its multiblock parent.</summary>
    public static bool TryRead(World world, WorldRayHitInfo hit, bool includeTerrain, out BlockValue value)
    {
        value = default;
        if (hit.hit.blockValue.isair)
            return false;

        Vector3i position = hit.hit.blockPos;
        value = world.GetBlock(position);
        if (value.type != hit.hit.blockValue.type)
            return false;
        if (value.ischild)
        {
            position = value.Block.multiBlockPos.GetParentPos(position, value);
            BlockValue parent = world.GetBlock(position);
            if (parent.type != value.type)
                return false;
            if (parent.ischild)
                throw new InvalidOperationException("The focused multiblock's parent is another child block.");
            value = parent;
        }

        return !value.isair && value.Block != null && (includeTerrain || !value.Block.shape.IsTerrain());
    }
}
