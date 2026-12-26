using System.Runtime.CompilerServices;

namespace MajdataMac.Compat;

// Avalonia reads a clip when the element is redrawn and does not notice that the geometry itself
// changed, which is how WPF code animates one.
internal static class ClipUpdates
{
    private static readonly ConditionalWeakTable<Visual, EventHandler> handlers = new();

#pragma warning disable CA2255 // The application and the tests have separate entry points.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Install() => Visual.ClipProperty.Changed.AddClassHandler<Visual>((element, e) =>
    {
        var redraw = handlers.GetValue(element, target => (_, _) => target.InvalidateVisual());
        if (e.OldValue is Geometry before) before.Changed -= redraw;
        if (e.NewValue is Geometry after) after.Changed += redraw;
    });
}
