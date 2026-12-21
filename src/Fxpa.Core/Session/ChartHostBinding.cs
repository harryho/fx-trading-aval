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
        => RaiseChanged();

    private void OnDataUpdated(AnalysisSession session, DataUpdateKind kind)
    {
        if (_session is not null)
        {
            Binding = _session.Bind(_hostHeight);
        }

        RaiseChanged();
    }

    /// <summary>
    /// Raises the change to the handlers holding it. The handlers are the
    /// ones this binding holds; the core resolves no call by name.
    /// </summary>
    private void RaiseChanged()
    {
        foreach (Action<ChartHostBinding> handler in _changed.All)
        {
            handler(this);
        }
    }
}
