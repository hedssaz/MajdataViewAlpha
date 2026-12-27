namespace MajdataEdit.Effects;

internal readonly record struct Words(string Chinese, string English, string Japanese)
{
    public override string ToString() => $"{Chinese} {English} {Japanese}";
    internal string For(string language) => language switch { "en" => English, "ja" => Japanese, _ => Chinese };
}

internal enum EffectInput { Slider, Color, Time, Check, Text, Choice, Hidden }

/// <summary>One argument. The name is the one that TEXT knows; elsewhere only the order counts.</summary>
internal sealed record EffectParameter(string Name, EffectInput Input, Words Label, string Default = "",
    double Minimum = 0, double Maximum = 1, double Step = 0.01, bool Optional = false, Words Hint = default);

internal sealed record EffectDefinition(string Name, int Category, Words Title, Words Summary,
    EffectParameter[] Parameters, bool Loop = false);

/// <summary>What the panel offers: the grammar knows the syntax, this table the ranges, starting values and words.</summary>
internal static class EffectCatalog
{
    internal static readonly Words[] Categories =
    {
        new("速度", "Speed", "速度"), new("颜色", "Colour", "色"), new("明暗", "Light", "明暗"),
        new("镜头", "Camera", "カメラ"), new("滤镜", "Filter", "フィルター"), new("字幕", "Caption", "字幕")
    };

    private static readonly Words Strength = new("强度", "Strength", "強さ");
    private static readonly Words Scale = new("倍率", "Factor", "倍率");
    private static readonly Words Angle = new("角度", "Angle", "角度");
    private static readonly Words Darkness = new("遮暗值", "Darkness", "暗さ");

    private static EffectParameter Amount(Words label, string start, double minimum, double maximum, double step = 0.01) =>
        new("amount", EffectInput.Slider, label, start, minimum, maximum, step);
    private static EffectParameter Time(string start = "") => new("time", EffectInput.Time, default, start, Optional: true);
    private static EffectParameter Flag(string start, Words label) =>
        new("flag", EffectInput.Check, label, start, Optional: true);
    private static EffectParameter Hidden(string name) => new(name, EffectInput.Hidden, default, Optional: true);

    private static readonly Words BackgroundToo = new("背景一起动", "Move the background too", "背景も動かす");

    internal static readonly EffectDefinition[] All =
    {
        new("SV", 0, new("真实滚动速度", "True scroll velocity", "実スクロール速度"),
            new("从这一拍起，画面上的音符一起变速。1 是原速，0 停住，负数倒着走。",
                "From this beat all notes on screen speed up or slow down together. 1 is normal, 0 stops, negative runs backwards.",
                "この拍から画面上のノーツがまとめて速く、または遅くなります。1 は等速、0 は停止、負の値は逆走です。"),
            new[] { Amount(Scale, "0.5", -2, 4, 0.05) }, Loop: true),
        new("HS", 0, new("传统下落速度", "Traditional fall speed", "従来の落下速度"),
            new("只影响这一拍之后的音符，已经在路上的不变。数字越大落得越快。",
                "Only for notes from this beat on; notes already on their way keep their speed. Larger falls faster.",
                "この拍以降のノーツだけに効き、すでに落ちているノーツは変わりません。大きいほど速く落ちます。"),
            new[] { Amount(Scale, "2", 0.1, 5, 0.05) }, Loop: true),
        new("COLOR", 1, new("音符颜色", "Note color", "ノーツ色"),
            new("从这一拍起给音符染色。", "Tints the notes from this beat on.", "この拍以降のノーツに色を付けます。"),
            new[] { new EffectParameter("amount", EffectInput.Color, new("颜色", "Colour", "色"), "FF6699") }),
        new("ALPHA", 1, new("音符透明度", "Note opacity", "ノーツ透明度"),
            new("0 完全看不见，1 是原样。", "0 is invisible, 1 is normal.", "0 で見えなくなり、1 が通常です。"),
            new[] { Amount(new("不透明度", "Opacity", "不透明度"), "0.4", 0, 1) }),
        new("SIZE", 1, new("音符尺寸", "Note scale", "ノーツサイズ"),
            new("从这一拍起放大或缩小音符，1 是原大小。", "Makes notes from this beat on larger or smaller; 1 is normal.",
                "この拍以降のノーツを拡大・縮小します。1 が通常です。"),
            new[] { Amount(Scale, "1.5", 0.1, 4, 0.05) }),
        new("INNERBRIGHTNESS", 2, new("内圈亮度", "Inner darkness", "内側の遮暗"),
            new("让判定圈里面的背景变暗，0 最亮，1 全黑。", "Darkens the background inside the ring; 0 is bright, 1 is black.",
                "判定円の内側の背景を暗くします。0 が最も明るく、1 で真っ黒です。"),
            new[] { Amount(Darkness, "0.8", 0, 1), Time("0.5") }),
        new("OUTERBRIGHTNESS", 2, new("外圈亮度", "Outer darkness", "外周の遮暗"),
            new("让判定圈外面的背景变暗，0 最亮，1 全黑。", "Darkens the background outside the ring; 0 is bright, 1 is black.",
                "判定円の外側の背景を暗くします。0 が最も明るく、1 で真っ黒です。"),
            new[] { Amount(Darkness, "0.8", 0, 1), Time("0.5") }),
        new("VIGNETTE", 2, new("黑角", "Vignette", "ビネット"),
            new("从画面四周往中间变黑，越大黑得越往里。", "Blackens the picture from the edge inwards; larger reaches further in.",
                "画面の周辺から中央へ黒くします。大きいほど内側まで届きます。"),
            new[] { Amount(Strength, "0.4", 0, 1), Time("0.5"), Flag("True", new("边缘柔和", "Soft edge", "縁をぼかす")) }),
        new("BRIGHTNESS", 2, new("增加亮度", "Brightness", "明るさ"),
            new("把整个画面提亮，0 是原样。", "Brightens the whole picture; 0 is normal.", "画面全体を明るくします。0 が通常です。"),
            new[] { Amount(Strength, "0.5", 0, 3, 0.05), Time("0.5") }),
        new("ZOOM", 3, new("缩放", "Zoom", "ズーム"),
            new("放大或缩小整个盘面，1 是原大小。", "Zooms the playfield in or out; 1 is normal.", "盤面全体を拡大・縮小します。1 が通常です。"),
            new[] { Amount(Scale, "1.2", 0.1, 4, 0.05), Time("0.5") }),
        new("ROTATE", 3, new("旋转", "Rotate", "回転"),
            new("绕中心转动盘面，单位是度。", "Turns the playfield around its centre, in degrees.", "盤面を中心の周りに回します（度）。"),
            new[] { Amount(Angle, "30", -180, 180, 1), Time("0.5"), Flag("False", BackgroundToo) }),
        new("MOVE", 3, new("平移", "Move", "移動"),
            new("把盘面推向一边，0.1 约是画面的十分之一。", "Shifts the playfield; 0.1 is about a tenth of the picture.",
                "盤面をずらします。0.1 で画面の約 1/10 です。"),
            new[]
            {
                new EffectParameter("x", EffectInput.Slider, new("左右", "Sideways", "左右"), "0.1", -1, 1,
                    Hint: new("正数往右，负数往左", "Positive is to the right", "正の値で右へ")),
                new EffectParameter("y", EffectInput.Slider, new("上下", "Up / down", "上下"), "0.1", -1, 1,
                    Hint: new("正数往上，负数往下", "Positive is up", "正の値で上へ")),
                Time("0.5"), Flag("False", BackgroundToo)
            }),
        new("SHAKE", 3, new("镜头震动", "Camera shake", "カメラの振動"),
            new("让画面抖起来。", "Shakes the picture.", "画面を揺らします。"),
            new[]
            {
                Amount(Strength, "1", 0, 4, 0.05),
                new EffectParameter("frequency", EffectInput.Slider, new("快慢", "Frequency", "速さ"), "12", 1, 40, 1),
                new EffectParameter("angle", EffectInput.Slider, new("方向", "Direction", "方向"), "", -180, 180, 1, true,
                    new("留空就往四面抖；0 是左右，90 是上下。", "Empty shakes in all directions; 0 is sideways, 90 up and down.",
                        "空欄なら全方向、0 は左右、90 は上下に揺れます。")),
                Time()
            }, Loop: true),
        new("HUE", 4, new("色相", "Hue", "色相"),
            new("把画面里所有颜色一起转，180 度正好变成反色调。", "Turns all colours of the picture; 180 degrees gives the opposite hues.",
                "画面の色をまとめて回します。180 度で反対の色になります。"),
            new[] { Amount(Angle, "90", -180, 180, 1), Time("0.5") }),
        new("SATURATION", 4, new("去饱和", "Saturation", "彩度"),
            new("画面慢慢失去颜色，1 就是黑白。", "Takes the colour out of the picture; 1 is black and white.",
                "画面の色を抜きます。1 で白黒になります。"),
            new[] { Amount(Strength, "1", 0, 1), Time("0.5") }),
        new("GAUSSIAN", 4, new("高斯模糊", "Gaussian blur", "ガウスぼかし"),
            new("整个画面变糊，越大越糊。", "Blurs the picture; larger is softer.", "画面をぼかします。大きいほど強くなります。"),
            new[] { Amount(Strength, "4", 0, 8, 0.1), Time("0.5") }),
        new("GLITCH", 4, new("故障错位", "Glitch displacement", "グリッチずれ"),
            new("画面像信号不好一样横向错位。", "Tears the picture sideways like a bad signal.", "電波が乱れたように画面が横にずれます。"),
            new[] { Amount(Strength, "1", 0, 1), Time() }, Loop: true),
        new("TEXT", 5, new("字幕", "Captions", "字幕"),
            new("在画面上写一行字，到时间自己消失。", "Writes on the picture and disappears after its time.",
                "画面に文字を出し、時間が来ると消えます。"),
            new[]
            {
                new EffectParameter("content", EffectInput.Text, new("内容", "Text", "内容"), "\"字幕\""),
                new EffectParameter("duration", EffectInput.Time, new("显示多久", "Shown for", "表示時間"), "2", Optional: true),
                new EffectParameter("x", EffectInput.Slider, new("左右", "Sideways", "左右"), "0", -0.5, 0.5, Optional: true,
                    Hint: new("0 在正中，正数往右", "0 is the middle, positive is to the right", "0 が中央、正の値で右へ")),
                new EffectParameter("y", EffectInput.Slider, new("上下", "Up / down", "上下"), "0", -0.5, 0.5, Optional: true,
                    Hint: new("0 在正中，正数往下", "0 is the middle, positive is down", "0 が中央、正の値で下へ")),
                new EffectParameter("size", EffectInput.Slider, new("字号", "Size", "サイズ"), "60", 8, 200, 1, true),
                Hidden("font"), Hidden("index"),
                new EffectParameter("style", EffectInput.Choice, new("出现方式", "Appears", "出し方"), "Fade", Optional: true),
                new EffectParameter("transition", EffectInput.Time, new("出现用时", "Takes", "出る時間"), "0.3", Optional: true),
                new EffectParameter("color", EffectInput.Color, new("颜色", "Colour", "色"), "FFFFFF", Optional: true),
                new EffectParameter("origin", EffectInput.Hidden, default, "Center", Optional: true)
            })
    };

    internal static readonly (string Value, Words Label)[] CaptionStyles =
    {
        ("Fade", new("淡入", "Fade in", "フェード")), ("Typewriter", new("打字机", "Typewriter", "タイプライター"))
    };

    internal static readonly Dictionary<string, Words> Targets = new()
    {
        ["tap"] = new("Tap", "Tap", "Tap"), ["each"] = new("双押", "Each", "Each"), ["hold"] = new("Hold", "Hold", "Hold"),
        ["slide"] = new("星星轨迹", "Slide path", "スライド軌道"), ["star"] = new("星星头", "Star head", "スター"),
        ["break"] = new("绝赞", "Break", "Break"), ["mine"] = new("地雷", "Mine", "地雷"), ["touch"] = new("Touch", "Touch", "Touch"),
        ["touchhold"] = new("Touch Hold", "Touch Hold", "Touch Hold"), ["slidestar"] = new("滑动的星星", "Moving star", "動く星"),
        ["blockarea"] = new("噪域", "Noise zone", "ノイズ領域"), ["tapline"] = new("引导线", "Guide line", "ガイド線")
    };

    internal static EffectDefinition? Find(string name) =>
        All.FirstOrDefault(effect => effect.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
