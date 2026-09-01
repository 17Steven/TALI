using Microsoft.Maui.Controls;

namespace Tali.Mobile;

public static class UiExtensions
{
    public static T Column<T>(this T view, int column) where T : BindableObject
    {
        Grid.SetColumn(view, column);
        return view;
    }

    public static T Row<T>(this T view, int row) where T : BindableObject
    {
        Grid.SetRow(view, row);
        return view;
    }

    public static T ColumnSpan<T>(this T view, int span) where T : BindableObject
    {
        Grid.SetColumnSpan(view, span);
        return view;
    }

    public static T CenterVertical<T>(this T view) where T : View
    {
        view.VerticalOptions = LayoutOptions.Center;
        return view;
    }
}
