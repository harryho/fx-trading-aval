namespace Fxpa.Core.Data;

/// <summary>
/// Minimal OHLCV bar carrying what rendering needs.
/// </summary>
public record Bar(DateTime Time, double Open, double High, double Low, double Close, double Volume);
