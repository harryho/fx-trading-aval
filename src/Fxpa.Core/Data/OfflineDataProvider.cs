using System;
using System.Collections.Generic;
using System.IO;

namespace Fxpa.Core.Data;

/// <summary>
/// The offline provider chain: the bundled history is located in the
/// source's own tree layout, read through the ported .cdl reader and handed
/// on. The load is keyed by the file's own interval - the source's chain
/// keys its load by the provider's current interval, whose default is the
/// shortest - and a session's period re-buckets the loaded bars rather than
/// re-loading at a different path. Every failure is a false with a detail;
/// nothing here throws at the caller and nothing here reaches the network.
/// </summary>
public static class OfflineDataProvider
{
    /// <summary>
    /// The source's own load key: the shortest interval, the one the
    /// bundled history sits under.
    /// </summary>
    public const Interval LoadKey = Interval.MIN1;

    public static bool TryLoad(string root, Symbol symbol, Interval interval, out List<Bar> bars, out string detail)
    {
        bars = new List<Bar>();
        string path = Path.Combine(root, "fxd", symbol.ToString(), interval.ToString(), "local", symbol.ToString() + ".cdl");
        try
        {
            if (!File.Exists(path))
            {
                detail = "the history file for " + symbol + " is missing: " + path;
                return false;
            }

            if (!CdlLoader.Load(path, out List<Bar> loaded) || loaded.Count == 0)
            {
                detail = "the history file for " + symbol + " could not be read: " + path;
                return false;
            }

            bars = loaded;
            detail = string.Empty;
            return true;
        }
        catch (Exception failure)
        {
            detail = "the history file for " + symbol + " could not be read: " + failure.Message;
            return false;
        }
    }
}
