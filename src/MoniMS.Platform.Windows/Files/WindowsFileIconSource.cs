using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;

namespace MoniMS.Platform.Windows.Files;

/// <summary>
/// 파일·폴더 아이콘과 표시 이름 (파일 탐색기와 같은 작은 아이콘).
/// 아이콘은 셸 확장이 그리기도 해서 느릴 수 있으므로 전용 STA 스레드에서 읽는다.
/// 실행 파일·바로 가기처럼 파일마다 다른 것만 파일별로, 나머지는 확장자별로 한 번만 읽는다.
/// 캐시는 호출하는 쪽(뷰모델)이 <see cref="FileIconRequest.Key"/>로 둔다.
/// </summary>
public sealed partial class WindowsFileIconSource : IFileIconSource
{
    /// <summary>파일마다 아이콘이 다른 확장자.</summary>
    private static readonly HashSet<string> PerFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".url", ".ico", ".cur", ".ani", ".msc", ".scr", ".cpl", ".appref-ms", ".website",
    };

    /// <summary>셸 스레드에서 할 일 (아이콘 읽기, 표시 이름 읽기).</summary>
    private readonly BlockingCollection<Action> _queue = new();

    public WindowsFileIconSource()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "MoniMS.ShellIcons" };
        thread.SetApartmentState(ApartmentState.STA); // 셸 아이콘 처리기는 STA를 요구한다
        thread.Start();
    }

    public FileIconRequest CreateRequest(string path, bool isFolder, FileAttributes attributes)
    {
        if (isFolder)
        {
            // 읽기 전용·시스템 속성 폴더는 desktop.ini로 아이콘을 바꿨을 수 있다 (문서, 다운로드, 드라이브 등)
            var custom = (attributes & (FileAttributes.ReadOnly | FileAttributes.System)) != 0 || Path.GetPathRoot(path) == path;
            return custom
                ? new FileIconRequest(path, path, true, 0)
                : new FileIconRequest("<folder>", "folder", false, (int)FILE_ATTRIBUTE_DIRECTORY);
        }
        var ext = Path.GetExtension(path);
        return PerFileExtensions.Contains(ext)
            ? new FileIconRequest(path, path, true, 0)
            : new FileIconRequest("ext:" + ext.ToLowerInvariant(), "file" + ext, false, (int)FILE_ATTRIBUTE_NORMAL);
    }

    /// <summary>전용 스레드에서 읽는다. 실패하거나 끝나는 중이면 null.</summary>
    public Task<DecodedPixels?> LoadAsync(FileIconRequest request)
    {
        var result = new TaskCompletionSource<DecodedPixels?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Enqueue(() => result.TrySetResult(LoadSafely(request))))
            result.TrySetResult(null);
        return result.Task;
    }

    /// <summary>
    /// 표시 이름을 셸 스레드에서 읽는다. 바탕 화면·문서처럼 이름이 바뀌어 보이는 폴더의 이름을 읽느라
    /// desktop.ini를 열기 때문에, 네트워크 폴더면 UI 스레드에서 부를 때 멈출 수 있다.
    /// </summary>
    public Task<string> GetDisplayNameAsync(string path)
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Enqueue(() => result.TrySetResult(GetDisplayName(path))))
            result.TrySetResult(GetDisplayName(path)); // 끝나는 중이면 호출한 스레드에서라도 읽는다
        return result.Task;
    }

    /// <summary>앱을 끄는 중이면 false.</summary>
    private bool Enqueue(Action work)
    {
        if (_queue.IsAddingCompleted)
            return false;
        try
        {
            _queue.Add(work);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false; // 그사이 종료됨
        }
    }

    private void Run()
    {
        // CompleteAdding 뒤에도 이미 들어간 일은 끝까지 처리한다 (기다리는 쪽이 멈추지 않게)
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch (Exception)
            {
                // 고장 난 셸 확장 등: 그 항목만 건너뛴다
            }
        }
    }

    private static DecodedPixels? LoadSafely(FileIconRequest request)
    {
        try
        {
            return Load(request);
        }
        catch (Exception)
        {
            return null; // 고장 난 셸 확장 등: 아이콘 없이 보여 준다
        }
    }

    private static unsafe DecodedPixels? Load(FileIconRequest request)
    {
        SHFILEINFOW info = default;
        var flags = SHGFI_ICON | SHGFI_SMALLICON | (request.PerFile ? SHGFI_LINKOVERLAY : SHGFI_USEFILEATTRIBUTES);
        if (SHGetFileInfoW(request.Path, (uint)request.Native, &info, (uint)sizeof(SHFILEINFOW), flags) == 0 || info.hIcon == 0)
            return null;
        try
        {
            return ReadPixels(info.hIcon);
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    /// <summary>아이콘의 색 비트맵을 위에서 아래로 놓인 32bpp BGRA로 읽고, 미리 곱한 알파로 바꾼다.</summary>
    private static unsafe DecodedPixels? ReadPixels(nint icon)
    {
        ICONINFO iconInfo = default;
        if (!GetIconInfo(icon, &iconInfo))
            return null;
        var hdc = CreateCompatibleDC(0);
        try
        {
            if (iconInfo.hbmColor == 0 || hdc == 0)
                return null; // 흑백 아이콘은 셸 아이콘에서 쓰이지 않는다
            BITMAP bitmap = default;
            if (GetObjectW(iconInfo.hbmColor, sizeof(BITMAP), &bitmap) == 0 || bitmap.bmWidth <= 0 || bitmap.bmHeight <= 0)
                return null;
            var width = bitmap.bmWidth;
            var height = bitmap.bmHeight;
            var bgra = ReadBits(hdc, iconInfo.hbmColor, width, height);
            if (bgra is null)
                return null;
            // 알파가 없는 옛 아이콘은 AND 마스크로 모양을 만든다
            if (iconInfo.hbmMask != 0 && ReadBits(hdc, iconInfo.hbmMask, width, height) is { } mask)
                IconPixels.ApplyMaskIfOpaqueMissing(bgra, mask);
            IconPixels.Premultiply(bgra);
            return new DecodedPixels(width, height, bgra);
        }
        finally
        {
            if (hdc != 0)
                DeleteDC(hdc);
            if (iconInfo.hbmColor != 0)
                DeleteObject(iconInfo.hbmColor);
            if (iconInfo.hbmMask != 0)
                DeleteObject(iconInfo.hbmMask);
        }
    }

    private static unsafe byte[]? ReadBits(nint hdc, nint bitmap, int width, int height)
    {
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = width,
            biHeight = -height, // 위에서 아래로
            biPlanes = 1,
            biBitCount = 32,
        };
        var buffer = new byte[width * height * 4];
        fixed (byte* pixels = buffer)
            return GetDIBits(hdc, bitmap, 0, (uint)height, pixels, &header, DIB_RGB_COLORS) == height ? buffer : null;
    }

    /// <summary>파일 탐색기에 보이는 이름 (예: Documents → "문서", C:\ → "Local Disk (C:)"). 실패하면 폴더 이름.</summary>
    private static unsafe string GetDisplayName(string path)
    {
        SHFILEINFOW info = default;
        if (SHGetFileInfoW(path, 0, &info, (uint)sizeof(SHFILEINFOW), SHGFI_DISPLAYNAME) != 0)
        {
            var name = new string(info.szDisplayName);
            if (name.Length > 0)
                return name;
        }
        return FolderName(path);
    }

    /// <summary>경로의 마지막 부분 (디스크를 읽지 않는다). 드라이브 루트면 경로 그대로.</summary>
    private static string FolderName(string path)
    {
        var fileName = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return fileName.Length > 0 ? fileName : path;
    }

    public void Dispose() => _queue.CompleteAdding();

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_DISPLAYNAME = 0x000000200;
    private const uint SHGFI_SMALLICON = 0x000000001;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint SHGFI_LINKOVERLAY = 0x000008000;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const uint DIB_RGB_COLORS = 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct SHFILEINFOW
    {
        public nint hIcon;
        public int iIcon;
        public uint dwAttributes;
        public fixed char szDisplayName[260];
        public fixed char szTypeName[80];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public nint hbmMask;
        public nint hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public nint bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial nint SHGetFileInfoW(string pszPath, uint dwFileAttributes, SHFILEINFOW* psfi, uint cbFileInfo, uint uFlags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetIconInfo(nint hIcon, ICONINFO* info);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint hdc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint hdc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint obj);

    [LibraryImport("gdi32.dll")]
    private static unsafe partial int GetObjectW(nint handle, int size, BITMAP* bitmap);

    [LibraryImport("gdi32.dll")]
    private static unsafe partial int GetDIBits(nint hdc, nint bitmap, uint startScan, uint scanLines, byte* bits, BITMAPINFOHEADER* info, uint usage);
}
