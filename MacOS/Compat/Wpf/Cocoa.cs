using System.Runtime.InteropServices;
using System.Text;

namespace MajdataMac;

// The few AppKit calls that have no Avalonia equivalent. Call them on the UI thread.
internal static class Cocoa
{
    private const string Runtime = "/usr/lib/libobjc.dylib";
    [DllImport(Runtime)] private static extern IntPtr objc_getClass(string name);
    [DllImport(Runtime)] private static extern IntPtr sel_registerName(string name);
    [DllImport(Runtime)] private static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(Runtime)] private static extern void objc_autoreleasePoolPop(IntPtr pool);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr target, IntPtr selector, IntPtr value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr target, IntPtr selector, IntPtr value, IntPtr second);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr target, IntPtr selector, byte[] value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern NativeRect MsgRect(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern nint MsgInteger(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr MsgIndex(IntPtr target, IntPtr selector, nint index);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void MsgBool(IntPtr target, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void MsgFrame(IntPtr target, IntPtr selector, double x, double y, double width, double height);
    [DllImport("/System/Library/Frameworks/AppKit.framework/AppKit")] private static extern void NSBeep();

    [StructLayout(LayoutKind.Sequential)] internal readonly struct NativeRect
    {
        public readonly double X, Y, Width, Height;
    }

    internal readonly struct Pool : IDisposable
    {
        private readonly IntPtr handle;
        public Pool() => handle = objc_autoreleasePoolPush();
        public void Dispose() => objc_autoreleasePoolPop(handle);
    }

    [StructLayout(LayoutKind.Sequential)] private unsafe struct BlockDescriptor { public nuint Reserved, Size; }
    [StructLayout(LayoutKind.Sequential)] private unsafe struct Block
    {
        public IntPtr Isa;
        public int Flags, Reserved;
        public delegate* unmanaged<IntPtr, IntPtr, void> Invoke;
        public BlockDescriptor* Descriptor;
    }

    // An Objective-C block with one argument and no captured variables, laid out as the compiler
    // would. It lives as long as the process.
    internal static unsafe IntPtr GlobalBlock(delegate* unmanaged<IntPtr, IntPtr, void> invoke)
    {
        const int global = 1 << 28;
        var descriptor = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
        descriptor->Size = (nuint)sizeof(Block);
        var block = (Block*)NativeMemory.AllocZeroed((nuint)sizeof(Block));
        block->Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock");
        block->Flags = global;
        block->Invoke = invoke;
        block->Descriptor = descriptor;
        return (IntPtr)block;
    }

    internal static IntPtr Class(string name) => objc_getClass(name);
    internal static IntPtr Selector(string name) => sel_registerName(name);
    internal static IntPtr Send(IntPtr target, string selector) => Msg(target, sel_registerName(selector));
    internal static IntPtr Send(IntPtr target, string selector, IntPtr value) => Msg(target, sel_registerName(selector), value);
    internal static IntPtr Send(IntPtr target, string selector, IntPtr value, IntPtr second) => Msg(target, sel_registerName(selector), value, second);
    // arm64 returns this structure in registers; x86_64 would need objc_msgSend_stret.
    internal static NativeRect SendRect(IntPtr target, string selector) => MsgRect(target, sel_registerName(selector));
    internal static void SetFrame(IntPtr view, double x, double y, double width, double height) => MsgFrame(view, sel_registerName("setFrame:"), x, y, width, height);
    internal static nint SendInteger(IntPtr target, string selector) => MsgInteger(target, sel_registerName(selector));
    internal static IntPtr SendIndex(IntPtr target, string selector, nint value) => MsgIndex(target, sel_registerName(selector), value);
    internal static void Send(IntPtr target, string selector, bool value) => MsgBool(target, sel_registerName(selector), value);
    internal static IntPtr Text(string value) => Msg(Class("NSString"), sel_registerName("stringWithUTF8String:"), Encoding.UTF8.GetBytes(value + "\0"));
    internal static string? Read(IntPtr text) => text == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(Send(text, "UTF8String"));
    internal static IntPtr Array(IEnumerable<IntPtr> items)
    {
        var array = Send(Class("NSMutableArray"), "array");
        foreach (var item in items) Send(array, "addObject:", item);
        return array;
    }
    internal static void Beep() => NSBeep();
}
