namespace Fxpa.Core.Data;

/// <summary>
/// Minimal OHLCV bar carrying what rendering and the indicator framework
/// need. Average is the application's price convention, (O+H+L+C)/4.
/// </summary>
public record Bar(DateTime Time, double Open, double High, double Low, double Close, double Volume)
{
    /// <summary>
    /// Member set and order follow the source bar model's value sources.
    /// </summary>
    public enum DataValueSourceEnum
    {
        High,
        Low,
        Average,
        Open,
        Volume,
        Close,
    }

    public double Average => (Open + High + Low + Close) / 4d;
}
