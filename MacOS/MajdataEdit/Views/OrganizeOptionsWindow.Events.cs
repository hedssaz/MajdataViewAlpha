using WPFLocalizeExtension.Engine;

namespace MajdataEdit;

public partial class OrganizeOptionsWindow
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        Title = LocalizeDictionary.Instance["AutoOrganize"];
    }
}
