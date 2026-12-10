namespace fxpa.tests;

/// <summary>
/// The milestone's new binding rule: the catalogue's direct call returns
/// its values compacted at index zero and reports the warm-up start
/// separately, so the values are put back on their own bars before an
/// overlay binds them. The warm-up region is missing, and so is anything
/// the catalogue did not compute.
/// </summary>
public static class IndicatorBinding
{
    public static double[] Expand(double[] compacted, int begIdx, int nbElement, int length)
    {
        var expanded = new double[length];
        for (int i = 0; i < length; i++)
        {
            expanded[i] = double.NaN;
        }

        for (int i = 0; i < nbElement && begIdx + i < length; i++)
        {
            expanded[begIdx + i] = compacted[i];
        }

        return expanded;
    }
}
