using System.Windows;
using System.Windows.Media;

namespace Ars;

public static class StudioTheme
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive", typeof(bool), typeof(StudioTheme), new FrameworkPropertyMetadata(false));

    public static bool GetIsActive(DependencyObject element) => (bool)element.GetValue(IsActiveProperty);
    public static void SetIsActive(DependencyObject element, bool value) => element.SetValue(IsActiveProperty, value);

    internal static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
}
