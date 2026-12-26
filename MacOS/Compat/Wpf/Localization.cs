using System.ComponentModel;
using System.Globalization;
using System.Resources;
using Avalonia.Metadata;

[assembly: XmlnsDefinition("http://wpflocalizeextension.codeplex.com", "WPFLocalizeExtension.Extensions")]

namespace WPFLocalizeExtension.Engine
{
    // Strings come from Langs/*.resx; bindings created by Loc re-read them when Culture changes.
    public sealed class LocalizeDictionary : INotifyPropertyChanged
    {
        public static LocalizeDictionary Instance { get; } = new();
        // Upstream XAML spells one key differently from the resource file.
        private readonly ResourceManager resources = new("MajdataEdit.Langs.Langs", typeof(LocalizeDictionary).Assembly) { IgnoreCase = true };
        private CultureInfo culture = CultureInfo.CurrentUICulture;

        public event PropertyChangedEventHandler? PropertyChanged;
        public bool SetCurrentThreadCulture { get; set; }
        public CultureInfo Culture
        {
            get => culture;
            set
            {
                if (Equals(culture, value)) return;
                culture = value;
                if (SetCurrentThreadCulture) Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = value;
                PropertyChanged?.Invoke(this, new(nameof(Culture)));
                PropertyChanged?.Invoke(this, new("Item"));
                PropertyChanged?.Invoke(this, new("Item[]"));
            }
        }
        public string this[string key] => resources.GetString(key, culture) ?? "Key: " + key;
    }
}

namespace WPFLocalizeExtension.Extensions
{
    using WPFLocalizeExtension.Engine;

    public sealed class LocExtension(string key)
    {
        public LocExtension() : this("") { }
        public string Key { get; set; } = key;
        public BindingBase ProvideValue(IServiceProvider services) =>
            new Binding($"[{Key}]") { Source = LocalizeDictionary.Instance, Mode = BindingMode.OneWay };
    }
}
