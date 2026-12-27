using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MajdataCore;
using MajdataEdit.Editor;
using MajdataSessionUi;

namespace MajdataEdit.Effects;

internal sealed class EffectPanel : Window
{
    private static readonly string[] Swatches = { "FFFFFF", "FF6699", "FF4D4D", "FF9933", "FFE14D", "66DD66", "4DD8E6", "5599FF", "AA77FF" };
    private readonly MainWindow editor;
    private readonly string language = AlphaCommandHints.Language;
    private readonly TextBox search = new();
    private readonly List<(EffectDefinition Effect, Button Button)> choices = new();
    private readonly List<(FrameworkElement Row, Button[] Buttons)> categories = new();
    private readonly TextBlock heading = SessionTheme.Text("", size: 15);
    private readonly TextBlock commandName = SessionTheme.Text("", muted: true, size: 12);
    private readonly TextBlock summary = SessionTheme.Text("", muted: true, size: 12);
    private readonly TextBlock notice = SessionTheme.Text("");
    private readonly StackPanel rows = new();
    private readonly CheckBox live, loop;
    private readonly TextBlock place = SessionTheme.Text("", muted: true, size: 12);
    private readonly TextBlock written = SessionTheme.Text("", size: 12);
    private readonly TextBlock status = SessionTheme.Text("", muted: true, size: 12);
    private readonly Button write, remove;

    private EffectCommand command;
    // Where the shown command stands in the text; without a place it is a new one.
    private (int Start, int Length)? edited;
    private int beatStart = -1;
    private object drag = new();
    private bool showing, writing, refreshQueued, textChanged;

    internal EffectPanel(MainWindow editor)
    {
        this.editor = editor;
        Title = MainWindow.GetLocalizedString("EffectPanel");
        SessionTheme.Apply(this, 420, 720);
        command = EffectCommand.Create(EffectCatalog.Find("ZOOM")!);

        var body = new StackPanel { Margin = new Thickness(12, 12, 12, 4) };
        body.Children.Add(CreateSearch());
        for (var index = 0; index < EffectCatalog.Categories.Length; index++) body.Children.Add(CreateCategory(index));
        var line = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 12) };
        line.SetResourceReference(Border.BackgroundProperty, "MenuSeparator");
        body.Children.Add(line);
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 4), Background = Brushes.Transparent };
        heading.FontWeight = FontWeights.SemiBold;
        commandName.Margin = new Thickness(8, 0, 0, 0);
        commandName.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(heading, Dock.Left);
        title.Children.Add(heading); title.Children.Add(commandName);
        body.Children.Add(title);
        summary.Margin = notice.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(summary); body.Children.Add(notice); body.Children.Add(rows);

        live = CreateCheck(Say("实时预览", "Live preview", "リアルタイムで表示"), true);
        loop = CreateCheck(Say("循环播放这一段", "Loop this part", "この部分をループ"), false);
        loop.ToolTip = Say("静音，只看画面", "Silent, picture only", "音は出ません");
        write = SessionTheme.Button(Say("写入这一拍", "Write into this beat", "この拍に書き込む"), primary: true);
        remove = SessionTheme.Button(Say("删除这条", "Delete it", "これを削除"));
        var foot = CreateFoot();
        var page = new DockPanel();
        DockPanel.SetDock(foot, Dock.Bottom);
        page.Children.Add(foot);
        page.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        page.SetResourceReference(Panel.BackgroundProperty, "PanelBackground");
        Content = page;

        // Everything between two presses or two fields is one step for undo.
        rows.Focusable = true;
        rows.FocusVisualStyle = null;
        rows.PreviewMouseLeftButtonDown += (_, _) => drag = new object();
        rows.GotKeyboardFocus += (_, _) => { if (Mouse.LeftButton != MouseButtonState.Pressed) drag = new object(); };
        page.IsVisibleChanged += (_, _) => { if (!page.IsVisible) editor.EndEffectPreview(); };
        page.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || search.IsKeyboardFocusWithin) return;
            e.Handled = editor.UndoText();
        };
        editor.FumenContent.TextArea.Caret.PositionChanged += CaretMoved;
        editor.FumenContent.TextChanged += TextEdited;
        editor.EffectPreviewFailed += ShowStatus;
        Closed += (_, _) =>
        {
            editor.FumenContent.TextArea.Caret.PositionChanged -= CaretMoved;
            editor.FumenContent.TextChanged -= TextEdited;
            editor.EffectPreviewFailed -= ShowStatus;
            editor.EndEffectPreview();
        };
        ShowCommand(command, null);
        Refresh();
    }

    private string Say(string chinese, string english, string japanese) => new Words(chinese, english, japanese).For(language);

    private void ShowStatus(string text)
    {
        status.Text = text;
        status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement CreateSearch()
    {
        SessionTheme.Input(search);
        search.Margin = new Thickness(0, 0, 0, 10);
        search.ToolTip = Say("搜索特效：名字、用途或指令名", "Search by name, purpose or command", "名前・用途・コマンド名で検索");
        search.TextChanged += (_, _) => Filter();
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || choices.FirstOrDefault(choice => choice.Button.Visibility == Visibility.Visible) is not { Button: not null } first) return;
            Choose(first.Effect);
            e.Handled = true;
        };
        var hint = SessionTheme.Text(Say("搜索特效，例如 变暗、字幕", "Search effects, e.g. blur", "検索：例 暗く、字幕"), muted: true);
        hint.Margin = new Thickness(10, 6, 0, 0);
        hint.IsHitTestVisible = false;
        search.TextChanged += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var field = new Grid();
        field.Children.Add(search); field.Children.Add(hint);
        return field;
    }

    private FrameworkElement CreateCategory(int index)
    {
        var row = CreateRow(EffectCatalog.Categories[index].For(language), 64);
        ((FrameworkElement)row.Children[0]).VerticalAlignment = VerticalAlignment.Top;
        ((FrameworkElement)row.Children[0]).Margin = new Thickness(0, 5, 0, 0);
        row.Margin = new Thickness(0);
        var buttons = new WrapPanel();
        foreach (var effect in EffectCatalog.All.Where(effect => effect.Category == index))
        {
            var button = SessionTheme.Button(effect.Title.For(language));
            button.Height = button.MinHeight = 26;
            button.FontSize = 12;
            button.Padding = new Thickness(8, 0, 8, 0);
            button.Margin = new Thickness(0, 0, 6, 6);
            button.ToolTip = effect.Name;
            button.Click += (_, _) => Choose(effect);
            buttons.Children.Add(button);
            choices.Add((effect, button));
        }
        Place(row, buttons, 1);
        categories.Add((row, buttons.Children.OfType<Button>().ToArray()));
        return row;
    }

    private void Filter()
    {
        var wanted = search.Text.Trim();
        foreach (var (effect, button) in choices)
        {
            var words = $"{effect.Name} {effect.Title} {effect.Summary} {EffectCatalog.Categories[effect.Category]}";
            button.Visibility = words.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var (row, buttons) in categories)
            row.Visibility = buttons.Any(button => button.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement CreateFoot()
    {
        var foot = new StackPanel { Margin = new Thickness(12, 10, 12, 12) };
        foot.Children.Add(place);
        written.FontFamily = new FontFamily("Cascadia Mono, Consolas");
        written.Margin = new Thickness(0, 2, 0, 8);
        foot.Children.Add(written);
        var checks = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        checks.Children.Add(live); checks.Children.Add(loop);
        foot.Children.Add(checks);
        var actions = new WrapPanel();
        actions.Children.Add(write); actions.Children.Add(remove);
        foot.Children.Add(actions);
        status.Margin = new Thickness(0, 6, 0, 0);
        foot.Children.Add(status);
        ShowStatus("");
        live.Click += (_, _) => { if (live.IsChecked == true) Preview(); else editor.EndEffectPreview(); };
        loop.Click += (_, _) => Preview();
        write.Click += (_, _) => Write();
        remove.Click += (_, _) => Remove();
        var frame = new Border { Child = foot, BorderThickness = new Thickness(0, 1, 0, 0) };
        frame.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
        return frame;
    }

    private static CheckBox CreateCheck(string title, bool on)
    {
        var check = new CheckBox { Content = title, IsChecked = on, Margin = new Thickness(0, 0, 14, 6) };
        check.SetResourceReference(Control.TemplateProperty, "DarkCheck");
        check.SetResourceReference(Control.ForegroundProperty, "ButtonForeground");
        return check;
    }

    private void Choose(EffectDefinition effect)
    {
        ShowStatus("");
        var existing = editor.ReadEffectBeat()?.Slot.Commands.Where(found => EffectCatalog.Find(found.name) == effect).ToArray();
        if (existing is { Length: > 0 }) ShowExisting(existing[0]);
        else ShowCommand(EffectCommand.Create(effect), null);
        if (rows.Visibility == Visibility.Visible) Preview();
        else editor.EndEffectPreview();
    }

    private void CaretMoved(object? sender, EventArgs e) => QueueRefresh(false);
    private void TextEdited(object? sender, EventArgs e) => QueueRefresh(true);

    private void QueueRefresh(bool changed)
    {
        if (writing) return;
        textChanged |= changed;
        if (refreshQueued) return;
        refreshQueued = true;
        Dispatcher.InvokeAsync(() => { refreshQueued = false; Refresh(); }, DispatcherPriority.Background);
    }

    /// <summary>Follows the caret and what was typed.</summary>
    private void Refresh()
    {
        var beat = editor.ReadEffectBeat();
        write.IsEnabled = beat != null;
        if (beat == null) { ShowStatus(Say("先打开一张谱面", "Open a chart first", "先に譜面を開いてください")); return; }
        if (editor.IsPlaying) return;
        var moved = beat.Start != beatStart || textChanged;
        beatStart = beat.Start;
        textChanged = false;
        if (beat.Slot.At(beat.Caret) is { } found)
        {
            if (!moved && edited?.Start == found.start) return;
            editor.EndEffectPreview();
            ShowExisting(found);
            return;
        }
        if (moved) editor.EndEffectPreview();
        if (moved && edited != null || rows.Visibility != Visibility.Visible) ShowCommand(command, null);
        else ShowPlace();
    }

    private void ShowExisting(AlphaCommandToken found)
    {
        var text = editor.ReadEffectBeat()!.Text.Substring(found.start, found.length);
        if (EffectCommand.Read(text[1..^1]) is { } read) { ShowCommand(read, (found.start, found.length)); return; }
        edited = null;
        SetVisible(false);
        heading.Text = EffectCatalog.Find(found.name)?.Title.For(language) ?? found.name.ToUpperInvariant();
        commandName.Text = "";
        notice.Text = Say("光标处的这条指令，面板还不会改，请直接改文字。面板不会动它。",
            "The panel cannot edit this command yet. Please change it in the text; the panel leaves it alone.",
            "カーソル位置のコマンドはまだパネルで編集できません。本文で直してください。パネルは変更しません。");
        written.Text = text;
        place.Text = "";
        Mark(null);
    }

    private void SetVisible(bool understood)
    {
        summary.Visibility = rows.Visibility = live.Visibility = loop.Visibility = understood ? Visibility.Visible : Visibility.Collapsed;
        notice.Visibility = understood ? Visibility.Collapsed : Visibility.Visible;
        write.Visibility = understood && edited == null ? Visibility.Visible : Visibility.Collapsed;
        remove.Visibility = understood && edited != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowCommand(EffectCommand shown, (int Start, int Length)? position)
    {
        if (shown.Effect != command.Effect || rows.Children.Count == 0) loop.IsChecked = shown.Effect.Loop;
        command = shown;
        edited = position;
        SetVisible(true);
        if (shown.IsCaption) loop.Visibility = Visibility.Collapsed;
        heading.Text = shown.Effect.Title.For(language);
        commandName.Text = shown.Effect.Name;
        ((FrameworkElement)heading.Parent).ToolTip = AlphaCommandHints.DescriptionOf(shown.Effect.Name);
        summary.Text = shown.Effect.Summary.For(language);
        Mark(shown.Effect);
        ShowRows();
        ShowPlace();
    }

    private void Mark(EffectDefinition? chosen)
    {
        foreach (var (effect, button) in choices)
        {
            button.SetResourceReference(Control.BackgroundProperty, effect == chosen ? "SelectionBackground" : "ButtonsBackground");
            button.SetResourceReference(Control.BorderBrushProperty, effect == chosen ? "AccentBrush" : "MenuSeparator");
        }
    }

    private void ShowPlace()
    {
        written.Text = "<" + command.Build() + ">";
        if (editor.ReadEffectBeat() is not { } beat) return;
        var time = TimeSpan.FromSeconds(Math.Max(0, beat.Time)).ToString(@"m\:ss\.ff", CultureInfo.InvariantCulture);
        place.Text = edited == null
            ? Say($"写到光标这一拍：第 {beat.Line} 行，{time}", $"Goes to the beat at the caret: line {beat.Line}, {time}",
                $"カーソルの拍に書き込みます：{beat.Line} 行目、{time}")
            : Say($"正在改谱面里的这条：第 {beat.Line} 行，{time}", $"Editing the one in the chart: line {beat.Line}, {time}",
                $"譜面のコマンドを編集中：{beat.Line} 行目、{time}");
    }

    private void ShowRows()
    {
        showing = true;
        // Keeps the keys, such as undo, in the panel while its controls are replaced.
        if (rows.IsKeyboardFocusWithin) rows.Focus();
        rows.Children.Clear();
        if (!command.IsCaption) AddState();
        foreach (var parameter in command.Effect.Parameters)
        {
            if (command.State == EffectState.Off && parameter.Name != "time") continue;
            switch (parameter.Input)
            {
                case EffectInput.Slider: AddSlider(parameter); break;
                case EffectInput.Time: AddTime(parameter); break;
                case EffectInput.Color: AddColor(parameter); break;
                case EffectInput.Check: AddCheck(parameter); break;
                case EffectInput.Text: AddText(parameter); break;
                case EffectInput.Choice: AddStyle(parameter); break;
            }
        }
        if (command.IsNote) AddTargets();
        showing = false;
    }

    /// <summary>A control has changed the command.</summary>
    private void Set(string name, string value)
    {
        if (showing) return;
        command[name] = value;
        Changed();
    }

    private void Changed()
    {
        ShowStatus("");
        if (edited is { } position)
        {
            var text = "<" + command.Build() + ">";
            writing = true;
            editor.ChangeEffectText(position.Start, position.Length, text, drag);
            writing = false;
            edited = (position.Start, text.Length);
        }
        ShowPlace();
        Preview();
    }

    private void Preview()
    {
        if (live.IsChecked != true || editor.ReadEffectBeat() is not { } beat) return;
        var text = edited != null ? beat.Text : beat.Text.Insert(beat.Slot.Insert, "<" + command.Build() + ">");
        if (!editor.PreviewEffect(text, beat.Time, command.Settled(beat.Bpm),
                loop.IsChecked == true && !command.IsCaption, command.IsCaption))
            ShowStatus(Say("播放停下来以后才能预览", "Stop playing to see the preview", "再生を止めるとプレビューできます"));
    }

    private void Write()
    {
        if (editor.ReadEffectBeat() is not { } beat) return;
        var text = "<" + command.Build() + ">";
        drag = new object();
        writing = true;
        editor.ChangeEffectText(beat.Slot.Insert, 0, text, drag);
        editor.ReturnToText(beat.Slot.Insert + text.Length);
        writing = false;
        drag = new object();
        beatStart = beat.Start;
        ShowCommand(command, (beat.Slot.Insert, text.Length));
        Preview();
    }

    private void Remove()
    {
        if (edited is not { } position) return;
        writing = true;
        editor.ChangeEffectText(position.Start, position.Length, "", new object());
        editor.ReturnToText(position.Start);
        writing = false;
        editor.EndEffectPreview();
        ShowCommand(command, null);
    }

    private static Grid CreateRow(string label, double labelWidth = 76, params double[] fields)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var width in fields) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        var caption = SessionTheme.Text(label);
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(caption);
        return row;
    }

    private static void Place(Grid row, UIElement element, int column)
    {
        Grid.SetColumn(element, column);
        row.Children.Add(element);
    }

    private static ComboBox CreateChoice(IEnumerable<string> titles, int selected)
    {
        var choice = new ComboBox { ItemsSource = titles.ToArray() };
        SessionTheme.Input(choice);
        choice.SelectedIndex = selected;
        return choice;
    }

    private void AddState()
    {
        var states = command.HasMoment ? new[] { EffectState.On, EffectState.Moment, EffectState.Off } : new[] { EffectState.On, EffectState.Off };
        var choice = CreateChoice(states.Select(state => state switch
        {
            EffectState.On => Say("从这一拍起一直有效", "From this beat on", "この拍からずっと"),
            EffectState.Moment => Say("只持续一小段时间", "Only for a moment", "少しの間だけ"),
            _ => Say("恢复原样", "Back to normal", "元に戻す")
        }), Array.IndexOf(states, command.State));
        choice.SelectionChanged += (_, _) =>
        {
            if (showing) return;
            command.State = states[choice.SelectedIndex];
            if (command.State == EffectState.Moment && command["time"].Length == 0) command["time"] = "4:1";
            foreach (var parameter in command.Effect.Parameters)
                if (command.State != EffectState.Off && !parameter.Optional && command[parameter.Name].Length == 0)
                    command[parameter.Name] = parameter.Default;
            // The list is still closing while it reports the choice.
            Dispatcher.InvokeAsync(ShowRows, DispatcherPriority.Background);
            Changed();
        };
        var row = CreateRow(Say("作用", "Effect", "効果"));
        Place(row, choice, 1);
        rows.Children.Add(row);
    }

    private TextBox CreateField(string text)
    {
        var field = new TextBox { Text = text, Margin = new Thickness(8, 0, 0, 0) };
        SessionTheme.Input(field);
        field.Margin = new Thickness(8, 0, 0, 0);
        return field;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private (Slider, TextBox) CreateNumber(Grid row, double minimum, double maximum, double step, string text)
    {
        var slider = SessionTheme.PlaybackSlider();
        slider.Minimum = minimum; slider.Maximum = maximum;
        slider.TickFrequency = step; slider.SmallChange = step; slider.IsSnapToTickEnabled = true;
        slider.VerticalAlignment = VerticalAlignment.Center;
        slider.Value = TryNumber(text, out var value) ? Math.Clamp(value, minimum, maximum) : Math.Clamp(0, minimum, maximum);
        var field = CreateField(text);
        Place(row, slider, 1); Place(row, field, 2);
        return (slider, field);
    }

    /// <summary>Slider and field show one value; numbers beyond the slider can be typed.</summary>
    private void Join(Slider slider, TextBox field, bool mayBeEmpty, Action<string> set)
    {
        slider.ValueChanged += (_, _) =>
        {
            if (showing) return;
            showing = true;
            field.Text = EffectTime.Number(slider.Value);
            showing = false;
            set(field.Text);
        };
        field.TextChanged += (_, _) =>
        {
            if (showing) return;
            var text = field.Text.Trim();
            if (!TryNumber(text, out var value) && !(mayBeEmpty && text.Length == 0)) return;
            showing = true;
            slider.Value = Math.Clamp(value, slider.Minimum, slider.Maximum);
            showing = false;
            set(text);
        };
    }

    private void AddSlider(EffectParameter parameter)
    {
        var row = CreateRow(parameter.Label.For(language), 76, 64);
        var hint = parameter.Hint.For(language);
        if (!string.IsNullOrEmpty(hint)) { row.ToolTip = hint; row.Background = Brushes.Transparent; }
        var (slider, field) = CreateNumber(row, parameter.Minimum, parameter.Maximum, parameter.Step, command[parameter.Name]);
        Join(slider, field, parameter.Optional, text => Set(parameter.Name, text));
        rows.Children.Add(row);
    }

    private void AddTime(EffectParameter parameter)
    {
        var label = parameter.Name != "time" ? parameter.Label.For(language) : command.State switch
        {
            EffectState.On => Say("变化用时", "Takes", "変化の時間"),
            EffectState.Moment => Say("持续多久", "Lasts", "続く時間"),
            _ => Say("恢复用时", "Takes", "戻る時間")
        };
        var row = CreateRow(label, 76, 64, 76);
        var inBeats = EffectTime.TryBeats(command[parameter.Name], out var beats);
        var (slider, field) = CreateNumber(row, 0, inBeats ? 8 : 5, inBeats ? 0.25 : 0.05,
            inBeats ? EffectTime.Number(beats) : command[parameter.Name].Length > 0 ? command[parameter.Name] : "0");
        var unit = CreateChoice(new[] { Say("秒", "sec", "秒"), Say("拍", "beats", "拍") }, inBeats ? 1 : 0);
        unit.Margin = new Thickness(6, 0, 0, 0);
        Place(row, unit, 3);
        void SetTime(string text)
        {
            TryNumber(text, out var value);
            var optional = command.State != EffectState.Moment;
            Set(parameter.Name, value <= 0 && optional ? "" : unit.SelectedIndex == 1 ? EffectTime.Beats(value) : text);
        }
        Join(slider, field, false, SetTime);
        unit.SelectionChanged += (_, _) =>
        {
            if (showing) return;
            showing = true;
            var beatsNow = unit.SelectedIndex == 1;
            slider.Maximum = beatsNow ? 8 : 5;
            slider.TickFrequency = beatsNow ? 0.25 : 0.05;
            slider.Value = beatsNow ? 1 : 0.5;
            field.Text = EffectTime.Number(slider.Value);
            showing = false;
            SetTime(field.Text);
        };
        if (command.IsCaption && parameter.Name == "duration")
        {
            row.ToolTip = Say("0 = 一直显示，直到下一条字幕", "0 keeps it until the next caption", "0 なら次の字幕まで表示します");
            row.Background = Brushes.Transparent;
        }
        rows.Children.Add(row);
    }

    private void AddColor(EffectParameter parameter)
    {
        var swatches = new WrapPanel();
        var palette = new ColorPalettePanel();
        foreach (var color in Swatches)
        {
            var swatch = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 6, 6),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = color,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + color)) };
            swatch.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            swatch.MouseLeftButtonDown += (_, _) => palette.Text = color;
            swatches.Children.Add(swatch);
        }
        var row = CreateRow(parameter.Label.For(language));
        ((FrameworkElement)row.Children[0]).VerticalAlignment = VerticalAlignment.Top;
        Place(row, swatches, 1);
        row.Margin = new Thickness(0);
        rows.Children.Add(row);
        var controls = palette.TakeControls();
        palette.Text = command[parameter.Name].TrimStart('#') is { Length: 6 } now ? now : parameter.Default;
        palette.Picked += () => Set(parameter.Name, palette.Text);
        rows.Children.Add(controls);
    }

    private void AddCheck(EffectParameter parameter)
    {
        var start = parameter.Default == "True";
        var check = CreateCheck(parameter.Label.For(language), bool.TryParse(command[parameter.Name], out var on) ? on : start);
        check.Margin = new Thickness(76, 0, 0, 8);
        check.Click += (_, _) => Set(parameter.Name, check.IsChecked == start ? "" : check.IsChecked == true ? "True" : "False");
        rows.Children.Add(check);
    }

    private void AddText(EffectParameter parameter)
    {
        var field = CreateField(command[parameter.Name][1..^1].Replace("\\\"", "\""));
        field.Margin = new Thickness(0);
        field.TextChanged += (_, _) => Set(parameter.Name, "\"" + field.Text.Replace("\"", "\\\"") + "\"");
        var row = CreateRow(parameter.Label.For(language));
        Place(row, field, 1);
        rows.Children.Add(row);
    }

    private void AddStyle(EffectParameter parameter)
    {
        var styles = EffectCatalog.CaptionStyles;
        var choice = CreateChoice(styles.Select(style => style.Label.For(language)),
            command[parameter.Name].Equals("Typewriter", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        choice.SelectionChanged += (_, _) => Set(parameter.Name, styles[choice.SelectedIndex].Value);
        var row = CreateRow(parameter.Label.For(language));
        Place(row, choice, 1);
        rows.Children.Add(row);
    }

    private void AddTargets()
    {
        var row = CreateRow(Say("只对", "Only for", "対象"));
        ((FrameworkElement)row.Children[0]).VerticalAlignment = VerticalAlignment.Top;
        var checks = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        foreach (var target in command.Grammar.targets)
        {
            var check = CreateCheck(EffectCatalog.Targets[target].For(language), command.Targets.Contains(target));
            check.MinWidth = 96;
            check.Margin = new Thickness(0, 0, 6, 6);
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true) command.Targets.Add(target); else command.Targets.Remove(target);
                Changed();
            };
            checks.Children.Add(check);
        }
        Place(row, checks, 1);
        rows.Children.Add(row);
        var hint = SessionTheme.Text(Say("都不勾就是所有普通音符。地雷、噪域要单独勾。",
            "None ticked means all ordinary notes. Mines and noise zones have to be ticked.",
            "何も選ばなければ通常のノーツすべて。地雷とノイズ領域は個別に選びます。"), muted: true, size: 12);
        hint.Margin = new Thickness(76, 0, 0, 8);
        rows.Children.Add(hint);
    }
}
