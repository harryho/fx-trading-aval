namespace Fxpa.Core.Indicators;

/// <summary>
/// Base type for indicators that fill named result sets from a data
/// provider. Calculation is explicit; each result set is NaN-filled up
/// to its warm-up index, exactly as the source fills them.
/// </summary>
public abstract class Indicator
{
    private IDataProvider? _dataProvider;
    private IndicatorResults? _results;

    protected Indicator(bool? isTradeable, bool? isScaledToQuotes, string displayName, string[] resultSetNames)
    {
        Tradeable = isTradeable;
        ScaledToQuotes = isScaledToQuotes;
        Name = displayName;
        _results = new IndicatorResults(resultSetNames);
    }

    public string Name { get; }

    public string Description { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public bool? Tradeable { get; }

    public bool? ScaledToQuotes { get; }

    public bool Initialized => _dataProvider != null;

    public IndicatorResults? Results => Enabled ? _results : null;

    protected IDataProvider DataProvider => _dataProvider!;

    public bool Initialize(IDataProvider dataProviderSession)
    {
        lock (this)
        {
            _dataProvider = dataProviderSession;
        }

        return true;
    }

    public void Calculate()
    {
        Results!.Clear();

        if (Initialized == false || Enabled == false)
        {
            return;
        }

        if (_dataProvider!.DataUnitCount == 0)
        {
            return;
        }

        OnCalculate(0, _dataProvider.DataUnitCount);
    }

    protected abstract void OnCalculate(int startingIndex, int indexCount);
}
