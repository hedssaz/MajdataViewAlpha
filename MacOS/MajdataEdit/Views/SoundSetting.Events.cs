using WPFLocalizeExtension.Engine;

namespace MajdataEdit;

public partial class SoundSetting
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        Title = LocalizeDictionary.Instance["SoundSettings"];
        Loaded += SoundSettingWindow_Loaded;
        Closing += SoundSettingWindow_Closing;
    }
}
