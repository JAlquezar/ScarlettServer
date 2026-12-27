using System.Windows;

namespace ScarlettServer;

/// <summary>What an empty box says it is for. Without one of its own, it says what its tooltip does.</summary>
public static class Field
{
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Field), new PropertyMetadata(""));

    public static string GetHint(DependencyObject box) => (string)box.GetValue(HintProperty);
    public static void SetHint(DependencyObject box, string text) => box.SetValue(HintProperty, text);
}
