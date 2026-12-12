using System;

namespace Waila;

/// <summary>Allocation-free placement of visible native effect tiles around the HUD.</summary>
internal readonly struct EffectLayout
{
    private readonly int count;
    private readonly int perLine;
    private readonly int lines;
    private readonly float stepX;
    private readonly float stepY;
    private readonly float alignment;
    private readonly bool horizontal;
    private readonly EffectFlow flow;
    private readonly EffectPlacement placement;
    private readonly bool automaticPlacement;
    private readonly int hudHeight;
    private readonly int gap;
    public float Scale { get; }
    public float X { get; }
    public float Y { get; }
    public float Width { get; }
    public float Height { get; }

    internal EffectLayout(int hudWidth, int hudHeight, int cellWidth, int cellHeight, int count, HudAnchor anchor, EffectSettings settings)
    {
        if (hudWidth <= 0 || hudHeight < 0 || cellWidth <= 0 || cellHeight <= 0 || count <= 0)
            throw new ArgumentException("Effect layout requires positive HUD width, cell dimensions and entry count, and non-negative HUD height.");
        this.count = count;
        this.hudHeight = hudHeight;
        gap = settings.Gap;
        automaticPlacement = settings.Placement == EffectPlacement.Automatic;
        placement = settings.Placement == EffectPlacement.Automatic
            ? HudDefinition.VerticalPosition(anchor) > 0.5f ? EffectPlacement.Above : EffectPlacement.Below
            : settings.Placement;
        if (placement == EffectPlacement.Native)
            throw new ArgumentException("Native effects do not use Waila's layout.", nameof(settings));
        bool beside = placement == EffectPlacement.Left || placement == EffectPlacement.Right;
        alignment = settings.Alignment switch
        {
            EffectAlignment.Automatic => beside ? HudDefinition.VerticalPosition(anchor) : HudDefinition.HorizontalPosition(anchor),
            EffectAlignment.Start => 0f,
            EffectAlignment.Center => 0.5f,
            EffectAlignment.End => 1f,
            _ => throw new ArgumentOutOfRangeException(nameof(settings))
        };
        flow = settings.Flow == EffectFlow.Automatic
            ? beside ? HudDefinition.VerticalPosition(anchor) > 0.5f ? EffectFlow.Up : EffectFlow.Down
                : HudDefinition.HorizontalPosition(anchor) > 0.5f ? EffectFlow.Left : EffectFlow.Right
            : settings.Flow;
        horizontal = flow == EffectFlow.Right || flow == EffectFlow.Left;
        perLine = Math.Min(count, settings.PerLine != 0 ? settings.PerLine : horizontal
            ? Math.Max(1, (hudWidth + settings.Spacing) / (cellWidth + settings.Spacing))
            : (int)Math.Ceiling(Math.Sqrt(count)));
        lines = (count + perLine - 1) / perLine;
        int columns = horizontal ? perLine : lines;
        int rows = horizontal ? lines : perLine;
        int width = columns * cellWidth + (columns - 1) * settings.Spacing;
        int height = rows * cellHeight + (rows - 1) * settings.Spacing;
        Scale = beside ? 1f : Math.Min(1f, (float)hudWidth / width);
        stepX = (cellWidth + settings.Spacing) * Scale;
        stepY = (cellHeight + settings.Spacing) * Scale;
        Width = width * Scale;
        Height = height * Scale;
        X = beside ? placement == EffectPlacement.Left ? -settings.Gap - Width : hudWidth + settings.Gap
            : (hudWidth - Width) * alignment;
        Y = beside ? -(hudHeight - Height) * alignment
            : placement == EffectPlacement.Above ? settings.Gap + Height : -hudHeight - settings.Gap;
    }

    /// <summary>Returns each tile's top-left in unscaled HUD coordinates.</summary>
    internal (float X, float Y) Position(int index)
    {
        if (index < 0 || index >= count)
            throw new ArgumentOutOfRangeException(nameof(index));
        int line = index / perLine;
        int offset = index % perLine;
        int inLine = Math.Min(perLine, count - line * perLine);
        if (horizontal)
        {
            int column = flow == EffectFlow.Left ? inLine - offset - 1 : offset;
            int row = placement == EffectPlacement.Above ? lines - line - 1 : line;
            return (X + (column + (perLine - inLine) * alignment) * stepX, Y - row * stepY);
        }
        else
        {
            int column = placement == EffectPlacement.Left ? lines - line - 1 : line;
            int row = flow == EffectFlow.Up ? inLine - offset - 1 : offset;
            return (X + column * stepX, Y - (row + (perLine - inLine) * alignment) * stepY);
        }
    }

    /// <summary>Keeps the whole group inside the local player's viewport, shrinking only when necessary.</summary>
    internal EffectLayout Fit(float left, float top, float right, float bottom)
    {
        if (!IsFinite(left) || !IsFinite(top) || !IsFinite(right) || !IsFinite(bottom) || left >= right || bottom >= top)
            throw new ArgumentException("Effect viewport bounds must have positive dimensions.");
        EffectPlacement side = placement;
        float originY = Y;
        float availableHeight = top - bottom;
        if (automaticPlacement)
        {
            float above = top - gap;
            float below = -hudHeight - gap - bottom;
            if ((side == EffectPlacement.Above && above < Height && below > above) ||
                (side == EffectPlacement.Below && below < Height && above > below))
                side = side == EffectPlacement.Above ? EffectPlacement.Below : EffectPlacement.Above;
            originY = side == EffectPlacement.Above ? gap + Height : -hudHeight - gap;
            float available = side == EffectPlacement.Above ? above : below;
            if (available > 0)
                availableHeight = Math.Min(availableHeight, available);
        }
        float fit = Math.Min(1f, Math.Min((right - left) / Width, availableHeight / Height));
        float width = Width * fit;
        float height = Height * fit;
        bool beside = placement == EffectPlacement.Left || placement == EffectPlacement.Right;
        float x = X + (Width - width) * (beside ? placement == EffectPlacement.Left ? 1f : 0f : alignment);
        float y = originY - (Height - height) * (beside ? alignment : side == EffectPlacement.Above ? 1f : 0f);
        return new EffectLayout(this, fit, Math.Max(left, Math.Min(right - width, x)), Math.Max(bottom + height, Math.Min(top, y)), side);
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private EffectLayout(EffectLayout original, float fit, float x, float y, EffectPlacement side)
    {
        count = original.count;
        perLine = original.perLine;
        lines = original.lines;
        stepX = original.stepX * fit;
        stepY = original.stepY * fit;
        alignment = original.alignment;
        horizontal = original.horizontal;
        flow = original.flow;
        placement = side;
        automaticPlacement = original.automaticPlacement;
        hudHeight = original.hudHeight;
        gap = original.gap;
        Scale = original.Scale * fit;
        X = x;
        Y = y;
        Width = original.Width * fit;
        Height = original.Height * fit;
    }
}
