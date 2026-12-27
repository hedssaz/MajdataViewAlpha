using System.Runtime.CompilerServices;
using Avalonia.LogicalTree;

namespace MajdataMac.Compat;

// WPF gives the focus back to the element that had it before a menu opened. Avalonia leaves it on the
// menu item, or on the list that was clicked, and typing goes nowhere.
internal static class FocusReturn
{
    private static readonly ConditionalWeakTable<InputElement, WeakReference<InputElement>> origins = new();

    [ModuleInitializer]
    internal static void Attach()
    {
        // Without this an opened context menu gets no key, not even Escape, until the pointer is over an entry.
        InputElement.FocusableProperty.OverrideDefaultValue<Avalonia.Controls.ContextMenu>(true);
        InputElement.GotFocusEvent.AddClassHandler<MenuBase>(Entered, handledEventsToo: true);
        InputElement.GotFocusEvent.AddClassHandler<ComboBox>((list, e) =>
        {
            // Reached with the keyboard, the list itself is where the user is.
            if (ReferenceEquals(e.Source, list) && e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional) origins.Remove(list);
            else Entered(list, e);
        }, handledEventsToo: true);
        MenuBase.ClosedEvent.AddClassHandler<MenuBase>((menu, e) => { if (ReferenceEquals(e.Source, menu)) Leave(menu); });
        ComboBox.IsDropDownOpenProperty.Changed.AddClassHandler<ComboBox>((list, e) => { if (e.NewValue is false) Leave(list); });
        // Avalonia closes the list of a main menu entry on Escape, but stays in the menu bar.
        InputElement.KeyDownEvent.AddClassHandler<Menu>((menu, e) =>
        {
            if (e.Key != Key.Escape || (e.Source as ILogical)?.FindLogicalAncestorOfType<MenuItem>(true)?.Parent is not MenuItem { Parent: Menu }) return;
            menu.Close();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private static void Entered(InputElement owner, FocusChangedEventArgs e)
    {
        if (e.OldFocusedElement is not InputElement old || Contains(owner, old)) return;
        // From one menu or list straight into the next.
        foreach (var other in old.GetSelfAndLogicalAncestors().OfType<InputElement>())
            if (other is MenuBase or ComboBox && origins.TryGetValue(other, out var before) && before.TryGetTarget(out var element)) { old = element; break; }
        origins.AddOrUpdate(owner, new(old));
    }

    private static void Leave(InputElement owner)
    {
        var known = origins.TryGetValue(owner, out var reference) && reference.TryGetTarget(out var found) ? found : null;
        origins.Remove(owner);
        // A command may already have moved the focus to what it opened.
        if (InputTracker.FocusManager?.GetFocusedElement() is ILogical current && !Contains(owner, current)) return;
        if (known is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && Host(known) is { } host && host == Host(owner) && known.Focus()) return;
        if (owner is ComboBox) owner.Focus();
    }

    private static bool Contains(InputElement owner, ILogical element) => element.GetSelfAndLogicalAncestors().Contains(owner);

    // Keyboard focus is one for the whole program, so the last element can belong to another window.
    private static TopLevel? Host(Visual element)
    {
        var top = TopLevel.GetTopLevel(element);
        while (top is PopupRoot popup) top = popup.ParentTopLevel;
        return top;
    }
}
