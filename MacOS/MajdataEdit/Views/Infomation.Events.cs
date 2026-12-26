namespace MajdataEdit;

public partial class Infomation
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        Loaded += InfomationWindow_Loaded;
        SaltImage.MouseDown += SaltImage_MouseDown;
    }
}
