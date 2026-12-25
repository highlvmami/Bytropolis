using System.Security.Cryptography;
using Bytropolis.Core.Model;
using Bytropolis.Scanning;

namespace Bytropolis.Operations;

public enum Outcome { Done, Forbidden, Changed, Gone, InUse, Denied, NoBin, Unread, CloudOnly, LastCopy, NoSpace, Exists, Canceled, Failed, NotRecycled }

/// <param name="Reason">Metin anahtarı; yoksa sonuç kendi başına yeter.</param>
/// <param name="BinPath">Geri almak için kutudaki yer.</param>
public sealed record ItemResult(ChangeTarget Target, Outcome Outcome, string? Reason = null, string? BinPath = null, string? NewPath = null);

/// <summary>Silinecek kaydın son kopya olup olmadığını denetleyen kural (K6). Arayüzden bağımsız, her işlemde sorulur.</summary>
public interface IKeepRule
{
    /// <param name="batch">Bu işlemde gidecek bütün yollar.</param>
    /// <param name="final">Silmeden hemen önceki soru: içerik de okunup karşılaştırılır.</param>
    /// <returns>Silinebilirse null, değilse metin anahtarı.</returns>
    string? Refuse(ChangeTarget target, IReadOnlyList<string> batch, bool final);
}

/// <summary>
/// Dosya değiştiren tek sınıf (D3–D7, D12). Her kayıtta sıra aynıdır: yasak bölge → taramadakiyle aynı mı →
/// son kopya mı → kutuya sığıyor mu → işlem → sonucu diskten doğrula. Şüphede reddeder.
/// </summary>
public sealed class FileChanger(Func<ProtectionPolicy> policy, IKeepRule? keep = null)
{
    /// <summary>Testler kutunun kapalı ya da dolu olduğu durumu gerçek ayara dokunmadan kursun diye değiştirilebilir.</summary>
    internal Func<string, long, string?> BinCheck { get; set; } = RecycleBin.Check;
    internal Func<string, Shell.Result> Send { get; set; } = Shell.Recycle;

    public Task<IReadOnlyList<ItemResult>> RecycleAsync(IReadOnlyList<ChangeTarget> targets, Action<int, ItemResult> done, CancellationToken cancel) => OnSta(() =>
    {
        var batch = targets.Select(t => t.Path).ToList();
        return Each(targets, done, cancel, t => Refuse(t, batch, out _, final: true) ?? Discard(t));
    });

    /// <summary>Başka sürücüye taşır: kopyala, içeriği doğrula, sonra eskisini kutuya gönder.</summary>
    public Task<IReadOnlyList<ItemResult>> MoveAsync(IReadOnlyList<ChangeTarget> targets, string folder, Action<int, ItemResult> done, Action<long> copied, CancellationToken cancel) => OnSta(() =>
    {
        var batch = targets.Select(t => t.Path).ToList();
        return Each(targets, done, cancel, t => MoveOne(t, folder, batch, copied, cancel));
    });

    /// <summary>Kutudan eski yerine koyar. Yerinde başka bir şey varsa üstüne yazmaz.</summary>
    public Task<IReadOnlyList<ItemResult>> RestoreAsync(IReadOnlyList<ItemResult> items, CancellationToken cancel) => OnSta(() =>
        Each([.. items.Select(i => i.Target)], (_, _) => { }, cancel, t =>
        {
            var item = items.First(i => i.Target == t);
            if (item.BinPath is not { } bin || !Path.Exists(LongPath.Extend(bin))) return new(t, Outcome.Gone, "undo.gone");
            if (!InBin(bin)) return new(t, Outcome.Forbidden, "zone.unclear");
            var zone = policy().ZoneOf(t.Path);
            if (!zone.Allowed) return new(t, Outcome.Forbidden, zone.Reason);
            if (Path.Exists(LongPath.Extend(t.Path))) return new(t, Outcome.Exists, "undo.exists");
            var parent = Path.GetDirectoryName(t.Path)!;
            Directory.CreateDirectory(LongPath.Extend(parent));
            var r = Shell.Restore(bin, parent, Path.GetFileName(t.Path));
            if (!Path.Exists(LongPath.Extend(t.Path))) return new(t, Translate(r.Code));
            RecycleBin.Forget(bin, t.Path);
            return new(t, Outcome.Done);
        }));

    /// <summary>Onaydan önceki toplu denetim. Reddedilenleri döner; kutunun toplamı da alıp alamayacağına bakar.</summary>
    public IReadOnlyDictionary<ChangeTarget, ItemResult> Review(IReadOnlyList<ChangeTarget> targets, bool move = false)
    {
        var batch = targets.Select(t => t.Path).ToList();
        var refused = new Dictionary<ChangeTarget, ItemResult>();
        var sums = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in targets)
        {
            ItemResult? no;
            FolderFacts? facts = null;
            try { no = Refuse(t, batch, out facts, move: move); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { no = new(t, Outcome.Unread); }
            if (no is null)
            {
                var drive = Path.GetPathRoot(t.Path)!;
                var sum = sums.GetValueOrDefault(drive) + (facts?.Bytes ?? Math.Max(t.Size, 0));
                if (BinCheck(t.Path, sum) is { } why) no = new(t, Outcome.NoBin, why == "bin.tooBig" ? "bin.full" : why);
                else sums[drive] = sum;
            }
            if (no is not null) refused[t] = no;
        }
        return refused;
    }

    /// <summary>İşlem yapılmadan bütün denetimler. Onay penceresi de bunu gösterir.</summary>
    public ItemResult? Refuse(ChangeTarget t, IReadOnlyList<string> batch, out FolderFacts? facts, bool final = false, bool move = false)
    {
        facts = null;
        if (!Path.Exists(LongPath.Extend(t.Path))) return new(t, Outcome.Gone);
        var zone = policy().CheckForChange(t.Path);
        if (!zone.Allowed) return new(t, Outcome.Forbidden, zone.Reason);

        if (FileProbe.Identify(t.Path) is not { } now) return new(t, Outcome.Unread);
        if ((now.Flags & NodeFlags.CloudOnly) != 0) return new(t, Outcome.CloudOnly);
        if ((now.Flags & NodeFlags.Directory) != 0 != t.IsDirectory || now.FileId != t.FileId) return new(t, Outcome.Changed);
        if (t.IsDirectory)
        {
            facts = FolderFacts.Of(t.Path);
            if (facts.Unread) return new(t, Outcome.Unread);
            if (facts.HasWindows) return new(t, Outcome.Forbidden, "zone.system");
            if (facts.HasCloudOnly) return new(t, Outcome.CloudOnly);
            if (facts.Stamp != t.Stamp) return new(t, Outcome.Changed);
        }
        else if (now.ModifiedUtcTicks != t.Modified || t.Size >= 0 && now.Size != t.Size) return new(t, Outcome.Changed);

        if (!move && keep?.Refuse(t, batch, final) is { } last) return new(t, Outcome.LastCopy, last);
        return BinCheck(t.Path, facts?.Bytes ?? now.Size) is { } why ? new(t, Outcome.NoBin, why) : null;
    }

    private ItemResult Discard(ChangeTarget t)
    {
        var r = Send(t.Path);
        if (r.Refused) return new(t, Outcome.NoBin, "bin.refused");
        if (Path.Exists(LongPath.Extend(t.Path))) return new(t, r.Code == 0 ? Outcome.Failed : Translate(r.Code));
        // Yer boşaldı ama kutuda karşılığı yoksa bunu saklamayız.
        return r.BinPath is { } bin && Path.Exists(LongPath.Extend(bin)) ? new(t, Outcome.Done, BinPath: bin) : new(t, Outcome.NotRecycled);
    }

    private ItemResult MoveOne(ChangeTarget t, string folder, IReadOnlyList<string> batch, Action<long> copied, CancellationToken cancel)
    {
        // Taşınan dosya yok olmaz, bu yüzden son kopya kuralı taşımaya uygulanmaz.
        if (Refuse(t, batch, out var facts, move: true) is { } no) return no;
        if (facts?.HasLink == true) return new(t, Outcome.Failed, "move.link");
        var to = policy().ZoneOf(folder + "\\" + t.Name);
        if (!to.Allowed || policy().CheckForChange(folder) is { Allowed: false, Reason: not ("zone.root" or "zone.profile") }) return new(t, Outcome.Forbidden, "move.badFolder");
        var target = Path.Combine(folder, t.Name);
        if (string.Equals(Path.GetPathRoot(target), Path.GetPathRoot(t.Path), StringComparison.OrdinalIgnoreCase)) return new(t, Outcome.Failed, "move.sameDrive");
        return CopyVerifyDiscard(t, target, facts, copied, cancel);
    }

    /// <summary>Hedef önce geçici adla yazılır; doğrulanmadan asıl adını almaz, eskisine dokunulmaz.</summary>
    internal ItemResult CopyVerifyDiscard(ChangeTarget t, string target, FolderFacts? facts, Action<long> copied, CancellationToken cancel)
    {
        if (Path.Exists(LongPath.Extend(target))) return new(t, Outcome.Exists, "move.exists");
        var bytes = facts?.Bytes ?? Math.Max(t.Size, 0);
        if (new DriveInfo(Path.GetPathRoot(target)!).AvailableFreeSpace < bytes + 64L * 1024 * 1024) return new(t, Outcome.NoSpace);
        var temp = target + ".bytropolis-tasiniyor";
        if (Path.Exists(LongPath.Extend(temp))) return new(t, Outcome.Exists, "move.leftover");
        try
        {
            if (t.IsDirectory) CopyFolder(t.Path, temp, copied, cancel); else CopyFile(t.Path, temp, copied, cancel);
            // Kopyalanırken kaynak değiştiyse kopya eskidir.
            if (t.IsDirectory ? FolderFacts.Of(t.Path).Stamp != t.Stamp : FileProbe.Identify(t.Path) is not { } now || now.ModifiedUtcTicks != t.Modified)
            {
                Drop(temp);
                return new(t, Outcome.Changed);
            }
            if (t.IsDirectory) Directory.Move(LongPath.Extend(temp), LongPath.Extend(target)); else File.Move(LongPath.Extend(temp), LongPath.Extend(target), overwrite: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException)
        {
            Drop(temp);
            return new(t, e is OperationCanceledException ? Outcome.Canceled : e is InvalidDataException ? Outcome.Failed : Translate(e.HResult), e is InvalidDataException ? "move.mismatch" : null);
        }
        var gone = Discard(t);
        return gone.Outcome == Outcome.Done ? gone with { NewPath = target } : gone with { Reason = "move.leftOriginal", NewPath = target };
    }

    private static void CopyFolder(string from, string to, Action<long> copied, CancellationToken cancel)
    {
        var source = new DirectoryInfo(LongPath.Extend(from));
        var made = Directory.CreateDirectory(LongPath.Extend(to));
        foreach (var f in source.EnumerateFiles()) CopyFile(from + "\\" + f.Name, to + "\\" + f.Name, copied, cancel);
        foreach (var d in source.EnumerateDirectories()) CopyFolder(from + "\\" + d.Name, to + "\\" + d.Name, copied, cancel);
        (made.CreationTimeUtc, made.LastWriteTimeUtc, made.Attributes) = (source.CreationTimeUtc, source.LastWriteTimeUtc, source.Attributes);
    }

    private static void CopyFile(string from, string to, Action<long> copied, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        File.Copy(LongPath.Extend(from), LongPath.Extend(to), overwrite: false); // tarihleri, öznitelikleri ve ek akışları da taşır
        if (!Hash(from, cancel).AsSpan().SequenceEqual(Hash(to, cancel))) throw new InvalidDataException("Kopya aslıyla aynı değil.");
        copied(new FileInfo(LongPath.Extend(to)).Length);
    }

    private static byte[] Hash(string path, CancellationToken cancel)
    {
        using var s = new FileStream(LongPath.Extend(path), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        for (int n; (n = s.Read(buffer)) > 0;) { cancel.ThrowIfCancellationRequested(); h.AppendData(buffer, 0, n); }
        return h.GetHashAndReset();
    }

    /// <summary>Yalnız bizim az önce yazdığımız geçici kopyayı kaldırır.</summary>
    private static void Drop(string temp)
    {
        if (!temp.EndsWith(".bytropolis-tasiniyor", StringComparison.Ordinal)) return;
        try
        {
            if (Directory.Exists(LongPath.Extend(temp))) Directory.Delete(LongPath.Extend(temp), recursive: true);
            else if (File.Exists(LongPath.Extend(temp))) { File.SetAttributes(LongPath.Extend(temp), FileAttributes.Normal); File.Delete(LongPath.Extend(temp)); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool InBin(string path) =>
        ProtectionPolicy.Normalize(path) is { } p && p[3..].Split('\\') is [var first, _, var name] &&
        first.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) && name.StartsWith("$R", StringComparison.OrdinalIgnoreCase);

    private static Outcome Translate(int hr) => unchecked((uint)hr) switch
    {
        0x80070020 or 0x80070021 or 0x80270027 or 0x80270028 => Outcome.InUse,
        0x80070005 or 0x80270021 or 0x80270022 => Outcome.Denied,
        0x80070002 or 0x80070003 => Outcome.Gone,
        0x80070070 or 0x80070027 => Outcome.NoSpace,
        _ => Outcome.Failed,
    };

    private static List<ItemResult> Each(IReadOnlyList<ChangeTarget> targets, Action<int, ItemResult> done, CancellationToken cancel, Func<ChangeTarget, ItemResult> one)
    {
        var results = new List<ItemResult>(targets.Count);
        for (var i = 0; i < targets.Count; i++)
        {
            ItemResult r;
            if (cancel.IsCancellationRequested) r = new(targets[i], Outcome.Canceled);
            else
                try { r = one(targets[i]); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException) { r = new(targets[i], Translate(e.HResult)); }
            results.Add(r);
            done(i, r);
        }
        return results;
    }

    private static Task<IReadOnlyList<ItemResult>> OnSta(Func<IReadOnlyList<ItemResult>> work)
    {
        var result = new TaskCompletionSource<IReadOnlyList<ItemResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { result.SetResult(work()); } catch (Exception e) { result.SetException(e); } }) { IsBackground = false, Name = "dosya-islemi" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }
}
