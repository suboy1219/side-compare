using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using SideCompare.Directories;

namespace SideCompare.ViewModels;

public sealed class DirectoryViewModel : INotifyPropertyChanged
{
    private string _leftPath = string.Empty;
    private string _rightPath = string.Empty;
    private string _leftTitle = "左侧目录";
    private string _rightTitle = "右侧目录";
    private string _leftMeta = string.Empty;
    private string _rightMeta = string.Empty;
    private IReadOnlyList<DirRow> _rows = Array.Empty<DirRow>();
    private string _statusText = "选择左右两个目录开始对比";
    private string _detailText = string.Empty;
    private string _filterText = FileFilter.DefaultText;
    private Brush _statusColor = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
    private bool _isBusy;
    private bool _onlyDifferences;
    private bool _showEmptyNotice = true;
    private string _emptyNotice = "左侧选一个目录，右侧选一个目录，然后开始对比";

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

    public IReadOnlyList<DirRow> Rows
    {
        get => _rows;
        set => Set(ref _rows, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => Set(ref _statusText, value);
    }

    public string DetailText
    {
        get => _detailText;
        set => Set(ref _detailText, value);
    }

    public string FilterText
    {
        get => _filterText;
        set => Set(ref _filterText, value);
    }

    public Brush StatusColor
    {
        get => _statusColor;
        set => Set(ref _statusColor, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => Set(ref _isBusy, value);
    }

    public bool OnlyDifferences
    {
        get => _onlyDifferences;
        set => Set(ref _onlyDifferences, value);
    }

    public bool ShowEmptyNotice
    {
        get => _showEmptyNotice;
        set => Set(ref _showEmptyNotice, value);
    }

    public string EmptyNotice
    {
        get => _emptyNotice;
        set => Set(ref _emptyNotice, value);
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
