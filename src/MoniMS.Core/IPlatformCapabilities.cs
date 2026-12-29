namespace MoniMS.Core;

/// <summary>지금 OS에서 되는 기능. 안 되는 기능은 오류를 내지 않고 화면에서 숨긴다.</summary>
public interface IPlatformCapabilities
{
    /// <summary>바탕화면 아이콘 배치를 읽고 쓸 수 있는지.</summary>
    bool SupportsDesktopIcons { get; }

    /// <summary>앱별 음량을 조절할 수 있는지.</summary>
    bool SupportsPerAppVolume { get; }

    /// <summary>배경화면을 읽고 바꿀 수 있는지.</summary>
    bool SupportsWallpaper { get; }

    /// <summary>시스템 테마(밝게·어둡게, 강조색)를 읽고 바꿀 수 있는지.</summary>
    bool SupportsThemeColors { get; }

    /// <summary>재생 중인 곡을 OS의 미디어 제어로 읽고 조작할 수 있는지.</summary>
    bool SupportsMediaSessions { get; }

    /// <summary>로그인할 때 앱을 자동으로 실행하도록 등록할 수 있는지.</summary>
    bool SupportsStartupRegistration { get; }

    /// <summary>파일 위젯의 열기·복사·삭제·이름 바꾸기·끌어 놓기 같은 파일 동작을 쓸 수 있는지.</summary>
    bool SupportsFileActions { get; }
}
