using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Bytropolis.App.City;

/// <summary>Windows'un küçük resmi: Gezgin'de görünenin aynısı. Dosyanın kendisi çalıştırılmaz. STA iş parçacığı ister.</summary>
internal static class Thumbnail
{
    private const int ThumbnailOnly = 0x8;

    public static BitmapSource? Of(string path, int size)
    {
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, in id, out var item) != 0 || item is null) return null;
        nint bitmap = 0;
        try
        {
            if (item.GetImage(new() { Width = size, Height = size }, ThumbnailOnly, out bitmap) != 0 || bitmap == 0) return null;
            var image = new WriteableBitmap(Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()));
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.ReleaseComObject(item);
        }
    }

    public static string Jpeg(BitmapSource image)
    {
        using var m = new MemoryStream();
        new JpegBitmapEncoder { QualityLevel = 82, Frames = { BitmapFrame.Create(image) } }.Save(m);
        return Convert.ToBase64String(m.GetBuffer(), 0, (int)m.Length);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size { public int Width, Height; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(Size size, int flags, out nint bitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string name, nint context, in Guid type, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);
}
