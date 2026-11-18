using System.Windows;
using SideCompare.Directories;

namespace SideCompare;

public partial class CompareTypeNameWindow : Window
{
    private readonly HashSet<string> _reservedNames;

    public CompareTypeNameWindow(string suggestedName, IEnumerable<string> reservedNames)
    {
        InitializeComponent();
        _reservedNames = new HashSet<string>(reservedNames, StringComparer.OrdinalIgnoreCase)
        {
            CompareTypeCatalog.CustomName
        };
        NameBox.Text = suggestedName;
        NameBox.TextChanged += (_, _) => ShowError(null);
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    public string TypeName => NameBox.Text.Trim();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string name = TypeName;
        if (name.Length == 0)
        {
            ShowError("请输入类型名称");
            return;
        }

        if (_reservedNames.Contains(name))
        {
            ShowError("该名称已被内置类型或「自定义」占用");
            return;
        }

        DialogResult = true;
    }

    private void ShowError(string? message)
    {
        ErrorText.Text = message ?? string.Empty;
        ErrorText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
