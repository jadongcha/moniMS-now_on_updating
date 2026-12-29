using Avalonia.Controls;
using Microsoft.Extensions.Logging;
using MoniMS.Core.Desktop;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 위젯 창 하나를 OS 창 기능(<see cref="IWidgetWindowPlatform"/>)에 잇는다.
/// 창이 열릴 때마다 바탕화면에 붙이고(숨겼다 보이면 OS가 설정을 지운다), 닫히면 기억된 상태를 지운다.
/// 모든 플랫폼 호출의 예외를 잡아 경고 로그로 남긴다 (창 기능이 실패해도 위젯은 보이고 앱은 계속 돈다).
/// </summary>
public sealed class WidgetWindowHost : IDisposable
{
    private readonly Window _window;
    private readonly IWidgetWindowPlatform _platform;
    private readonly WidgetWindowOptions _options;
    private readonly ILogger _logger;
    private bool _clickThrough;
    private bool _attached;
#if WINDOWS
    private readonly Win32Properties.CustomWndProcHookCallback _hook;
    private bool _hookFailed;
#endif

    /// <summary>마지막으로 Apply한 핸들. 닫힌 뒤에는 창에서 핸들을 못 얻을 수 있어서 기억해 둔다.</summary>
    private nint _appliedHandle;

    public WidgetWindowHost(Window window, IWidgetWindowPlatform platform, WidgetWindowOptions options, ILogger logger)
    {
        _window = window;
        _platform = platform;
        _options = options;
        _logger = logger;
        window.Opened += OnOpened;
        window.Closed += OnClosed;
#if WINDOWS
        // Windows 창이 아니면(화면 없는 테스트) 아무 일도 하지 않는다
        _hook = WndProc;
        Win32Properties.AddWndProcHookCallback(window, _hook);
#endif
        _attached = true;
    }

    /// <summary>창의 네이티브 핸들. 못 얻으면 0.</summary>
    public nint Handle
    {
        get
        {
            try
            {
                return _window.TryGetPlatformHandle()?.Handle ?? 0;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not get the widget window handle");
                return 0;
            }
        }
    }

    /// <summary>클릭 통과. 바꾸면 바로 적용하고, 창이 다시 열릴 때(Apply 뒤)에도 다시 건다.</summary>
    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            _clickThrough = value;
            ApplyClickThrough(Handle);
        }
    }

    /// <summary>다른 창이 위젯을 통째로 가렸는지. 확인에 실패하면 false (보이는 것으로 본다).</summary>
    public bool IsOccluded()
    {
        try
        {
            return _platform.IsOccluded(Handle);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Widget occlusion check failed");
            return false;
        }
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        var handle = Handle;
        _appliedHandle = handle;
        try
        {
            _platform.Apply(handle, _options);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not pin the widget window to the desktop");
        }
        // Apply가 확장 스타일을 다시 쓰므로 클릭 통과는 그 뒤에 다시 건다
        ApplyClickThrough(handle);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        var handle = _appliedHandle != 0 ? _appliedHandle : Handle;
        try
        {
            _platform.Forget(handle);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not release the widget window state");
        }
        Detach();
    }

    private void ApplyClickThrough(nint handle)
    {
        try
        {
            _platform.SetClickThrough(handle, _clickThrough);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not set widget click-through to {Enabled}", _clickThrough);
        }
    }

#if WINDOWS
    /// <summary>창 메시지를 플랫폼에 넘긴다. 결과가 null이면 기본 처리를 계속한다.</summary>
    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        try
        {
            if (_platform.ProcessMessage(hWnd, msg, wParam, lParam) is { } result)
            {
                handled = true;
                return result;
            }
        }
        catch (Exception ex)
        {
            // 메시지는 아주 자주 오므로 로그는 한 번만 남긴다
            if (!_hookFailed)
            {
                _hookFailed = true;
                _logger.LogWarning(ex, "Widget window message hook failed (message 0x{Message:X})", msg);
            }
        }
        handled = false;
        return 0;
    }
#endif

    private void Detach()
    {
        if (!_attached)
            return;
        _attached = false;
        _window.Opened -= OnOpened;
        _window.Closed -= OnClosed;
#if WINDOWS
        Win32Properties.RemoveWndProcHookCallback(_window, _hook);
#endif
    }

    /// <summary>창과의 연결을 끊는다 (창은 닫지 않는다).</summary>
    public void Dispose() => Detach();
}
