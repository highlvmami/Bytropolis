using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Bytropolis.App.City;
using Bytropolis.Core;
using Bytropolis.Operations;
using Bytropolis.Storage;

namespace Bytropolis.App.Windows;

/// <param name="Refusal">Denetimden geçmediyse nedeni; bu öğeye dokunulmaz.</param>
public sealed record PlannedItem(ChangeTarget Target, Risk Risk, IReadOnlyList<string> Warnings, ItemResult? Refusal = null);

internal static class Tables
{
    /// <summary>Uzun listelerde de akıcı kalan, klavyeyle gezilen tablo.</summary>
    public static System.Windows.Controls.ListView Of(string name, double height, IEnumerable<object> rows, params (string Header, string Path, double Width)[] columns)
    {
        var grid = new GridView();
        foreach (var (h, p, w) in columns) grid.Columns.Add(new GridViewColumn { Header = h, DisplayMemberBinding = new System.Windows.Data.Binding(p), Width = w });
        var list = new System.Windows.Controls.ListView { View = grid, ItemsSource = rows.ToList(), Height = height, Margin = new(0, 0, 0, 12) };
        VirtualizingPanel.SetIsVirtualizing(list, true);
        System.Windows.Automation.AutomationProperties.SetName(list, name);
        return list;
    }

    public static string Why(Texts t, ItemResult r) => t[r.Reason ?? "outcome." + r.Outcome];
}

/// <summary>Silme ve taşıma onayı (D2). Sahnenin içinde değil, yerel penceredir. Enter ve Esc iptal eder.</summary>
public sealed class ConfirmWindow : Window
{
    public ConfirmWindow(IReadOnlyList<PlannedItem> plan, string? folder)
    {
        var t = Texts.Current;
        var go = plan.Where(p => p.Refusal is null).ToList();
        var stay = plan.Where(p => p.Refusal is not null).ToList();
        Ui.Dialog(this, t[folder is null ? "confirm.title" : "confirm.moveTitle"], 860);
        var files = go.Sum(p => (long)p.Target.Files);
        var warnings = go.SelectMany(p => p.Warnings).GroupBy(w => w).Select(g => t.Format("confirm.warnCount", g.Count()) + " " + t[g.Key]).ToList();
        object Line(PlannedItem p) => new
        {
            p.Target.Name, Where = System.IO.Path.GetDirectoryName(p.Target.Path), Files = p.Target.Files.ToString("N0", t.Culture), Size = t.Size(p.Target.Bytes),
            Note = p.Refusal is { } r ? Tables.Why(t, r) : string.Join(" ", p.Warnings.Select(w => t[w])),
        };
        (string, string, double)[] columns = [(t["confirm.item"], "Name", 170), (t["confirm.where"], "Where", 180), (t["confirm.files"], "Files", 60), (t["confirm.size"], "Size", 80), (t["confirm.note"], "Note", 295)];

        var cancel = Ui.Button(t["common.cancel"], (_, _) => { DialogResult = false; });
        (cancel.IsDefault, cancel.IsCancel) = (true, true);
        var yes = Ui.Button(folder is null ? t.Format("confirm.yes", go.Count) : t.Format("confirm.moveYes", go.Count), (_, _) => { DialogResult = true; });
        yes.IsEnabled = go.Count > 0;
        Content = Ui.Stack(24,
            Ui.Heading(go.Count == 0 ? t["confirm.none"] : t.Format(folder is null ? "confirm.head" : "confirm.moveHead", go.Count, files, t.Size(go.Sum(p => p.Target.Bytes)))),
            Ui.Text(folder is null ? t["confirm.about"] : t.Format("confirm.moveAbout", folder)),
            go.Count == 0 ? null : Tables.Of(t["confirm.list"], Math.Clamp(52 + go.Count * 43, 110, 290), go.OrderByDescending(p => p.Target.Bytes).Select(Line), columns),
            warnings.Count == 0 ? null : Ui.Text(string.Join(Environment.NewLine, warnings), bold: true),
            stay.Count == 0 ? null : Ui.Text(t.Format("confirm.stay", stay.Count)),
            stay.Count == 0 ? null : Tables.Of(t["confirm.stayList"], Math.Clamp(52 + stay.Count * 43, 96, 190), stay.Select(Line), columns),
            Ui.Buttons(yes, cancel));
        Loaded += (_, _) => cancel.Focus();
    }
}

/// <summary>İşlem sürerken ilerleme ve durdurma. İş bitmeden kapanmaz.</summary>
public sealed class WorkWindow : Window
{
    private bool _finished;

    private WorkWindow(string title, CancellationTokenSource cancel, out System.Windows.Controls.ProgressBar bar, out TextBlock now)
    {
        var t = Texts.Current;
        Ui.Dialog(this, title, 460);
        bar = new() { Maximum = 1, Height = 8, Margin = new(0, 4, 0, 12) };
        System.Windows.Automation.AutomationProperties.SetName(bar, title);
        now = Ui.Text("", opacity: 0.75);
        var stop = Ui.Button(t["work.stop"], (s, _) => { cancel.Cancel(); ((System.Windows.Controls.Button)s).IsEnabled = false; });
        Content = Ui.Stack(24, Ui.Heading(title), bar, now, Ui.Text(t["work.stopAbout"], opacity: 0.75), Ui.Buttons(stop));
        Closing += (_, e) => { if (!_finished) { cancel.Cancel(); e.Cancel = true; } };
    }

    public static IReadOnlyList<ItemResult> Run(string title, CancellationTokenSource cancel, Func<Action<double, string?>, Task<IReadOnlyList<ItemResult>>> work)
    {
        var w = new WorkWindow(title, cancel, out var bar, out var now);
        var task = work((part, name) => w.Dispatcher.BeginInvoke(() => { bar.Value = part; if (name is not null) now.Text = name; }));
        _ = task.ContinueWith(_ => w.Dispatcher.BeginInvoke(() => { w._finished = true; w.Close(); }), TaskScheduler.Default);
        if (!task.IsCompleted) w.ShowDialog();
        return task.GetAwaiter().GetResult();
    }
}

/// <summary>Tamamlanamayanlar tek tek ve nedeniyle (D9). Geri alma mümkün değilse de burada söylenir (D7).</summary>
public sealed class ResultWindow : Window
{
    private readonly int _done;
    private readonly IReadOnlyList<ItemResult> _left;
    private readonly bool _move;
    public bool Undo { get; init; }

    public ResultWindow(int done, IReadOnlyList<ItemResult> left, bool move)
    {
        (_done, _left, _move) = (done, left, move);
        Initialized += (_, _) => Build();
        SourceInitialized += (_, _) => Build();
        Ui.Dialog(this, Texts.Current["result.title"], 640);
    }

    private void Build()
    {
        var t = Texts.Current;
        var lost = _left.Where(r => r.Outcome == Outcome.NotRecycled).ToList();
        var groups = _left.GroupBy(r => Tables.Why(t, r)).Select(g => t.Format("result.group", g.Count(), g.Key));
        Content = Ui.Stack(24,
            Ui.Heading(Undo ? t[_left.Count == 0 ? "undo.nothing" : "undo.partly"] : t.Format(_move ? "result.moved" : "result.recycled", _done, _left.Count)),
            Undo ? Ui.Text(t["undo.openBin"]) : null,
            _left.Count == 0 ? null : Ui.Text(string.Join(Environment.NewLine, groups)),
            lost.Count == 0 ? null : Ui.Text(t["result.lost"], bold: true),
            _left.Count == 0 ? null : Tables.Of(t["result.title"], Math.Clamp(52 + _left.Count * 43, 96, 270), _left.Select(r => (object)new { r.Target.Path, Why = Tables.Why(t, r) }), (t["confirm.item"], "Path", 320), (t["result.why"], "Why", 240)),
            Ui.Buttons(Ui.Button(t["bin.open"], (_, _) => CityController.OpenBin()), Ui.Primary(t["common.ok"], (_, _) => Close())));
    }
}

/// <summary>İşlem geçmişi (D8). Yalnız bu bilgisayarda durur.</summary>
public sealed class HistoryWindow : Window
{
    public HistoryWindow(ChangeLog log, Action<long> undo)
    {
        var t = Texts.Current;
        Ui.Dialog(this, t["history.title"], 860);
        var rows = log.Read();
        if (rows.Count == 0)
        {
            Content = Ui.Stack(24, Ui.Heading(t["history.title"]), Ui.Text(t["history.empty"]), Ui.Buttons(Ui.Primary(t["common.ok"], (_, _) => Close())));
            return;
        }
        var list = Tables.Of(t["history.title"], 380, rows.Select(r => (object)new Line(r.Batch, r.Bin is not null && r.Outcome == 0,
                r.At.LocalDateTime.ToString("g", t.Culture), t["history." + r.Kind], r.Path, t.Size(r.Bytes),
                r.Outcome == ChangeLog.Unfinished ? t["history.unfinished"] : r.Kind == ChangeKind.Restore ? t["history.restored"] : t[r.Reason ?? "outcome." + (Outcome)r.Outcome])),
            (t["history.when"], "When", 130), (t["history.what"], "What", 75), (t["confirm.item"], "Path", 300), (t["confirm.size"], "Size", 80), (t["history.result"], "Result", 180));
        list.SelectionMode = System.Windows.Controls.SelectionMode.Single;
        var back = Ui.Button(t["history.undo"], (_, _) => { if (list.SelectedItem is Line l) { Close(); undo(l.Batch); } });
        back.IsEnabled = false;
        list.SelectionChanged += (_, _) => back.IsEnabled = list.SelectedItem is Line { CanUndo: true };
        var clear = Ui.Button(t["history.clear"], (_, _) =>
        {
            if (System.Windows.MessageBox.Show(this, t["history.clearAsk"], t["history.title"], MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            log.Clear();
            Close();
        });
        Content = Ui.Stack(24, Ui.Heading(t["history.title"]), Ui.Text(t["history.about"], opacity: 0.75), list,
            Ui.Buttons(clear, Ui.Button(t["bin.open"], (_, _) => CityController.OpenBin()), back, Ui.Primary(t["common.close"], (_, _) => Close())));
    }

    private sealed record Line(long Batch, bool CanUndo, string When, string What, string Path, string Size, string Result);
}
