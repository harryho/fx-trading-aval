using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// The handlers an announcement reaches. The core's registration table is
/// its one binder, so an announcement raises the handlers it holds instead
/// of resolving a call by name.
/// </summary>
public sealed class Handlers<THandler>
{
    private readonly List<THandler> _handlers = new();

    public void Add(THandler handler) => _handlers.Add(handler);

    public void Remove(THandler handler) => _handlers.Remove(handler);

    /// <summary>
    /// The handlers holding the announcement, copied so that one which
    /// subscribes or unsubscribes while it is raised does not disturb this
    /// round.
    /// </summary>
    public IReadOnlyList<THandler> All => new List<THandler>(_handlers);
}
