using System.Windows.Input;
using NativeText = Avalonia.Controls.Documents.TextElement;

namespace System.Windows.Controls
{
    using System.Windows.Documents;

    public class FlowDocumentScrollViewer : ScrollViewer
    {
        protected override Type StyleKeyOverride => typeof(ScrollViewer);
        public FlowDocument Document { get => (FlowDocument)Content!; set => Content = value; }
    }
}

namespace System.Windows.Documents
{
    // One column of paragraphs whose text can be selected across paragraph borders.
    public class FlowDocument : Avalonia.Controls.Panel
    {
        private (int Block, int Index) anchor, caret;
        private bool selecting;

        public FlowDocument()
        {
            Blocks = new BlockCollection(this);
            Background = Brushes.Transparent;
            Focusable = true;
            FocusAdorner = null;
            Cursor = new Cursor(StandardCursorType.Ibeam);
            var copy = new MenuItem { Header = "复制" };
            copy.Click += (_, _) => Copy();
            var all = new MenuItem { Header = "全选" };
            all.Click += (_, _) => SelectAll();
            ContextFlyout = new MenuFlyout { Items = { copy, all } };
        }

        public BlockCollection Blocks { get; }
        public Thickness PagePadding { get; set; }
        // Avalonia has no multi-column text; every caller asks for a single column.
        public double ColumnWidth { get; set; }
        public double LineHeight { get; set; } = double.NaN;
        public FontFamily FontFamily { get => NativeText.GetFontFamily(this); set => NativeText.SetFontFamily(this, value); }
        public double FontSize { get => NativeText.GetFontSize(this); set => NativeText.SetFontSize(this, value); }
        public TextAlignment TextAlignment { get => TextBlock.GetTextAlignment(this); set => TextBlock.SetTextAlignment(this, value); }

        // Touching vertical margins collapse into the larger one, as in WPF.
        private static double Overlap(FrameworkElement? before, FrameworkElement block) =>
            before == null ? 0 : Math.Min(before.Margin.Bottom, block.Margin.Top);

        protected override Size MeasureOverride(Size available)
        {
            var width = Math.Max(0, available.Width - PagePadding.Left - PagePadding.Right);
            double height = 0, widest = 0;
            FrameworkElement? before = null;
            foreach (var block in Children)
            {
                ((Block)block).DocumentLineHeight = LineHeight;
                block.Measure(new Size(width, double.PositiveInfinity));
                height += block.DesiredSize.Height - Overlap(before, block);
                widest = Math.Max(widest, block.DesiredSize.Width);
                before = block;
            }
            return new Size(widest + PagePadding.Left + PagePadding.Right, height + PagePadding.Top + PagePadding.Bottom);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var width = Math.Max(0, final.Width - PagePadding.Left - PagePadding.Right);
            var top = PagePadding.Top;
            FrameworkElement? before = null;
            foreach (var block in Children)
            {
                top -= Overlap(before, block);
                block.Arrange(new Rect(PagePadding.Left, top, width, block.DesiredSize.Height));
                top += block.DesiredSize.Height;
                before = block;
            }
            return final;
        }

        private IEnumerable<SelectableTextBlock> Texts => Children.Select(block => ((Block)block).Text);
        public string SelectedText => string.Join(Environment.NewLine, Texts.Select(text => text.SelectedText).Where(text => text.Length > 0));
        public void Copy() { if (SelectedText is { Length: > 0 } text) Clipboard.SetText(text); }
        public void SelectAll()
        {
            if (Children.Count == 0) return;
            anchor = (0, 0);
            caret = (Children.Count - 1, Length(Children.Count - 1));
            ShowSelection();
        }

        private int Length(int block) => ((Block)Children[block]).Text.Inlines?.Text?.Length ?? 0;

        private (int Block, int Index) Locate(Point point)
        {
            var block = 0;
            while (block + 1 < Children.Count && Children[block + 1].Bounds.Top <= point.Y) block++;
            var text = ((Block)Children[block]).Text;
            var local = Avalonia.VisualExtensions.TranslatePoint(this, point, text) ?? default;
            return (block, text.TextLayout.HitTestPoint(local).TextPosition);
        }

        private void ShowSelection()
        {
            var (from, to) = anchor.CompareTo(caret) <= 0 ? (anchor, caret) : (caret, anchor);
            var block = 0;
            foreach (var text in Texts)
            {
                text.SelectionStart = block < from.Block ? 0 : block == from.Block ? from.Index : 0;
                text.SelectionEnd = block < from.Block || block > to.Block ? text.SelectionStart : block == to.Block ? to.Index : Length(block);
                block++;
            }
        }

        private Hyperlink? LinkAt(Point point)
        {
            foreach (var child in Children)
            {
                if (!child.Bounds.Contains(point)) continue;
                var text = ((Block)child).Text;
                var local = Avalonia.VisualExtensions.TranslatePoint(this, point, text) ?? default;
                var start = 0;
                foreach (var inline in text.Inlines!)
                {
                    var length = inline is Run run ? run.Text?.Length ?? 0 : inline is Hyperlink link ? link.Length : 1;
                    if (inline is Hyperlink found && text.TextLayout.HitTestTextRange(start, length).Any(area => area.Contains(local))) return found;
                    start += length;
                }
            }
            return null;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.Properties.IsLeftButtonPressed || Children.Count == 0) return;
            Focus();
            e.Handled = true;
            var point = e.GetPosition(this);
            anchor = caret = Locate(point);
            if (e.ClickCount > 1)
            {
                var text = ((Block)Children[anchor.Block]).Text.Inlines?.Text ?? "";
                var (start, end) = e.ClickCount == 2 ? Word(text, anchor.Index) : (0, text.Length);
                (anchor, caret) = ((anchor.Block, start), (anchor.Block, end));
            }
            else
            {
                selecting = true;
                e.Pointer.Capture(this);
            }
            ShowSelection();
        }

        private static (int Start, int End) Word(string text, int index)
        {
            int start = Math.Min(index, text.Length), end = start;
            while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
            while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
            return (start, end);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var point = e.GetPosition(this);
            if (selecting) { caret = Locate(point); ShowSelection(); return; }
            Cursor = new Cursor(LinkAt(point) != null ? StandardCursorType.Hand : StandardCursorType.Ibeam);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!selecting) return;
            selecting = false;
            e.Pointer.Capture(null);
            if (anchor == caret) LinkAt(e.GetPosition(this))?.Follow();
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); selecting = false; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyModifiers != KeyModifiers.Meta || e.Key is not (Key.C or Key.A)) return;
            if (e.Key == Key.C) Copy(); else SelectAll();
            e.Handled = true;
        }

        public sealed class BlockCollection(FlowDocument owner) : IEnumerable<Block>
        {
            public void Add(Block block) => owner.Children.Add(block);
            public void Clear()
            {
                owner.Children.Clear();
                (owner.Parent as ScrollViewer)?.ScrollToHome();
            }
            public IEnumerator<Block> GetEnumerator() => owner.Children.Cast<Block>().GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public abstract class Block : Border
    {
        internal SelectableTextBlock Text { get; } = new() { TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false, Focusable = false };
        protected override Type StyleKeyOverride => typeof(Border);
        public double LineHeight { get; set; } = double.NaN;
        // The document already scrolled to its start, where a first block is.
        public void BringIntoView() { UpdateLayout(); if (Parent is FlowDocument document && document.Children[0] != this) ControlExtensions.BringIntoView(this); }

        // LineHeight is a minimum in WPF and exact in Avalonia.
        internal double DocumentLineHeight
        {
            set
            {
                var wanted = double.IsNaN(LineHeight) ? value : LineHeight;
                Text.LineHeight = wanted >= FontSize * 1.4 ? wanted : double.NaN;
            }
        }
        public FontFamily FontFamily { get => NativeText.GetFontFamily(this); set => NativeText.SetFontFamily(this, value); }
        public double FontSize { get => NativeText.GetFontSize(this); set => NativeText.SetFontSize(this, value); }
        public FontWeight FontWeight { get => NativeText.GetFontWeight(this); set => NativeText.SetFontWeight(this, value); }
        public TextAlignment TextAlignment { get => TextBlock.GetTextAlignment(this); set => TextBlock.SetTextAlignment(this, value); }
    }

    public class Paragraph : Block
    {
        public Paragraph()
        {
            Text.Inlines = [];
            Text.SetResourceReference(SelectableTextBlock.SelectionBrushProperty, "SelectionBackground");
            Child = Text;
        }
        public Paragraph(Inline inline) : this() => Inlines.Add(inline);
        public InlineCollection Inlines => Text.Inlines!;
        // Only affects page breaks, which a scrolled document does not have.
        public bool KeepWithNext { get; set; }
    }

    public sealed class RequestNavigateEventArgs(Uri uri) : RoutedEventArgs
    {
        public Uri Uri => uri;
    }

    public class Hyperlink : Span
    {
        private readonly Run content;
        public Hyperlink(Run content)
        {
            Inlines.Add(this.content = content);
            Foreground = new SolidColorBrush(Color.Parse("#0066CC"));
            TextDecorations = Avalonia.Media.TextDecorations.Underline;
        }
        public Uri? NavigateUri { get; set; }
        public event EventHandler<RequestNavigateEventArgs>? RequestNavigate;
        internal int Length => content.Text?.Length ?? 0;
        internal void Follow() { if (NavigateUri != null) RequestNavigate?.Invoke(this, new RequestNavigateEventArgs(NavigateUri)); }
    }
}
