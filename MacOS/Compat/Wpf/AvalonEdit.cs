using System.Windows.Input;
using Avalonia.Metadata;
using Avalonia.VisualTree;

[assembly: XmlnsDefinition("http://icsharpcode.net/sharpdevelop/avalonedit", "ICSharpCode.AvalonEdit")]

namespace ICSharpCode.AvalonEdit
{
    public class TextEditor : AvaloniaEdit.TextEditor
    {
        private ScrollViewer? scroller;
        // 1.2 is AvalonEdit's line height, .85 the factor WrappedLineSpacing applies to it.
        public TextEditor() => Options.LineHeightFactor = 1.02;
        protected override Type StyleKeyOverride => typeof(AvaloniaEdit.TextEditor);

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);
            scroller = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
            // The editor has its own find panel on the same shortcut.
            SearchPanel?.Uninstall();
            if (scroller != null) scroller.PropertyChanged += (_, change) =>
            {
                if (change.Property == ScrollViewer.ViewportProperty) ViewportChanged(change.GetOldValue<Size>().Height, change.GetNewValue<Size>().Height);
            };
        }

        // WPF keeps the viewport of a hidden editor. Here it becomes empty, so a caret brought into
        // view meanwhile ends up at the wrong offset.
        private Vector offsetWhenHidden;
        private bool showCaret;
        private void ViewportChanged(double before, double now)
        {
            var offset = TextArea.TextView.ScrollOffset;
            if (now == 0) offsetWhenHidden = offset;
            else if (before == 0 && offset != offsetWhenHidden)
            {
                showCaret = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (!showCaret) return;
                    showCaret = false;
                    ScrollToHome();
                    ScrollTo(TextArea.Caret.Line, TextArea.Caret.Column);
                }, Avalonia.Threading.DispatcherPriority.Loaded);
            }
        }

        // The inherited methods are empty.
        public new void ScrollToVerticalOffset(double offset)
        {
            scroller?.ScrollToVerticalOffset(offset);
            // A stored position wins over the caret.
            showCaret = false;
        }
        public new void ScrollToHorizontalOffset(double offset) => scroller?.ScrollToHorizontalOffset(offset);
    }
}

namespace ICSharpCode.AvalonEdit.Document { public static class DocumentNamespace; }
namespace ICSharpCode.AvalonEdit.CodeCompletion { public static class CodeCompletionNamespace; }
namespace ICSharpCode.AvalonEdit.Editing { public static class EditingNamespace; }
namespace ICSharpCode.AvalonEdit.Rendering
{
    public static class VisualYPosition
    {
        public const AvaloniaEdit.Rendering.VisualYPosition LineTop = AvaloniaEdit.Rendering.VisualYPosition.LineTop;
        public const AvaloniaEdit.Rendering.VisualYPosition LineBottom = AvaloniaEdit.Rendering.VisualYPosition.LineBottom;
    }
}
