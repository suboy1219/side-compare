using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace SideCompare.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private string _leftPath = string.Empty;
    private string _rightPath = string.Empty;
    private string _leftTitle = "未选择文件";
    private string _rightTitle = "未选择文件";
    private string _leftMeta = string.Empty;
    private string _rightMeta = string.Empty;
    private string _leftNotice = "把文件拖到这里，或点击「打开左侧」";
    private string _rightNotice = "把文件拖到这里，或点击「打开右侧」";
    private bool _showLeftNotice = true;
    private bool _showRightNotice = true;
    private IReadOnlyList<object> _rows = Array.Empty<object>();
    private double _contentWidth = 640;
    private string _statusText = "选择两个文件后开始对比";
    private string _hunkText = string.Empty;
    private Brush _statusColor = new SolidColorBrush(Color.FromRgb(0x8A, 0x91, 0x99));
    private bool _isBusy;
    private bool _hasDiff;
    private bool _isHexMode;
    private bool _leftDirty;
    private bool _rightDirty;
    private bool _ignoreWhitespace;
    private bool _ignoreCase;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string LeftPath
    {
        get => _leftPath;
        set => Set(ref _leftPath, value);
    }

    public string RightPath
    {
        get => _rightPath;
        set => Set(ref _rightPath, value);
    }

    public string LeftTitle
    {
        get => _leftTitle;
        set => Set(ref _leftTitle, value);
    }

    public string RightTitle
    {
        get => _rightTitle;
        set => Set(ref _rightTitle, value);
    }

    public string LeftMeta
    {
        get => _leftMeta;
        set => Set(ref _leftMeta, value);
    }

    public string RightMeta
    {
        get => _rightMeta;
        set => Set(ref _rightMeta, value);
    }

    public string LeftNotice
    {
        get => _leftNotice;
        set => Set(ref _leftNotice, value);
    }

    public string RightNotice
    {
        get => _rightNotice;
        set => Set(ref _rightNotice, value);
    }

    public bool ShowLeftNotice
    {
        get => _showLeftNotice;
        set => Set(ref _showLeftNotice, value);
    }

    public bool ShowRightNotice
    {
        get => _showRightNotice;
        set => Set(ref _showRightNotice, value);
    }

    public IReadOnlyList<object> Rows
    {
        get => _rows;
        set => Set(ref _rows, value);
    }

    public double ContentWidth
    {
        get => _contentWidth;
        set => Set(ref _contentWidth, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => Set(ref _statusText, value);
    }

    public string HunkText
    {
        get => _hunkText;
        set => Set(ref _hunkText, value);
    }

    public Brush StatusColor
    {
        get => _statusColor;
        set => Set(ref _statusColor, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (Set(ref _isBusy, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCopy)));
            }
        }
    }

    public bool HasDiff
    {
        get => _hasDiff;
        set
        {
            if (Set(ref _hasDiff, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCopy)));
            }
        }
    }

    public bool IsHexMode
    {
        get => _isHexMode;
        set
        {
            if (Set(ref _isHexMode, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTextMode)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCopy)));
            }
        }
    }

    public bool IsTextMode => !_isHexMode;

    public bool LeftDirty
    {
        get => _leftDirty;
        set => Set(ref _leftDirty, value);
    }

    public bool RightDirty
    {
        get => _rightDirty;
        set => Set(ref _rightDirty, value);
    }

    public bool CanCopy => _hasDiff && !_isBusy && !_isHexMode;

    public bool IgnoreWhitespace
    {
        get => _ignoreWhitespace;
        set => Set(ref _ignoreWhitespace, value);
    }

    public bool IgnoreCase
    {
        get => _ignoreCase;
        set => Set(ref _ignoreCase, value);
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
