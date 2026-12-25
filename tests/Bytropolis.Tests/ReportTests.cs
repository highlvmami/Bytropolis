using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Bytropolis.Core;
using Bytropolis.Core.Text;
using Bytropolis.Duplicates;

namespace Bytropolis.Tests;

public class ReportTests
{
    [Fact]
    public void Workbook_keeps_names_as_text_and_numbers_as_numbers()
    {
        using var m = new MemoryStream();
        Workbook.Write(m, [new("Büyük/dosyalar: [1]", [["Ad", "MB"], ["=1+1 & <b>\u0001\ud800 😀", 1234.5], ["x", 7L]], 20, 10), new("İki", [["a"]])]);
        using var zip = new ZipArchive(m, ZipArchiveMode.Read);
        foreach (var e in zip.Entries) using (var s = e.Open()) XDocument.Load(s);
        XDocument Read(string n) { using var s = zip.GetEntry(n)!.Open(); return XDocument.Load(s); }
        var cells = Read("xl/worksheets/sheet1.xml").Descendants().Where(e => e.Name.LocalName == "c").ToList();
        Assert.DoesNotContain(Read("xl/worksheets/sheet1.xml").Descendants(), e => e.Name.LocalName == "f");
        Assert.Equal(("inlineStr", "=1+1 & <b>\ufffd\ufffd 😀"), (cells[2].Attribute("t")!.Value, cells[2].Value));
        Assert.Equal((null, 1234.5), (cells[3].Attribute("t")?.Value, double.Parse(cells[3].Value, CultureInfo.InvariantCulture)));
        Assert.Equal("Büyük dosyalar   1 ", Read("xl/workbook.xml").Descendants().First(e => e.Name.LocalName == "sheet").Attribute("name")!.Value);
    }

    private static byte[] Scene(int w, int h, double sun, int light, bool other = false)
    {
        var p = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                double u = (double)x / w, v = (double)y / h, d = Math.Sqrt((u - sun) * (u - sun) + (v - 0.3) * (v - 0.3));
                var l = other ? 128 + 90 * Math.Sin(u * 21 + v * 3) * Math.Cos(v * 17) : d < 0.18 ? 240 : v > 0.6 ? 60 + 50 * Math.Sin(u * 9) : 110 + 60 * v + 30 * u;
                p.AsSpan((y * w + x) * 4, 3).Fill((byte)Math.Clamp(l + light, 0, 255));
            }
        return p;
    }

    [Fact]
    public void Similar_photos_match_across_size_and_light_but_different_ones_do_not()
    {
        PhotoMark?[] marks = [PhotoMark.Of(Scene(96, 64, 0.5, 0), 96, 64), PhotoMark.Of(Scene(96, 64, 0.5, 0, other: true), 96, 64), PhotoMark.Of(Scene(48, 32, 0.505, 8), 48, 32), PhotoMark.Of(Scene(96, 64, 0.2, 0), 96, 64), PhotoMark.Of(new byte[96 * 64 * 4], 96, 64)];
        Assert.Null(marks[4]);
        Assert.Equal([0, 2], Assert.Single(PhotoMark.Group(marks)));
    }

    [Fact]
    public void Last_start_is_found_by_folder_or_shortcut_name()
    {
        Assert.Equal(@"P:\Cebtenz Svyrf\n.rkr", UserAssist.Decode(@"C:\Program Files\a.exe"));
        var at = new DateTime(2026, 5, 4, 3, 2, 1, DateTimeKind.Utc);
        var value = new byte[72];
        BitConverter.GetBytes(at.ToFileTimeUtc()).CopyTo(value, 60);
        Assert.Equal(at, UserAssist.LastRun(value));
        Assert.Null(UserAssist.LastRun(new byte[72]));
        (string, DateTime)[] runs = [(@"C:\P\Cizim\bin\c.exe", at.AddDays(-9)), (@"C:\P\Cizim 2\c.exe", at), (@"{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}\Defter.lnk", at)];
        Assert.Equal(at.AddDays(-9), UserAssist.For("Çizim", @"C:\P\Cizim\", runs));
        Assert.Equal(at, UserAssist.For("Defter 4.1", null, runs));
        Assert.Null(UserAssist.For("Def", null, runs));
        Assert.Null(UserAssist.For("Başka", null, runs));
    }
}
