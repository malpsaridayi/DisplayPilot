using DisplayPilot.Core;
using System.ComponentModel;

namespace DisplayPilot.App;

/// <summary>Monitör Seçimi'ndeki bir kartın verisi. Ad, model ve UID kayıtlı kimlikten ve Windows'tan gelir.</summary>
internal sealed class MonitorTile : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _model = "";
    private string _uid = "";
    private double _screenWidth = 118;

    internal MonitorTile(string screenId, string name)
    {
        ScreenId = screenId;
        Name = name;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Kullanıcı seçimi değiştirdiğinde (kod tarafından yapılan güncellemeler dahil) tetiklenir.</summary>
    internal event Action<MonitorTile>? SelectionChanged;

    public string ScreenId { get; }
    public string Name { get; }

    public string Model
    {
        get => _model;
        set { if (_model != value) { _model = value; Raise(nameof(Model)); Raise(nameof(Detail)); Raise(nameof(AutomationName)); } }
    }

    public string Uid
    {
        get => _uid;
        set { if (_uid != value) { _uid = value; Raise(nameof(Uid)); Raise(nameof(Detail)); Raise(nameof(AutomationName)); } }
    }

    /// <summary>Çizimin genişliği; monitörün en-boy oranına göre belirlenir (yükseklik sabit).</summary>
    public double ScreenWidth
    {
        get => _screenWidth;
        set { if (Math.Abs(_screenWidth - value) > 0.5) { _screenWidth = value; Raise(nameof(ScreenWidth)); } }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            Raise(nameof(IsSelected));
            SelectionChanged?.Invoke(this);
        }
    }

    public string Detail => string.IsNullOrEmpty(Uid) ? Model : $"{Model} · {Uid}";
    public string AutomationName => Loc.F("tile_aut", Name, Detail);

    private void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
