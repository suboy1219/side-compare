using System.Windows;
using System.Windows.Controls;
using SideCompare.Diff;

namespace SideCompare.Ui;

public sealed class CompareRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? TextTemplate { get; set; }

    public DataTemplate? HexTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        return item is HexRow ? HexTemplate : TextTemplate;
    }
}
