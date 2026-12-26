using WPFLocalizeExtension.Engine;

namespace MajdataEdit;

public partial class MuriCheck
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        Title = LocalizeDictionary.Instance["MapMuriDetc"];
        Loaded += Window_Loaded;
        Window_Initialized(this, EventArgs.Empty);
    }
}
