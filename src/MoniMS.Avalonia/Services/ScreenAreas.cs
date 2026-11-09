using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Services;

/// <summary>Avalonia 화면 정보를 Core의 <see cref="ScreenArea"/>로 바꾼다 (위치 계산은 Core의 순수 함수가 한다).</summary>
public static class ScreenAreas
{
    /// <summary>
    /// 모든 화면. Bounds·WorkingArea는 물리 픽셀 그대로, 배율은 Scaling.
    /// 화면 정보가 없으면(화면 없는 테스트 등) 빈 목록이고, Core는 1920×1080 주 화면으로 본다.
    /// </summary>
    public static IReadOnlyList<ScreenArea> From(Screens? screens)
    {
        var all = screens?.All;
        if (all is null || all.Count == 0)
            return [];
        return all.Select(FromScreen).ToList();
    }

    /// <summary>화면 하나.</summary>
    public static ScreenArea FromScreen(Screen screen) =>
        new(ToSnap(screen.Bounds), ToSnap(screen.WorkingArea), screen.Scaling, screen.IsPrimary);

    private static SnapRect ToSnap(PixelRect r) => new(r.X, r.Y, r.Right, r.Bottom);
}
