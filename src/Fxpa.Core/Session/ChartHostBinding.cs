using System;

namespace Fxpa.Core.Session;

/// <summary>
/// The chart host's binding. It holds one session at a time, and binding
/// another one unhooks the previous session's announcements and leaves
/// nothing of it behind.
/// </summary>
public sealed class ChartHostBinding
{
    private AnalysisSession? _session;
    private int _hostHeight;
    private readonly Handlers<Action<ChartHostBinding>> _changed = new();

    public AnalysisSession? Session => _session;

    public SessionBinding? Binding { get; private set; }

    /// <summary>Raised when the held session or its data changes.</summary>
    public event Action<ChartHostBinding>? Changed
    {
        add
        {
            if (value is not null)
            {
                _changed.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _changed.Remove(value);
            }
        }
    }

    public void Bind(AnalysisSession? session, int hostHeight)
    {
        Unbind();

        _hostHeight = hostHeight;
        _session = session;
        if (session is null)
        {
            RaiseChanged();
            return;
        }

        session.IndicatorAdded += OnIndicatorChanged;
        session.IndicatorRemoved += OnIndicatorChanged;
        session.DataUpdated += OnDataUpdated;

        Binding = session.Bind(hostHeight);
        RaiseChanged();
    }

    /// <summary>
    /// Reads the session's binding again, so the host's binding is the
    /// session's current state and not the state it held at the last bind.
    /// </summary>
    public void Refresh()
    {
        if (_session is not null)
        {
            Binding = _session.Bind(_hostHeight);
        }
    }

    /// <summary>
    /// Reads the session's binding again for a host of a new height. The
    /// panes are a quarter of the host's height, so a host that changes
    /// size reads the binding again. The height is not the session's data
    /// and does not change it, so nothing is announced.
    /// </summary>
    public void Resize(int hostHeight)
    {
        _hostHeight = hostHeight;
        Refresh();
    }

    private void Unbind()
    {
        if (_session is null)
        {
            return;
        }

        _session.IndicatorAdded -= OnIndicatorChanged;
        _session.IndicatorRemoved -= OnIndicatorChanged;
        _session.DataUpdated -= OnDataUpdated;
        _session = null;
        Binding = null;
    }

    private void OnIndicatorChanged(AnalysisSession session, SessionIndicator indicator)
    {
        Refresh();
        RaiseChanged();
    }

    private void OnDataUpdated(AnalysisSession session, DataUpdateKind kind)
    {
        Refresh();
        RaiseChanged();
    }

    /// <summary>
    /// Raises the change to the handlers holding it.
    /// </summary>
    private void RaiseChanged()
    {
        foreach (Action<ChartHostBinding> handler in _changed.All)
        {
            handler(this);
        }
    }
}
