using System.Runtime.InteropServices;

namespace System.Media
{
    public sealed class SystemSound { public void Play() => MajdataMac.Cocoa.Beep(); }
    public static class SystemSounds { public static SystemSound Beep { get; } = new(); }
}

namespace System.Windows
{
    // Screen coordinates are points from the top left of the primary display, as in Avalonia on macOS.
    public static class SystemParameters
    {
        public const double MinimumHorizontalDragDistance = 4;
        public const double MinimumVerticalDragDistance = 4;
        public const double VerticalScrollBarWidth = 17;
        public const double HorizontalScrollBarHeight = 17;
        public static double PrimaryScreenWidth => Screen("frame").Width;
        public static double PrimaryScreenHeight => Screen("frame").Height;
        public static Rect WorkArea => Screen("visibleFrame");

        private static Rect Screen(string area)
        {
            using var pool = new MajdataMac.Cocoa.Pool();
            var screen = MajdataMac.Cocoa.SendIndex(MajdataMac.Cocoa.Send(MajdataMac.Cocoa.Class("NSScreen"), "screens"), "objectAtIndex:", 0);
            var full = MajdataMac.Cocoa.SendRect(screen, "frame");
            var part = MajdataMac.Cocoa.SendRect(screen, area);
            // AppKit measures upwards from the bottom left.
            return new Rect(part.X, full.Height - part.Y - part.Height, part.Width, part.Height);
        }
    }

    public static class SystemColors
    {
        public const string ControlBrushKey = "SystemColors.ControlBrush";
        public const string HighlightBrushKey = "SystemColors.HighlightBrush";
        public const string HighlightTextBrushKey = "SystemColors.HighlightTextBrush";
        public const string InactiveSelectionHighlightBrushKey = "SystemColors.InactiveSelectionHighlightBrush";
        public const string InactiveSelectionHighlightTextBrushKey = "SystemColors.InactiveSelectionHighlightTextBrush";
    }

    public static class Clipboard
    {
        private const string PlainText = "public.utf8-plain-text";
        public static void SetText(string text)
        {
            using var pool = new MajdataMac.Cocoa.Pool();
            var board = MajdataMac.Cocoa.Send(MajdataMac.Cocoa.Class("NSPasteboard"), "generalPasteboard");
            MajdataMac.Cocoa.SendInteger(board, "clearContents");
            MajdataMac.Cocoa.Send(board, "setString:forType:", MajdataMac.Cocoa.Text(text), MajdataMac.Cocoa.Text(PlainText));
        }
        public static string GetText()
        {
            using var pool = new MajdataMac.Cocoa.Pool();
            var board = MajdataMac.Cocoa.Send(MajdataMac.Cocoa.Class("NSPasteboard"), "generalPasteboard");
            return MajdataMac.Cocoa.Read(MajdataMac.Cocoa.Send(board, "stringForType:", MajdataMac.Cocoa.Text(PlainText))) ?? "";
        }
        public static bool ContainsText() => GetText().Length > 0;
    }
}
