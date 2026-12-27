#if MACOS || UNITY_STANDALONE_OSX
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MajdataCore
{
    // What Edit and View share for the entrance animation after a start from the pet. Each process
    // hides, photographs and shows its own window; the requests travel through the session folder:
    //   startup-hidden   exists while View's window is hidden
    //   startup-capture  Edit asks for View's picture, which arrives as startup-picture. Holds the time
    //                    from which View may take it: the window server drops frames meanwhile
    //   startup-show     "start duration": when View's window fades in, on the clock of Now
    // Call the window methods on the main thread.
    public static class MacEntrance
    {
        public const string HiddenFile = "startup-hidden", CaptureFile = "startup-capture", PictureFile = "startup-picture", ShowFile = "startup-show";
        public static readonly string[] Files = { HiddenFile, CaptureFile, PictureFile, ShowFile };

        // Seconds on a clock that all processes and Core Animation share.
        public static double Now => CACurrentMediaTime();

        public static void Hide(IntPtr window)
        {
            SetAlpha(window, 0);
            SendBool(window, Selector("setIgnoresMouseEvents:"), true);
        }

        public static void SetAlpha(IntPtr window, double alpha) => SendDouble(window, Selector("setAlphaValue:"), alpha);

        public static void Show(IntPtr window)
        {
            SetAlpha(window, 1);
            SendBool(window, Selector("setIgnoresMouseEvents:"), false);
        }

        // Hands the changes made so far to the window server.
        public static void Commit() => Send(objc_getClass("CATransaction"), Selector("flush"));

        public static void Request(string folder, string name, string value)
        {
            // The other process may look at any moment, so the file has to appear complete.
            var path = Path.Combine(folder, name);
            File.WriteAllText(path + ".new", value);
            File.Delete(path);
            File.Move(path + ".new", path);
        }

        public static string ShowRequest(double start, double duration) =>
            string.Format(CultureInfo.InvariantCulture, "{0:R} {1:R}", start, duration);

        public static string CaptureRequest(double earliest) => earliest.ToString("R", CultureInfo.InvariantCulture);

        public static bool MayCapture(string request, double now) =>
            !double.TryParse(request, NumberStyles.Float, CultureInfo.InvariantCulture, out var earliest) || now >= earliest;

        // How visible View's window is by now. Anything unreadable shows it.
        public static double Visibility(string request, double now)
        {
            var parts = request.Split(' ');
            return parts.Length == 2 &&
                   double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var start) &&
                   double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var duration) && duration > 0
                ? Math.Max(0, Math.Min(1, (now - start) / duration)) : 1;
        }

        // A picture of a hidden window of this process with title bar, rounded corners and shadow.
        // The window server gives a program its own windows without any permission.
        public static MacWindowPicture Photograph(IntPtr window, double x, double y, double width, double height)
        {
            const uint thisWindow = 8, bestResolution = 8;
            const int minimumLevel = 1, below = -1;
            var number = SendLong(window, Selector("windowNumber"));
            var above = NextAbove(number);
            var area = new Rectangle
            {
                X = x - MacWindowPicture.Margin, Y = y - MacWindowPicture.Margin,
                Width = width + 2 * MacWindowPicture.Margin, Height = height + 2 * MacWindowPicture.Margin
            };
            IntPtr image;
            // The picture has the transparency of the window, so the window is opaque for a moment, but
            // behind the desktop picture.
            SendInteger(window, Selector("setLevel:"), CGWindowLevelForKey(minimumLevel));
            SetAlpha(window, 1);
            Commit();
            try { image = CGWindowListCreateImage(area, thisWindow, (uint)number, bestResolution); }
            finally
            {
                SetAlpha(window, 0);
                SendInteger(window, Selector("setLevel:"), 0);
                if (above != 0) SendOrder(window, Selector("orderWindow:relativeTo:"), below, above);
                Commit();
            }
            if (image == IntPtr.Zero) throw new IOException("The window server returned no picture.");
            try { return new MacWindowPicture(x, y, width, height, image); }
            finally { CFRelease(image); }
        }

        // The normal window directly in front of this one, of whatever program.
        private static long NextAbove(long number)
        {
            const uint onScreenAbove = 2;
            var windows = CGWindowListCopyWindowInfo(onScreenAbove, (uint)number);
            if (windows == IntPtr.Zero) return 0;
            try
            {
                for (var index = SendLong(windows, Selector("count")) - 1; index >= 0; index--)
                {
                    var entry = SendIndex(windows, Selector("objectAtIndex:"), index);
                    if (Entry(entry, "kCGWindowLayer") == 0) return Entry(entry, "kCGWindowNumber");
                }
                return 0;
            }
            finally { CFRelease(windows); }
        }

        private static long Entry(IntPtr window, string key)
        {
            var name = SendText(objc_getClass("NSString"), Selector("stringWithUTF8String:"), key);
            return SendLong(SendObject(window, Selector("objectForKey:"), name), Selector("longLongValue"));
        }

        [StructLayout(LayoutKind.Sequential)] private struct Rectangle { public double X, Y, Width, Height; }

        private const string Runtime = "/usr/lib/libobjc.dylib", Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        [DllImport("/System/Library/Frameworks/QuartzCore.framework/QuartzCore")] private static extern double CACurrentMediaTime();
        [DllImport(Graphics)] private static extern IntPtr CGWindowListCreateImage(Rectangle area, uint option, uint window, uint quality);
        [DllImport(Graphics)] private static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint window);
        [DllImport(Graphics)] private static extern int CGWindowLevelForKey(int key);
        [DllImport(Foundation)] private static extern void CFRelease(IntPtr value);
        [DllImport(Runtime)] private static extern IntPtr objc_getClass(string name);
        [DllImport(Runtime, EntryPoint = "sel_registerName")] private static extern IntPtr Selector(string name);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr target, IntPtr selector);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr SendObject(IntPtr target, IntPtr selector, IntPtr value);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr SendIndex(IntPtr target, IntPtr selector, long value);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr SendText(IntPtr target, IntPtr selector, string value);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern long SendLong(IntPtr target, IntPtr selector);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendInteger(IntPtr target, IntPtr selector, long value);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendDouble(IntPtr target, IntPtr selector, double value);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendOrder(IntPtr target, IntPtr selector, long place, long other);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendBool(IntPtr target, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);
    }

    // Premultiplied BGRA rows of a window and the Margin around it. The frame is in points from the
    // top left corner of the primary display.
    public sealed class MacWindowPicture
    {
        // Wider than the shadow of an active window.
        public const double Margin = 100;

        public readonly double X, Y, Width, Height;
        public readonly int PixelWidth, PixelHeight, Stride;
        public readonly byte[] ColorProfile, Pixels;

        internal MacWindowPicture(double x, double y, double width, double height, IntPtr image)
        {
            const uint premultipliedFirstLittleEndian = 0x2002, alphaAndOrder = 0x701F;
            (X, Y, Width, Height) = (x, y, width, height);
            if ((long)CGImageGetBitsPerPixel(image) != 32 || (CGImageGetBitmapInfo(image) & alphaAndOrder) != premultipliedFirstLittleEndian)
                throw new NotSupportedException("The window server uses an unknown pixel format.");
            PixelWidth = (int)CGImageGetWidth(image);
            PixelHeight = (int)CGImageGetHeight(image);
            Stride = (int)CGImageGetBytesPerRow(image);
            Pixels = Take(CGDataProviderCopyData(CGImageGetDataProvider(image)));
            ColorProfile = Take(CGColorSpaceCopyICCData(CGImageGetColorSpace(image)));
            Check();
        }

        private MacWindowPicture(BinaryReader reader)
        {
            (X, Y, Width, Height) = (reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble());
            (PixelWidth, PixelHeight, Stride) = (reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            ColorProfile = reader.ReadBytes(reader.ReadInt32());
            Pixels = reader.ReadBytes(reader.ReadInt32());
            Check();
        }

        private void Check()
        {
            if (Width <= 0 || Height <= 0 || PixelWidth <= 0 || PixelHeight <= 0 || Stride < PixelWidth * 4 || Pixels.Length < (long)Stride * PixelHeight)
                throw new InvalidDataException("The picture of the window is incomplete.");
        }

        public void Write(string path)
        {
            using (var writer = new BinaryWriter(File.Create(path + ".new")))
            {
                foreach (var value in new[] { X, Y, Width, Height }) writer.Write(value);
                foreach (var value in new[] { PixelWidth, PixelHeight, Stride }) writer.Write(value);
                writer.Write(ColorProfile.Length);
                writer.Write(ColorProfile);
                writer.Write(Pixels.Length);
                writer.Write(Pixels);
            }
            File.Move(path + ".new", path);
        }

        public static MacWindowPicture Read(string path)
        {
            using (var reader = new BinaryReader(File.OpenRead(path))) return new MacWindowPicture(reader);
        }

        private static byte[] Take(IntPtr data)
        {
            if (data == IntPtr.Zero) return Array.Empty<byte>();
            var bytes = new byte[(int)CFDataGetLength(data)];
            Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, bytes.Length);
            CFRelease(data);
            return bytes;
        }

        private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        [DllImport(Graphics)] private static extern IntPtr CGImageGetWidth(IntPtr image);
        [DllImport(Graphics)] private static extern IntPtr CGImageGetHeight(IntPtr image);
        [DllImport(Graphics)] private static extern IntPtr CGImageGetBytesPerRow(IntPtr image);
        [DllImport(Graphics)] private static extern IntPtr CGImageGetBitsPerPixel(IntPtr image);
        [DllImport(Graphics)] private static extern uint CGImageGetBitmapInfo(IntPtr image);
        [DllImport(Graphics)] private static extern IntPtr CGImageGetDataProvider(IntPtr image);
        [DllImport(Graphics)] private static extern IntPtr CGImageGetColorSpace(IntPtr image);
        [DllImport(Graphics)] private static extern IntPtr CGDataProviderCopyData(IntPtr provider);
        [DllImport(Graphics)] private static extern IntPtr CGColorSpaceCopyICCData(IntPtr space);
        [DllImport(Foundation)] private static extern IntPtr CFDataGetLength(IntPtr data);
        [DllImport(Foundation)] private static extern IntPtr CFDataGetBytePtr(IntPtr data);
        [DllImport(Foundation)] private static extern void CFRelease(IntPtr value);
    }
}
#endif
