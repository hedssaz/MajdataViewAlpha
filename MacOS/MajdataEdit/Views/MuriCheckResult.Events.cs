using WPFLocalizeExtension.Engine;

namespace MajdataEdit;

public partial class MuriCheckResult
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        Title = LocalizeDictionary.Instance["DetResult"];
    }
}
