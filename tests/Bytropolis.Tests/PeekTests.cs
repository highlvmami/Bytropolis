using Bytropolis.Scanning;

namespace Bytropolis.Tests;

public sealed class PeekTests
{
    [Fact]
    public void Reading_does_not_make_a_file_look_recently_used()
    {
        using var tmp = new TempFolder();
        var f = tmp.File("eski.txt", 5000, (byte)'a');
        var long_ago = new DateTime(2020, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastAccessTimeUtc(f, long_ago);
        Assert.StartsWith("aaaa", TextPeek.Read(f));
        using (var s = QuietFile.Open(f, sequential: true)) Assert.Equal(5000, s.Read(new byte[9000]));
        Assert.Equal(long_ago, File.GetLastAccessTimeUtc(f));
    }

    [Fact]
    public void Text_preview_is_short_and_refuses_what_is_not_text()
    {
        using var tmp = new TempFolder();
        string Put(string name, byte[] data) { var p = tmp.File(name, 1); File.WriteAllBytes(p, data); return p; }
        Assert.Equal(901, TextPeek.Read(Put("uzun.md", System.Text.Encoding.UTF8.GetBytes(new string('ş', 3000))))!.Length);
        Assert.Equal("İğne", TextPeek.Read(Put("utf16.txt", [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("İğne")])));
        Assert.Null(TextPeek.Read(Put("sahte.txt", [1, 0, 2, 0, 0])));
        Assert.Null(TextPeek.Read(Put("bos.txt", [])));
        Assert.Null(TextPeek.Read(Put("program.exe", [65, 66])));
    }
}
