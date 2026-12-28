using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Binding = System.Windows.Data.Binding;

namespace Custodian.App.Controls;

/// <summary>Shows a text block's full text as a tooltip, but only while the text is cut off.</summary>
public static class TrimmedTextToolTip
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(TrimmedTextToolTip),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock text)
        {
            return;
        }

        text.ToolTipOpening -= OnToolTipOpening;
        if ((bool)e.NewValue)
        {
            text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = text });
            text.ToolTipOpening += OnToolTipOpening;
        }
        else
        {
            BindingOperations.ClearBinding(text, FrameworkElement.ToolTipProperty);
        }
    }

    private static void OnToolTipOpening(object sender, ToolTipEventArgs e)
        => e.Handled = !IsTrimmed((TextBlock)sender);

    internal static bool IsTrimmed(TextBlock text)
    {
        var full = new FormattedText(
            text.Text,
            CultureInfo.CurrentUICulture,
            text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
            text.FontSize,
            text.Foreground,
            null,
            TextOptions.GetTextFormattingMode(text),
            VisualTreeHelper.GetDpi(text).PixelsPerDip);
        return full.WidthIncludingTrailingWhitespace > text.ActualWidth + 0.5;
    }
}
