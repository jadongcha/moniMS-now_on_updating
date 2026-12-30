using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace MoniMS.Platform.Linux.Desktop;

/// <summary>
/// libX11·libXext로 하는 <see cref="IX11Display"/>. 앱(Avalonia)과 따로 연결을 하나 연다
/// (X11에서는 다른 연결이 만든 창의 속성도 바꿀 수 있다).
/// X 오류(이미 닫힌 창 등)는 비동기로 오고, Xlib 기본 처리기는 프로세스를 끝낸다. 오류 처리기는 프로세스 전체에
/// 하나뿐이라, 우리 처리기를 앞에 끼워 우리 연결의 오류만 삼키고 나머지(Avalonia 연결)는 원래 처리기로 넘긴다.
/// </summary>
internal sealed unsafe partial class X11Display : IX11Display
{
    /// <summary>오류를 삼킬 우리 연결과, 끼우기 전의 처리기. 연결은 앱에 하나다.</summary>
    private static nint s_ownDisplay;
    private static nint s_previousHandler;
    private static bool s_handlerInstalled;

    private const string X11 = "libX11.so.6";
    private const string Xext = "libXext.so.6";

    private const nint XaAtom = 4;
    private const nint XaWindow = 33;
    private const int PropModeAppend = 2;
    private const int ClientMessage = 33;
    private const nint SubstructureNotifyMask = 1 << 19;
    private const nint SubstructureRedirectMask = 1 << 20;
    private const int ShapeInput = 2;
    private const int ShapeSet = 0;
    private const int Unsorted = 0;
    private const int IsViewable = 2;

    private readonly nint _display;
    private readonly nint _root;
    private readonly nint _netWmState;

    private X11Display(nint display)
    {
        _display = display;
        s_ownDisplay = display;
        if (!s_handlerInstalled)
        {
            s_handlerInstalled = true;
            s_previousHandler = XSetErrorHandler(&OnError);
        }
        _root = XDefaultRootWindow(display);
        _netWmState = InternAtom("_NET_WM_STATE");
    }

    /// <summary>X11에 연결한다. 라이브러리가 없거나 디스플레이를 못 열면 경고를 남기고 null.</summary>
    public static X11Display? TryOpen(ILogger logger)
    {
        try
        {
            var display = XOpenDisplay(null);
            if (display != 0)
                return new X11Display(display);
            logger.LogWarning("X11 display could not be opened; widget windows stay normal windows");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            logger.LogWarning("X11 is not available ({Message}); widget windows stay normal windows", ex.Message);
        }
        return null;
    }

    public nint InternAtom(string name) => XInternAtom(_display, name, 0);

    public void AppendAtoms(nint window, nint property, IReadOnlyList<nint> atoms)
    {
        // 형식 32의 항목은 C long (64비트)이다
        var data = atoms.ToArray();
        XChangeProperty(_display, window, property, XaAtom, 32, PropModeAppend, data, data.Length);
    }

    public void SendNetWmState(nint window, bool add, nint first, nint second)
    {
        var e = new XClientMessageEvent
        {
            Type = ClientMessage,
            SendEvent = 1,
            Display = _display,
            Window = window,
            MessageType = _netWmState,
            Format = 32,
            Data0 = add ? 1 : 0,
            Data1 = first,
            Data2 = second,
            Data3 = 1, // 일반 앱이 보낸 요청
        };
        XSendEvent(_display, _root, 0, SubstructureRedirectMask | SubstructureNotifyMask, ref e);
    }

    public void SetInputShapeEmpty(nint window) =>
        XShapeCombineRectangles(_display, window, ShapeInput, 0, 0, 0, 0, ShapeSet, Unsorted);

    public void ResetInputShape(nint window) =>
        XShapeCombineMask(_display, window, ShapeInput, 0, 0, 0, ShapeSet);

    public IReadOnlyList<nint> GetRootWindowList(nint property) => ReadLongs(_root, property, XaWindow);

    public IReadOnlyList<nint> GetAtoms(nint window, nint property) => ReadLongs(window, property, XaAtom);

    public X11Rect? GetFrameRect(nint window)
    {
        if (XGetWindowAttributes(_display, window, out var attributes) == 0 || attributes.MapState != IsViewable)
            return null;
        if (XTranslateCoordinates(_display, window, _root, 0, 0, out var x, out var y, out _) == 0)
            return null;
        return new X11Rect(x, y, attributes.Width, attributes.Height);
    }

    public void Flush() => _ = XFlush(_display);

    public void Dispose()
    {
        if (s_ownDisplay == _display)
            s_ownDisplay = 0;
        _ = XCloseDisplay(_display);
    }

    /// <summary>우리 연결의 오류는 무시한다 (닫힌 창에 대한 늦은 호출 등). 다른 연결의 오류는 원래 처리기로.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static int OnError(nint display, nint error)
    {
        if (display == s_ownDisplay || s_previousHandler == 0)
            return 0;
        return ((delegate* unmanaged[Cdecl]<nint, nint, int>)s_previousHandler)(display, error);
    }

    private List<nint> ReadLongs(nint window, nint property, nint type)
    {
        var result = new List<nint>();
        if (XGetWindowProperty(_display, window, property, 0, 4096, 0, type,
                out _, out var format, out var count, out _, out var data) != 0)
            return result;
        try
        {
            if (format == 32 && data != 0)
            {
                for (var i = 0; i < (long)count; i++)
                    result.Add(Marshal.ReadIntPtr(data, i * IntPtr.Size));
            }
        }
        finally
        {
            if (data != 0)
                _ = XFree(data);
        }
        return result;
    }

    /// <summary>XEvent 공용체 크기(192바이트)에 맞춘 XClientMessageEvent (64비트).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    private struct XClientMessageEvent
    {
        [FieldOffset(0)] public int Type;
        [FieldOffset(8)] public nint Serial;
        [FieldOffset(16)] public int SendEvent;
        [FieldOffset(24)] public nint Display;
        [FieldOffset(32)] public nint Window;
        [FieldOffset(40)] public nint MessageType;
        [FieldOffset(48)] public int Format;
        [FieldOffset(56)] public nint Data0;
        [FieldOffset(64)] public nint Data1;
        [FieldOffset(72)] public nint Data2;
        [FieldOffset(80)] public nint Data3;
        [FieldOffset(88)] public nint Data4;
    }

    /// <summary>XWindowAttributes (64비트, 136바이트). 쓰는 필드만 이름을 붙인다.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 136)]
    private struct XWindowAttributes
    {
        [FieldOffset(0)] public int X;
        [FieldOffset(4)] public int Y;
        [FieldOffset(8)] public int Width;
        [FieldOffset(12)] public int Height;
        [FieldOffset(92)] public int MapState;
    }

    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XOpenDisplay(string? name);

    [LibraryImport(X11)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(X11)]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(nint display, string name, int onlyIfExists);

    [LibraryImport(X11)]
    private static partial int XChangeProperty(nint display, nint window, nint property, nint type, int format, int mode,
        [In] nint[] data, int count);

    [LibraryImport(X11)]
    private static partial int XSendEvent(nint display, nint window, int propagate, nint eventMask, ref XClientMessageEvent e);

    [LibraryImport(X11)]
    private static partial int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length,
        int delete, nint requestedType, out nint actualType, out int actualFormat, out nint count, out nint bytesAfter,
        out nint data);

    [LibraryImport(X11)]
    private static partial int XGetWindowAttributes(nint display, nint window, out XWindowAttributes attributes);

    [LibraryImport(X11)]
    private static partial int XTranslateCoordinates(nint display, nint source, nint destination, int x, int y,
        out int destinationX, out int destinationY, out nint child);

    [LibraryImport(X11)]
    private static partial int XFree(nint data);

    [LibraryImport(X11)]
    private static partial int XFlush(nint display);

    [LibraryImport(X11)]
    private static partial nint XSetErrorHandler(delegate* unmanaged[Cdecl]<nint, nint, int> handler);

    [LibraryImport(Xext)]
    private static partial void XShapeCombineRectangles(nint display, nint window, int kind, int x, int y, nint rectangles,
        int count, int operation, int ordering);

    [LibraryImport(Xext)]
    private static partial void XShapeCombineMask(nint display, nint window, int kind, int x, int y, nint mask, int operation);
}
