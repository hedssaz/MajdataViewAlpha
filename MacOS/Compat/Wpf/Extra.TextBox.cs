using System.Runtime.CompilerServices;

namespace MajdataMac.Compat;

// WPF raises TextChanged inside the assignment, and callers rely on it: they set a "loading" flag
// around it. Avalonia posts the event to the dispatcher. WPF's Text is also never null.
internal static class TextBoxEvents
{
    private sealed class ImmediateArgs() : TextChangedEventArgs(TextBox.TextChangedEvent);
    [ThreadStatic] private static bool normalising;

#pragma warning disable CA2255 // The application and the tests have separate entry points.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Install()
    {
        TextBox.TextChangingEvent.AddClassHandler<TextBox>((box, _) => { if (!normalising) box.RaiseEvent(new ImmediateArgs()); });
        // Drops the posted duplicate before any handler sees it.
        TextBox.TextChangedEvent.AddClassHandler<TextBox>((_, e) => { if (e is not ImmediateArgs) e.Handled = true; });
        TextBox.TextProperty.Changed.AddClassHandler<TextBox>((box, _) => FillNull(box));
        StyledElement.ParentProperty.Changed.AddClassHandler<TextBox>((box, _) => FillNull(box));
    }

    private static void FillNull(TextBox box)
    {
        if (box.Text != null) return;
        normalising = true;
        try { box.SetCurrentValue(TextBox.TextProperty, ""); }
        finally { normalising = false; }
    }
}
