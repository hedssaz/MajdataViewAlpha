using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MajdataCore;

namespace MajdataEdit.Editor;

// The completion list, hints and curve plots are popups on macOS: a window would take the keyboard
// away from the editor, which closes the list.
internal static partial class AlphaCommandHints
{
    private const double SideGap = 8;
    private static SidePopup? curvePopup;
    private static string curvePopupKey = "";

    private static void CloseCurveWindows()
    {
        curvePopup?.Close();
        curvePopup = null;
        curvePopupKey = "";
    }

    private static void UpdateCurveWindows(Popup hint, string name, string text)
    {
        var filter = Describe(name)?.kind == AlphaCommandKind.Effect;
        var key = filter ? name : name + ":" + text;
        var shown = curvePopup is { IsOpen: true } && curvePopup.Beside == hint;
        if (shown && curvePopupKey == key) return;
        FrameworkElement? content = filter ? CurveBox(BuildFilterPreview(name), name + "  ·  " + Localized("示例预览", "Effect preview", "効果プレビュー"))
            : BuildCurvePreview(name, text) is StackPanel preview ? CurveBoxes(preview) : null;
        if (content == null || !shown) CloseCurveWindows();
        curvePopupKey = key;
        if (content == null) return;
        if (curvePopup == null) (curvePopup = new SidePopup(hint, content)).Open();
        else curvePopup.Child = content;
    }

    private static StackPanel CurveBoxes(StackPanel preview)
    {
        var plots = preview.Children.OfType<Canvas>().ToArray();
        var title = ((TextBlock)preview.Children[0]).Text;
        preview.Children.Clear();
        var boxes = new StackPanel { Spacing = 6, Children = { CurveBox(plots[0], title) } };
        if (plots.Length > 1) boxes.Children.Add(CurveBox(plots[1], Localized("位移 · t/T", "Displacement · t/T", "変位 · t/T")));
        return boxes;
    }

    private static Border CurveBox(FrameworkElement plot, string? caption)
    {
        var box = HintBox(new StackPanel
        {
            Children = { new TextBlock { Text = caption, Foreground = HintAccent, FontSize = 11, Margin = new Thickness(0, 0, 0, 5) }, plot }
        }, new Thickness(10));
        box.HorizontalAlignment = HorizontalAlignment.Left;
        return box;
    }

    private static Border HintBox(FrameworkElement content, Thickness padding)
    {
        var box = new Border
        {
            Child = content, Padding = padding, Background = HintBackground, BorderBrush = HintBorder, BorderThickness = new Thickness(1)
        };
        TextElement.SetForeground(box, HintForeground);
        return box;
    }

    private static void ShowWithSideHint(CompletionWindow window)
    {
        SidePopup? commandHint = null;
        void PreviewSelected()
        {
            if (window.CompletionList.SelectedItem is not AlphaCompletionData selected)
            {
                CloseCurveWindows();
                commandHint?.Close();
                commandHint = null;
                return;
            }
            var effect = Describe(selected.Text)?.kind == AlphaCommandKind.Effect;
            var content = HintBox(BuildHintPanel(selected.command), effect ? new Thickness(12, 10, 12, 10) : new Thickness(10, 8, 10, 8));
            if (commandHint == null) (commandHint = new SidePopup(window, content)).Open();
            else commandHint.Child = content;
            if (effect) UpdateCurveWindows(commandHint, selected.Text, "");
            else CloseCurveWindows();
        }
        var refreshing = false;
        window.CompletionList.ListBox.SelectionChanged += (_, _) =>
        {
            // Filtering clears the selection and restores it a moment later.
            if (refreshing) return;
            refreshing = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                refreshing = false;
                if (window.IsOpen) PreviewSelected();
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        };
        window.Closed += (_, _) =>
        {
            if (commandHint != null && curvePopup?.Beside == commandHint) CloseCurveWindows();
            commandHint?.Close();
            if (ReferenceEquals(completionWindow, window)) completionWindow = null;
        };
        window.Show();
        PreviewSelected();
    }

    private static void ApplyDarkStyle(CompletionWindow window)
    {
        window.Background = HintBackground;
        window.BorderBrush = HintBorder;
        window.BorderThickness = new Thickness(1);
        window.Foreground = HintForeground;
        window.CompletionList.CompletionAcceptAction = CompletionAcceptAction.PointerReleased;

        var listBox = window.CompletionList.ListBox;
        listBox.Background = HintBackground;
        listBox.Foreground = HintForeground;
        listBox.BorderThickness = new Thickness(0);
        listBox.FontFamily = HintMonoFont;
        listBox.Padding = new Thickness(0, 1, 0, 1);
        listBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        listBox.ItemContainerTheme = (Avalonia.Styling.ControlTheme)listBox.FindResource("CompletionListItem");
        listBox.ItemTemplate = new FuncDataTemplate<ICompletionData>((item, _) =>
            item?.Content as FrameworkElement ?? new TextBlock { Text = item?.Content as string });
        listBox.PreviewMouseMove += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(listBox, e.OriginalSource as DependencyObject) is ListBoxItem item)
                listBox.SelectedItem = listBox.ItemFromContainer(item);
        };
    }

    // Sits to the right of another popup and follows it.
    private sealed class SidePopup : Popup
    {
        private readonly FrameworkElement anchor;

        internal SidePopup(Popup beside, FrameworkElement content)
        {
            Beside = beside;
            anchor = beside.Child!;
            Child = content;
            PlacementTarget = anchor;
            Placement = PlacementMode.RightEdgeAlignedTop;
            HorizontalOffset = SideGap;
            IsHitTestVisible = false;
            TakesFocusFromNativeControl = false;
            ((Avalonia.Controls.ISetLogicalParent)this).SetParent(anchor);
            anchor.SizeChanged += Follow;
            Closed += (_, _) =>
            {
                anchor.SizeChanged -= Follow;
                ((Avalonia.Controls.ISetLogicalParent)this).SetParent(null);
            };
        }

        internal Popup Beside { get; }

        // An open popup is only placed again when one of its own properties changes.
        private void Follow(object? sender, SizeChangedEventArgs e) => PlacementRect = new Rect(e.NewSize);
    }
}
