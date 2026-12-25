using System.Runtime.InteropServices;

namespace Bytropolis.Operations;

/// <summary>Windows'un kendi dosya işlemi. Kalıcı silme isteyen hiçbir çağrı yoktur. STA iş parçacığında kullanılır.</summary>
internal static class Shell
{
    private const uint Silent = 0x4, NoConfirmation = 0x10, AllowUndo = 0x40, NoConfirmMkdir = 0x200, NoErrorUi = 0x400, NukeWarning = 0x4000,
        EarlyFailure = 0x00100000, RecycleOnDelete = 0x00080000;
    private const uint RecycleIfPossible = 0x80;
    private const int Abort = unchecked((int)0x80004004);

    /// <param name="BinPath">Kutudaki yeri; null ise dosya kutuya gitmemiştir.</param>
    public readonly record struct Result(int Code, string? BinPath, bool Refused);

    /// <summary>Kutuya gönderir. Windows "kutuya koyamam" derse daha başlamadan iptal eder.</summary>
    public static Result Recycle(string path)
    {
        var sink = new Sink();
        var op = (IFileOperation)new FileOperation();
        op.SetOperationFlags(Silent | NoConfirmation | AllowUndo | NoErrorUi | NukeWarning | EarlyFailure | RecycleOnDelete);
        var hr = SHCreateItemFromParsingName(path, 0, typeof(IShellItem).GUID, out var item);
        if (hr != 0) return new(hr, null, false);
        op.DeleteItem(item, sink);
        hr = op.PerformOperations();
        op.GetAnyOperationsAborted(out var aborted);
        return new(sink.Code != 0 ? sink.Code : hr != 0 ? hr : aborted ? Abort : 0, sink.NewPath, sink.Refused);
    }

    /// <summary>Kutudaki kaydı eski yerine koyar. Yerinde aynı adda bir şey varsa çağıran taraf buraya hiç gelmez.</summary>
    public static Result Restore(string binPath, string folder, string name)
    {
        var sink = new Sink();
        var op = (IFileOperation)new FileOperation();
        op.SetOperationFlags(Silent | NoConfirmMkdir | NoErrorUi | EarlyFailure);
        var hr = SHCreateItemFromParsingName(binPath, 0, typeof(IShellItem).GUID, out var item);
        if (hr != 0) return new(hr, null, false);
        hr = SHCreateItemFromParsingName(folder, 0, typeof(IShellItem).GUID, out var to);
        if (hr != 0) return new(hr, null, false);
        op.MoveItem(item, to, name, sink);
        hr = op.PerformOperations();
        op.GetAnyOperationsAborted(out var aborted);
        return new(sink.Code != 0 ? sink.Code : hr != 0 ? hr : aborted ? Abort : 0, sink.NewPath, false);
    }

    private sealed class Sink : IFileOperationProgressSink
    {
        public int Code;
        public bool Refused;
        public string? NewPath;

        public int PreDeleteItem(uint flags, IShellItem item)
        {
            if ((flags & RecycleIfPossible) != 0) return 0;
            Refused = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, IShellItem item, int hr, IShellItem? created) => After(hr, created);
        public int PostMoveItem(uint flags, IShellItem item, IShellItem folder, string? name, int hr, IShellItem? created) => After(hr, created);

        private int After(int hr, IShellItem? created)
        {
            if (hr < 0) Code = hr;
            else if (created is not null && created.GetDisplayName(0x80028000, out var p) == 0 && p != 0)
            {
                NewPath = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
            }
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int hr) => 0;
        public int PreRenameItem(uint f, IShellItem i, string? n) => 0;
        public int PostRenameItem(uint f, IShellItem i, string? n, int hr, IShellItem? c) => 0;
        public int PreMoveItem(uint f, IShellItem i, IShellItem d, string? n) => 0;
        public int PreCopyItem(uint f, IShellItem i, IShellItem d, string? n) => 0;
        public int PostCopyItem(uint f, IShellItem i, IShellItem d, string? n, int hr, IShellItem? c) => 0;
        public int PreNewItem(uint f, IShellItem d, string? n) => 0;
        public int PostNewItem(uint f, IShellItem d, string? n, string? t, uint a, int hr, IShellItem? c) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string name, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
}

[ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
internal class FileOperation;

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal interface IShellItem
{
    [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid id, out nint result);
    [PreserveSig] int GetParent(out IShellItem parent);
    [PreserveSig] int GetDisplayName(uint kind, out nint name);
    [PreserveSig] int GetAttributes(uint mask, out uint attributes);
    [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal interface IFileOperation
{
    void Advise(IFileOperationProgressSink sink, out uint cookie);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
    void SetProgressDialog(nint dialog);
    void SetProperties(nint properties);
    void SetOwnerWindow(nint window);
    void ApplyPropertiesToItem(IShellItem item);
    void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);
    void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink? sink);
    void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string name);
    void MoveItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
    void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
    void CopyItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
    void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
    void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
    void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);
    void NewItem(IShellItem folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);
    [PreserveSig] int PerformOperations();
    void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
internal interface IFileOperationProgressSink
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int hr);
    [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name, int hr, IShellItem? created);
    [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, int hr, IShellItem? created);
    [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, int hr, IShellItem? created);
    [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
    [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int hr, IShellItem? created);
    [PreserveSig] int PreNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int hr, IShellItem? created);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}
