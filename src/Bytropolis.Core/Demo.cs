using Bytropolis.Core.Model;

namespace Bytropolis.Core;

/// <summary>Gerçek diske bakmadan örnek şehir üretir (--demo) ve performans denemesi için sahte veri yapar.</summary>
public static class Demo
{
    public const string RootPath = "X:";
    private static readonly DateTime Epoch = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    public static DiskTree Create()
    {
        var t = new DiskTree(RootPath, 8192);
        var r = new Random(8);
        var users = Dir(t, 0, "Users");
        var me = Dir(t, users, "Deniz");
        Fill(t, r, Dir(t, me, "Videos"), 34, 90, 9000, ["Tatil {0}.mp4", "Doğum günü {0}.mkv", "Drone çekimi {0}.mov"], 900);
        Fill(t, r, Dir(t, me, "Pictures"), 420, 1, 24, ["IMG_{0}.jpg", "Ekran görüntüsü {0}.png", "Manzara {0}.heic"], 1400);
        Fill(t, r, Dir(t, me, "Music"), 210, 3, 60, ["Parça {0}.flac", "Kayıt {0}.mp3"], 1200);
        Fill(t, r, Dir(t, me, "Documents"), 180, 0.02, 40, ["Rapor {0}.pdf", "Sunum {0}.pptx", "Notlar {0}.docx"], 1100);
        var down = Dir(t, me, "Downloads");
        Fill(t, r, down, 60, 2, 3200, ["kurulum-{0}.exe", "arşiv-{0}.zip", "belge-{0}.pdf", "film-{0}.mkv"], 700);
        File(t, down, "ubuntu-26.04.iso", 6200, 210);
        File(t, down, "yedek (1).zip", 2400, 800);
        File(t, down, "yedek.zip", 2400, 801);
        var projects = Dir(t, me, "Projeler");
        foreach (var p in new[] { "bahce-sitesi", "hava-durumu", "oyun-motoru", "not-defteri" })
        {
            var proj = Dir(t, projects, p);
            File(t, proj, "package.json", 0.01, 40);
            Fill(t, r, Dir(t, proj, "src"), 70, 0.004, 0.3, ["modul{0}.ts", "sayfa{0}.tsx", "stil{0}.css"], 90);
            var nm = Dir(t, proj, "node_modules");
            for (var i = 0; i < 24; i++)
                Fill(t, r, Dir(t, nm, $"paket-{i}"), 26, 0.002, 4, ["index{0}.js", "harita{0}.map", "tipler{0}.ts"], 300);
        }
        var app = Dir(t, Dir(t, me, "AppData"), "Local");
        Fill(t, r, Dir(t, app, "Temp"), 90, 0.1, 180, ["gecici{0}.tmp", "kurulum{0}.log"], 60);
        var games = Dir(t, 0, "Games");
        foreach (var g in new[] { "Yıldız Yolu", "Kayıp Ada", "Hız Pisti" })
            Fill(t, r, Dir(t, games, g), 22, 40, 7000, ["veri{0}.pak", "doku{0}.ucas", "oyun{0}.exe"], 500);
        var vms = Dir(t, 0, "Sanal Makineler");
        File(t, vms, "gelistirme.vhdx", 38000, 12);
        File(t, vms, "eski-deneme.vmdk", 21000, 760);
        Fill(t, r, Dir(t, 0, "Windows"), 300, 0.1, 500, ["sistem{0}.dll", "surucu{0}.sys", "kaynak{0}.mui"], 400);
        Fill(t, r, Dir(t, 0, "Program Files"), 160, 0.5, 700, ["uygulama{0}.exe", "kitaplik{0}.dll", "veri{0}.dat"], 500);
        return t;
    }

    /// <summary>Örnek şehrin o günkü hali: sonradan oluşan dosyalar yoktur, silinmiş birkaç eski dosya durur.</summary>
    public static DiskTree CreateAt(DateTimeOffset at)
    {
        var now = Create();
        var then = new DiskTree(RootPath, now.Count);
        var map = new Dictionary<int, int> { [DiskTree.Root] = DiskTree.Root };
        foreach (var id in now.Walk(DiskTree.Root))
        {
            if (id == DiskTree.Root || !now.IsDirectory(id) && now.Created(id) > at.UtcTicks) continue;
            map[id] = then.Add(map[now.Parent(id)], new()
            {
                Name = now.Name(id), Flags = now.Flags(id), Created = now.Created(id), Modified = now.Modified(id), Accessed = Math.Min(now.Accessed(id), at.UtcTicks),
                Logical = now.Logical(id), Allocated = now.Allocated(id),
            });
        }
        var downloads = then.Find(RootPath + @"\Users\Deniz\Downloads");
        for (var i = 1; i <= 5; i++)
        {
            var gone = Epoch.AddDays(-50 * i);
            if (at.UtcDateTime < gone && at.UtcDateTime > gone.AddDays(-160)) File(then, downloads, $"eski-kurulum-{i}.iso", 3500 + 900 * i, 50 * i + 160);
        }
        return then;
    }

    /// <summary>Verilen sayıda düğümlük, her çalıştırmada aynı olan sahte ağaç.</summary>
    public static DiskTree CreateLarge(int nodes, int seed = 1)
    {
        var t = new DiskTree(RootPath, nodes + 1);
        var r = new Random(seed);
        var open = new List<int> { 0 };
        string[] ext = ["mp4", "jpg", "mp3", "pdf", "cs", "zip", "dll", "pak", "iso", "dat", "js", "png"];
        var batch = new List<DiskEntry>();
        while (t.Count < nodes)
        {
            var parent = open[r.Next(Math.Max(0, open.Count - 4000), open.Count)];
            batch.Clear();
            var files = Math.Min(r.Next(4, 60), nodes - t.Count);
            for (var i = 0; i < files; i++)
            {
                var size = (long)Math.Exp(r.NextDouble() * r.NextDouble() * 22);
                batch.Add(Entry($"dosya{t.Count + i}.{ext[r.Next(ext.Length)]}", size, r.Next(0, 1500)));
            }
            var dirs = Math.Min(r.Next(1, 5), Math.Max(0, nodes - t.Count - files));
            for (var i = 0; i < dirs; i++) batch.Add(new DiskEntry { Name = $"klasor{t.Count + i}", Flags = NodeFlags.Directory });
            var first = t.AddChildren(parent, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(batch));
            for (var i = 0; i < dirs; i++) open.Add(first + files + i);
        }
        return t;
    }

    private static int Dir(DiskTree t, int parent, string name) =>
        t.Add(parent, new DiskEntry { Name = name, Flags = NodeFlags.Directory });

    private static void File(DiskTree t, int parent, string name, double mb, int ageDays) =>
        t.Add(parent, Entry(name, (long)(mb * 1048576), ageDays));

    private static DiskEntry Entry(string name, long size, int ageDays)
    {
        var ticks = Epoch.AddDays(-ageDays).Ticks;
        return new DiskEntry
        {
            Name = name, Logical = size, Allocated = (size + 4095) / 4096 * 4096,
            Created = ticks, Modified = ticks, Accessed = ticks,
        };
    }

    private static void Fill(DiskTree t, Random r, int parent, int count, double minMb, double maxMb, string[] names, int maxAge)
    {
        for (var i = 1; i <= count; i++)
        {
            var mb = minMb * Math.Pow(maxMb / minMb, Math.Pow(r.NextDouble(), 1.6));
            File(t, parent, string.Format(names[r.Next(names.Length)], i), mb, r.Next(0, maxAge));
        }
    }
}
