#if !WINDOWS
using MoniMS.Core;
#endif

namespace MoniMS.Avalonia.Services;

/// <summary>앱을 하나만 실행되게 한다.</summary>
public interface ISingleInstance : IDisposable
{
    /// <summary>실행 권한을 얻는다. false면 이미 다른 MoniMS가 실행 중이다.</summary>
    bool TryAcquire();

    /// <summary>두 번째 실행 시도가 설정 창을 띄워 달라고 했다. 백그라운드 스레드에서 온다.</summary>
    event EventHandler? ActivateRequested;

    /// <summary>새 버전이 실행되면서 종료를 요청했다. 백그라운드 스레드에서 온다.</summary>
    event EventHandler? ExitRequested;
}

public static class SingleInstance
{
    /// <summary>이 OS에 맞는 구현.</summary>
    public static ISingleInstance Create() =>
#if WINDOWS
        new NamedEventInstance();
#else
        new LockFileInstance(Path.Combine(AppPaths.DataDirectory, "moniMS.lock"));
#endif

    /// <summary>
    /// 예전 빌드 넘겨받기의 대상인지. 앱 실행 파일 이름은 MoniMS.exe 하나이므로 이름이 정확히 같은 것만 본다.
    /// 이름이 MoniMS로 시작하는 테스트·도구 실행 파일(MoniMS.App.Tests 등)은 건드리지 않는다.
    /// </summary>
    internal static bool IsMoniMSProcess(string processName) =>
        string.Equals(processName, "MoniMS", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// 리눅스: 데이터 폴더의 잠금 파일로 중복 실행만 막는다. 두 번째 실행은 조용히 끝낸다
/// (실행 중인 창을 띄우는 기능은 Phase 5 이후).
/// 잠금은 파일을 연 동안만 유지되므로(.NET은 리눅스에서 flock을 건다) 앱이 강제 종료돼도 남은 파일 때문에 막히지 않는다.
/// </summary>
internal sealed class LockFileInstance(string path) : ISingleInstance
{
    private FileStream? _lock;

    // 리눅스에서는 아직 다른 실행과 신호를 주고받지 않는다
    public event EventHandler? ActivateRequested
    {
        add { }
        remove { }
    }

    public event EventHandler? ExitRequested
    {
        add { }
        remove { }
    }

    public bool TryAcquire()
    {
        if (_lock is not null)
            return true;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            _lock = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false; // 다른 실행이 잠그고 있다
        }
    }

    // 파일은 지우지 않는다. 지우면 그 사이에 연 다른 실행이 사라진 파일을 잠그게 될 수 있다.
    public void Dispose()
    {
        _lock?.Dispose();
        _lock = null;
    }
}

#if WINDOWS
/// <summary>
/// Windows: WPF 앱과 같은 이름의 뮤텍스와 이벤트를 써서 두 앱이 한 잠금을 나눠 쓴다.
/// 같은 빌드가 이미 실행 중이면 그쪽 설정 창을 띄우고 false.
/// 예전 빌드가 실행 중이면(업데이트 직후) 그걸 종료시키고 새 버전이 대신 실행된다.
/// </summary>
internal sealed class NamedEventInstance : ISingleInstance
{
    private const string MutexName = @"Local\MoniMS.SingleInstance";
    private const string ActivateEventName = @"Local\MoniMS.Activate";
    private const string ExitEventName = @"Local\MoniMS.Exit";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private EventWaitHandle? _exitEvent;
    private volatile bool _disposed;

    public event EventHandler? ActivateRequested;

    public event EventHandler? ExitRequested;

    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew && !TakeOverOlderInstance())
        {
            try
            {
                using var activate = EventWaitHandle.OpenExisting(ActivateEventName);
                activate.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
            }
            return false;
        }

        ListenForActivation();
        ListenForExit();
        return true;
    }

    /// <summary>
    /// 실행 중인 다른 MoniMS가 지금 exe 파일보다 먼저 시작됐다면 예전 빌드로 보고 종료시킨다.
    /// (같은 exe를 두 번 실행한 경우는 false → 기존 인스턴스 활성화)
    /// 교체 뒤 앱 실행 파일 이름은 MoniMS.exe 하나다. 테스트·도구 실행 파일은 건드리지 않는다 (<see cref="SingleInstance.IsMoniMSProcess"/>).
    /// </summary>
    private bool TakeOverOlderInstance()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
            return false;
        var builtAt = File.GetLastWriteTimeUtc(exe);
        var myId = Environment.ProcessId;

        var older = System.Diagnostics.Process.GetProcesses()
            .Where(p => p.Id != myId && SingleInstance.IsMoniMSProcess(p.ProcessName))
            .Where(p =>
            {
                try
                {
                    return p.StartTime.ToUniversalTime() < builtAt;
                }
                catch (Exception)
                {
                    return false; // 권한 없음 등
                }
            })
            .ToList();
        if (older.Count == 0)
            return false;

        // 새 빌드는 종료 이벤트를 듣는다. 예전 빌드는 못 들으므로 잠시 기다린 뒤 강제 종료.
        try
        {
            using var exit = EventWaitHandle.OpenExisting(ExitEventName);
            exit.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
        }
        foreach (var p in older)
        {
            try
            {
                if (!p.WaitForExit(3000))
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
            }
            catch (Exception)
            {
            }
        }

        try
        {
            return _mutex!.WaitOne(TimeSpan.FromSeconds(5));
        }
        catch (AbandonedMutexException)
        {
            return true; // 강제 종료된 쪽이 놓고 간 뮤텍스 → 소유권은 우리에게 넘어옴
        }
    }

    /// <summary>다른(새) 버전이 실행되면서 종료를 요청하면 알린다.</summary>
    private void ListenForExit()
    {
        var exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        exitEvent.Reset(); // 우리가 예전 인스턴스에게 보낸 신호가 남아 있을 수 있음
        _exitEvent = exitEvent;
        StartListener("MoniMS.Exit", () =>
        {
            if (exitEvent.WaitOne() && !_disposed)
                ExitRequested?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <summary>두 번째 실행 시도가 오면 알린다.</summary>
    private void ListenForActivation()
    {
        var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _activateEvent = activateEvent;
        StartListener("MoniMS.Activation", () =>
        {
            while (activateEvent.WaitOne())
            {
                if (_disposed)
                    return;
                ActivateRequested?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    private static void StartListener(string name, Action wait)
    {
        var thread = new Thread(() =>
        {
            try
            {
                wait();
            }
            catch (ObjectDisposedException)
            {
                // 앱이 끝나면서 핸들을 닫았다
            }
        })
        {
            IsBackground = true,
            Name = name,
        };
        thread.Start();
    }

    public void Dispose()
    {
        _disposed = true;
        // 대기 중인 스레드를 깨워서 끝낸다 (_disposed라 아무것도 알리지 않음)
        _activateEvent?.Set();
        _activateEvent?.Dispose();
        _activateEvent = null;
        _exitEvent?.Set();
        _exitEvent?.Dispose();
        _exitEvent = null;
        _mutex?.Dispose();
        _mutex = null;
    }
}
#endif
