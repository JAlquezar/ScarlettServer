using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ScarlettServer.Services;

namespace ScarlettServer;

/// <summary>The line of the live console: commands with completion, history, and chat for whatever does not start with a slash.</summary>
public partial class MainWindow
{
    private const int MaxUsages = 3;

    private readonly List<string> _cmdHistory = [];
    private int _cmdHistoryIndex = -1;
    private ConsoleInputSession? _consoleInput;
    private bool _writingConsoleLine;

    private ConsoleInputSession ConsoleInput => _consoleInput ??= new ConsoleInputSession(ConsoleSources.From(_apiHost));

    private void OnHostChatKeyDown(object sender, KeyEventArgs e)
    {
        bool open = ConsoleSuggestions.IsOpen;
        switch (e.Key)
        {
            case Key.Tab when TxtHostChat.Text.StartsWith('/'):
                e.Handled = true;  // the focus stays in the line
                if (ConsoleInput.Current is null) ConsoleInput.Edited(TxtHostChat.Text, TxtHostChat.CaretIndex);
                WriteConsoleLine(ConsoleInput.Tab((Keyboard.Modifiers & ModifierKeys.Shift) != 0));
                break;
            case Key.Enter:
                e.Handled = true;
                if (open && ConsoleInput.HasPending) WriteConsoleLine(ConsoleInput.Accept(ConsoleInput.Selected));
                else SendChatFromBox(TxtHostChat);
                break;
            case Key.Escape when open:
                e.Handled = true;
                CloseConsoleSuggestions();
                break;
            case Key.Up or Key.Down when open:
                e.Handled = true;
                ConsoleInput.Move(e.Key == Key.Up ? -1 : 1);
                ShowConsoleSuggestions();
                break;
            case Key.Up or Key.Down when _cmdHistory.Count > 0:
                e.Handled = true;
                RecallConsoleLine(e.Key == Key.Up ? -1 : 1);
                break;
        }
    }

    private void RecallConsoleLine(int step)
    {
        if (_cmdHistoryIndex < 0 && step > 0) return;
        int next = _cmdHistoryIndex < 0 ? _cmdHistory.Count - 1 : Math.Max(0, _cmdHistoryIndex + step);
        _cmdHistoryIndex = next >= _cmdHistory.Count ? -1 : next;
        string text = _cmdHistoryIndex < 0 ? "" : _cmdHistory[_cmdHistoryIndex];
        // The list stays closed, so that the arrows go on through the history.
        ConsoleInput.Close();
        WriteConsoleLine(new ConsoleLine(text, text.Length));
    }

    private void OnHostChatChanged(object sender, TextChangedEventArgs e) => FollowConsoleLine();

    private void OnHostChatCaretMoved(object sender, RoutedEventArgs e)
    {
        // Moving the caret to another word changes what can go there. A closed list stays closed.
        if (ConsoleInput.Current is not null) FollowConsoleLine();
    }

    private void FollowConsoleLine()
    {
        if (_writingConsoleLine) return;
        ConsoleInput.Edited(TxtHostChat.Text, TxtHostChat.CaretIndex);
        ShowConsoleSuggestions();
    }

    private void WriteConsoleLine(ConsoleLine? line)
    {
        if (line is { } l)
        {
            _writingConsoleLine = true;
            TxtHostChat.Text = l.Text;
            TxtHostChat.CaretIndex = l.Caret;
            _writingConsoleLine = false;
        }
        ShowConsoleSuggestions();
    }

    private void ShowConsoleSuggestions()
    {
        ConsoleCompletion? c = ConsoleInput.Current;
        ShowConsoleUsage(c);
        if (c is not { Items.Count: > 0, Settled: false } || !TxtHostChat.IsKeyboardFocused)
        {
            ConsoleSuggestions.IsOpen = false;
            return;
        }
        if (!ReferenceEquals(ConsoleSuggestionList.ItemsSource, c.Items)) ConsoleSuggestionList.ItemsSource = c.Items;
        ConsoleSuggestionList.SelectedIndex = ConsoleInput.Selected;
        ConsoleSuggestions.IsOpen = true;
        if (ConsoleInput.Selected >= 0) ConsoleSuggestionList.ScrollIntoView(c.Items[ConsoleInput.Selected]);
        else if (ConsoleSuggestionList.Items.Count > 0) ConsoleSuggestionList.ScrollIntoView(ConsoleSuggestionList.Items[0]);
    }

    /// <summary>Under the line: how the command is written, with the current word highlighted, and what is wrong with it.</summary>
    private void ShowConsoleUsage(ConsoleCompletion? c)
    {
        TxtConsoleUsage.Inlines.Clear();
        bool shown = c is not null && (c.Usages.Count > 0 || c.Problem.Length > 0);
        TxtConsoleHint.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
        TxtConsoleUsage.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (!shown || c is null) return;

        if (c.Problem.Length > 0) TxtConsoleUsage.Inlines.Add(new Run(c.Problem + "   ") { Foreground = (Brush)FindResource("Warn") });
        foreach (ConsoleUsage usage in c.Usages.Take(MaxUsages))
        {
            for (int i = 0; i < usage.Parts.Count; i++)
            {
                bool here = i == usage.Active;
                TxtConsoleUsage.Inlines.Add(new Run(usage.Parts[i] + " ")
                {
                    Foreground = (Brush)FindResource(here ? "Text" : "Muted"),
                    FontWeight = here ? FontWeights.Bold : FontWeights.Normal,
                });
            }
            TxtConsoleUsage.Inlines.Add(new Run("  "));
        }
        TxtConsoleUsage.Inlines.Add(new Run(c.Help) { Foreground = (Brush)FindResource("Muted"), FontStyle = FontStyles.Italic });
    }

    private void CloseConsoleSuggestions()
    {
        ConsoleInput.Close();
        ShowConsoleSuggestions();
    }

    private void OnHostChatLostFocus(object sender, KeyboardFocusChangedEventArgs e) => CloseConsoleSuggestions();

    private void OnConsoleSuggestionClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(ConsoleSuggestionList, (DependencyObject)e.OriginalSource) is not ListBoxItem item) return;
        e.Handled = true;  // without this the line would lose the focus and close the list
        WriteConsoleLine(ConsoleInput.Accept(ConsoleSuggestionList.ItemContainerGenerator.IndexFromContainer(item)));
    }

    private void OnSendHostChat(object sender, RoutedEventArgs e) => SendChatFromBox(TxtHostChat);

    private void SendChatFromBox(TextBox? box)
    {
        if (box is null) return;
        string text = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        _cmdHistory.Add(text);
        if (_cmdHistory.Count > 40) _cmdHistory.RemoveAt(0);
        _cmdHistoryIndex = -1;
        box.Clear();

        if (ConsoleCommandProcessor.TryExecute(text, _apiHost, _config, _configPath ?? ServerConfigStore.DefaultPath, () =>
        {
            PopulateSyncFields();
            RefreshBotsView();
            RefreshPlayersList();
            RefreshUiState();
            RebuildConsoleText();
        }))
        {
            return;
        }

        _apiHost.SendHostChat("[Server]", text);
    }
}
