using System;

namespace Fxpa.Core.Indicators;

/// <summary>
/// The five enhanced indicators. The source compiles them but never
/// registers them, so its own picker cannot reach them; the rewrite
/// registers them, and their parameters live in their own typed members.
/// </summary>
public static class EnhancedIndicators
{
    public static readonly string[] Names = { "ATR", "EMA", "MACD", "MFI", "STO" };

    public static Indicator Create(string name) => name switch
    {
        "ATR" => new ATR(),
        "EMA" => new EMA(),
        "MACD" => new MACD(),
        "MFI" => new MFI(),
        "STO" => new STO(),
        _ => throw new ArgumentException("unknown enhanced indicator: " + name, nameof(name)),
    };
}
