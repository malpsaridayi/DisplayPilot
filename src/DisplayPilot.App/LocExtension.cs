using System.ComponentModel;
using System.Windows.Data;
using Binding = System.Windows.Data.Binding;
using System.Windows.Markup;
using DisplayPilot.Core;

namespace DisplayPilot.App;

/// <summary>XAML'in dil değişince kendini yenilemesi için metinleri indeksleyici üzerinden sunar.</summary>
internal sealed class LocSource : INotifyPropertyChanged
{
    internal static LocSource Instance { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
    public string this[string key] => Loc.T(key);
    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
}

/// <summary>Kullanım: Text="{l:Loc anahtar}" — metin seçili dile göre gelir ve dil değişince güncellenir.</summary>
[MarkupExtensionReturnType(typeof(string))]
internal sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = LocSource.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}