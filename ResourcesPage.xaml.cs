using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScarlettServer.Services;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Resources;

namespace ScarlettServer;

/// <summary>The resources of the server, and the bazaar to bring more.</summary>
public partial class ResourcesPage : UserControl
{
    private ServerApiHost? _host;
    private BazaarView? _view;
    private bool _asking;
    private string? _aboutToRemove;
    private string _tag = "";
    /// <summary>The resources that come with the server are one card, with its modules. Each one apart only when somebody asks to see them.</summary>
    private bool _pieces;
    /// <summary>The one that is changing: its card is written again while it works.</summary>
    private (string Id, string Text, double Progress)? _working;

    /// <summary>How many of the bazaar have a new version, each time that it is known.</summary>
    public event Action<int>? UpdatesKnown;
    /// <summary>A module of Scarlett is turned on or off. The window has the options of the server, and keeps them.</summary>
    public event Action<string, bool>? ModuleChosen;

    public ResourcesPage() => InitializeComponent();

    public void Attach(ServerApiHost host)
    {
        _host = host;
        Refresh();
    }

    /// <summary>The page is opened. With the server closed nobody watches the folder, so it is read here.</summary>
    public void Open()
    {
        if (_host is { IsRunning: false } host) host.Resources.ScanAndReload();
        Refresh();
        if (TabBazaar.IsChecked == true && _view?.State != BazaarState.Ok) _ = AskHubAsync();
    }

    /// <summary>Asks the hub without showing anything, to tell the owner that there are updates. Only when something came from there.</summary>
    public async Task LookForUpdatesAsync()
    {
        if (_host?.FromBazaar().Count > 0) await AskHubAsync();
    }

    private bool ShowsBazaar => TabBazaar.IsChecked == true;

    public void Refresh()
    {
        if (_host is not { } host) return;
        IReadOnlyList<ResourceInfo> mine = host.Resources.GetAll();
        HashSet<string> brought = host.FromBazaar();
        Dictionary<string, string> sets = host.FromFrameworks();
        BazaarRow[] rows = _view is null ? [] : [.. _view.Frameworks, .. _view.Rows];
        string text = TxtSearch.Text.Trim();
        if (!_pieces && text.Length == 0) mine = [.. mine.Where(r => !IsOfTheServer(host, r.Id))];
        ShowModules(host, visible: !ShowsBazaar && text.Length == 0);
        TabMine.Content = I18n.F("str.bz.tab_mine_fmt", mine.Count);
        TabBazaar.Content = rows.Length > 0 ? I18n.F("str.bz.tab_bazaar_fmt", rows.Length) : I18n.T("str.bz.tab_bazaar");
        BtnSample.Visibility = ShowsBazaar ? Visibility.Collapsed : Visibility.Visible;
        ShowTags(rows);

        ResourceInfo? Here(string id) => mine.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? host.CoreOf(id);
        ResourceCard[] all = ShowsBazaar
            ? [.. rows.Where(r => _tag.Length == 0 || r.Item.Tags.Contains(_tag)).Select(r => ResourceCard.Of(r, Here(r.Item.Id), host.IsRunning))]
            : [.. mine.OrderBy(r => Rank(host, r.Id)).ThenBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
                .Select(r => ResourceCard.Of(r, rows.FirstOrDefault(b => b.Installed is not null && b.Item.Id.Equals(r.Id, StringComparison.OrdinalIgnoreCase)), sets.TryGetValue(r.Id, out string? set) ? I18n.F("str.bz.from_set_fmt", set) : OriginOf(host, r.Id, brought), brought.Contains(r.Id), host.IsRunning))];
        ResourceCard[] cards = text.Length == 0 ? all : [.. all.Where(c => $"{c.Id} {c.Title} {c.Details} {c.Summary} {string.Join(' ', c.Tags)}".Contains(text, StringComparison.CurrentCultureIgnoreCase))];
        if (_working is { } w && cards.FirstOrDefault(c => c.Id == w.Id) is { } busy) (busy.Progress, busy.BusyText) = (w.Progress, w.Text);
        if (cards.FirstOrDefault(c => c.Id == _aboutToRemove) is { } asked) asked.Asked = true;
        Cards.ItemsSource = cards;
        ShowEmpty(cards.Length == 0, all.Length > 0);
    }

    private void ShowModules(ServerApiHost host, bool visible)
    {
        ScarlettCard.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        BtnPieces.Content = I18n.T(_pieces ? "str.srv.mod_hide" : "str.srv.mod_show");
        Modules.ItemsSource = BaseResources.Modules.Select(m => ModuleRow.Of(m, host)).ToArray();
    }

    private void OnPieces(object sender, RoutedEventArgs e) { _pieces = !_pieces; Refresh(); }

    private void OnModule(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ModuleRow row && _host is { } host) ModuleChosen?.Invoke(row.Id, !row.On);
        Refresh();
    }

    /// <summary>First what the owner chose, and at the end what comes with the server.</summary>
    private static int Rank(ServerApiHost host, string id) => IsOfTheServer(host, id) ? 1 : 0;
    private static bool IsOfTheServer(ServerApiHost host, string id) => host.Resources.IsBase(id) || id == "scarlett-core";

    private static string OriginOf(ServerApiHost host, string id, HashSet<string> brought) =>
        I18n.T(brought.Contains(id) ? "str.bz.from_bazaar" : IsOfTheServer(host, id) ? "str.bz.from_server" : "str.bz.from_owner");

    private void ShowEmpty(bool empty, bool filtered)
    {
        // The frameworks are there also without the hub: its failure is told above them.
        bool failed = ShowsBazaar && _view is { State: not BazaarState.Ok };
        empty |= failed;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (!empty) return;
        filtered &= !failed;
        TxtEmpty.Text = filtered ? I18n.T("str.bz.nothing")
            : !ShowsBazaar ? I18n.T("str.bz.empty_mine")
            : _asking || _view is null ? I18n.T("str.bz.asking")
            : failed ? _view.Reason : I18n.T("str.bz.empty_bazaar");
        BtnEmpty.Visibility = !filtered && (!ShowsBazaar || (failed && !_asking)) ? Visibility.Visible : Visibility.Collapsed;
        BtnEmpty.Content = I18n.T(ShowsBazaar ? "str.bz.retry" : "str.bz.go_bazaar");
    }

    private void ShowTags(BazaarRow[] rows)
    {
        PanelTags.Children.Clear();
        PanelTags.Visibility = ShowsBazaar && rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (PanelTags.Visibility != Visibility.Visible) return;
        foreach (string tag in rows.SelectMany(r => r.Item.Tags).Distinct().Order().Prepend(""))
        {
            var chip = new RadioButton { Content = tag.Length == 0 ? I18n.T("str.bz.all") : ResourceCard.TagName(tag), Style = (Style)FindResource("FilterChip"), GroupName = "restag", IsChecked = tag == _tag, Margin = new Thickness(0, 0, 6, 6) };
            chip.Checked += (_, _) => { _tag = tag; Refresh(); };
            PanelTags.Children.Add(chip);
        }
    }

    private async Task AskHubAsync()
    {
        if (_host is not { } host || _asking) return;
        _asking = true;
        Refresh();
        try { _view = await Task.Run(() => host.ListBazaarAsync(CancellationToken.None)); }
        catch (Exception ex) { _view = new BazaarView(BazaarState.Unreachable, ex.Message, [], []); }
        _asking = false;
        UpdatesKnown?.Invoke(_view.Frameworks.Concat(_view.Rows).Count(r => r.CanUpdate));
        Refresh();
    }

    private async Task ChangeAsync(BazaarAction action, string id)
    {
        if (_host is not { } host || _working is not null) return;
        string text = I18n.T(action switch { BazaarAction.Install => "str.bz.installing", BazaarAction.Update => "str.bz.updating", _ => "str.bz.removing" });
        _working = (id, text, 0);
        Refresh();
        var progress = new Progress<double>(p =>
        {
            if (_working is null) return;
            _working = (id, text, p);
            if ((Cards.ItemsSource as ResourceCard[])?.FirstOrDefault(c => c.Id == id) is { } card) card.Progress = p;
        });
        BazaarOutcome done = await Task.Run(() => host.ChangeBazaarAsync(action, id, progress, CancellationToken.None));
        _working = null;
        Tell(done.Message, done.Ok);
        await AskHubAsync();
    }

    private void Tell(string text, bool ok)
    {
        TxtNotice.Text = text;
        NoticeDot.Fill = (Brush)FindResource(ok ? "Ok" : "Err");
        Notice.Visibility = Visibility.Visible;
    }

    private static ResourceCard? CardOf(object sender) => (sender as FrameworkElement)?.DataContext as ResourceCard;

    private async void OnMain(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { Main: { } action } card) await ChangeAsync(action, card.Id);
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is not { } card) return;
        bool sure = card.Asked;
        _aboutToRemove = sure ? null : card.Id;
        if (sure) await ChangeAsync(BazaarAction.Remove, card.Id);
        else Refresh();
    }

    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is not { } card || _host is not { } host) return;
        if (!await host.SetFrameworkWantedAsync(card.Id, !card.Runs)) host.SetResourceWanted(card.Id, !card.Runs);
        Refresh();
    }

    private void OnTab(object sender, RoutedEventArgs e)
    {
        if (_host is null) return;
        Refresh();
        if (ShowsBazaar && _view?.State != BazaarState.Ok) _ = AskHubAsync();
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        TxtSearchHint.Visibility = TxtSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }

    private void OnReload(object sender, RoutedEventArgs e)
    {
        _host?.Resources.ScanAndReload();
        if (ShowsBazaar) _ = AskHubAsync(); else Refresh();
    }

    private void OnSample(object sender, RoutedEventArgs e)
    {
        if (_host?.Resources.CreateSampleResource() is { } made) Tell(I18n.F("str.bz.sample_made_fmt", made.Name), ok: true);
        Refresh();
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (_host is null) return;
        Directory.CreateDirectory(_host.Resources.DirectoryPath);
        Process.Start(new ProcessStartInfo(_host.Resources.DirectoryPath) { UseShellExecute = true });
    }

    private void OnEmptyButton(object sender, RoutedEventArgs e)
    {
        if (ShowsBazaar) _ = AskHubAsync();
        else TabBazaar.IsChecked = true;
    }

    private void OnCloseNotice(object sender, RoutedEventArgs e) => Notice.Visibility = Visibility.Collapsed;
}
