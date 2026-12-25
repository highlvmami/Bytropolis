using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Bytropolis.App.Windows;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;
using Bytropolis.Layout;
using Bytropolis.Operations;
using Bytropolis.Scanning;
using Bytropolis.Storage;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>Temizlik sepeti (D1–D12). Sahne yalnız düğüm numarası gönderir; ne yapılacağına WPF penceresi ve çekirdek karar verir.</summary>
public sealed partial class CityController
{
    private readonly List<int> _basket = [];
    private readonly Warnings _warnings;
    private readonly ChangeLog _history;
    private readonly FileChanger _changer;

    private void WireBasket()
    {
        static int Id(JsonElement p) => p.GetProperty("id").GetInt32();
        _bridge.On("basketAdd", p => { var id = Id(p); Post("basketAdd", () => AddToBasket(id)); });
        _bridge.On("basketRemove", p => { var id = Id(p); Post("basketRemove", () => { _basket.Remove(id); SendBasket(); SendCard(id, false); }); });
        _bridge.On("basketClear", _ => Post("basketClear", ClearBasket));
        _bridge.On("basketReview", _ => Post("basketReview", () => ReviewBasket(move: false)));
        _bridge.On("basketMove", _ => Post("basketMove", () => ReviewBasket(move: true)));
        _bridge.On("undo", p => { var batch = p.GetProperty("batch").GetInt64(); Post("undo", () => Undo(batch)); });
        _bridge.On("openHistory", _ => OpenWindow(() => new HistoryWindow(_history, b => Post("undo", () => Undo(b)))));
    }

    private bool InBasket(int id) => Shown == _tree && _basket.Contains(id);

    /// <summary>Çağıran taraf ağaç kilidini tutar. Dönen neden kullanıcının dilindedir.</summary>
    private (bool Ok, string? Reason) MayAdd(DiskTree t, int id)
    {
        if (t != _tree) return (false, _t["basket.past"]);
        if (_scan is not null && _scan.Tree == t) return (false, _t["basket.scanning"]);
        if (id == DiskTree.Root) return (false, _t["zone.root"]);
        if (t.Has(id, NodeFlags.Link)) return (false, _t["zone.link"]);
        if (t.Has(id, NodeFlags.CloudOnly)) return (false, _t["mark.cloud"]);
        if (t.Has(id, NodeFlags.AccessDenied | NodeFlags.Excluded)) return (false, _t["outcome.Unread"]);
        for (var n = t.Parent(id); n > 0; n = t.Parent(n)) if (_basket.Contains(n)) return (false, _t.Format("basket.inside", t.Name(n)));
        if (_demo) return (TagOf(t, id) & CityFlags.Protected) != 0 || ZoneIn(t, id) == Zone.Forbidden ? (false, _t["zone.system"]) : (true, null);
        var path = t.PathOf(id);
        var zone = _policy.ZoneOf(path);
        if (!zone.Allowed) return (false, _t[zone.Reason]);
        return _lastCopy.Refuse(ChangeTarget.Named(path), [.. _basket.Select(t.PathOf), path], final: false) is { } last ? (false, _t[last]) : (true, null);
    }

    private void AddToBasket(int id) => AddToBasket([id]);

    private void AddToBasket(IReadOnlyList<int> ids)
    {
        if (_tree is not { } t) return;
        string? refused = null;
        lock (t.Gate)
            foreach (var id in ids)
            {
                if (!t.IsValid(id)) { refused = _t["card.gone"]; continue; }
                if (_basket.Contains(id)) continue;
                var (ok, reason) = MayAdd(t, id);
                if (!ok) { refused = reason; continue; }
                _basket.RemoveAll(b => t.IsUnder(b, id));
                _basket.Add(id);
            }
        if (refused is not null) _bridge.Send("toast", new { text = refused, bad = true });
        SendBasket();
        if (ids.Count == 1) SendCard(ids[0], false);
    }

    private void ClearBasket() { _basket.Clear(); SendBasket(); }

    /// <summary>Yeni taramadan sonra sepettekiler yollarıyla yeni ağaçta bulunur; kaybolanlar düşer.</summary>
    private void ResetBasketFor(DiskTree next)
    {
        if (_basket.Count == 0 || _tree is not { } old || old == next) return;
        List<string> paths;
        lock (old.Gate) paths = [.. _basket.Where(old.IsValid).Select(old.PathOf)];
        _basket.Clear();
        lock (next.Gate) _basket.AddRange(paths.Select(next.Find).Where(i => i > 0));
        Post("basket", SendBasket);
    }

    /// <summary>Çağıran taraf ağaç kilidini tutar.</summary>
    private (Risk Risk, IReadOnlyList<string> Keys) Warn(DiskTree t, int id)
    {
        var regenerable = false;
        for (var n = id; n > 0 && !regenerable; n = t.Parent(n)) regenerable = _rules.Classify(t, n).Kind == FolderKind.Regenerable;
        var synced = t.Has(id, NodeFlags.CloudSynced);
        var git = t.Name(id).Equals(".git", StringComparison.OrdinalIgnoreCase);
        if (t.IsDirectory(id))
            foreach (var n in t.Walk(id))
            {
                git |= t.IsDirectory(n) && t.Name(n).Equals(".git", StringComparison.OrdinalIgnoreCase);
                synced |= t.Has(n, NodeFlags.CloudSynced);
            }
        var path = t.PathOf(id);
        return _warnings.For(path, _demo ? Zone.Free : _policy.ZoneOf(path).Zone, regenerable, git, synced);
    }

    private void SendBasket()
    {
        if (!_ready) return;
        if (_tree is not { } t || _basket.Count == 0) { _bridge.Send("basket", new { rows = Array.Empty<object>(), bytes = 0, risk = 0 }); return; }
        lock (t.Gate)
        {
            _basket.RemoveAll(i => !t.IsValid(i));
            var rows = _basket.Select(i => (Id: i, Risk: (int)Warn(t, i).Risk)).ToList();
            _bridge.Send("basket", new
            {
                rows = rows.Select(r => new
                {
                    id = r.Id, name = t.Name(r.Id), where = t.PathOf(t.Parent(r.Id)), bytes = t.Allocated(r.Id), category = t.IsDirectory(r.Id) ? -1 : (int)t.Category(r.Id),
                    files = t.FileCount(r.Id), lastUsed = Ms(t.LastUsed(r.Id)), risk = r.Risk,
                }),
                bytes = rows.Sum(r => t.Allocated(r.Id)), risk = rows.Count == 0 ? 0 : rows.Max(r => r.Risk),
            });
        }
    }

    // ---- Onay ve işlem ----
    private async Task ReviewBasket(bool move)
    {
        if (_demo) { Toast("demo.only"); return; }
        if (_tree is not { } tree || _basket.Count == 0) return;
        List<PlannedItem> plan;
        lock (tree.Gate)
        {
            _basket.RemoveAll(i => !tree.IsValid(i));
            plan = [.. _basket.Select(i => { var (r, k) = Warn(tree, i); return new PlannedItem(ChangeTarget.From(tree, i), r, k); })];
        }
        if (plan.Count == 0) { SendBasket(); return; }
        // Denetim diski okur; büyük klasörde sürebilir.
        Toast("basket.checking");
        var refused = await Task.Run(() => _changer.Review([.. plan.Select(p => p.Target)], move));
        plan = [.. plan.Select(p => p with { Refusal = refused.GetValueOrDefault(p.Target) })];

        var folder = await OnUi(() =>
        {
            if (!move) return new ConfirmWindow(plan, null).ShowDialog() == true ? "" : null;
            var d = new Microsoft.Win32.OpenFolderDialog { Title = _t["move.pick"] };
            return d.ShowDialog(Owner) == true && new ConfirmWindow(plan, d.FolderName).ShowDialog() == true ? d.FolderName : null;
        });
        if (folder is null) return;
        await Execute(tree, [.. plan.Where(p => p.Refusal is null).Select(p => p.Target)], move ? folder : null, [.. plan.Where(p => p.Refusal is not null).Select(p => p.Refusal!)]);
    }

    private async Task Execute(DiskTree tree, IReadOnlyList<ChangeTarget> targets, string? folder, IReadOnlyList<ItemResult> refused)
    {
        if (targets.Count == 0) return;
        var kind = folder is null ? ChangeKind.Recycle : ChangeKind.Move;
        var batch = _history.NextBatch();
        // İşlemden önce yazılır; uygulama yarıda kapansa da ne başladığı geçmişte görünür.
        var rows = targets.Select(t => _history.Begin(batch, kind, t.Path, t.IsDirectory, t.Bytes, t.Files, folder is null ? null : Path.Combine(folder, t.Name))).ToList();
        void Done(int i, ItemResult r)
        {
            _history.End(rows[i], (int)r.Outcome, r.Reason, r.BinPath, r.NewPath);
        }

        using var cancel = new CancellationTokenSource();
        IReadOnlyList<ItemResult> results;
        ErrorWindow.FilesMayHaveChanged = true;
        try
        {
            var total = targets.Sum(t => Math.Max(t.Bytes, 1));
            results = await OnUi(() => WorkWindow.Run(_t[folder is null ? "work.recycling" : "work.moving"], cancel, report =>
            {
                long finished = 0, copied = 0;
                void Step(int i, ItemResult r) { Done(i, r); finished += Math.Max(targets[i].Bytes, 1); copied = 0; report((double)finished / total, r.Target.Name); }
                return folder is null
                    ? _changer.RecycleAsync(targets, Step, cancel.Token)
                    : _changer.MoveAsync(targets, folder, Step, b => { copied += b; report(Math.Min(1, (double)(finished + copied) / total), null); }, cancel.Token);
            }));
        }
        finally { ErrorWindow.FilesMayHaveChanged = false; }

        var gone = results.Where(r => r.Outcome is Outcome.Done or Outcome.NotRecycled).ToList();
        _log.LogInformation("{Kind}: {Done} tamam, {Left} kaldı", kind, gone.Count, results.Count - gone.Count);
        await ShowGone(tree, [.. gone.Select(r => r.Target.Path)]);
        foreach (var r in results.Where(r => r.NewPath is not null)) Patch(r.NewPath!);
        _basket.Clear();
        SendBasket();
        SendDrives();
        if (folder is null) Cleaned([.. results.Where(r => r.Outcome == Outcome.Done)]);

        var left = results.Where(r => r.Outcome != Outcome.Done).Concat(refused).ToList();
        var done = results.Count(r => r.Outcome == Outcome.Done);
        var bytes = results.Where(r => r.Outcome == Outcome.Done).Sum(r => r.Target.Bytes);
        if (done > 0) _bridge.Send("toast", new { text = _t.Format(folder is null ? "work.recycled" : "work.moved", done, _t.Size(bytes)), bad = false, undo = batch });
        if (left.Count > 0) OpenWindow(() => new ResultWindow(done, left, folder is not null));
    }

    /// <summary>Yıkım animasyonu görünür, sonra şehir yeni haliyle çizilir.</summary>
    private async Task ShowGone(DiskTree tree, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || _tree != tree) return;
        var events = new List<object>();
        lock (tree.Gate)
            foreach (var p in paths)
            {
                var id = tree.Find(p);
                if (id <= 0) continue;
                if (Shown == tree && _index is { } index && events.Count < 40)
                    foreach (var b in index.Find(tree, id) is >= 0 and var own && index.IsOwn(own, id) ? [own] : BuildingsUnder(tree, id).Take(40 - events.Count).ToList())
                        events.Add(new { kind = "delete", building = b, name = tree.Name(id) });
                tree.Remove(id);
            }
        if (events.Count > 0 && Shown == tree)
        {
            _bridge.Send("live", new { events, summary = (object?)null, replan = false, quiet = true });
            if (!_appearance.ReduceMotion && _visible) await Task.Delay(1000);
        }
        _tags.Clear();
        if (Shown == tree) SendCity(keep: true);
    }

    private IEnumerable<int> BuildingsUnder(DiskTree tree, int folder)
    {
        for (var i = 0; i < _index!.Buildings.Count; i++)
            if (tree.IsValid(_index.Buildings[i].Id) && tree.IsUnder(_index.Buildings[i].Id, folder)) yield return i;
    }

    /// <summary>Tek yolu diskten yeniden okuyup ağaca işler. Ağacın dışındaysa bir şey yapmaz.</summary>
    private void Patch(string path)
    {
        if (_demo || _tree is not { } t) return;
        if (path.StartsWith(t.RootPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) TreePatch.Refresh(t, path, _excluded);
    }

    // ---- Geri alma ----
    private async Task Undo(long batch)
    {
        var rows = _history.Read(batch);
        var items = rows.Where(r => r.Outcome == (int)Outcome.Done && r.Bin is not null)
            .Select(r => (Row: r, Item: new ItemResult(new(r.Path, r.Folder, r.Bytes, r.Files, 0, -1, 0, 0), Outcome.Done, BinPath: r.Bin))).ToList();
        if (items.Count == 0) { OpenWindow(() => new ResultWindow(0, [], false) { Undo = true }); return; }
        IReadOnlyList<ItemResult> results;
        ErrorWindow.FilesMayHaveChanged = true;
        try { results = await _changer.RestoreAsync([.. items.Select(i => i.Item)], default); }
        finally { ErrorWindow.FilesMayHaveChanged = false; }
        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Outcome != Outcome.Done) continue;
            _history.Restored(items[i].Row.Id);
            Patch(results[i].Target.Path);
        }
        _tags.Clear();
        if (_tree is not null) SendCity(keep: true);
        SendDrives();
        var done = results.Count(r => r.Outcome == Outcome.Done);
        Uncleaned(items.Where((i, n) => i.Row.Kind == ChangeKind.Recycle && results[n].Outcome == Outcome.Done).Sum(i => i.Row.Bytes));
        if (done > 0) Toast(rows.Any(r => r.Target is not null) ? "undo.doneMove" : "undo.done", args: done);
        var left = results.Where(r => r.Outcome != Outcome.Done).ToList();
        if (left.Count > 0) OpenWindow(() => new ResultWindow(done, left, false) { Undo = true });
    }

    internal static void OpenBin() => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "shell:RecycleBinFolder" } });

    private static Task<T> OnUi<T>(Func<T> work) => System.Windows.Application.Current.Dispatcher.InvokeAsync(work).Task;
}
