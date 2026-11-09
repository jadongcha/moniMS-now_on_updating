using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MoniMS.Core.Localization;

namespace MoniMS.Platform.Windows.Files;

/// <summary>
/// 파일 목록 클립보드 (CF_HDROP + Preferred DropEffect). 파일 탐색기와 서로 복사·붙여넣기가 된다.
/// 인코딩·해석은 순수 함수라 시험할 수 있고, 나머지는 실제 클립보드를 건드린다.
/// </summary>
internal static partial class FileClipboard
{
    private const uint CF_UNICODETEXT = 13;
    private const uint CF_HDROP = 15;
    private const uint GMEM_MOVEABLE = 0x0002;

    private const int DropEffectCopy = 1;
    private const int DropEffectMove = 2;
    private const int DropEffectLink = 4;

    /// <summary>DROPFILES 구조체 크기: pFiles(4) + pt(8) + fNC(4) + fWide(4).</summary>
    private const int HeaderSize = 20;

    private const int OpenAttempts = 5;
    private const int OpenRetryMs = 30;

    private static readonly uint PreferredDropEffectFormat = RegisterClipboardFormatW("Preferred DropEffect");

    // ---------- 순수 함수 ----------

    /// <summary>DROPFILES(유니코드) 머리 + NUL로 끝나는 경로들 + 마지막 빈 NUL.</summary>
    public static byte[] EncodeDropFiles(IReadOnlyList<string> paths)
    {
        var list = Encoding.Unicode.GetBytes(string.Concat(paths.Select(p => p + "\0")) + "\0");
        var data = new byte[HeaderSize + list.Length];
        BitConverter.TryWriteBytes(data.AsSpan(0, 4), (uint)HeaderSize);
        BitConverter.TryWriteBytes(data.AsSpan(16, 4), 1); // fWide
        list.CopyTo(data, HeaderSize);
        return data;
    }

    /// <summary>경로 목록을 읽는다 (유니코드·ANSI). 잘못된 데이터면 빈 목록.</summary>
    public static IReadOnlyList<string> DecodeDropFiles(byte[] data)
    {
        if (data.Length < HeaderSize)
            return [];
        var start = BitConverter.ToUInt32(data, 0);
        if (start < HeaderSize || start > data.Length)
            return [];
        var wide = BitConverter.ToInt32(data, 16) != 0;
        var unit = wide ? 2 : 1;
        var encoding = wide ? Encoding.Unicode : AnsiEncoding();

        var paths = new List<string>();
        var pos = (int)start;
        while (pos + unit <= data.Length)
        {
            var end = pos;
            while (end + unit <= data.Length && !IsNul(data, end, unit))
                end += unit;
            if (end + unit > data.Length)
                return []; // 끝나는 NUL이 없다
            if (end == pos)
                return paths; // 빈 문자열 = 목록의 끝
            paths.Add(encoding.GetString(data, pos, end - pos));
            pos = end + unit;
        }
        return paths;
    }

    /// <summary>이동만 하는 효과(잘라내기)인지. 복사가 섞여 있으면 복사다.</summary>
    public static bool IsCut(int preferredEffect) =>
        (preferredEffect & DropEffectMove) != 0 && (preferredEffect & DropEffectCopy) == 0;

    private static bool IsNul(byte[] data, int index, int unit) =>
        unit == 1 ? data[index] == 0 : data[index] == 0 && data[index + 1] == 0;

    private static Encoding AnsiEncoding()
    {
        // .NET은 기본으로 UTF-8만 알아서, Windows ANSI 코드 페이지는 공급자를 등록해야 한다
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
    }

    // ---------- 실제 클립보드 ----------

    /// <summary>복사(탐색기에서 붙여 넣으면 복사) 또는 잘라내기(이동)로 파일을 올린다.</summary>
    /// <exception cref="IOException">다른 프로그램이 클립보드를 잠그고 있다</exception>
    public static void SetFiles(nint owner, IReadOnlyList<string> paths, bool cut)
    {
        var drop = EncodeDropFiles(paths);
        var effect = BitConverter.GetBytes(cut ? DropEffectMove : DropEffectCopy | DropEffectLink);
        Open(owner);
        try
        {
            EmptyClipboard();
            Put(CF_HDROP, drop);
            Put(PreferredDropEffectFormat, effect);
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>클립보드의 파일 (없으면 빈 목록) 과 잘라내기였는지.</summary>
    public static (IReadOnlyList<string> Paths, bool Cut) GetFiles(nint owner)
    {
        if (!HasFiles())
            return ([], false);
        Open(owner);
        try
        {
            var drop = Read(CF_HDROP);
            var paths = drop is null ? [] : DecodeDropFiles(drop);
            if (paths.Count == 0)
                return ([], false);
            var effect = Read(PreferredDropEffectFormat);
            var cut = effect is { Length: >= 4 } && IsCut(BitConverter.ToInt32(effect, 0));
            return (paths, cut);
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>파일이 있는지만 본다 (클립보드를 열지 않아서 잠겨 있어도 실패하지 않는다).</summary>
    public static bool HasFiles() => IsClipboardFormatAvailable(CF_HDROP);

    public static void Clear(nint owner)
    {
        Open(owner);
        try
        {
            EmptyClipboard();
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static void SetText(nint owner, string text)
    {
        var bytes = Encoding.Unicode.GetBytes(text + "\0");
        Open(owner);
        try
        {
            EmptyClipboard();
            Put(CF_UNICODETEXT, bytes);
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <remarks>소유 창이 없으면(NULL) EmptyClipboard 뒤 SetClipboardData가 실패하므로 항상 실제 창을 넘긴다.</remarks>
    /// <summary>다른 프로그램이 클립보드를 잠깐 열고 있으면 실패하므로 30ms 간격으로 5번 시도한다.</summary>
    private static void Open(nint owner)
    {
        for (var attempt = 0; attempt < OpenAttempts; attempt++)
        {
            if (OpenClipboard(owner))
                return;
            if (attempt < OpenAttempts - 1)
                Thread.Sleep(OpenRetryMs);
        }
        throw new IOException(Localizer.Instance["File.Error.ClipboardBusy"]);
    }

    /// <summary>SetClipboardData가 성공해야 메모리 주인이 클립보드로 넘어간다. 그 전에 실패하면 직접 해제한다.</summary>
    private static void Put(uint format, byte[] data)
    {
        var handle = GlobalAlloc(GMEM_MOVEABLE, (nuint)data.Length);
        if (handle == 0)
            throw new IOException(Localizer.Instance["File.Error.ClipboardBusy"]);
        var owned = false; // true면 클립보드가 주인
        try
        {
            var target = GlobalLock(handle);
            if (target == 0)
                throw new IOException(Localizer.Instance["File.Error.ClipboardBusy"]);
            try
            {
                Marshal.Copy(data, 0, target, data.Length);
            }
            finally
            {
                GlobalUnlock(handle);
            }
            if (SetClipboardData(format, handle) == 0)
                throw new IOException(Localizer.Instance["File.Error.ClipboardBusy"]);
            owned = true;
        }
        finally
        {
            if (!owned)
                GlobalFree(handle);
        }
    }

    /// <summary>클립보드가 열려 있을 때만 부른다. 없으면 null.</summary>
    private static byte[]? Read(uint format)
    {
        var handle = GetClipboardData(format);
        if (handle == 0)
            return null;
        var source = GlobalLock(handle);
        if (source == 0)
            return null;
        try
        {
            var buffer = new byte[(int)GlobalSize(handle)];
            Marshal.Copy(source, buffer, 0, buffer.Length);
            return buffer;
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll")]
    private static partial nint SetClipboardData(uint format, nint memory);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalFree(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint memory);
}
