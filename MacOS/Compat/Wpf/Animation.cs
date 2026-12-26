using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace System.Windows
{
    public readonly record struct Duration(TimeSpan TimeSpan)
    {
        public static implicit operator Duration(TimeSpan value) => new(value);
    }
}

namespace System.Windows.Media.Animation
{
    public enum FillBehavior { HoldEnd, Stop }
    public enum EasingMode { EaseIn, EaseOut, EaseInOut }

    public readonly record struct RepeatBehavior(double Count)
    {
        public static RepeatBehavior Forever => new(double.PositiveInfinity);
    }

    public abstract class EasingFunctionBase
    {
        public EasingMode EasingMode { get; set; } = EasingMode.EaseOut;
        protected abstract double EaseInCore(double time);
        public double Ease(double time) => EasingMode switch
        {
            EasingMode.EaseIn => EaseInCore(time),
            EasingMode.EaseOut => 1 - EaseInCore(1 - time),
            _ => time < .5 ? EaseInCore(time * 2) / 2 : 1 - EaseInCore((1 - time) * 2) / 2
        };
    }
    public sealed class CubicEase : EasingFunctionBase { protected override double EaseInCore(double t) => t * t * t; }
    public sealed class QuadraticEase : EasingFunctionBase { protected override double EaseInCore(double t) => t * t; }
    public sealed class SineEase : EasingFunctionBase { protected override double EaseInCore(double t) => 1 - Math.Cos(t * Math.PI / 2); }

    public sealed class KeySpline(double x1, double y1, double x2, double y2)
    {
        public double Progress(double time)
        {
            double low = 0, high = 1;
            for (var step = 0; step < 24; step++)
            {
                var middle = (low + high) / 2;
                if (Bezier(middle, x1, x2) < time) low = middle; else high = middle;
            }
            return Bezier((low + high) / 2, y1, y2);
        }
        private static double Bezier(double t, double a, double b) =>
            3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
    }

    public readonly record struct KeyTime(TimeSpan TimeSpan, double? Percent = null)
    {
        public static KeyTime FromTimeSpan(TimeSpan time) => new(time);
        public static KeyTime FromPercent(double part) => new(TimeSpan.Zero, part);
        internal TimeSpan Resolve(TimeSpan length) => Percent is { } part ? length * part : TimeSpan;
        public static implicit operator KeyTime(TimeSpan time) => new(time);
    }
    public abstract class KeyFrame<T>(T value, KeyTime time)
    {
        public T Value { get; set; } = value;
        public KeyTime KeyTime { get; set; } = time;
        internal virtual double Shape(double progress) => progress;
    }
    public abstract class DoubleKeyFrame(double value, KeyTime time) : KeyFrame<double>(value, time);
    public sealed class LinearDoubleKeyFrame(double value, KeyTime time) : DoubleKeyFrame(value, time);
    public sealed class DiscreteDoubleKeyFrame(double value, KeyTime time) : DoubleKeyFrame(value, time) { internal override double Shape(double p) => p < 1 ? 0 : 1; }
    public sealed class EasingDoubleKeyFrame(double value, KeyTime time, EasingFunctionBase? easing = null) : DoubleKeyFrame(value, time)
    { internal override double Shape(double p) => easing?.Ease(p) ?? p; }
    public sealed class SplineDoubleKeyFrame(double value, KeyTime time, KeySpline spline) : DoubleKeyFrame(value, time) { internal override double Shape(double p) => spline.Progress(p); }
    public abstract class RectKeyFrame(Rect value, KeyTime time) : KeyFrame<Rect>(value, time);
    public sealed class LinearRectKeyFrame(Rect value, KeyTime time) : RectKeyFrame(value, time);
    public sealed class DiscreteRectKeyFrame(Rect value, KeyTime time) : RectKeyFrame(value, time) { internal override double Shape(double p) => p < 1 ? 0 : 1; }

    public abstract class Freezable
    {
        protected virtual Freezable CreateInstanceCore() => throw new NotSupportedException();
    }

    // What a custom timeline is given to compute its value from.
    public sealed class AnimationClock
    {
        public double? CurrentProgress { get; internal set; }
    }

    public abstract class AnimationTimeline : Freezable
    {
        public TimeSpan? BeginTime { get; set; } = TimeSpan.Zero;
        public Duration Duration { get; set; }
        public bool AutoReverse { get; set; }
        public RepeatBehavior RepeatBehavior { get; set; } = new(1);
        public FillBehavior FillBehavior { get; set; }
        public event EventHandler? Completed;
        public virtual Type TargetPropertyType => typeof(double);
        public abstract object GetCurrentValue(object defaultOriginValue, object defaultDestinationValue, AnimationClock clock);
        internal void RaiseCompleted() => Completed?.Invoke(this, EventArgs.Empty);
        internal virtual TimeSpan Length => Duration.TimeSpan;
    }

    public sealed class DoubleAnimation : AnimationTimeline
    {
        public DoubleAnimation() { }
        public DoubleAnimation(double to, Duration duration) { To = to; Duration = duration; }
        public DoubleAnimation(double from, double to, Duration duration) { From = from; To = to; Duration = duration; }
        public DoubleAnimation(double from, double to, Duration duration, FillBehavior fill) : this(from, to, duration) => FillBehavior = fill;
        public double? From { get; set; }
        public double? To { get; set; }
        public EasingFunctionBase? EasingFunction { get; set; }
        public override object GetCurrentValue(object origin, object destination, AnimationClock clock)
        {
            var progress = clock.CurrentProgress ?? 0;
            var from = From ?? (double)origin;
            var to = To ?? (double)destination;
            return from + (to - from) * (EasingFunction?.Ease(progress) ?? progress);
        }
    }

    public abstract class KeyFrameAnimation<T, TFrame> : AnimationTimeline where TFrame : KeyFrame<T>
    {
        public List<TFrame> KeyFrames { get; } = [];
        internal override TimeSpan Length => Duration.TimeSpan > TimeSpan.Zero ? Duration.TimeSpan :
            KeyFrames.Count == 0 ? TimeSpan.Zero : KeyFrames.Max(frame => frame.KeyTime.TimeSpan);
        protected abstract T Mix(T from, T to, double part);
        public override object GetCurrentValue(object origin, object destination, AnimationClock clock)
        {
            var length = Length;
            var time = length * (clock.CurrentProgress ?? 0);
            var previous = (T)origin;
            var previousTime = TimeSpan.Zero;
            foreach (var frame in KeyFrames.OrderBy(frame => frame.KeyTime.Resolve(length)))
            {
                var end = frame.KeyTime.Resolve(length);
                if (time < end) return Mix(previous, frame.Value, frame.Shape((time - previousTime) / (end - previousTime)))!;
                (previous, previousTime) = (frame.Value, end);
            }
            return previous!;
        }
    }
    public sealed class DoubleAnimationUsingKeyFrames : KeyFrameAnimation<double, DoubleKeyFrame>
    {
        protected override double Mix(double from, double to, double part) => from + (to - from) * part;
    }
    public sealed class RectAnimationUsingKeyFrames : KeyFrameAnimation<Rect, RectKeyFrame>
    {
        public override Type TargetPropertyType => typeof(Rect);
        protected override Rect Mix(Rect from, Rect to, double part) => new(from.X + (to.X - from.X) * part, from.Y + (to.Y - from.Y) * part,
            from.Width + (to.Width - from.Width) * part, from.Height + (to.Height - from.Height) * part);
    }
}

namespace MajdataMac.Compat
{
    using System.Windows.Media.Animation;

    public static class AnimationMembers
    {
        extension(DependencyObject target)
        {
            public void BeginAnimation(DependencyProperty property, AnimationTimeline? timeline) => AnimationEngine.Begin(target, property, timeline);
        }
    }

    // Writes at animation priority, so a local value set meanwhile shows up when the animation is
    // removed or stops, as in WPF. One display-synchronised callback advances everything.
    internal static class AnimationEngine
    {
        private sealed class Running : IObservable<object?>, IDisposable
        {
            internal required AvaloniaObject Target;
            internal required AvaloniaProperty Property;
            internal required AnimationTimeline Timeline;
            internal required object Origin, Destination;
            internal readonly AnimationClock Clock = new();
            internal readonly long Started = Stopwatch.GetTimestamp();
            private IObserver<object?>? observer;
            private object? pending;
            private IDisposable? binding;

            internal void Write()
            {
                var value = Timeline.GetCurrentValue(Origin, Destination, Clock);
                pending = value;
                if (binding == null) binding = Target.Bind(Property, this, BindingPriority.Animation);
                else observer?.OnNext(value);
            }
            public IDisposable Subscribe(IObserver<object?> target) { observer = target; target.OnNext(pending); return this; }
            void IDisposable.Dispose() => observer = null;
            internal void Remove() { binding?.Dispose(); binding = null; }
        }

        private static readonly ConditionalWeakTable<AvaloniaObject, Dictionary<AvaloniaProperty, Running>> applied = new();
        private static readonly List<Running> active = [];
        private static bool scheduled;

        internal static void Begin(AvaloniaObject target, AvaloniaProperty property, AnimationTimeline? timeline)
        {
            var known = applied.GetOrCreateValue(target);
            var origin = target.GetValue(property);
            if (known.Remove(property, out var previous)) { active.Remove(previous); previous.Remove(); }
            if (timeline == null) return;
            var item = new Running { Target = target, Property = property, Timeline = timeline, Origin = origin!, Destination = target.GetValue(property)! };
            known[property] = item;
            active.Add(item);
            Advance(item);
            Schedule();
        }

        private static void Schedule()
        {
            if (scheduled || active.Count == 0) return;
            scheduled = true;
            FrameClock.Request(() =>
            {
                scheduled = false;
                foreach (var item in active.ToArray()) if (active.Contains(item)) Advance(item);
                Schedule();
            });
        }

        private static void Advance(Running item)
        {
            var timeline = item.Timeline;
            var elapsed = Stopwatch.GetElapsedTime(item.Started) - (timeline.BeginTime ?? TimeSpan.Zero);
            if (elapsed < TimeSpan.Zero) return;
            var length = timeline.Length;
            var perRepeat = timeline.AutoReverse ? 2 : 1;
            var passes = length > TimeSpan.Zero ? elapsed / length : double.PositiveInfinity;
            var finished = passes >= timeline.RepeatBehavior.Count * perRepeat;
            var phase = finished ? perRepeat : passes % perRepeat;
            item.Clock.CurrentProgress = phase > 1 ? 2 - phase : phase;
            item.Write();
            if (!finished) return;
            active.Remove(item);
            if (timeline.FillBehavior == FillBehavior.Stop)
            {
                item.Remove();
                applied.GetOrCreateValue(item.Target).Remove(item.Property);
            }
            timeline.RaiseCompleted();
        }
    }
}

namespace MajdataMac
{
    // One tick per display refresh while something asks for it: 120 Hz on ProMotion.
    public static class FrameClock
    {
        public static void Request(Action tick)
        {
            var window = InputTracker.MainTopLevel as Avalonia.Controls.Window;
            // The display link of a hidden or minimised window does not run.
            if (window is { IsVisible: true, WindowState: not WindowState.Minimized }) window.RequestAnimationFrame(_ => tick());
            else Avalonia.Threading.DispatcherTimer.RunOnce(tick, TimeSpan.FromMilliseconds(16), Avalonia.Threading.DispatcherPriority.Render);
        }
    }
}
