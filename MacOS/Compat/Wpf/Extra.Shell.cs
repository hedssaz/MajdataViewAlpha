using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace MajdataMac.Compat
{
    public static class ShellMembers
    {
        extension(FrameworkElement element)
        {
            // Setting a value ends a resource reference in WPF. In Avalonia the reference stays
            // and writes its own value again the next time the element is attached.
            public void DropReference(DependencyProperty property) =>
                element.Bind(property, new Binding { Source = element.GetValue(property) }).Dispose();
        }
    }

    // Avalonia sometimes draws a new window before AppKit can show the picture
    // (RenderTargetNotReadyException) and does not try again until something in it changes, which
    // leaves a dialog or a detached page empty.
    internal static class FirstFrame
    {
        [ModuleInitializer]
        internal static void Attach() => Visual.IsVisibleProperty.Changed.AddClassHandler<WindowBase>((window, _) =>
        {
            foreach (var delay in new[] { 60, 200, 600 })
                DispatcherTimer.RunOnce(() => Redraw(window), TimeSpan.FromMilliseconds(delay));
        });

        private static void Redraw(WindowBase window)
        {
            if (!window.IsVisible) return;
            PresentAtOnce(window);
            foreach (var visual in window.GetVisualDescendants()) visual.InvalidateVisual();
        }

        // Avalonia draws on the display link and skips a refresh when no Metal drawable is free at
        // that moment. A layer that also waits for the display keeps its drawables one refresh
        // longer, which cost a fifth of all frames while View was running. The window server
        // composites the window, so this cannot tear.
        private static void PresentAtOnce(WindowBase window)
        {
            if (window.TryGetPlatformHandle() is not Avalonia.Platform.IMacOSTopLevelPlatformHandle handle) return;
            var layer = Cocoa.Send(handle.NSView, "layer");
            var metal = Cocoa.Class("CAMetalLayer");
            if (layer != IntPtr.Zero && metal != IntPtr.Zero && (Cocoa.Send(layer, "isKindOfClass:", metal) & 1) != 0)
                Cocoa.Send(layer, "setDisplaySyncEnabled:", false);
        }
    }
}
