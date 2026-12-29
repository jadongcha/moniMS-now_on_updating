using System.Globalization;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;

namespace MoniMS.Core.Presets;

/// <summary>현재 화면: 픽셀 크기와 배율 (0이면 모름).</summary>
public sealed record PreviewScreen(double PixelWidth, double PixelHeight, double Scaling);

public enum PreviewStretch { UniformToFill, Uniform, Fill, None }

public sealed record PreviewRect(double Left, double Top, double Width, double Height);

/// <summary>색 상자. Alpha는 0~1 (최소 0.25 적용 후).</summary>
public sealed record PreviewBox(PreviewRect Rect, Rgb Color, double Alpha);

public sealed record PreviewPicture(PreviewRect Rect, string File, double CornerRadius, double Opacity);

public sealed record PreviewIcon(double X, double Y, string Name);

public sealed record PreviewRow(string Label, string Value);

/// <summary>
/// 선택한 프리셋의 미리보기 계산: 축소된 바탕화면(배경화면 + 아이콘 위치 + 위젯 위치)과 저장된 항목 요약.
/// 화면 없이 계산만 한다. 좌표는 캔버스(기준 화면의 실제 픽셀) 기준이고, 그리는 쪽이 화면 크기에 맞게 줄인다.
/// <see cref="ShowAccent"/>: 강조색 줄을 보일지. WPF처럼 테마를 저장하지 않았어도 라벨은 보이고, 이 OS가 테마를 못 바꿀 때만 숨긴다.
/// </summary>
public sealed record PresetPreviewLayout(
    string Name, double CanvasWidth, double CanvasHeight,
    string? WallpaperFile, PreviewStretch WallpaperStretch, Rgb Background,
    IReadOnlyList<PreviewIcon> Icons, PreviewBox? Widget, PreviewPicture? Image, PreviewBox? Files, PreviewBox? Media,
    Rgb? Accent, string AccentText, IReadOnlyList<PreviewRow> Rows, bool ShowAccent)
{
    private const double FallbackWidth = 1920;
    private const double FallbackHeight = 1080;
    private const string DefaultFontName = "JetBrains Mono";

    /// <summary>배경화면 줄의 위치. 그릴 파일이 있을 때만 (없으면 -1).</summary>
    private int WallpaperRow { get; init; } = -1;

    /// <summary>사진 줄의 위치. 그릴 사진이 있을 때만 (없으면 -1).</summary>
    private int ImageRow { get; init; } = -1;

    public static PresetPreviewLayout Create(Preset preset, string presetDirectory, PreviewScreen screen, IPlatformCapabilities capabilities)
    {
        var loc = Localizer.Instance;

        // 화면 정보가 없으면(0) 1920×1080, 배율 1
        var screenW = screen.PixelWidth > 0 ? screen.PixelWidth : FallbackWidth;
        var screenH = screen.PixelHeight > 0 ? screen.PixelHeight : FallbackHeight;
        if (screen.PixelWidth <= 0 || screen.PixelHeight <= 0)
        {
            screenW = FallbackWidth;
            screenH = FallbackHeight;
        }
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;

        // 기준 화면 크기(픽셀): 아이콘 저장 당시 해상도 → 주 모니터 배경화면 정보 → 현재 화면.
        // 이 OS가 못 쓰는 항목이어도 저장 당시 화면 크기는 위젯 좌표를 해석하는 데 도움이 되므로 그대로 쓴다.
        var primary = preset.Wallpaper?.Monitors
            .OrderBy(m => m.Left == 0 && m.Top == 0 ? 0 : 1).ThenBy(m => m.Index).FirstOrDefault();
        var width = preset.Icons is { ScreenWidth: > 0 } i ? i.ScreenWidth
            : primary is { Width: > 0 } ? primary.Width
            : screenW;
        var height = preset.Icons is { ScreenHeight: > 0 } j ? j.ScreenHeight
            : primary is { Height: > 0 } ? primary.Height
            : screenH;

        // 위젯 좌표는 DIP 단위라서 픽셀로 바꿀 비율 (현재 화면 배율 기준 근사치)
        var dpiScale = width / (screenW / scaling);

        var rows = new List<PreviewRow>();
        int wallpaperRow = -1, imageRow = -1;
        var notSaved = loc["Preview.NotSaved"];
        var hidden = loc["Preview.Hidden"];

        // ----- 배경화면 -----
        string? wallpaperFile = null;
        var stretch = PreviewStretch.UniformToFill;
        var background = new Rgb(0, 0, 0);
        if (capabilities.SupportsWallpaper)
        {
            if (preset.Wallpaper is { } wp)
            {
                background = ParseColor(wp.BackgroundColor) ?? background;
                var file = primary?.ImageFile ?? wp.Monitors.FirstOrDefault(m => m.ImageFile is not null)?.ImageFile;
                if (file is not null && File.Exists(Path.Combine(presetDirectory, file)))
                    wallpaperFile = Path.Combine(presetDirectory, file);
                stretch = wp.Position switch
                {
                    WallpaperPosition.Fit => PreviewStretch.Uniform,
                    WallpaperPosition.Stretch => PreviewStretch.Fill,
                    WallpaperPosition.Center or WallpaperPosition.Tile => PreviewStretch.None,
                    _ => PreviewStretch.UniformToFill,
                };
                if (wallpaperFile is not null)
                    wallpaperRow = rows.Count;
                rows.Add(new PreviewRow(loc["Preview.Wallpaper"],
                    $"{loc.Format("Preview.Monitors", wp.Monitors.Count)} · {loc["WallpaperPosition." + wp.Position]}"
                    + (wallpaperFile is null && file is not null ? " · " + loc["Preview.ImageMissing"] : "")));
            }
            else
            {
                rows.Add(new PreviewRow(loc["Preview.Wallpaper"], notSaved));
            }
        }

        // ----- 테마 -----
        Rgb? accent = null;
        var accentText = "";
        if (capabilities.SupportsThemeColors)
        {
            if (preset.Theme is { } th)
            {
                accent = th.AutoAccentFromWallpaper ? null : ParseColor(th.AccentColor);
                accentText = th.AutoAccentFromWallpaper ? loc["Preview.AccentAuto"] : th.AccentColor.ToUpperInvariant();
                rows.Add(new PreviewRow(loc["Preview.Theme"],
                    loc.Format("Preview.ThemeValue", loc[th.AppsUseLightTheme ? "Preview.Light" : "Preview.Dark"],
                        loc[th.SystemUsesLightTheme ? "Preview.Light" : "Preview.Dark"])
                    + (th.EnableTransparency ? " · " + loc["Preview.Transparency"] : "")));
            }
            else
            {
                rows.Add(new PreviewRow(loc["Preview.Theme"], notSaved));
            }
        }

        // ----- 아이콘 -----
        var icons = new List<PreviewIcon>();
        if (capabilities.SupportsDesktopIcons)
        {
            if (preset.Icons is { } il)
            {
                icons.AddRange(il.Icons.Select(x => new PreviewIcon(x.X, x.Y, x.Name)));
                rows.Add(new PreviewRow(loc["Preview.Icons"], loc.Format("Preview.IconCount", il.Icons.Count)));
            }
            else
            {
                rows.Add(new PreviewRow(loc["Preview.Icons"], notSaved));
            }
        }

        // ----- 정보 위젯 -----
        PreviewBox? widgetBox = null;
        if (preset.Widget is { } w)
        {
            if (w.Visible)
            {
                // 실제 위젯과 같은 규칙: 화면에서 차지하는 비율이 해상도와 관계없이 같음
                var sized = w.Clone();
                sized.UpgradeLegacySize(); // 적용할 때와 같은 크기로 미리보기
                var (fw, fh, _) = WidgetSizing.Fit(sized.Width, sized.Height, sized.Scale, width, height, dpiScale);
                var ww = fw * dpiScale;
                var wh = fh * dpiScale;
                var (wl, wt) = double.IsNaN(w.Left) || double.IsNaN(w.Top)
                    ? (width - ww - 24 * dpiScale, 24 * dpiScale) // 기본 위치: 오른쪽 위
                    : (w.Left * dpiScale, w.Top * dpiScale);
                var (baseColor, baseAlpha) = w.Style switch
                {
                    WidgetStyle.Light => (new Rgb(0xF8, 0xFA, 0xFC), 1.0),
                    WidgetStyle.Glass => (new Rgb(0, 0, 0), 0.4),
                    _ => (new Rgb(0x14, 0x18, 0x20), 1.0),
                };
                widgetBox = new PreviewBox(new PreviewRect(wl, wt, ww, wh), baseColor, Math.Max(0.25, baseAlpha * w.Opacity));
            }
            var font = string.IsNullOrWhiteSpace(w.FontFamily) ? DefaultFontName : w.FontFamily;
            rows.Add(new PreviewRow(loc["Preview.Widget"], w.Visible
                ? $"{loc["WidgetStyle." + w.Style]} · {w.Width:0}×{w.Height:0} · {loc.Format("Preview.Background", w.Opacity.ToString("P0", CultureInfo.InvariantCulture))} · {font}"
                : hidden));
            rows.Add(new PreviewRow(loc["Preview.Sections"], string.Join(", ", w.Sections.Select(s => loc["Section." + s]))));
        }
        else
        {
            rows.Add(new PreviewRow(loc["Preview.Widget"], notSaved));
        }

        // ----- 사진 위젯 -----
        PreviewPicture? picture = null;
        if (preset.ImageWidget is { } p)
        {
            if (p.Visible && p.ImagePath is { } imagePath)
            {
                var full = Path.Combine(presetDirectory, Path.GetFileName(imagePath));
                if (File.Exists(full))
                {
                    var iw = p.Width * dpiScale;
                    var ih = p.Height * dpiScale;
                    var (il2, it) = double.IsNaN(p.Left) || double.IsNaN(p.Top)
                        ? ((width - iw) / 2, (height - ih) / 2) // 기본 위치: 가운데
                        : (p.Left * dpiScale, p.Top * dpiScale);
                    picture = new PreviewPicture(new PreviewRect(il2, it, iw, ih), full, p.CornerRadius * dpiScale, p.Opacity);
                }
            }
            if (picture is not null)
                imageRow = rows.Count;
            rows.Add(new PreviewRow(loc["Preview.Image"], p.ImagePath is null ? loc["Preview.None"]
                : !p.Visible ? $"{p.ImageName} · {hidden}"
                : $"{p.ImageName} · {p.Width:0}×{p.Height:0}" + (picture is null ? " · " + loc["Preview.ImageMissing"] : "")));
        }
        else
        {
            rows.Add(new PreviewRow(loc["Preview.Image"], notSaved));
        }

        // ----- 파일 위젯 -----
        PreviewBox? filesBox = null;
        if (preset.FileWidget is { } f)
        {
            if (f.Visible && f.HasFolders)
            {
                var fw = f.Width * dpiScale;
                var fh = f.Height * dpiScale;
                var (fl, ft) = double.IsNaN(f.Left) || double.IsNaN(f.Top)
                    ? ((width - fw) * 0.3, (height - fh) * 0.3) // 기본 위치: 가운데보다 조금 왼쪽 위
                    : (f.Left * dpiScale, f.Top * dpiScale);
                var (baseColor, baseAlpha) = f.Style switch
                {
                    WidgetStyle.Light => (new Rgb(0xF9, 0xFA, 0xFB), 1.0),
                    WidgetStyle.Glass => (new Rgb(0, 0, 0), 0.4),
                    _ => (new Rgb(0x1F, 0x20, 0x23), 1.0),
                };
                filesBox = new PreviewBox(new PreviewRect(fl, ft, fw, fh), baseColor, Math.Max(0.25, baseAlpha * f.Opacity));
            }
            var names = string.Join(", ", f.Folders.Select(folder =>
                Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) is { Length: > 0 } n ? n : folder));
            rows.Add(new PreviewRow(loc["Preview.Files"], !f.HasFolders ? loc["Preview.NoFolders"]
                : !f.Visible ? $"{names} · {hidden}"
                : $"{names} · {f.Width:0}×{f.Height:0}"));
        }
        else
        {
            rows.Add(new PreviewRow(loc["Preview.Files"], notSaved));
        }

        // ----- 음악 위젯 -----
        PreviewBox? mediaBox = null;
        if (capabilities.SupportsMediaSessions)
        {
            if (preset.MediaWidget is { } m)
            {
                if (m.Visible)
                {
                    var mw = m.Width * dpiScale;
                    var mh = m.Height * dpiScale;
                    var (ml, mt) = double.IsNaN(m.Left) || double.IsNaN(m.Top)
                        ? (width - mw - 24 * dpiScale, height - 48 * dpiScale - mh - 24 * dpiScale) // 기본 위치: 오른쪽 아래 (작업표시줄 위)
                        : (m.Left * dpiScale, m.Top * dpiScale);
                    var (baseColor, baseAlpha) = m.Style switch
                    {
                        WidgetStyle.Light => (new Rgb(0xF9, 0xFA, 0xFB), 1.0),
                        WidgetStyle.Glass => (new Rgb(0, 0, 0), 0.4),
                        _ => (new Rgb(0x1F, 0x20, 0x23), 1.0),
                    };
                    mediaBox = new PreviewBox(new PreviewRect(ml, mt, mw, mh), baseColor, Math.Max(0.25, baseAlpha * m.Opacity));
                }
                var volume = loc[m.VolumeTarget == MediaVolumeTarget.App ? "Preview.AppVolume" : "Preview.SystemVolume"];
                rows.Add(new PreviewRow(loc["Preview.Media"],
                    m.Visible ? $"{loc["WidgetStyle." + m.Style]} · {m.Width:0}×{m.Height:0} · {volume}" : hidden));
            }
            else
            {
                rows.Add(new PreviewRow(loc["Preview.Media"], notSaved));
            }
        }

        rows.Add(new PreviewRow(loc["Preview.Saved"], preset.UpdatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));

        return new PresetPreviewLayout(preset.Name, width, height, wallpaperFile, stretch, background,
            icons, widgetBox, picture, filesBox, mediaBox, accent, accentText, rows, capabilities.SupportsThemeColors)
        {
            WallpaperRow = wallpaperRow,
            ImageRow = imageRow,
        };
    }

    /// <summary>
    /// 파일은 있었지만 그림을 읽지 못했을 때(깨졌거나 너무 큼)의 레이아웃. 그 그림을 빼고 줄에 " · image missing"을 붙인다.
    /// WPF는 읽기에 실패하면 파일이 없을 때와 똑같이 보였다 (사진 칸을 그리지 않음). 이미 뺀 그림은 다시 붙이지 않는다.
    /// </summary>
    public PresetPreviewLayout WithMissingImages(bool wallpaper, bool picture)
    {
        wallpaper &= WallpaperFile is not null && WallpaperRow >= 0;
        picture &= Image is not null && ImageRow >= 0;
        if (!wallpaper && !picture)
            return this;

        var suffix = " · " + Localizer.Instance["Preview.ImageMissing"];
        var rows = Rows.ToList();
        if (wallpaper)
            rows[WallpaperRow] = rows[WallpaperRow] with { Value = rows[WallpaperRow].Value + suffix };
        if (picture)
            rows[ImageRow] = rows[ImageRow] with { Value = rows[ImageRow].Value + suffix };
        return this with
        {
            WallpaperFile = wallpaper ? null : WallpaperFile,
            WallpaperRow = wallpaper ? -1 : WallpaperRow,
            Image = picture ? null : Image,
            ImageRow = picture ? -1 : ImageRow,
            Rows = rows,
        };
    }

    private static Rgb? ParseColor(string? hex)
    {
        try
        {
            return Rgb.Parse(hex ?? "");
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
