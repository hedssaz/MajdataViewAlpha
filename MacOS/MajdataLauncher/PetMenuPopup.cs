using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace MajdataMac;

// Shows a context menu as an NSMenu. It takes keys and closes on a click elsewhere although this
// program is never active, which an Avalonia popup cannot do.
internal static unsafe class PetMenuPopup
{
    private const string Runtime = "/usr/lib/libobjc.dylib";
    [DllImport(Runtime)] private static extern IntPtr objc_allocateClassPair(IntPtr parent, string name, nint extra);
    [DllImport(Runtime)] private static extern void objc_registerClassPair(IntPtr type);
    [DllImport(Runtime)] private static extern IntPtr sel_registerName(string name);
    [DllImport(Runtime)] private static extern byte class_addMethod(IntPtr type, IntPtr selector, delegate* unmanaged<IntPtr, IntPtr, IntPtr, void> method, string types);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern byte PopUp(IntPtr menu, IntPtr selector, IntPtr item, PetWindow.NativePoint location, IntPtr view);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern IntPtr AddItem(IntPtr menu, IntPtr selector, IntPtr title, IntPtr action, IntPtr key);

    private static IntPtr target;
    private static nint chosen;
    private static bool open;

    internal static void Show(ItemsControl menu)
    {
        if (open) return;
        open = true;
        // The menu runs its own event loop, which must not start inside a pointer event.
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var entries = menu.Items.OfType<Avalonia.Controls.Control>().ToArray();
                chosen = -1;
                Run(entries);
                if (chosen >= 0) entries[chosen].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            finally { open = false; }
        });
    }

    private static void Run(Avalonia.Controls.Control[] entries)
    {
        using var pool = new Cocoa.Pool();
        if (target == IntPtr.Zero)
        {
            var type = objc_allocateClassPair(Cocoa.Class("NSObject"), "MajdataPetMenuTarget", 0);
            class_addMethod(type, sel_registerName("pick:"), &Pick, "v@:@");
            objc_registerClassPair(type);
            target = Cocoa.Send(Cocoa.Send(type, "alloc"), "init");
        }
        var menu = Cocoa.Send(Cocoa.Send(Cocoa.Send(Cocoa.Class("NSMenu"), "alloc"), "init"), "autorelease");
        Cocoa.Send(menu, "setAutoenablesItems:", false);
        for (var index = 0; index < entries.Length; index++)
        {
            if (entries[index] is not MenuItem entry)
            {
                Cocoa.Send(menu, "addItem:", Cocoa.Send(Cocoa.Class("NSMenuItem"), "separatorItem"));
                continue;
            }
            var item = AddItem(menu, sel_registerName("addItemWithTitle:action:keyEquivalent:"), Cocoa.Text(entry.Header?.ToString() ?? ""),
                sel_registerName("pick:"), Cocoa.Text(""));
            Cocoa.Send(item, "setTarget:", target);
            Cocoa.SendIndex(item, "setTag:", index);
            Cocoa.Send(item, "setEnabled:", entry.IsEnabled);
        }
        // Upwards when there is no room below: AppKit would shorten the menu and make it scroll.
        var at = PetWindow.Mouse;
        var height = PetWindow.Pair(menu, "size").Y;
        if (at.Y + height > PetWindow.VisibleBottom(at)) at = at.WithY(at.Y - height);
        PopUp(menu, sel_registerName("popUpMenuPositioningItem:atLocation:inView:"), IntPtr.Zero,
            new(at.X, System.Windows.SystemParameters.PrimaryScreenHeight - at.Y), IntPtr.Zero);
    }

    [UnmanagedCallersOnly]
    private static void Pick(IntPtr self, IntPtr command, IntPtr sender) => chosen = Cocoa.SendInteger(sender, "tag");
}
