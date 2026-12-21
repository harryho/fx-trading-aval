using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators;

/// <summary>
/// A catalogue entry bound to a data provider: it reads the price series
/// the entry's signature names, computes through the entry's direct call
/// and publishes one result set per output the signature names.
/// </summary>
public sealed class CatalogueIndicator : Indicator
{
    private readonly CatalogEntry _entry;
    private readonly Bar.DataValueSourceEnum[] _inputs;
    private readonly string[] _outputs;
    private readonly object[] _parameters;

    public CatalogueIndicator(CatalogEntry entry)
        : base(entry.Tradeable, entry.ScaledToQuotes, entry.DisplayName,
            CatalogSignatures.OutputsFor(entry.Function))
    {
        _entry = entry;
        _inputs = CatalogSignatures.InputsFor(entry.Function);
        _outputs = CatalogSignatures.OutputsFor(entry.Function);

        // The entry carries the defaults; the indicator carries its own
        // settings, as the source's clone does - two sessions never share
        // one indicator's parameters.
        _parameters = new object[entry.Parameters.Length];
        for (int i = 0; i < entry.Parameters.Length; i++)
        {
            _parameters[i] = entry.Parameters[i];
        }
    }

    public CatalogEntry Entry => _entry;

    /// <summary>The indicator's own parameters, edited in place.</summary>
    public object[] Parameters => _parameters;

    protected override void OnCalculate(int startingIndex, int indexCount)
    {
        var inputs = new double[_inputs.Length][];
        for (int i = 0; i < _inputs.Length; i++)
        {
            inputs[i] = DataProvider.GetDataValues(_inputs[i], startingIndex, indexCount);
        }

        var outputs = new double[_outputs.Length][];
        for (int i = 0; i < _outputs.Length; i++)
        {
            outputs[i] = new double[indexCount];
        }

        int begIdx;
        int nbElement;
        IndicatorCatalog.Compute(_entry.Function, inputs, _parameters, out begIdx, out nbElement, outputs);

        for (int i = 0; i < _outputs.Length; i++)
        {
            Results!.SetResultSetValues(_outputs[i], begIdx, nbElement, outputs[i]);
        }
    }
}
