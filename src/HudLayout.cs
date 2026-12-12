using System;

namespace Waila;

/// <summary>One vertical stack shared by the live HUD, preview and effect docking.</summary>
internal readonly struct HudLayout
{
    internal const int Width = 360;
    internal const int HorizontalPadding = 12;
    internal const int TopPadding = 4;
    internal const int BottomPadding = 3;
    internal const int Gap = 2;
    internal const int NameHeight = 28;
    internal const int HealthHeight = 22;
    internal const int BarHeight = 3;
    internal const int FullHeight = TopPadding + NameHeight + HealthHeight + BarHeight + 2 * Gap + BottomPadding;

    public bool NameVisible { get; }
    public bool HealthVisible { get; }
    public bool BarVisible { get; }
    public int NameY { get; }
    public int HealthY { get; }
    public int BarY { get; }
    public int Height { get; }

    internal HudLayout(HudSettings settings, bool hasHealth, bool hasName)
    {
        NameVisible = settings.ShowTargetName && hasName;
        HealthVisible = settings.ShowHealthNumbers && hasHealth;
        BarVisible = settings.ShowHealthBar && hasHealth;
        Height = 0;
        NameY = HealthY = BarY = 0;
        (HudElement first, HudElement second, HudElement third) = settings.Elements;
        int cursor = TopPadding;
        for (int index = 0; index < 3; index++)
        {
            HudElement element = index == 0 ? first : index == 1 ? second : third;
            bool visible = element switch
            {
                HudElement.Name => NameVisible,
                HudElement.Health => HealthVisible,
                HudElement.Bar => BarVisible,
                _ => throw new InvalidOperationException("Unknown Waila HUD element.")
            };
            if (!visible)
                continue;
            switch (element)
            {
                case HudElement.Name: NameY = -cursor; break;
                case HudElement.Health: HealthY = -cursor; break;
                case HudElement.Bar: BarY = -cursor; break;
            }
            cursor += ElementHeight(element);
            Height = cursor + BottomPadding;
            cursor += Gap;
        }
    }

    internal static int ElementHeight(HudElement element) => element switch
    {
        HudElement.Name => NameHeight,
        HudElement.Health => HealthHeight,
        HudElement.Bar => BarHeight,
        _ => throw new ArgumentOutOfRangeException(nameof(element))
    };
}
