using System.Runtime.CompilerServices;
using NativeDispatcher = Avalonia.Threading.Dispatcher;
using NativeOperation = Avalonia.Threading.DispatcherOperation;
using NativePriority = Avalonia.Threading.DispatcherPriority;
using NativeStatus = Avalonia.Threading.DispatcherOperationStatus;

namespace System.Windows.Threading
{
    public readonly record struct DispatcherPriority(NativePriority Native)
    {
        public static DispatcherPriority Send => new(NativePriority.Send);
        public static DispatcherPriority Normal => new(NativePriority.Normal);
        public static DispatcherPriority DataBind => new(NativePriority.Render);
        public static DispatcherPriority Render => new(NativePriority.Render);
        public static DispatcherPriority Loaded => new(NativePriority.Loaded);
        public static DispatcherPriority Input => new(NativePriority.Input);
        public static DispatcherPriority Background => new(NativePriority.Background);
        public static DispatcherPriority ContextIdle => new(NativePriority.ContextIdle);
        public static DispatcherPriority ApplicationIdle => new(NativePriority.ApplicationIdle);
        public static DispatcherPriority SystemIdle => new(NativePriority.SystemIdle);
        public static implicit operator NativePriority(DispatcherPriority value) => value.Native;
        public static implicit operator DispatcherPriority(NativePriority value) => new(value);
    }

    public enum DispatcherOperationStatus { Pending, Aborted, Completed, Executing }

    // Avalonia's own operation swallows a callback's exception into its task. WPF's BeginInvoke
    // reports it as an unhandled dispatcher exception, which Post does as well.
    public sealed class DispatcherOperation
    {
        private readonly NativeOperation? native;
        private readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int state;

        private DispatcherOperation(NativeOperation native) => this.native = native;
        internal DispatcherOperation(NativeDispatcher dispatcher, Action action, NativePriority priority) =>
            dispatcher.Post(() =>
            {
                if (Interlocked.CompareExchange(ref state, (int)DispatcherOperationStatus.Executing, 0) != 0) return;
                try { action(); }
                finally { state = (int)DispatcherOperationStatus.Completed; done.TrySetResult(); }
            }, priority);

        public DispatcherOperationStatus Status => native == null ? (DispatcherOperationStatus)state : native.Status switch
        {
            NativeStatus.Pending => DispatcherOperationStatus.Pending,
            NativeStatus.Aborted => DispatcherOperationStatus.Aborted,
            NativeStatus.Executing => DispatcherOperationStatus.Executing,
            _ => DispatcherOperationStatus.Completed
        };
        public bool Abort()
        {
            if (native != null) return native.Abort();
            if (Interlocked.CompareExchange(ref state, (int)DispatcherOperationStatus.Aborted, 0) != 0) return false;
            done.TrySetCanceled();
            return true;
        }
        public Task Task => native?.GetTask() ?? done.Task;
        public TaskAwaiter GetAwaiter() => Task.GetAwaiter();
        public static implicit operator DispatcherOperation(NativeOperation native) => new(native);
    }

    public static class Dispatcher
    {
        public static NativeDispatcher CurrentDispatcher => NativeDispatcher.CurrentDispatcher;
        public static Avalonia.Threading.DispatcherPriorityAwaitable Yield(DispatcherPriority priority) => NativeDispatcher.Yield(priority);
        public static Avalonia.Threading.DispatcherPriorityAwaitable Yield() => NativeDispatcher.Yield(NativePriority.Background);
    }

    public class DispatcherTimer : Avalonia.Threading.DispatcherTimer
    {
        public DispatcherTimer() : base(NativePriority.Background) { }
        public DispatcherTimer(DispatcherPriority priority) : base(priority.Native) { }
        public DispatcherTimer(DispatcherPriority priority, NativeDispatcher dispatcher) : base(priority.Native, dispatcher) { }
        public DispatcherTimer(TimeSpan interval, DispatcherPriority priority, EventHandler callback, NativeDispatcher dispatcher)
            : base(interval, priority.Native, dispatcher, callback) => Start();
    }
}

namespace MajdataMac.Compat
{
    using System.Windows.Threading;

    public static class DispatcherMembers
    {
        extension(NativeDispatcher dispatcher)
        {
            public DispatcherOperation BeginInvoke(Action action) => new(dispatcher, action, NativePriority.Normal);
            public DispatcherOperation BeginInvoke(Action action, DispatcherPriority priority) => new(dispatcher, action, priority);
            public DispatcherOperation BeginInvoke(DispatcherPriority priority, Action action) => new(dispatcher, action, priority);
            public DispatcherOperation BeginInvoke(Delegate action, params object?[] arguments) =>
                new(dispatcher, () => action.DynamicInvoke(arguments), NativePriority.Normal);
            public DispatcherOperation BeginInvoke(Delegate action, DispatcherPriority priority, params object?[] arguments) =>
                new(dispatcher, () => action.DynamicInvoke(arguments), priority);
            public DispatcherOperation BeginInvoke(DispatcherPriority priority, Delegate action, params object?[] arguments) =>
                new(dispatcher, () => action.DynamicInvoke(arguments), priority);
            public void Invoke(DispatcherPriority priority, Action action) => dispatcher.Invoke(action, priority.Native);
        }
    }
}
