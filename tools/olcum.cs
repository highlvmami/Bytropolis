#:project ../src/Bytropolis.Scanning/Bytropolis.Scanning.csproj
#:project ../src/Bytropolis.Layout/Bytropolis.Layout.csproj
#:property TargetFramework=net10.0-windows10.0.19041.0
#:property PublishAot=false
// Ölçüm aracı. Yalnız okur.
//   dotnet run -c Release tools/olcum.cs -- tara <klasör>     tarama süresi ve toplamlar
//   dotnet run -c Release tools/olcum.cs -- sahte <düğüm>     sahte veriyle plan süresi ve bellek
using System.Diagnostics;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Layout;
using Bytropolis.Scanning;

DiskTree tree;
if (args is ["tara", var path, ..])
{
    var scan = new ScanSession(new() { Path = path, Threads = args.Length > 2 ? int.Parse(args[2]) : 0 });
    var state = await scan.RunAsync();
    var p = scan.Progress;
    Console.WriteLine($"{state}: {p.Elapsed.TotalSeconds:0.0} sn, {scan.Threads} iş parçacığı, {p.Files} dosya, {p.Folders} klasör, {p.Denied} erişilemedi");
    Console.WriteLine($"mantıksal {p.Logical}  diskte {p.Allocated}");
    tree = scan.Tree;
    int Count(NodeFlags f) { var n = 0; for (var i = 0; i < tree.Count; i++) if (tree.Has(i, f)) n++; return n; }
    Console.WriteLine($"hard link eki {Count(NodeFlags.HardLinkExtra)}, bağ {Count(NodeFlags.Link)}, bulut {Count(NodeFlags.CloudOnly)}, sıkışık {Count(NodeFlags.Compressed)}, seyrek {Count(NodeFlags.Sparse)}");
}
else
{
    var clock0 = Stopwatch.StartNew();
    tree = Demo.CreateLarge(args.Length > 1 ? int.Parse(args[1]) : 1_000_000);
    Console.WriteLine($"{tree.Count} düğüm {clock0.ElapsedMilliseconds} ms'de üretildi");
}
var memory = new PlanMemory();
for (var i = 0; i < 3; i++)
{
    var clock = Stopwatch.StartNew();
    var plan = CityPlanner.Plan(tree, new() { Root = 0 }, memory);
    var bytes = CityPacket.Write(plan);
    Console.WriteLine($"plan {clock.ElapsedMilliseconds} ms, {plan.Buildings.Count} bina, {plan.Districts.Count} mahalle, paket {bytes.Length / 1024} KB");
}
GC.Collect();
Console.WriteLine($"yönetilen bellek {GC.GetTotalMemory(true) / 1048576} MB");
