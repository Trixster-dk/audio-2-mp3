using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Markup;

namespace Audio2MP3;

/// <summary>Language texts from the embedded JSON files. Falls back to English, then to the key.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static readonly (string Code, string Name)[] Languages =
    {
        ("da", "Dansk"), ("en", "English"), ("de", "Deutsch"), ("no", "Norsk"),
    };

    // must come after Languages: the constructor uses it
    public static Loc Instance { get; } = new();

    private readonly Dictionary<string, Dictionary<string, string>> _all = new();
    private Dictionary<string, string> _current = new();
    private Dictionary<string, string> _fallback = new();

    public string Code { get; private set; } = "en";

    public event PropertyChangedEventHandler? PropertyChanged;

    private Loc()
    {
        var asm = Assembly.GetExecutingAssembly();
        foreach (var (code, _) in Languages)
        {
            using var stream = asm.GetManifestResourceStream($"lang.{code}.json");
            if (stream == null) continue;
            _all[code] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new();
        }
        _fallback = _all.GetValueOrDefault("en") ?? new();
    }

    public static string DetectSystemLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
        {
            "da" => "da",
            "de" => "de",
            "nb" or "nn" or "no" => "no",
            _ => "en",
        };

    public void SetLanguage(string code)
    {
        if (!_all.ContainsKey(code)) code = "en";
        Code = code;
        _current = _all.GetValueOrDefault(code) ?? new();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    public string this[string key] =>
        _current.TryGetValue(key, out var v) ? v :
        _fallback.TryGetValue(key, out var f) ? f : key;

    public string F(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, this[key], args);
}

/// <summary>XAML: Text="{l:Loc add_files}" - updates live when the language changes.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class LocExtension : MarkupExtension
{
    public string Key { get; set; } = "";

    public LocExtension() { }
    public LocExtension(string key) => Key = key;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
        return binding.ProvideValue(serviceProvider);
    }
}

/// <summary>An entry for a ComboBox whose text can be localized.</summary>
public sealed class Choice : INotifyPropertyChanged
{
    private readonly string? _locKey;
    private readonly string _text;

    public Choice(string value, string? locKey, string? text = null)
    {
        Value = value;
        _locKey = locKey;
        _text = text ?? value;
        if (locKey != null)
            Loc.Instance.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
    }

    public string Value { get; }
    public string Display => _locKey != null ? Loc.Instance[_locKey] : _text;

    public event PropertyChangedEventHandler? PropertyChanged;
}
