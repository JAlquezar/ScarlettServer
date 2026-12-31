using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ScarlettServer.Services;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Resources;

namespace ScarlettServer;

/// <summary>What a card of the Resources page shows, with its texts already written.</summary>
public sealed class ResourceCard : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private string _busyText = "";
    private double _progress;
    private bool _asked;

    public string Id { get; private init; } = "";
    public string Title { get; private init; } = "";
    public string Details { get; private init; } = "";
    public string Summary { get; private init; } = "";
    public string Limits { get; private init; } = "";
    public string[] Tags { get; private init; } = [];
    public string State { get; private init; } = "";
    public bool IsGood { get; private init; }
    public bool CanRemove { get; private init; }
    public bool CanToggle { get; private init; }
    public bool Runs { get; private init; }
    /// <summary>Install or Update, or null when there is nothing to bring.</summary>
    public BazaarAction? Main { get; private init; }
    public string MainText { get; private init; } = "";

    public bool HasMain => Main is not null;
    public bool HasState => State.Length > 0;
    public string SummaryShown => Whole(Summary);
    public string LimitsShown => Whole(Limits);
    public bool HasSummary => Summary.Length > 0;
    public bool HasLimits => Limits.Length > 0;
    public string ToggleText => I18n.T(Runs ? "str.srv.res_stop_btn" : "str.srv.res_start_btn");
    /// <summary>The first press asks and the second does it: a slip does not take a resource away from the players.</summary>
    public string RemoveText => I18n.T(_asked ? "str.bz.remove_sure" : "str.bz.remove");
    public bool Asked { get => _asked; set { _asked = value; Changed(nameof(RemoveText)); } }

    public string BusyText { get => _busyText; set { _busyText = value; Changed(nameof(BusyText)); Changed(nameof(IsBusy)); Changed(nameof(IsIdle)); } }
    public bool IsBusy => _busyText.Length > 0;
    public bool IsIdle => !IsBusy;
    public double Progress { get => _progress; set { _progress = value; Changed(nameof(Progress)); } }

    private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>One of the bazaar. <paramref name="here"/> is null when this server does not have it.</summary>
    public static ResourceCard Of(BazaarRow row, ResourceInfo? here, bool serverIsOpen)
    {
        BazaarItem item = row.Item;
        return new ResourceCard
        {
            Id = item.Id,
            Title = item.Title,
            Details = Join(item.Version, string.Join(", ", item.Authors), item.License),
            Summary = item.Summary(I18n.CurrentCode),
            Limits = LimitsOf(item),
            Tags = [.. item.Tags.Select(TagName)],
            State = here is not null && row.Installed is not null ? StateOf(here, serverIsOpen) : I18n.T(item.Tested ? "str.bz.tested" : "str.bz.compatible"),
            IsGood = row.Installed is not null ? here?.Running == true : item.Tested,
            CanRemove = row.Installed is not null,
            CanToggle = here is not null && row.Installed is not null,
            Runs = here?.Running == true,
            Main = row.Installed is null ? BazaarAction.Install : row.CanUpdate ? BazaarAction.Update : null,
            MainText = row.Installed is null ? I18n.T("str.bz.install") : row.CanUpdate ? I18n.F("str.bz.update_to_fmt", item.Version) : "",
        };
    }

    /// <summary>One that this server has. <paramref name="row"/> is null when it did not come from the bazaar, or the hub was not asked.</summary>
    public static ResourceCard Of(ResourceInfo info, BazaarRow? row, string origin, bool fromBazaar, bool serverIsOpen) => new()
    {
        Id = info.Id,
        Title = row?.Item.Title ?? info.Name,
        Details = Join(info.Version, row is null ? info.Author : string.Join(", ", row.Item.Authors), origin),
        Summary = row?.Item.Summary(I18n.CurrentCode) ?? info.Description,
        Limits = row is null ? "" : LimitsOf(row.Item),
        State = StateOf(info, serverIsOpen),
        IsGood = info.Running,
        CanRemove = fromBazaar,
        CanToggle = true,
        Runs = info.Running,
        Main = row?.CanUpdate == true ? BazaarAction.Update : null,
        MainText = row?.CanUpdate == true ? I18n.F("str.bz.update_to_fmt", row.Item.Version) : "",
    };

    private static string StateOf(ResourceInfo info, bool serverIsOpen) =>
        I18n.T(!info.Running ? "str.srv.res_stopped" : serverIsOpen ? "str.srv.res_running" : "str.srv.res_with_server");

    private static string LimitsOf(BazaarItem item) => item.Limits(I18n.CurrentCode) is { Length: > 0 } limits ? I18n.F("str.bz.limits_fmt", limits) : "";
    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>A command is not split after its bar at the end of a line.</summary>
    private static string Whole(string text) => text.Replace("/", "/\u2060", StringComparison.Ordinal);

    /// <summary>A newer hub may use a word that this version does not have in its languages.</summary>
    public static string TagName(string tag) => I18n.T("str.bz.tag." + tag) is var text && text.StartsWith("str.", StringComparison.Ordinal) ? tag : text;
}

/// <summary>A module of Scarlett: some resources of the server that are turned on and off together.</summary>
public sealed record ModuleRow(string Id, string Title, string About, bool On, string Note)
{
    public static ModuleRow Of(BaseResources.Module module, ServerApiHost host)
    {
        string[] states = [.. module.Parts.Select(host.StateOfBase)];
        bool on = states.Any(s => s != "off");
        string note = !on || states.All(s => s == "on") ? "" : states.Contains("the one of your folder") ? I18n.T("str.srv.mod_yours") : host.IsRunning && states.Contains("stopped") ? I18n.T("str.srv.mod_part") : "";
        return new(module.Id, I18n.T("str.srv.mod_" + module.Id), I18n.T($"str.srv.mod_{module.Id}_about"), on, note.Length > 0 ? "  " + note : "");
    }
}

/// <summary>Cards in one or two columns, with the ones of the same row equally tall.</summary>
public sealed class CardsPanel : Panel
{
    private const double Gap = 12;
    private const double TwoFrom = 760;
    private double[] _rows = [];

    private static (int Columns, double Width) Fit(double width) => width >= TwoFrom ? (2, (width - Gap) / 2) : (1, width);

    protected override Size MeasureOverride(Size available)
    {
        double all = double.IsInfinity(available.Width) ? TwoFrom : available.Width;
        (int columns, double width) = Fit(all);
        _rows = new double[(InternalChildren.Count + columns - 1) / columns];
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(width, double.PositiveInfinity));
            _rows[i / columns] = Math.Max(_rows[i / columns], InternalChildren[i].DesiredSize.Height);
        }
        return new Size(all, _rows.Sum() + Gap * _rows.Length);
    }

    protected override Size ArrangeOverride(Size final)
    {
        (int columns, double width) = Fit(final.Width);
        double top = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            if (i > 0 && i % columns == 0) top += _rows[i / columns - 1] + Gap;
            InternalChildren[i].Arrange(new Rect(i % columns * (width + Gap), top, width, _rows[i / columns]));
        }
        return final;
    }
}
