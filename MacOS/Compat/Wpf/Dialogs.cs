using System.IO;
using Avalonia.Threading;

namespace System.Windows
{
    public enum MessageBoxButton { OK, OKCancel, YesNoCancel, YesNo }
    public enum MessageBoxImage { None, Error, Question, Warning, Information, Stop = Error, Hand = Error, Exclamation = Warning, Asterisk = Information }
    public enum MessageBoxResult { None, OK, Cancel, Yes, No }

    // NSAlert blocks like the Win32 message box, so save and close prompts keep their original flow.
    public static class MessageBox
    {
        // Raised on the UI thread before a box appears.
        internal static event Action? Opening;

        public static MessageBoxResult Show(string? text, string? caption = "", MessageBoxButton button = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None) =>
            Dispatcher.UIThread.CheckAccess()
                ? Run(text ?? "", caption ?? "", button, icon, defaultResult)
                : FromWorker(text ?? "", caption ?? "", button, icon, defaultResult);

        public static MessageBoxResult Show(Window? owner, string? text, string? caption = "", MessageBoxButton button = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None) =>
            Show(text, caption, button, icon, defaultResult);

        private static MessageBoxResult Run(string text, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult preferred)
        {
            using var pool = new Cocoa.Pool();
            var (alert, choices) = Create(text, caption, button, icon, preferred);
            var answer = Cocoa.SendInteger(alert, "runModal");
            Cocoa.Send(alert, "release");
            return Result(choices, answer);
        }

        // A box opened by a background thread stops only that thread, so the editor has to keep
        // running behind it. A sheet does that; an application-modal alert would not.
        private static unsafe MessageBoxResult FromWorker(string text, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult preferred)
        {
            var answered = new TaskCompletionSource<MessageBoxResult>();
            Dispatcher.UIThread.Invoke(() =>
            {
                var owner = (MajdataMac.Compat.InputTracker.MainTopLevel?.TryGetPlatformHandle() as Avalonia.Platform.IMacOSTopLevelPlatformHandle)?.NSWindow ?? IntPtr.Zero;
                using var pool = new Cocoa.Pool();
                if (owner == IntPtr.Zero || Cocoa.SendInteger(owner, "isVisible") == 0)
                {
                    answered.SetResult(Run(text, caption, button, icon, preferred));
                    return;
                }
                var (alert, choices) = Create(text, caption, button, icon, preferred);
                if (sheetEnded == IntPtr.Zero) sheetEnded = Cocoa.GlobalBlock(&SheetEnded);
                // AppKit shows the sheets of one window in the order they were requested.
                sheets.Enqueue(answer => { Cocoa.Send(alert, "release"); answered.SetResult(Result(choices, answer)); });
                Cocoa.Send(alert, "beginSheetModalForWindow:completionHandler:", owner, sheetEnded);
            });
            return answered.Task.GetAwaiter().GetResult();
        }

        private static readonly Queue<Action<nint>> sheets = new();
        private static IntPtr sheetEnded;
        [System.Runtime.InteropServices.UnmanagedCallersOnly]
        private static void SheetEnded(IntPtr block, IntPtr answer) => sheets.Dequeue()(answer);

        private static MessageBoxResult Result((string Title, MessageBoxResult Result)[] choices, nint answer)
        {
            const int firstButton = 1000;
            var index = answer - firstButton;
            return index >= 0 && index < choices.Length ? choices[index].Result : MessageBoxResult.Cancel;
        }

        private static (IntPtr Alert, (string Title, MessageBoxResult Result)[] Choices) Create(
            string text, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult preferred)
        {
            Opening?.Invoke();
            var alert = Cocoa.Send(Cocoa.Send(Cocoa.Class("NSAlert"), "alloc"), "init");
            // An alert grows with its text, also past the bottom of the screen, where its buttons are.
            const int mostLines = 20, charactersPerLine = 40;
            if (text.Split('\n').Sum(line => 1 + line.Length / charactersPerLine) > mostLines)
            {
                Cocoa.Send(alert, "setMessageText:", Cocoa.Text(caption.Length > 0 ? caption : text.Split('\n')[0]));
                Cocoa.Send(alert, "setAccessoryView:", Scrolling(text));
            }
            else
            {
                Cocoa.Send(alert, "setMessageText:", Cocoa.Text(caption.Length > 0 ? caption : text));
                if (caption.Length > 0) Cocoa.Send(alert, "setInformativeText:", Cocoa.Text(text));
            }
            Cocoa.SendIndex(alert, "setAlertStyle:", icon switch { MessageBoxImage.Error => 2, MessageBoxImage.Warning => 0, _ => 1 });
            (string Title, MessageBoxResult Result)[] choices = button switch
            {
                MessageBoxButton.OKCancel => [("OK", MessageBoxResult.OK), ("Cancel", MessageBoxResult.Cancel)],
                MessageBoxButton.YesNo => [("Yes", MessageBoxResult.Yes), ("No", MessageBoxResult.No)],
                MessageBoxButton.YesNoCancel => [("Yes", MessageBoxResult.Yes), ("Cancel", MessageBoxResult.Cancel), ("No", MessageBoxResult.No)],
                _ => [("OK", MessageBoxResult.OK)]
            };
            for (var index = 0; index < choices.Length; index++)
            {
                var added = Cocoa.Send(alert, "addButtonWithTitle:", Cocoa.Text(Localize(choices[index].Title)));
                // Escape cancels, and with an explicit default only that button answers to Return.
                if (choices[index].Result is MessageBoxResult.Cancel || button == MessageBoxButton.YesNo && choices[index].Result == MessageBoxResult.No)
                    Cocoa.Send(added, "setKeyEquivalent:", Cocoa.Text("\u001b"));
                else if (preferred != MessageBoxResult.None)
                    Cocoa.Send(added, "setKeyEquivalent:", Cocoa.Text(choices[index].Result == preferred ? "\r" : ""));
            }
            return (alert, choices);
        }

        private static IntPtr Scrolling(string text)
        {
            var scroller = Cocoa.Send(Cocoa.Class("NSTextView"), "scrollableTextView");
            Cocoa.SetFrame(scroller, 0, 0, 420, 260);
            var view = Cocoa.Send(scroller, "documentView");
            Cocoa.Send(view, "setString:", Cocoa.Text(text));
            Cocoa.Send(view, "setTextColor:", Cocoa.Send(Cocoa.Class("NSColor"), "textColor"));
            Cocoa.Send(view, "setEditable:", false);
            // Otherwise it takes the focus, and the alert then scrolls to the middle of the text.
            Cocoa.Send(view, "setSelectable:", false);
            return scroller;
        }

        private static string Localize(string title) => WPFLocalizeExtension.Engine.LocalizeDictionary.Instance.Culture.TwoLetterISOLanguageName switch
        {
            "zh" => title switch { "OK" => "确定", "Cancel" => "取消", "Yes" => "是", _ => "否" },
            "ja" => title switch { "OK" => "OK", "Cancel" => "キャンセル", "Yes" => "はい", _ => "いいえ" },
            _ => title
        };
    }
}

namespace Microsoft.Win32
{
    public abstract class FileDialog
    {
        public string Filter { get; set; } = "";
        public int FilterIndex { get; set; } = 1;
        public string FileName { get; set; } = "";
        public string[] FileNames { get; protected set; } = [];
        public string InitialDirectory { get; set; } = "";
        public string Title { get; set; } = "";
        public string DefaultExt { get; set; } = "";
        public bool AddExtension { get; set; } = true;
        public bool CheckFileExists { get; set; } = true;
        public bool CheckPathExists { get; set; } = true;
        public string SafeFileName => Path.GetFileName(FileName);
        public bool? ShowDialog(System.Windows.Window? owner = null) => Dispatcher.UIThread.Invoke(() =>
        {
            using var pool = new Cocoa.Pool();
            return Run();
        });
        protected abstract bool Run();

        protected bool Present(IntPtr panel)
        {
            if (Title.Length > 0) Cocoa.Send(panel, "setMessage:", Cocoa.Text(Title));
            if (Directory.Exists(InitialDirectory))
                Cocoa.Send(panel, "setDirectoryURL:", Cocoa.Send(Cocoa.Class("NSURL"), "fileURLWithPath:", Cocoa.Text(InitialDirectory)));
            const int accepted = 1;
            return Cocoa.SendInteger(panel, "runModal") == accepted;
        }

        protected void Restrict(IntPtr panel)
        {
            var patterns = Filter.Split('|').Where((_, index) => index % 2 == 1)
                .SelectMany(group => group.Split(';')).Select(pattern => pattern.Trim()).ToArray();
            if (patterns.Any(pattern => pattern is "*" or "*.*")) return;
            var types = patterns.Select(Path.GetExtension).OfType<string>().Where(extension => extension.Length > 1)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(extension => Cocoa.Send(Cocoa.Class("UTType"), "typeWithFilenameExtension:", Cocoa.Text(extension[1..])))
                .Where(type => type != IntPtr.Zero).ToArray();
            if (types.Length > 0) Cocoa.Send(panel, "setAllowedContentTypes:", Cocoa.Array(types));
        }

        protected static string PathOf(IntPtr url) => Cocoa.Read(Cocoa.Send(url, "path"))!;
    }

    public sealed class OpenFileDialog : FileDialog
    {
        public bool Multiselect { get; set; }
        protected override bool Run()
        {
            var panel = Cocoa.Send(Cocoa.Class("NSOpenPanel"), "openPanel");
            Cocoa.Send(panel, "setAllowsMultipleSelection:", Multiselect);
            Restrict(panel);
            if (!Present(panel)) return false;
            var urls = Cocoa.Send(panel, "URLs");
            FileNames = Enumerable.Range(0, (int)Cocoa.SendInteger(urls, "count"))
                .Select(index => PathOf(Cocoa.SendIndex(urls, "objectAtIndex:", index))).ToArray();
            FileName = FileNames[0];
            return true;
        }
    }

    public sealed class SaveFileDialog : FileDialog
    {
        public bool OverwritePrompt { get; set; } = true;
        protected override bool Run()
        {
            var panel = Cocoa.Send(Cocoa.Class("NSSavePanel"), "savePanel");
            Restrict(panel);
            Cocoa.Send(panel, "setCanCreateDirectories:", true);
            if (FileName.Length > 0) Cocoa.Send(panel, "setNameFieldStringValue:", Cocoa.Text(Path.GetFileName(FileName)));
            if (!Present(panel)) return false;
            FileName = PathOf(Cocoa.Send(panel, "URL"));
            if (AddExtension && DefaultExt.Length > 0 && !Path.HasExtension(FileName)) FileName += "." + DefaultExt.TrimStart('.');
            FileNames = [FileName];
            return true;
        }
    }

    public sealed class OpenFolderDialog : FileDialog
    {
        public string FolderName => FileName;
        protected override bool Run()
        {
            var panel = Cocoa.Send(Cocoa.Class("NSOpenPanel"), "openPanel");
            Cocoa.Send(panel, "setCanChooseDirectories:", true);
            Cocoa.Send(panel, "setCanChooseFiles:", false);
            Cocoa.Send(panel, "setCanCreateDirectories:", true);
            if (!Present(panel)) return false;
            FileName = PathOf(Cocoa.Send(panel, "URL"));
            FileNames = [FileName];
            return true;
        }
    }
}
