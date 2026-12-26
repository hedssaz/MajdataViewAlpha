using System.Reflection;
using System.Windows;

namespace System.Windows
{
    [Flags] public enum FrameworkPropertyMetadataOptions
    {
        None = 0, AffectsMeasure = 1, AffectsArrange = 2, AffectsParentMeasure = 4, AffectsParentArrange = 8, AffectsRender = 16, Inherits = 32
    }
    public delegate void PropertyChangedCallback(DependencyObject target, DependencyPropertyChangedEventArgs e);
    public class PropertyMetadata(object? defaultValue = null, PropertyChangedCallback? changed = null)
    {
        public object? DefaultValue => defaultValue;
        public PropertyChangedCallback? PropertyChangedCallback => changed;
    }
    public class FrameworkPropertyMetadata(object? defaultValue = null, FrameworkPropertyMetadataOptions options = FrameworkPropertyMetadataOptions.None,
        PropertyChangedCallback? changed = null) : PropertyMetadata(defaultValue, changed)
    {
        public FrameworkPropertyMetadataOptions Options => options;
    }
}

namespace MajdataMac.Compat
{
    public static class PropertyMembers
    {
        extension(DependencyProperty)
        {
            public static DependencyProperty Register(string name, Type type, Type owner, PropertyMetadata? metadata = null) =>
                Create(nameof(CreateStyled), name, type, owner, metadata);
            public static DependencyProperty RegisterAttached(string name, Type type, Type owner, PropertyMetadata? metadata = null) =>
                Create(nameof(CreateAttached), name, type, owner, metadata);
        }

        private static DependencyProperty Create(string factory, string name, Type type, Type owner, PropertyMetadata? metadata)
        {
            var value = metadata?.DefaultValue ?? (type.IsValueType ? Activator.CreateInstance(type) : null);
            var options = (metadata as FrameworkPropertyMetadata)?.Options ?? FrameworkPropertyMetadataOptions.None;
            var property = (DependencyProperty)typeof(PropertyMembers).GetMethod(factory, BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(type).Invoke(null, [name, owner, value, options.HasFlag(FrameworkPropertyMetadataOptions.Inherits)])!;
            if (options == FrameworkPropertyMetadataOptions.None && metadata?.PropertyChangedCallback == null) return property;
            property.Changed.AddClassHandler<DependencyObject>((target, e) =>
            {
                metadata!.PropertyChangedCallback?.Invoke(target, new(e.Property, e.OldValue, e.NewValue));
                if (target is not Layoutable element) return;
                var parent = Avalonia.VisualTree.VisualExtensions.GetVisualParent(element) as Layoutable;
                if (options.HasFlag(FrameworkPropertyMetadataOptions.AffectsMeasure)) element.InvalidateMeasure();
                if (options.HasFlag(FrameworkPropertyMetadataOptions.AffectsArrange)) element.InvalidateArrange();
                if (options.HasFlag(FrameworkPropertyMetadataOptions.AffectsRender)) element.InvalidateVisual();
                if (options.HasFlag(FrameworkPropertyMetadataOptions.AffectsParentMeasure)) parent?.InvalidateMeasure();
                if (options.HasFlag(FrameworkPropertyMetadataOptions.AffectsParentArrange)) parent?.InvalidateArrange();
            });
            return property;
        }

        private static DependencyProperty CreateStyled<T>(string name, Type owner, object? value, bool inherits)
        {
            var register = typeof(DependencyProperty).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(method => method.Name == nameof(AvaloniaProperty.Register) && method.GetParameters().Length == 7);
            return (DependencyProperty)register.MakeGenericMethod(owner, typeof(T))
                .Invoke(null, [name, (T?)value, inherits, BindingMode.OneWay, null, null, false])!;
        }

        private static DependencyProperty CreateAttached<T>(string name, Type owner, object? value, bool inherits) =>
#pragma warning disable AVP1001 // Runs from the static initialisers of the declaring types.
            AvaloniaProperty.RegisterAttached<DependencyObject, T?>(name, owner, (T?)value, inherits);
#pragma warning restore AVP1001
    }
}
