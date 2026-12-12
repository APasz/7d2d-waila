using System;

namespace Waila;

internal readonly struct TargetHealth : IEquatable<TargetHealth>
{
    public int Current { get; }
    public int Maximum { get; }
    public bool HasHealth => Maximum > 0;
    public float Fill => HasHealth ? Math.Min(1f, (float)Current / Maximum) : 0f;

    private TargetHealth(int current, int maximum)
    {
        Current = current;
        Maximum = maximum;
    }

    public static TargetHealth FromCurrent(int current, int maximum)
    {
        if (current < 0)
            throw new ArgumentOutOfRangeException(nameof(current), "Current health cannot be negative.");
        if (maximum < 0)
            throw new ArgumentOutOfRangeException(nameof(maximum), "Maximum health cannot be negative.");
        return new TargetHealth(current, maximum);
    }

    public static TargetHealth FromDamage(int maximum, int damage)
    {
        if (maximum < 0)
            throw new ArgumentOutOfRangeException(nameof(maximum), "Maximum health cannot be negative.");
        if (damage < 0)
            throw new ArgumentOutOfRangeException(nameof(damage), "Block damage cannot be negative.");
        return FromCurrent(Math.Max(0, maximum - damage), maximum);
    }

    public bool Equals(TargetHealth other) => Current == other.Current && Maximum == other.Maximum;
    public override bool Equals(object? obj) => obj is TargetHealth other && Equals(other);
    public override int GetHashCode() => unchecked((Current * 397) ^ Maximum);
}
