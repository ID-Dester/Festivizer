namespace GarlandForWindows;

// Coalesce before posting. A queued callback reads current state when it runs.
internal sealed class RefreshScheduler(Action<Action> post, Action refresh) : IDisposable
{
    private readonly object gate = new();
    private bool pending, disposed;

    internal WinEventRouter.Kind Route(uint ev, int objectId, int childId)
    {
        var kind = WinEventRouter.Route(ev, objectId, childId);
        if (kind is WinEventRouter.Kind.Foreground or WinEventRouter.Kind.Menu) Request();
        return kind;
    }

    internal void Request()
    {
        lock (gate) {
            if (disposed || pending) return;
            pending = true;
        }
        try { post(Run); }
        catch {
            lock (gate) pending = false;
            throw;
        }
    }

    private void Run()
    {
        lock (gate) {
            pending = false;
            if (disposed) return;
        }
        refresh();
    }

    public void Dispose() { lock (gate) disposed = true; }
}
