using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Bytropolis.Core;
using Bytropolis.Operations;
using Bytropolis.Storage;

namespace Bytropolis.Tests;

public sealed class TextKeyTests
{
    private static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, @"..\..\src"));

    [Fact]
    public void Both_languages_say_the_same_thing()
    {
        var (tr, en) = (Texts.Load("tr"), Texts.Load("en"));
        Assert.Equal(tr.Keys.Order(), en.Keys.Order());
        static string Places(string s) => string.Join(",", Regex.Matches(s, @"\{\d[^}]*\}").Select(m => m.Value).Distinct().Order());
        foreach (var (k, v) in tr)
        {
            Assert.False(string.IsNullOrWhiteSpace(v) || string.IsNullOrWhiteSpace(en[k]), k);
            Assert.True(Places(v) == Places(en[k]), k);
        }
        // İngilizce metinde Türkçe harf unutulmuş çeviridir.
        Assert.Equal(["settings.language.tr"], en.Where(p => p.Value.AsSpan().IndexOfAny("çğıöşüÇĞİÖŞÜ") >= 0).Select(p => p.Key).Except(["setup.language.tr"]));
    }

    /// <summary>Kodda geçen metin anahtarı iki dilde de olmalı; yoksa kullanıcı "[anahtar]" görür.</summary>
    [Fact]
    public void Every_key_used_in_code_exists_in_both_languages()
    {
        var known = Texts.Load("tr").Keys.Select(k => k[..k.IndexOf('.')]).ToHashSet();
        var used = Directory.EnumerateFiles(Source(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".ts")) && !f.Contains(@"\obj\") && !f.Contains(@"\node_modules\") && !f.Contains(@"\dist\"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), """["']([a-z][A-Za-z]*\.[a-zA-Z][A-Za-z0-9.]*)["']""").Select(m => m.Groups[1].Value))
            .Where(k => known.Contains(k[..k.IndexOf('.')]))
            .Concat(Enum.GetNames<Outcome>().Select(o => "outcome." + o)).Concat(Enum.GetNames<ChangeKind>().Select(o => "history." + o)).Distinct();
        foreach (var lang in Texts.Languages)
        {
            var map = Texts.Load(lang);
            var missing = used.Where(k => !map.ContainsKey(k) && !Regex.IsMatch(k, @"\.(json|exe|cs|gradle|py|example|db|log|txt|ico|html)\b|\.$"));
            Assert.Equal("", string.Join(", ", missing));
        }
    }
}
