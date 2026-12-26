global using CompletionWindow = ICSharpCode.AvalonEdit.CodeCompletion.CompletionWindow;
global using OverloadInsightWindow = ICSharpCode.AvalonEdit.CodeCompletion.OverloadInsightWindow;

namespace ICSharpCode.AvalonEdit.CodeCompletion
{
    // AvaloniaEdit shows these in popups, which have no surface of their own. A border around the
    // content takes the properties a WPF window has.
    public class CompletionWindow : AvaloniaEdit.CodeCompletion.CompletionWindow
    {
        private readonly Border frame = new();

        public CompletionWindow(TextArea area) : base(area)
        {
            Child = null;
            frame.Child = CompletionList;
            Child = frame;
        }

        // The list counts its entries when they are assigned, and callers fill it after styling it.
        public new void Show()
        {
            var selected = CompletionList.SelectedItem;
            CompletionList.ListBox.ItemsSource = null;
            CompletionList.ListBox.ItemsSource = CompletionList.CompletionData;
            CompletionList.SelectedItem = selected;
            base.Show();
        }

        public new bool IsVisible => IsOpen;
        public IBrush? Background { get => frame.Background; set => frame.Background = value; }
        public IBrush? BorderBrush { get => frame.BorderBrush; set => frame.BorderBrush = value; }
        public Thickness BorderThickness { get => frame.BorderThickness; set => frame.BorderThickness = value; }
        public IBrush? Foreground { get => TextElement.GetForeground(frame); set => TextElement.SetForeground(frame, value); }
    }

    public class OverloadInsightWindow : InsightWindow
    {
        private readonly Border frame = new();
        private readonly ContentControl header = new(), content = new();
        private IOverloadProvider? provider;

        public OverloadInsightWindow(TextArea area) : base(area)
        {
            frame.Child = new StackPanel { Children = { header, content } };
            Child = frame;
            Closed += (_, _) => Provider = null;
            // The base class divides the screen height by the display scale, but it is in points already.
            MaxHeight *= TopLevel.GetTopLevel(area)?.RenderScaling ?? 1;
        }

        // Callers here only have one overload, so the arrows and the index are left out.
        public IOverloadProvider? Provider
        {
            get => provider;
            set
            {
                if (value is { Count: > 1 }) throw new NotSupportedException("Only a single overload is shown.");
                if (provider != null) provider.PropertyChanged -= ProviderChanged;
                provider = value;
                if (provider == null) return;
                provider.PropertyChanged += ProviderChanged;
                header.Content = provider.CurrentHeader;
                content.Content = provider.CurrentContent;
            }
        }

        private void ProviderChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IOverloadProvider.CurrentHeader)) header.Content = provider!.CurrentHeader;
            if (e.PropertyName == nameof(IOverloadProvider.CurrentContent)) content.Content = provider!.CurrentContent;
        }

        public IBrush? Background { get => frame.Background; set => frame.Background = value; }
        public IBrush? BorderBrush { get => frame.BorderBrush; set => frame.BorderBrush = value; }
        public Thickness BorderThickness { get => frame.BorderThickness; set => frame.BorderThickness = value; }
        public Thickness Padding { get => frame.Padding; set => frame.Padding = value; }
        public IBrush? Foreground { get => TextElement.GetForeground(frame); set => TextElement.SetForeground(frame, value); }
    }
}

namespace MajdataMac.Compat
{
    internal static class PackUris
    {
        // Uri reads the commas of pack://application:,,,/ as a port unless the scheme is known.
        [System.Runtime.CompilerServices.ModuleInitializer]
        internal static void Register()
        {
            if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        }
    }
}
