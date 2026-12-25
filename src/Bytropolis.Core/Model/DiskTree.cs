using System.Runtime.CompilerServices;

namespace Bytropolis.Core.Model;

/// <summary>
/// Taranan ağaç. Bir milyon düğümde bellek az kalsın diye nesne değil dizi tutar.
/// Bütün okuma ve yazmalar <see cref="Gate"/> kilidi altında yapılır.
/// Düğüm kimliği dizideki yeridir ve oturum boyunca başka bir şeye verilmez.
/// </summary>
public sealed class DiskTree
{
    private readonly NameTable _name;
    private int[] _parent, _firstChild, _nextSibling, _fileCount;
    private long[] _logical, _allocated, _created, _modified, _accessed;
    private ulong[] _fileId;
    private NodeFlags[] _flags;
    private FileCategory[] _category;

    public DiskTree(string rootPath, int capacity = 1024)
    {
        RootPath = TrimEnd(rootPath);
        _name = new NameTable(capacity);
        _parent = new int[capacity];
        _firstChild = new int[capacity];
        _nextSibling = new int[capacity];
        _fileCount = new int[capacity];
        _logical = new long[capacity];
        _allocated = new long[capacity];
        _created = new long[capacity];
        _modified = new long[capacity];
        _accessed = new long[capacity];
        _fileId = new ulong[capacity];
        _flags = new NodeFlags[capacity];
        _category = new FileCategory[capacity];
        _name[0] = RootPath;
        _parent[0] = -1;
        _firstChild[0] = -1;
        _nextSibling[0] = -1;
        _flags[0] = NodeFlags.Directory;
        Count = 1;
    }

    public Lock Gate { get; } = new();
    public string RootPath { get; }
    public int Count { get; private set; }
    public long Version { get; private set; }
    public const int Root = 0;

    public string Name(int id) => _name[id];
    internal int PackedNameBytes => _name.PackedBytes;
    /// <summary>Büyük küçük harf ayırmadan arar; dizge üretmez.</summary>
    public bool NameContains(int id, string text) => _name.Contains(id, text);
    public int Parent(int id) => _parent[id];
    public int FirstChild(int id) => _firstChild[id];
    public int NextSibling(int id) => _nextSibling[id];
    public long Logical(int id) => _logical[id];
    public long Allocated(int id) => _allocated[id];
    public long Created(int id) => _created[id];
    public long Modified(int id) => _modified[id];
    public long Accessed(int id) => _accessed[id];
    public ulong FileId(int id) => _fileId[id];
    public NodeFlags Flags(int id) => _flags[id];
    public FileCategory Category(int id) => _category[id];

    /// <summary>Klasörde: altındaki dosya sayısı. Dosyada: 1.</summary>
    public int FileCount(int id) => Has(id, NodeFlags.Directory | NodeFlags.Rest) ? _fileCount[id] : 1;

    public bool IsDirectory(int id) => (_flags[id] & NodeFlags.Directory) != 0;
    public bool Has(int id, NodeFlags flag) => (_flags[id] & flag) != 0;
    public bool IsValid(int id) => id >= 0 && id < Count && !Has(id, NodeFlags.Removed);

    /// <summary>Son erişim, değiştirme ve oluşturmanın en yenisi (B9).</summary>
    public long LastUsed(int id) => Math.Max(_accessed[id], Math.Max(_modified[id], _created[id]));

    public ChildEnumerable Children(int id) => new(this, id);

    public string PathOf(int id)
    {
        if (id == Root) return RootPath.EndsWith(':') ? RootPath + "\\" : RootPath;
        var parts = new Stack<string>();
        for (var n = id; n > 0; n = _parent[n]) parts.Push(_name[n]);
        return RootPath + "\\" + string.Join('\\', parts);
    }

    public int Depth(int id)
    {
        var d = 0;
        for (var n = _parent[id]; n >= 0; n = _parent[n]) d++;
        return d;
    }

    /// <summary>Yolu düğüme çevirir. Bulunamazsa -1.</summary>
    public int Find(string path)
    {
        path = TrimEnd(path);
        if (path.Equals(RootPath, StringComparison.OrdinalIgnoreCase)) return Root;
        if (path.Length <= RootPath.Length + 1 || path[RootPath.Length] != '\\' ||
            !path.StartsWith(RootPath, StringComparison.OrdinalIgnoreCase)) return -1;
        var node = Root;
        foreach (var part in path[(RootPath.Length + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            node = FindChild(node, part);
            if (node < 0) return -1;
        }
        return node;
    }

    public int FindChild(int parent, string name)
    {
        for (var c = _firstChild[parent]; c >= 0; c = _nextSibling[c])
            if (_name.Same(c, name)) return c;
        return -1;
    }

    /// <summary>Kayıtları klasöre ekler ve toplamları köke kadar taşır. İlk eklenenin kimliğini döner.</summary>
    public int AddChildren(int parent, ReadOnlySpan<DiskEntry> entries)
    {
        EnsureCapacity(Count + entries.Length);
        var first = Count;
        long logical = 0, allocated = 0;
        var files = 0;
        foreach (ref readonly var e in entries)
        {
            var id = Count++;
            Write(id, e);
            _parent[id] = parent;
            _firstChild[id] = -1;
            _nextSibling[id] = _firstChild[parent];
            _firstChild[parent] = id;
            if (e.IsDirectory) continue;
            files++;
            logical += _logical[id];
            allocated += _allocated[id];
        }
        Propagate(parent, logical, allocated, files);
        return first;
    }

    public int Add(int parent, DiskEntry entry) => AddChildren(parent, new ReadOnlySpan<DiskEntry>(ref entry));

    /// <summary>Klasöre tek tek bilinmeyen dosyaların toplamını ekler.</summary>
    public void AddRest(int parent, long logical, long allocated, int files)
    {
        var id = AddChildren(parent, [new DiskEntry { Name = "", Flags = NodeFlags.Rest, Logical = logical, Allocated = allocated }]);
        _fileCount[id] = files;
        Propagate(parent, 0, 0, files - 1);
    }

    public void UpdateFile(int id, in DiskEntry e)
    {
        var dl = -_logical[id];
        var da = -_allocated[id];
        Write(id, e);
        Propagate(_parent[id], dl + _logical[id], da + _allocated[id], 0);
    }

    /// <summary>
    /// Aynı dosyaya giden hard link'lerden hangisinin alanı taşıyacağını taramanın sırasından bağımsız seçer:
    /// en sığ, eşitse adı önce gelen yol. Böylece aynı disk hep aynı şehri verir.
    /// </summary>
    public void SettleHardLinks()
    {
        var groups = new Dictionary<ulong, List<int>>();
        for (var i = 1; i < Count; i++) if (Has(i, NodeFlags.HardLinkExtra) && IsValid(i)) groups.TryAdd(_fileId[i], []);
        if (groups.Count == 0) return;
        for (var i = 1; i < Count; i++) if (!IsDirectory(i) && IsValid(i) && groups.TryGetValue(_fileId[i], out var g)) g.Add(i);
        foreach (var g in groups.Values)
        {
            var now = g.FindIndex(i => !Has(i, NodeFlags.HardLinkExtra));
            if (now < 0 || g.Count < 2) continue;
            var best = g.Select(i => (Id: i, Depth: Depth(i), Path: PathOf(i))).OrderBy(x => x.Depth).ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase).First().Id;
            var old = g[now];
            if (best == old) continue;
            var (l, a) = (_logical[old], _allocated[old]);
            (_logical[old], _allocated[old], _logical[best], _allocated[best]) = (0, 0, l, a);
            _flags[old] |= NodeFlags.HardLinkExtra;
            _flags[best] &= ~NodeFlags.HardLinkExtra;
            Propagate(_parent[old], -l, -a, 0);
            Propagate(_parent[best], l, a, 0);
        }
    }

    public void Rename(int id, string name)
    {
        _name[id] = name;
        if (!IsDirectory(id)) _category[id] = Categories.Of(name);
        Version++;
    }

    public void Move(int id, int newParent)
    {
        var (l, a, f) = (_logical[id], _allocated[id], FileCount(id));
        Unlink(id);
        Propagate(_parent[id], -l, -a, -f);
        _parent[id] = newParent;
        _nextSibling[id] = _firstChild[newParent];
        _firstChild[newParent] = id;
        Propagate(newParent, l, a, f);
    }

    public void Remove(int id)
    {
        if (id == Root || !IsValid(id)) return;
        Unlink(id);
        Propagate(_parent[id], -_logical[id], -_allocated[id], -FileCount(id));
        MarkRemoved(id);
    }

    /// <summary>Klasörün altını boşaltır, klasör kalır. Yeniden tarama öncesi kullanılır.</summary>
    public void Clear(int id)
    {
        for (var c = _firstChild[id]; c >= 0;)
        {
            var next = _nextSibling[c];
            MarkRemoved(c);
            c = next;
        }
        _firstChild[id] = -1;
        var (l, a, f) = (_logical[id], _allocated[id], _fileCount[id]);
        Propagate(id, -l, -a, -f);
    }

    public void SetFlag(int id, NodeFlags flag, bool on = true)
    {
        _flags[id] = on ? _flags[id] | flag : _flags[id] & ~flag;
        Version++;
    }

    /// <summary>Alt ağacı gezer. Kök dahildir, kaldırılmış düğüm gelmez.</summary>
    public IEnumerable<int> Walk(int start)
    {
        var stack = new Stack<int>();
        stack.Push(start);
        while (stack.TryPop(out var n))
        {
            yield return n;
            for (var c = _firstChild[n]; c >= 0; c = _nextSibling[c]) stack.Push(c);
        }
    }

    public bool IsUnder(int id, int ancestor)
    {
        for (var n = id; n >= 0; n = _parent[n]) if (n == ancestor) return true;
        return false;
    }

    private void Write(int id, in DiskEntry e)
    {
        _name[id] = e.Name;
        _flags[id] = e.Flags;
        _created[id] = e.Created;
        _modified[id] = e.Modified;
        _accessed[id] = e.Accessed;
        _fileId[id] = e.FileId;
        if (e.IsDirectory) return;
        // Bağların, ikinci hard link'lerin ve bulut dosyalarının yerelde kapladığı alan sayılmaz.
        var counted = (e.Flags & (NodeFlags.HardLinkExtra | NodeFlags.Link)) == 0;
        _logical[id] = counted ? e.Logical : 0;
        _allocated[id] = counted && (e.Flags & NodeFlags.CloudOnly) == 0 ? e.Allocated : 0;
        _category[id] = Categories.Of(e.Name);
    }

    private void Propagate(int id, long logical, long allocated, int files)
    {
        for (var n = id; n >= 0; n = _parent[n])
        {
            _logical[n] += logical;
            _allocated[n] += allocated;
            _fileCount[n] += files;
        }
        Version++;
    }

    private void Unlink(int id)
    {
        var p = _parent[id];
        if (_firstChild[p] == id) { _firstChild[p] = _nextSibling[id]; return; }
        for (var c = _firstChild[p]; c >= 0; c = _nextSibling[c])
            if (_nextSibling[c] == id) { _nextSibling[c] = _nextSibling[id]; return; }
    }

    private void MarkRemoved(int id)
    {
        foreach (var n in Walk(id)) _flags[n] |= NodeFlags.Removed;
    }

    private void EnsureCapacity(int needed)
    {
        if (needed <= _name.Capacity) return;
        // Büyük ağaçta ikiye katlamak yüzlerce MB boş yer demektir; canlı izlemenin ekledikleri için sekizde bir yeter.
        Resize(Math.Max(needed, _name.Capacity + (_name.Capacity < 65_536 ? _name.Capacity : _name.Capacity / 8)));
    }

    /// <summary>Tarama bitince çağrılır: adlar tek bayt dizisine sıkışır, dizilerin boş kuyruğu bırakılır.</summary>
    public void Compact()
    {
        _name.Pack(Count);
        Resize(Count + Math.Max(256, Count / 50));
    }

    private void Resize(int size)
    {
        _name.Resize(size);
        Array.Resize(ref _parent, size);
        Array.Resize(ref _firstChild, size);
        Array.Resize(ref _nextSibling, size);
        Array.Resize(ref _fileCount, size);
        Array.Resize(ref _logical, size);
        Array.Resize(ref _allocated, size);
        Array.Resize(ref _created, size);
        Array.Resize(ref _modified, size);
        Array.Resize(ref _accessed, size);
        Array.Resize(ref _fileId, size);
        Array.Resize(ref _flags, size);
        Array.Resize(ref _category, size);
    }

    private static string TrimEnd(string path) => path.TrimEnd('\\', '/');

    public readonly struct ChildEnumerable(DiskTree tree, int id)
    {
        public Enumerator GetEnumerator() => new(tree, tree._firstChild[id]);
    }

    public struct Enumerator(DiskTree tree, int first)
    {
        private int _next = first;
        public int Current { get; private set; } = -1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext()
        {
            if (_next < 0) return false;
            Current = _next;
            _next = tree._nextSibling[_next];
            return true;
        }
    }
}
