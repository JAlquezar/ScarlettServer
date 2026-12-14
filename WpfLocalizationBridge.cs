using System.Windows;

namespace ScarlettServer;

/// <summary>
/// Pushes runtime <see cref="ScarlettServer.Services.I18n"/> updates into WPF Application resources.
/// </summary>
public static class WpfLocalizationBridge
{
    private static ResourceDictionary? _activeResourceDict;

    public static void ApplyToApplication(IReadOnlyDictionary<string, string> strings)
    {
        Application? app = Application.Current;
        if (app is null)
            return;

        void ApplyOnUi()
        {
            var dict = new ResourceDictionary();
            foreach (var kv in strings)
                dict[kv.Key] = kv.Value;

            if (_activeResourceDict is not null)
                app.Resources.MergedDictionaries.Remove(_activeResourceDict);

            app.Resources.MergedDictionaries.Add(dict);
            _activeResourceDict = dict;
        }

        if (app.Dispatcher.CheckAccess())
            ApplyOnUi();
        else
            app.Dispatcher.BeginInvoke((Action)ApplyOnUi);
    }
}
