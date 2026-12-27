#if UNITY_STANDALONE_OSX || MACOS
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

namespace MajdataCore
{
    // Connects a View without a window of its own to the preview in its Edit's window.
    //
    // Pictures are IOSurfaces. View sends each one to Edit once, as a Mach port, through a service named
    // after the session. Everything else is a page of memory that both map from the session folder:
    // which picture is newest, the size Edit wants, and the pointer events for View. Edit sends an
    // empty message before every display refresh, and View starts one picture for each.
    public sealed class PreviewLink : IDisposable
    {
        // Edit may hold the pictures of its last three frames. One more is the newest, and two are being drawn.
        public const int Slots = 6;
        public const string Marker = "preview-embedded";
        public enum Message { Hello = 1, Surface = 2, Tick = 3 }
        public enum Pointer { Move, Down, Up, Wheel }

        public struct Frame { public long Number, Surface; public int Slot, Width, Height; public long Started, Finished; }
        public struct Input { public Pointer Kind; public int Button; public float X, Y; public long Modifiers; }
        public struct Received { public Message Kind; public uint Port; public int Slot, Width, Height; public long Surface; public int Sender; }

        private const int Length = 16384, SlotBase = 256, SlotSize = 64, InputBase = 1024, InputSize = 32, Inputs = 128;
        private const int NewestAt = 0, WantedAt = 8, InputHeadAt = 16, InputTailAt = 24, DroppedAt = 32;
        private readonly MemoryMappedFile file;
        private readonly MemoryMappedViewAccessor view;
        private readonly IntPtr memory;
        private readonly string service;

        public PreviewLink(AlphaSession session)
        {
            service = "majdata.preview." + session.Id;
            var stream = new FileStream(Path.Combine(session.DirectoryPath, "view-preview"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < Length) stream.SetLength(Length);
            file = MemoryMappedFile.CreateFromFile(stream, null, Length, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, false);
            view = file.CreateViewAccessor(0, Length);
            memory = view.SafeMemoryMappedViewHandle.DangerousGetHandle();
        }

        public static bool IsEmbedded(AlphaSession session) =>
            session != null && !session.IsBackgroundWorker && File.Exists(Path.Combine(session.DirectoryPath, Marker));

        public void Dispose() { view.Dispose(); file.Dispose(); }

        private long this[int offset]
        {
            get { var value = Marshal.ReadInt64(memory, offset); Thread.MemoryBarrier(); return value; }
            set { Thread.MemoryBarrier(); Marshal.WriteInt64(memory, offset, value); Thread.MemoryBarrier(); }
        }

        // The number of the newest finished picture, and where it is.
        public long Newest => this[NewestAt];
        public void Reset() => this[NewestAt] = 0;
        public long Dropped { get => this[DroppedAt]; set => this[DroppedAt] = value; }

        public (int Width, int Height) Wanted
        {
            get { var value = this[WantedAt]; return ((int)(value >> 32), (int)value); }
            set => this[WantedAt] = (long)value.Width << 32 | (uint)value.Height;
        }

        private static int SlotAt(int slot) => SlotBase + slot * SlotSize;

        // View: takes the picture out of circulation before looking whether Edit still uses it. Edit does the
        // opposite: it marks the picture as used, and then looks whether it is still the same one.
        public void Withdraw(int slot) => this[SlotAt(slot)] = 0;

        public void Publish(in Frame frame)
        {
            var at = SlotAt(frame.Slot);
            this[at + 8] = frame.Surface;
            this[at + 16] = (long)frame.Width << 32 | (uint)frame.Height;
            this[at + 24] = frame.Started;
            this[at + 32] = frame.Finished;
            this[at] = frame.Number;
            this[NewestAt] = frame.Number << 8 | (uint)frame.Slot;
        }

        public bool TryRead(long newest, out Frame frame)
        {
            var slot = (int)(newest & 0xFF);
            var at = SlotAt(slot);
            var size = this[at + 16];
            frame = new Frame { Number = newest >> 8, Slot = slot, Surface = this[at + 8], Width = (int)(size >> 32), Height = (int)size,
                Started = this[at + 24], Finished = this[at + 32] };
            return newest != 0 && IsCurrent(frame);
        }

        public bool IsCurrent(in Frame frame) => this[SlotAt(frame.Slot)] == frame.Number;

        public void Send(in Input input)
        {
            var head = this[InputHeadAt];
            if (head - this[InputTailAt] >= Inputs) return;
            var at = InputBase + (int)(head % Inputs) * InputSize;
            this[at] = (long)input.Kind << 32 | (uint)input.Button;
            this[at + 8] = BitConverter.DoubleToInt64Bits(input.X);
            this[at + 16] = BitConverter.DoubleToInt64Bits(input.Y);
            this[at + 24] = input.Modifiers;
            this[InputHeadAt] = head + 1;
        }

        public bool TryReceive(out Input input)
        {
            input = default;
            var tail = this[InputTailAt];
            if (tail >= this[InputHeadAt]) return false;
            var at = InputBase + (int)(tail % Inputs) * InputSize;
            var kind = this[at];
            input = new Input { Kind = (Pointer)(kind >> 32), Button = (int)kind, X = (float)BitConverter.Int64BitsToDouble(this[at + 8]),
                Y = (float)BitConverter.Int64BitsToDouble(this[at + 16]), Modifiers = this[at + 24] };
            this[InputTailAt] = tail + 1;
            return true;
        }

        // Nanoseconds on a clock that both programs share.
        public static long Now => (long)clock_gettime_nsec_np(8);

        #region Mach messages

        private const int HeaderSize = 24, MessageSize = 64, TrailerSize = 52;
        private const int SendMessage = 1, ReceiveMessage = 2, SendTimeout = 0x10, ReceiveTimeout = 0x100, AuditTrailer = 3 << 24;
        private const int MoveSend = 17, CopySend = 19, MakeSend = 20;

        public static uint NewPort()
        {
            const uint receive = 1;
            Check(mach_port_allocate(task_self_trap(), receive, out var port), "mach_port_allocate");
            return port;
        }

        // Edit: the port that its View will find.
        public uint Listen()
        {
            Check(bootstrap_check_in(Bootstrap, service, out var port), "bootstrap_check_in");
            return port;
        }

        // View: zero while Edit is not listening.
        public uint FindEditor() => bootstrap_look_up(Bootstrap, service, out var port) == 0 ? port : 0;

        private static uint Bootstrap
        {
            get { Check(task_get_special_port(task_self_trap(), 4, out var port), "task_get_special_port"); return port; }
        }

        public static bool SendHello(uint editor, uint ticks) => Send(editor, Message.Hello, ticks, MakeSend, default);

        // The port names the surface and is given away.
        public static bool SendSurface(uint editor, uint port, in Frame frame) => Send(editor, Message.Surface, port, MoveSend, frame);

        private static bool Send(uint target, Message kind, uint port, int disposition, in Frame frame)
        {
            var message = Marshal.AllocHGlobal(MessageSize);
            try
            {
                Header(message, unchecked((int)0x80000000) | CopySend, MessageSize, target, 0, kind);
                Marshal.WriteInt32(message, HeaderSize, 1);
                Marshal.WriteInt32(message, HeaderSize + 4, (int)port);
                Marshal.WriteInt32(message, HeaderSize + 8, 0);
                Marshal.WriteInt32(message, HeaderSize + 12, disposition << 16);
                Marshal.WriteInt64(message, 40, frame.Surface);
                Marshal.WriteInt32(message, 48, frame.Slot);
                Marshal.WriteInt32(message, 52, frame.Width);
                Marshal.WriteInt32(message, 56, frame.Height);
                Marshal.WriteInt32(message, 60, 0);
                return mach_msg(message, SendMessage | SendTimeout, MessageSize, 0, 0, 100, 0) == 0;
            }
            finally { Marshal.FreeHGlobal(message); }
        }

        // False once View is gone. A View that is behind has enough of them waiting.
        public static bool SendTick(uint view)
        {
            const int timedOut = 0x10000004;
            var message = Marshal.AllocHGlobal(HeaderSize);
            try
            {
                Header(message, CopySend, HeaderSize, view, 0, Message.Tick);
                return mach_msg(message, SendMessage | SendTimeout, HeaderSize, 0, 0, 0, 0) is 0 or timedOut;
            }
            finally { Marshal.FreeHGlobal(message); }
        }

        // Negative waits for ever. The sender comes from the kernel, so another program cannot pretend to be View.
        public static bool TryReceive(uint port, int milliseconds, out Received received)
        {
            const int size = MessageSize + TrailerSize;
            var message = Marshal.AllocHGlobal(size);
            received = default;
            try
            {
                if (mach_msg(message, ReceiveMessage | AuditTrailer | (milliseconds < 0 ? 0 : ReceiveTimeout), 0, size, port,
                        (uint)Math.Max(0, milliseconds), 0) != 0) return false;
                var length = Marshal.ReadInt32(message, 4);
                received.Kind = (Message)Marshal.ReadInt32(message, 20);
                received.Sender = Marshal.ReadInt32(message, length + 40);
                if (Marshal.ReadInt32(message) >= 0) return true;
                received.Port = (uint)Marshal.ReadInt32(message, HeaderSize + 4);
                received.Surface = Marshal.ReadInt64(message, 40);
                received.Slot = Marshal.ReadInt32(message, 48);
                received.Width = Marshal.ReadInt32(message, 52);
                received.Height = Marshal.ReadInt32(message, 56);
                return true;
            }
            finally { Marshal.FreeHGlobal(message); }
        }

        public static void Release(uint port) => mach_port_deallocate(task_self_trap(), port);

        private static void Header(IntPtr message, int bits, int size, uint remote, uint local, Message kind)
        {
            Marshal.WriteInt32(message, 0, bits);
            Marshal.WriteInt32(message, 4, size);
            Marshal.WriteInt32(message, 8, (int)remote);
            Marshal.WriteInt32(message, 12, (int)local);
            Marshal.WriteInt32(message, 16, 0);
            Marshal.WriteInt32(message, 20, (int)kind);
        }

        private static void Check(int result, string call)
        {
            if (result != 0) throw new IOException($"{call} failed: 0x{result:X}");
        }

        #endregion

        #region Surfaces

        public static bool InUse(IntPtr surface) => IOSurfaceIsInUse(surface) != 0;
        // The kernel takes these back when the program that called them ends.
        public static void Hold(IntPtr surface) => IOSurfaceIncrementUseCount(surface);
        public static void LetGo(IntPtr surface) => IOSurfaceDecrementUseCount(surface);
        public static uint PortOf(IntPtr surface) => IOSurfaceCreateMachPort(surface);
        public static IntPtr SurfaceOf(uint port) => IOSurfaceLookupFromMachPort(port);

        private const string Kernel = "/usr/lib/libSystem.B.dylib", Surfaces = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
        [DllImport(Kernel)] private static extern ulong clock_gettime_nsec_np(int clock);
        [DllImport(Kernel)] private static extern uint task_self_trap();
        [DllImport(Kernel)] private static extern int task_get_special_port(uint task, int which, out uint port);
        [DllImport(Kernel)] private static extern int mach_port_allocate(uint task, uint right, out uint port);
        [DllImport(Kernel)] private static extern int mach_port_deallocate(uint task, uint port);
        [DllImport(Kernel)] private static extern int bootstrap_check_in(uint bootstrap, string name, out uint port);
        [DllImport(Kernel)] private static extern int bootstrap_look_up(uint bootstrap, string name, out uint port);
        [DllImport(Kernel)] private static extern int mach_msg(IntPtr message, int options, uint sendSize, uint receiveSize, uint receivePort, uint timeout, uint notify);
        [DllImport(Surfaces)] private static extern uint IOSurfaceCreateMachPort(IntPtr surface);
        [DllImport(Surfaces)] private static extern IntPtr IOSurfaceLookupFromMachPort(uint port);
        [DllImport(Surfaces)] private static extern byte IOSurfaceIsInUse(IntPtr surface);
        [DllImport(Surfaces)] private static extern void IOSurfaceIncrementUseCount(IntPtr surface);
        [DllImport(Surfaces)] private static extern void IOSurfaceDecrementUseCount(IntPtr surface);

        #endregion
    }
}
#endif
