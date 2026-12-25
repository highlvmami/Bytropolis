using System.Collections.Frozen;

namespace Bytropolis.Core.Model;

/// <summary>Dosya türünü uzantıdan bulur. İçeriğe bakmaz.</summary>
public static class Categories
{
    private static readonly FrozenDictionary<string, FileCategory> Map = Build();
    private static readonly FrozenDictionary<string, FileCategory>.AlternateLookup<ReadOnlySpan<char>> Lookup =
        Map.GetAlternateLookup<ReadOnlySpan<char>>();

    public static FileCategory Of(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1 && Lookup.TryGetValue(name.AsSpan(dot + 1), out var c)
            ? c : FileCategory.Unknown;
    }

    private static FrozenDictionary<string, FileCategory> Build()
    {
        var map = new Dictionary<string, FileCategory>(StringComparer.OrdinalIgnoreCase);
        void Add(FileCategory c, string list)
        {
            foreach (var e in list.Split(' ')) map[e] = c;
        }
        Add(FileCategory.Video, "mp4 mkv avi mov wmv webm m4v mpg mpeg flv 3gp m2ts vob ogv");
        Add(FileCategory.Image, "jpg jpeg png gif bmp tif tiff webp heic heif avif raw cr2 cr3 nef arw dng psd psb ai svg ico xcf kra blend");
        Add(FileCategory.Audio, "mp3 wav flac aac m4a ogg opus wma aiff aif mid midi als flp");
        Add(FileCategory.Document, "pdf doc docx xls xlsx ppt pptx odt ods odp txt rtf md csv epub mobi tex one pages numbers key log");
        Add(FileCategory.Code, "cs js mjs cjs ts tsx jsx py java kt c cpp cc h hpp go rs rb php swift dart html htm css scss less json xml yaml yml toml sql sh ps1 bat cmd vue svelte lua r ipynb map gradle csproj sln slnx");
        Add(FileCategory.Archive, "zip rar 7z tar gz bz2 xz zst cab lz4 tgz nupkg jar war apk aab whl");
        Add(FileCategory.Program, "exe dll msi msix appx sys ocx drv com scr so dylib pyd node lib obj pdb winmd mui efi");
        Add(FileCategory.Game, "pak ucas utoc vpk bsa ba2 forge rpf wad unity3d assets ress bundle gcf rom nds gba nes sfc pck uasset umap big");
        Add(FileCategory.DiskImage, "iso img vhd vhdx vmdk vdi qcow2 wim esd dmg ova avhdx hdd toast");
        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
