using System;
using System.Collections.Generic;

namespace Fxpa.Core.Indicators;

/// <summary>
/// What a property surface offers: a number, a moving-average type, a
/// colour, a wording or a value that is shown and not edited. A property
/// its subject does not expose is not offered.
/// </summary>
public enum IndicatorPropertyKind
{
    Number,
    MovingAverageType,
    Colour,
    Text,
    ReadOnly,
}

/// <summary>
/// One editable property of an indicator: what it is called, what kind it
/// is, what it holds, the choices it offers and how a new value is written
/// into the indicator.
/// </summary>
public sealed class IndicatorProperty
{
    private readonly Func<object?> _read;
    private readonly Action<object?> _write;

    public IndicatorProperty(string label, IndicatorPropertyKind kind, Func<object?> read, Action<object?> write,
        IReadOnlyList<object>? choices = null)
    {
        Label = label;
        Kind = kind;
        _read = read;
        _write = write;
        Choices = choices ?? Array.Empty<object>();
    }

    public string Label { get; }

    public IndicatorPropertyKind Kind { get; }

    /// <summary>
    /// The choices the property offers: the values of the moving-average
    /// type, and nothing for a number or a colour.
    /// </summary>
    public IReadOnlyList<object> Choices { get; }

    public object? Value => _read();

    public void Write(object? value) => _write(value);
}
