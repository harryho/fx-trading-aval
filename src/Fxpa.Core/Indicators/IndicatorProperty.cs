using System;

namespace Fxpa.Core.Indicators;

/// <summary>
/// What a property surface offers: a number, a moving-average type or a
/// colour. A property the indicator does not expose is not offered.
/// </summary>
public enum IndicatorPropertyKind
{
    Number,
    MovingAverageType,
    Colour,
}

/// <summary>
/// One editable property of an indicator: what it is called, what kind it
/// is, what it holds and how a new value is written into the indicator.
/// </summary>
public sealed class IndicatorProperty
{
    private readonly Func<object?> _read;
    private readonly Action<object?> _write;

    public IndicatorProperty(string label, IndicatorPropertyKind kind, Func<object?> read, Action<object?> write)
    {
        Label = label;
        Kind = kind;
        _read = read;
        _write = write;
    }

    public string Label { get; }

    public IndicatorPropertyKind Kind { get; }

    public object? Value => _read();

    public void Write(object? value) => _write(value);
}
