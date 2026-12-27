using System.Windows.Controls;

namespace MajdataEdit;

public partial class RecordVideoWindow
{
    // The preview in the editor's window has the size of its pane, which nobody means by "current".
    private void ChooseExportSize()
    {
        void Offer() => ((ComboBoxItem)ResolutionBox.Items[0]!).IsVisible = !main.PreviewIsInside;
        Offer();
        ResolutionBox.DropDownOpened += (_, _) => Offer();
        if (!main.PreviewIsInside || exportGif) return;
        var (width, height) = (main.editorSetting!.ExportWidth, main.editorSetting.ExportHeight);
        var known = ResolutionBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Content as string == $"{width} × {height}");
        ResolutionBox.SelectedItem = known ?? ResolutionBox.Items[^1];
        CustomResolutionBox.IsVisible = known == null;
        if (known == null) CustomResolutionBox.Text = $"{width} × {height}";
    }

    private void RememberExportSize(int width, int height)
    {
        if (exportGif || width == 0) return;
        (main.editorSetting!.ExportWidth, main.editorSetting.ExportHeight) = (width, height);
        main.SaveEditorSetting();
    }
}
