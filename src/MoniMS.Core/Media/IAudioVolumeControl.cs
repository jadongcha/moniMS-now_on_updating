namespace MoniMS.Core.Media;

/// <summary>음량 (0 ~ 1)과 음소거.</summary>
public readonly record struct VolumeState(float Level, bool Muted);

/// <summary>앱별 음량과 시스템 전체 음량. 기본 출력 장치 기준.</summary>
public interface IAudioVolumeControl
{
    VolumeState? GetSystem();

    bool SetSystem(float level);

    bool SetSystemMute(bool mute);

    /// <param name="processNames">확장자 없는 프로세스 이름 (대소문자 무시).</param>
    /// <returns>그 앱의 소리 세션이 없으면(아직 소리를 낸 적 없음) null.</returns>
    VolumeState? GetApp(IReadOnlyCollection<string> processNames);

    /// <summary>그 앱의 소리 세션 모두에 적용. 세션이 하나도 없으면 false.</summary>
    bool SetApp(IReadOnlyCollection<string> processNames, float level);

    bool SetAppMute(IReadOnlyCollection<string> processNames, bool mute);
}
