using System.Timers;

namespace MajdataMac;

// Raises Elapsed on the UI thread just before every display refresh. It has the members of
// System.Timers.Timer that a redraw timer needs. Start and Stop work on any thread.
public sealed class FrameTimer
{
    private volatile bool running;
    private bool waiting;

    public event ElapsedEventHandler? Elapsed;

    public void Start()
    {
        running = true;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Wait();
        else Avalonia.Threading.Dispatcher.UIThread.Post(Wait);
    }

    public void Stop() => running = false;

    private void Wait()
    {
        if (waiting || !running) return;
        waiting = true;
        FrameClock.Request(Tick);
    }

    private void Tick()
    {
        waiting = false;
        if (!running) return;
        // Asked for first, so that an exception in a handler does not end the timer.
        Wait();
        Elapsed?.Invoke(this, new ElapsedEventArgs(DateTime.Now));
    }
}
