#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Bytropolis.Shared;

/// <summary>
/// Güncellemeyi uygular ve ilk açılışları izler. Yeni sürüm üst üste iki kez sağlıklı açılamazsa
/// önceki paketi ve yedeği geri koyar, bozuk sürümü engeller (G9, G10).
/// </summary>
public sealed class Guard
{
    private const int Allowed = 2;
    private static readonly string[] Saved = ["settings.json", "bytropolis.db", "bytropolis.db-wal", "bytropolis.db-shm"];
    private readonly Install _install;
    private readonly string _folder;
    private readonly string _data;

    public Guard(Install install, string folder)
    {
        (_install, _folder, _data) = (install, folder, Path.GetDirectoryName(folder)!);
        ApplyPackage = install.Apply;
        Start = args => Launch.Start(install.App, args, install.Current);
    }

    /// <summary>Testler gerçek kurulum olmadan karar akışını sınasın diye değiştirilebilir.</summary>
    internal Func<string, string, bool> ApplyPackage { get; set; }
    internal Func<string[], Process> Start { get; set; }
    /// <summary>Şehir bu sürede görünmezse açılış bozuk sayılır.</summary>
    internal TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(90);

    public int Run(string[] args)
    {
        using var one = new Mutex(true, @"Local\Bytropolis-bekci", out var first);
        if (!first) return 0;
        try
        {
            var running = _install.Running();
            if (running.Count > 0) { foreach (var p in running) p.Dispose(); Start(args).Dispose(); return 0; }
            var state = GuardState.Load(_folder);
            if (state.Pending is not null) Update(state);
            if (state.Trying is null) { Start(args).Dispose(); return 0; }
            Watch(state, args);
            return 0;
        }
        finally { one.ReleaseMutex(); }
    }

    private void Update(GuardState state)
    {
        var (version, file, hash) = (state.Pending!, state.PendingFile, state.PendingSha256);
        var now = _install.Version;
        state.ClearPending();
        // Geri dönülecek paket yoksa ya da paket indirildiği gibi değilse hiçbir şeye dokunulmaz.
        var problem = file is null || !File.Exists(file) || now is null ? "missing"
            : !string.Equals(Install.Sha256(file), hash, StringComparison.OrdinalIgnoreCase) ? "hash"
            : !File.Exists(state.PreviousPackage) ? "previous" : null;
        if (problem is null)
        {
            Backup(state);
            (state.Trying, state.Previous, state.FailedStarts) = (version, now, 0);
            state.Save();
            if (ApplyPackage(file!, version)) return;
            problem = "apply";
            state.Trying = null;
            if (_install.Version != now) ApplyPackage(state.PreviousPackage, now!);
        }
        state.Problem = problem;
        state.Save();
    }

    private void Watch(GuardState state, string[] args)
    {
        while (true)
        {
            File.Delete(state.HealthyMark);
            File.Delete(state.ClosedMark);
            bool? healthy = null;
            try
            {
                using var app = Start(args);
                healthy = Wait(state, app);
            }
            catch (System.ComponentModel.Win32Exception) { healthy = false; }
            catch (InvalidOperationException) { healthy = false; }
            if (healthy is null) return; // kullanıcı kapattı: karar sonraki açılışa kalır
            if (healthy.Value)
            {
                (state.Trying, state.Previous, state.FailedStarts) = (null, null, 0);
                state.Save();
                File.Delete(state.PreviousPackage);
                return;
            }
            state.FailedStarts++;
            state.Save();
            if (state.FailedStarts < Allowed) continue;
            Rollback(state);
            Start(args).Dispose();
            return;
        }
    }

    private bool? Wait(GuardState state, Process app)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < Patience)
        {
            var gone = app.WaitForExit(200);
            if (File.Exists(state.HealthyMark)) return true;
            if (gone) return File.Exists(state.ClosedMark) ? null : false;
        }
        // Şehrini hiç gösterememiş, askıda kalmış kopya. Dosya işlemi başlatmış olamaz.
        try { app.Kill(); app.WaitForExit(10_000); } catch (InvalidOperationException) { }
        return false;
    }

    private void Rollback(GuardState state)
    {
        var (bad, good) = (state.Trying!, state.Previous);
        state.Block(bad);
        state.Trying = null;
        state.FailedStarts = 0;
        state.Problem = good is not null && ApplyPackage(state.PreviousPackage, good) ? null : "rollback";
        if (state.Problem is null)
        {
            Restore(state);
            state.RolledBack = bad;
            KeepForNextTime(state, bad, good!);
        }
        state.Save();
    }

    /// <summary>Kurulu sürümün paketi yerine konur ki sonraki güncellemede geri dönüş yine hazırlanabilsin; bozuk paket kaldırılır.</summary>
    private void KeepForNextTime(GuardState state, string bad, string good)
    {
        try
        {
            if (!Directory.Exists(_install.Packages)) return;
            foreach (var f in Directory.GetFiles(_install.Packages, "*-" + bad + "-full.nupkg")) File.Delete(f);
            var name = Path.Combine(_install.Packages, "Bytropolis-" + good + "-full.nupkg");
            if (!File.Exists(name)) File.Move(state.PreviousPackage, name);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void Backup(GuardState state)
    {
        if (Directory.Exists(state.Backup)) Directory.Delete(state.Backup, recursive: true);
        Directory.CreateDirectory(state.Backup);
        foreach (var f in Saved)
            if (File.Exists(Path.Combine(_data, f))) File.Copy(Path.Combine(_data, f), Path.Combine(state.Backup, f));
    }

    private void Restore(GuardState state)
    {
        foreach (var f in Saved)
        {
            // Yedekte olmayan günlük dosyası yenidir; eski veritabanıyla kalırsa onu bozar.
            File.Delete(Path.Combine(_data, f));
            if (File.Exists(Path.Combine(state.Backup, f))) File.Copy(Path.Combine(state.Backup, f), Path.Combine(_data, f));
        }
    }
}
