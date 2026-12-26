using WPFLocalizeExtension.Engine;

namespace MajdataMac;

// The menu that carries the program's name. Avalonia builds it in English, with its own about box
// and an unusual shortcut for "Hide Others".
internal static class AppMenu
{
    private static readonly Dictionary<string, (string Chinese, string Japanese)> titles = new()
    {
        ["About MajdataEdit"] = ("关于 MajdataEdit", "MajdataEditについて"),
        ["Services"] = ("服务", "サービス"),
        ["Hide MajdataEdit"] = ("隐藏 MajdataEdit", "MajdataEditを隠す"),
        ["Hide Others"] = ("隐藏其他", "ほかを隠す"),
        ["Show All"] = ("全部显示", "すべてを表示"),
        ["Quit MajdataEdit"] = ("退出 MajdataEdit", "MajdataEditを終了")
    };

    internal static void Prepare()
    {
        using var pool = new Cocoa.Pool();
        var application = Cocoa.Send(Cocoa.Class("NSApplication"), "sharedApplication");
        var bar = Cocoa.Send(application, "mainMenu");
        if (bar == IntPtr.Zero || Cocoa.SendInteger(bar, "numberOfItems") == 0) return;
        var menu = Cocoa.Send(Cocoa.SendIndex(bar, "itemAtIndex:", 0), "submenu");
        var language = LocalizeDictionary.Instance.Culture.TwoLetterISOLanguageName;
        for (nint index = 0; index < Cocoa.SendInteger(menu, "numberOfItems"); index++)
        {
            var item = Cocoa.SendIndex(menu, "itemAtIndex:", index);
            var title = Cocoa.Read(Cocoa.Send(item, "title"));
            if (title == "About Avalonia")
            {
                title = "About MajdataEdit";
                Cocoa.Send(item, "setTarget:", application);
                Cocoa.Send(item, "setAction:", Cocoa.Selector("orderFrontStandardAboutPanel:"));
            }
            else if (title == "Quit") title = "Quit MajdataEdit";
            else if (title == "Hide Others") Cocoa.Send(item, "setKeyEquivalent:", Cocoa.Text("h"));
            if (title == null || !titles.TryGetValue(title, out var translated)) continue;
            Cocoa.Send(item, "setTitle:", Cocoa.Text(language switch { "zh" => translated.Chinese, "ja" => translated.Japanese, _ => title }));
        }
    }
}
