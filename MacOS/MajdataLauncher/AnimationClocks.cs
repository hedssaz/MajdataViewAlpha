using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Animation;
using MajdataMac.Compat;

// The controllable, composable clocks of WPF that the pet's breathing and click feedback use.
// The shared animation layer only plays one timeline per property and cannot seek.
namespace System.Windows.Media.Animation
{
    public enum HandoffBehavior { SnapshotAndReplace, Compose }
    public enum TimeSeekOrigin { BeginTime, Duration }

    public sealed class ClockController(AnimationClock clock)
    {
        public void Remove() => ClockEngine.Remove(clock);
        public void SeekAlignedToLastTick(TimeSpan offset, TimeSeekOrigin origin) => ClockEngine.Seek(clock, offset);
    }
}

namespace System.Windows.Media
{
    public sealed class RenderingEventArgs(TimeSpan time) : EventArgs
    {
        public TimeSpan RenderingTime => time;
    }
}

namespace MajdataMac.Compat
{
    public static class ClockMembers
    {
        private static readonly ConditionalWeakTable<AnimationTimeline, object> additive = new();

        extension(AnimationTimeline timeline)
        {
            public bool IsAdditive
            {
                get => additive.TryGetValue(timeline, out _);
                set { if (value) additive.AddOrUpdate(timeline, timeline); else additive.Remove(timeline); }
            }
            public AnimationClock CreateClock(bool hasControllableRoot) => ClockEngine.Create(timeline);
        }

        extension(AnimationClock clock)
        {
            public ClockController? Controller => new(clock);
            public EventHook<EventHandler> Completed
            {
                get => new(handler => ClockEngine.State(clock).Completed += handler, handler => ClockEngine.State(clock).Completed -= handler);
                set { }
            }
        }

        extension(ScaleTransform target)
        {
            // Also ends the clocks, as in WPF.
            public void BeginAnimation(DependencyProperty property, AnimationTimeline? timeline)
            {
                ClockEngine.Clear(target, property);
                AnimationMembers.BeginAnimation((DependencyObject)target, property, timeline);
            }
            public void ApplyAnimationClock(DependencyProperty property, AnimationClock clock, HandoffBehavior handoff = HandoffBehavior.SnapshotAndReplace)
            {
                if (handoff == HandoffBehavior.SnapshotAndReplace) ClockEngine.Clear(target, property);
                ClockEngine.Apply(target, property, clock);
            }
        }

        extension(CompositionTarget)
        {
            public static EventHook<EventHandler> Rendering
            {
                get => new(FrameEvents.Add, FrameEvents.Remove);
                set { }
            }
        }
    }

    // CompositionTarget.Rendering: one call per display refresh while someone listens.
    internal static class FrameEvents
    {
        private static EventHandler? handlers;
        private static bool waiting;
        internal static void Add(EventHandler handler) { handlers += handler; Wait(); }
        internal static void Remove(EventHandler handler) => handlers -= handler;
        private static void Wait()
        {
            if (waiting || handlers == null) return;
            waiting = true;
            FrameClock.Request(() =>
            {
                waiting = false;
                Wait();
                handlers?.Invoke(null, new System.Windows.Media.RenderingEventArgs(Stopwatch.GetElapsedTime(0)));
            });
        }
    }

    internal static class ClockEngine
    {
        internal sealed class ClockState
        {
            internal required AnimationTimeline Timeline;
            internal long Started = Stopwatch.GetTimestamp();
            internal event EventHandler? Completed;
            internal void Raise(AnimationClock clock) => Completed?.Invoke(clock, EventArgs.Empty);
        }
        private sealed record Stack(AvaloniaObject Target, AvaloniaProperty Property, double Base, List<AnimationClock> Clocks);

        private static readonly ConditionalWeakTable<AnimationClock, ClockState> states = new();
        private static readonly List<Stack> stacks = [];
        // Breathing moves the outline by a few points in two seconds, so half of 60 Hz is enough.
        // A click is over in a third of a second and gets every refresh.
        private static readonly Avalonia.Threading.DispatcherTimer slow = new(Avalonia.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        private static bool waiting;

        static ClockEngine() => slow.Tick += (_, _) => { if (!waiting) Tick(); };

        // Nothing has to move while the pet is hidden; the clocks themselves go on.
        internal static bool Paused { get; set { field = value; if (value) slow.Stop(); else Tick(); } }

        internal static ClockState State(AnimationClock clock) => states.TryGetValue(clock, out var state) ? state : throw new InvalidOperationException("Clock without a timeline.");
        internal static AnimationClock Create(AnimationTimeline timeline)
        {
            var clock = new AnimationClock();
            states.Add(clock, new ClockState { Timeline = timeline });
            return clock;
        }

        internal static void Apply(AvaloniaObject target, AvaloniaProperty property, AnimationClock clock)
        {
            var stack = stacks.Find(item => item.Target == target && item.Property == property);
            if (stack == null) stacks.Add(stack = new(target, property, (double)target.GetValue(property)!, []));
            stack.Clocks.Add(clock);
            State(clock).Started = Stopwatch.GetTimestamp();
            Tick();
        }

        internal static void Clear(AvaloniaObject target, AvaloniaProperty property)
        {
            var index = stacks.FindIndex(item => item.Target == target && item.Property == property);
            if (index < 0) return;
            target.SetValue(property, stacks[index].Base);
            stacks.RemoveAt(index);
        }

        internal static void Remove(AnimationClock clock)
        {
            foreach (var stack in stacks) if (stack.Clocks.Remove(clock)) Write(stack);
        }

        internal static void Seek(AnimationClock clock, TimeSpan offset)
        {
            State(clock).Started = Stopwatch.GetTimestamp() - (long)(offset.TotalSeconds * Stopwatch.Frequency);
            foreach (var stack in stacks) if (stack.Clocks.Contains(clock)) Write(stack);
        }

        private static void Tick()
        {
            if (Paused) return;
            var quick = false;
            // Half a pixel of the pet's height on a Retina display. Smaller steps are not worth a redraw.
            const double visible = .0014;
            if (stacks.Exists(stack => Math.Abs(Value(stack) - (double)stack.Target.GetValue(stack.Property)!) >= visible)) stacks.ForEach(Write);
            foreach (var stack in stacks.ToArray())
            {
                foreach (var clock in stack.Clocks.ToArray())
                {
                    var state = State(clock);
                    if (state.Timeline.FillBehavior != FillBehavior.Stop) continue;
                    if (Elapsed(state) < state.Timeline.Length) quick = true;
                    else { stack.Clocks.Remove(clock); state.Raise(clock); }
                }
            }
            if (stacks.All(stack => stack.Clocks.Count == 0)) slow.Stop();
            else if (!slow.IsEnabled) slow.Start();
            if (!quick || waiting) return;
            waiting = true;
            FrameClock.Request(() => { waiting = false; Tick(); });
        }

        private static TimeSpan Elapsed(ClockState state) => Stopwatch.GetElapsedTime(state.Started);

        private static void Write(Stack stack) => stack.Target.SetValue(stack.Property, Value(stack));

        private static double Value(Stack stack)
        {
            var value = stack.Base;
            foreach (var clock in stack.Clocks)
            {
                var state = State(clock);
                var length = state.Timeline.Length;
                var passes = Elapsed(state) / length;
                if (passes >= state.Timeline.RepeatBehavior.Count)
                {
                    if (state.Timeline.FillBehavior == FillBehavior.Stop) continue;
                    passes = 1;
                }
                else passes %= 1;
                clock.CurrentProgress = passes;
                var current = (double)state.Timeline.GetCurrentValue(value, value, clock);
                value = state.Timeline.IsAdditive ? value + current : current;
            }
            return value;
        }
    }
}
