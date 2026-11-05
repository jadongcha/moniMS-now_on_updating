namespace MoniMS.Core;

/// <summary>지금 OS에서 되는 기능. 안 되는 기능은 오류를 내지 않고 화면에서 숨긴다.</summary>
public interface IPlatformCapabilities
{
    /// <summary>바탕화면 아이콘 배치를 읽고 쓸 수 있는지.</summary>
    bool SupportsDesktopIcons { get; }

    /// <summary>앱별 음량을 조절할 수 있는지.</summary>
    bool SupportsPerAppVolume { get; }
}
