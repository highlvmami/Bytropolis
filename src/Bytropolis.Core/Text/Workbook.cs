using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Bytropolis.Core.Text;

/// <summary>Bir sayfa: ilk satır başlıktır. Hücre metin, tam sayı, ondalık ya da tarih olabilir.</summary>
public sealed record Sheet(string Name, IReadOnlyList<object?[]> Rows, params double[] Widths);

/// <summary>Kitaplıksız Excel dosyası (A4). Metinler formül olarak yorumlanmaz: "=..." adlı bir dosya hücrede yazı kalır.</summary>
public static class Workbook
{
    public static void Write(Stream to, IReadOnlyList<Sheet> sheets)
    {
        using var zip = new ZipArchive(to, ZipArchiveMode.Create, leaveOpen: true);
        const string head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>", main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", pack = "http://schemas.openxmlformats.org/package/2006/";
        void Put(string path, string xml) { using var w = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false)); w.Write(head); w.Write(xml); }
        string Each(Func<Sheet, int, string> f) => string.Concat(sheets.Select((s, i) => f(s, i + 1)));

        Put("[Content_Types].xml", $"<Types xmlns=\"{pack}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>"
            + Each((_, i) => $"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>") + "</Types>");
        Put("_rels/.rels", $"<Relationships xmlns=\"{pack}relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Put("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets>" + Each((s, i) => $"<sheet name=\"{Escape(SafeName(s.Name))}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>") + "</sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{pack}relationships\">" + Each((_, i) => $"<Relationship Id=\"rId{i}\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>") + $"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
        // Biçimler: 0 düz, 1 başlık, 2 binlik ayraçlı tam sayı, 3 iki ondalık, 4 tarih.
        Put("xl/styles.xml", $"<styleSheet xmlns=\"{main}\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"5\"><xf/><xf fontId=\"1\" applyFont=\"1\"/><xf numFmtId=\"3\" applyNumberFormat=\"1\"/><xf numFmtId=\"4\" applyNumberFormat=\"1\"/><xf numFmtId=\"14\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>");
        for (var i = 0; i < sheets.Count; i++) Put($"xl/worksheets/sheet{i + 1}.xml", Body(sheets[i], main));
    }

    private static string Body(Sheet s, string main)
    {
        var b = new StringBuilder($"<worksheet xmlns=\"{main}\"><sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        if (s.Widths.Length > 0) b.Append("<cols>").AppendJoin("", s.Widths.Select((w, i) => string.Create(CultureInfo.InvariantCulture, $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{w}\" customWidth=\"1\"/>"))).Append("</cols>");
        b.Append("<sheetData>");
        for (var r = 0; r < s.Rows.Count; r++)
        {
            b.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
            for (var c = 0; c < s.Rows[r].Length; c++)
            {
                var at = $"{(char)('A' + c)}{r + 1}";
                b.Append(s.Rows[r][c] switch
                {
                    null => "",
                    long or int => string.Create(CultureInfo.InvariantCulture, $"<c r=\"{at}\" s=\"2\"><v>{s.Rows[r][c]}</v></c>"),
                    double d => string.Create(CultureInfo.InvariantCulture, $"<c r=\"{at}\" s=\"3\"><v>{d:R}</v></c>"),
                    DateTime t => string.Create(CultureInfo.InvariantCulture, $"<c r=\"{at}\" s=\"4\"><v>{t.ToOADate():R}</v></c>"),
                    var x => $"<c r=\"{at}\" t=\"inlineStr\"{(r == 0 ? " s=\"1\"" : "")}><is><t xml:space=\"preserve\">{Escape(x.ToString()!)}</t></is></c>",
                });
            }
            b.Append("</row>");
        }
        return b.Append("</sheetData></worksheet>").ToString();
    }

    /// <summary>XML'e giremeyen karakterler (dosya adında olabilir) soru işareti kutusuna döner; Excel metin sınırı 32767'dir.</summary>
    private static string Escape(string s)
    {
        var b = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length && b.Length < 32_000; i++)
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) b.Append(s[i]).Append(s[++i]);
            else b.Append(s[i] switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", '\t' => " ", < ' ' or '\uFFFE' or '\uFFFF' => "\uFFFD", var c when char.IsSurrogate(c) => "\uFFFD", var c => c.ToString() });
        return b.ToString();
    }

    private static string SafeName(string name) { var s = string.Concat(name.Select(c => @"[]:*?/\".Contains(c) ? ' ' : c)); return s.Length > 31 ? s[..31] : s; }
}
