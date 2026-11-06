# Phase 3 세션 2 구현 계획: 정보 위젯, 사진 위젯, GIF

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 새 Avalonia 앱에서 정보 위젯과 사진·GIF 위젯이 WPF 앱과 같은 모양·동작으로 바탕화면에 뜬다.

**Architecture:** 세션 1에서 만든 창 없는 컨트롤러(`InfoWidgetController`, `ImageWidgetController`)에 Avalonia 창을 붙인다. 창과 OS 창 기능(`IWidgetWindowPlatform`) 사이는 새 `WidgetWindowHost`가 잇는다. 좌표 변환·크기 조절 계산은 Core의 순수 함수로 두어 리눅스(Phase 4)에서도 쓴다. 이미지는 SkiaSharp `SKCodec`으로 읽고, SkiaSharp가 못 읽는 TIFF는 Windows에서만 WIC로 읽는다.

**Tech Stack:** .NET 10, Avalonia 12.1.5, SkiaSharp 3.119.4, CommunityToolkit.Mvvm 8.4.2, Microsoft.Win32.SystemEvents 10.0.12, xUnit v3, Avalonia.Headless.XUnit 12.1.5

**Spec:** `docs/superpowers/specs/2026-11-05-phase3-avalonia-design.md` (세션 2 행), 세션 1 결과와 넘긴 일: `docs/LINUX_PORT_PLAN.md` Phase 3 절

## Global Constraints

- 코드 주석은 한국어. 사용자에게 보이는 문구는 `Strings.resx`(영어, WPF 문구와 똑같이)와 `Strings.ko.resx`(한국어)에 넣는다. 진단·로그는 영어.
- WPF 앱(`src/MoniMS.App`)은 고치지 않는다. 세션 끝까지 빌드·실행되어야 한다.
- `Core`와 `Platform.Windows`는 Avalonia를 참조하지 않는다.
- 패키지 버전 고정. Avalonia 계열 `12.1.5`, SkiaSharp는 Avalonia가 쓰는 `3.119.4`를 직접 참조한다. 새 런타임 패키지는 `THIRD-PARTY-NOTICES.md`에 적는다 (SkiaSharp는 이미 있음).
- 설정 파일 호환: `Left`, `Top`, `Width`, `Height`는 WPF와 같은 **DIP**로 저장한다. Avalonia 창 위치(물리 픽셀)와는 Task 1의 함수로만 바꾼다.
- 위젯 창: 장식 없음, 투명 배경, 작업 표시줄에 없음, 보일 때 활성화 안 함, 크기 조절 불가, 맨 위 아님. 기본 창 스타일(`Styles.axaml`의 `Window`)의 배경·글자색·글꼴 크기를 창에서 직접 덮어쓴다.
- 렌더링은 세션 1 그대로 (Windows 소프트웨어 + `RedirectionSurface`).
- 이미지 규칙은 WPF `ImageLoader`와 같다: 최대 변 2048, 프레임 1000개, 애니메이션 메모리 160 MB, 미리 맞춘 프레임 128 MB, 지연 0~10 ms는 100 ms, EXIF 회전 반영, 파일을 잠그지 않음, 실패하면 null.
- 정보 위젯 갱신 주기: `settings.RefreshIntervalMs`를 250~10000으로 잘라 `ISystemMonitor.Interval`에 넣는다 (WPF `App.OnStartup`과 같음).
- 커밋은 태스크마다. 파일을 지정해 스테이징하고 `.gitignore`, `CLAUDE.md`, `.claude/`는 넣지 않는다. 커밋 직전에 한국어 설명과 등급을 적는다. 푸시하지 않는다.
- 저장소 밖을 바꾸는 명령, 설치된 MoniMS를 끄는 실행, explorer 재시작은 직전에 한국어로 설명한다 (CLAUDE.md 형식).
- `CHANGELOG.md`는 고치지 않는다. 사용자가 받는 앱은 아직 WPF다.

## 세션 2의 임시 상태 (뒤 세션에서 해결)

| 항목 | 이번 세션 | 해결 |
|---|---|---|
| 트레이 | 없음. 설정 창을 닫으면 앱이 끝난다. `--background`면 설정 창 없이 위젯만 띄우고, 다시 실행하면 설정 창이 뜨고 그 창을 닫으면 끝난다 | 세션 4 |
| 정보 위젯 편집 안내 | WPF 문구 그대로 "finish from the tray menu" (끝내기는 설정 창에서) | 세션 4 |
| 리눅스 위젯 | 일반 창으로 뜬다. 끌어 옮긴 위치 저장은 Windows만 확인 | Phase 4 |

## Review Focus

1. **WPF가 저장한 위치**: 배율이 다른 두 번째 모니터의 위젯, 지금은 없는 모니터의 위젯. 같은 자리에 뜨거나 화면 안으로 들어와야 한다. (Task 1 `ToPixels`·`Clamp` 테스트, Task 5 `Saved_position_from_wpf_is_restored`)
2. **이상한 이미지 파일**: 0바이트, 확장자만 `.gif`인 텍스트, 프레임이 1000개 넘는 GIF, 아주 큰 GIF, TIFF. 예외 없이 null(또는 제한된 결과)이고 설정 창에 오류 문구가 나와야 한다. (Task 3)
3. **불러오는 중 이미지가 또 바뀜**: 예전 결과가 늦게 와도 마지막 이미지만 보여야 하고, 버린 프레임은 해제된다. (Task 6 `Image_change_during_load_keeps_the_latest`)
4. **창 기능 실패**: 핸들을 못 얻거나 Win32 호출이 예외를 던져도 위젯은 보이고 앱은 계속 돈다. 로그가 남는다. (Task 5 `Platform_failure_is_logged_and_does_not_throw`)
5. **explorer 재시작 알림이 위젯 수만큼 옴**: 위젯마다 창을 한 번만 다시 만든다. (Task 2 `Repeated_TaskbarCreated_raises_once`)

---

### Task 1: 위치 변환과 크기 조절 계산 (Core)

**Files:**
- Create: `src/MoniMS.Core/Presets/WidgetPlacement.cs`, `src/MoniMS.Core/Presets/WidgetResize.cs`
- Test: `tests/MoniMS.Core.Tests/WidgetPlacementTests.cs`, `tests/MoniMS.Core.Tests/WidgetResizeTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace MoniMS.Core.Presets;

  /// 화면 하나 (모두 물리 픽셀). Scale은 1.0 = 100%.
  public readonly record struct ScreenArea(SnapRect Bounds, SnapRect WorkArea, double Scale, bool IsPrimary);

  public static class WidgetPlacement
  {
      public static ScreenArea Primary(IReadOnlyList<ScreenArea> screens);   // IsPrimary, 없으면 첫째
      // WPF(PerMonitorV2)의 DIP 좌표 → 픽셀: 화면마다 (left*Scale, top*Scale)이 그 화면 Bounds 안인지 보고 처음 맞는 화면을 쓴다. 없으면 주 화면 배율.
      public static (int X, int Y) ToPixels(double left, double top, IReadOnlyList<ScreenArea> screens);
      // 픽셀 → DIP: 점이 든 화면(없으면 주 화면)의 Scale로 나눈다.
      public static (double Left, double Top) ToDips(int x, int y, IReadOnlyList<ScreenArea> screens);
      // 가상 화면(모든 Bounds를 합친 사각형) 안으로. 왼쪽·위는 가장자리까지, 오른쪽·아래는 keepVisible 픽셀이 남게. WPF의 Math.Clamp와 같은 규칙.
      public static (int X, int Y) Clamp(int x, int y, IReadOnlyList<ScreenArea> screens, int keepVisible);
  }

  // 값은 Win32 WMSZ_*와 같다
  public enum ResizeEdge { Left = 1, Right, Top, TopLeft, TopRight, Bottom, BottomLeft, BottomRight }

  public static class WidgetResize
  {
      // WPF ImageWidgetWindow.ResizeRect를 SnapRect로 옮긴 것 (규칙은 그 주석 그대로)
      public static SnapRect Rect(SnapRect start, ResizeEdge edge, int dx, int dy, double aspect, double minSide);
      // WPF HitTestEdges 규칙: 오른쪽 아래 corner×corner가 먼저, 그다음 edge 폭의 변·모서리. 안쪽이면 null.
      public static ResizeEdge? HitTest(SnapRect window, int x, int y, int edge, int corner);
  }
  ```
- 화면 목록이 비어 있으면: `Primary`는 `new ScreenArea(new(0,0,1920,1080), new(0,0,1920,1080), 1, true)`를 돌려주고 나머지 함수도 그것을 쓴다 (화면 없는 테스트 환경).

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
// 화면: A = 주 화면 2880×1800 @2.0 (0,0), B = 1920×1080 @1.0 (2880,0), 작업 영역은 아래 96 px 제외
[Fact] public void Single_screen_multiplies_by_its_scale();          // C @1.75: ToPixels(100, 40) == (175, 70)
[Fact] public void Point_on_a_second_monitor_uses_that_monitor_scale(); // A,B: ToPixels(3000, 100) == (3000, 100)
[Fact] public void Point_on_no_monitor_uses_the_primary_scale();      // A,B: ToPixels(-500, 100) == (-1000, 200)
[Fact] public void ToDips_inverts_ToPixels_on_each_screen();          // A: (400,300)→(800,600)→(400,300), B: (3000,100) 그대로
[Fact] public void Clamp_keeps_part_of_the_widget_on_screen();        // A,B: Clamp(9000, -50, s, 80) == (4800-80, 0)
[Fact] public void Clamp_leaves_a_visible_point_alone();
[Fact] public void Empty_screen_list_uses_a_1080p_primary();
// 크기 조절 (start = (100,100,300,200), aspect 2, minSide 48)
[Fact] public void Right_edge_follows_width();                        // Right dx=+100 → (100,100,400,250)
[Fact] public void Bottom_edge_follows_height();                      // Bottom dy=+50 → (100,100,400,250)
[Fact] public void Corner_follows_the_bigger_relative_move();         // TopLeft dx=-10 dy=-50 → 높이를 따름, 오른쪽·아래 변 고정
[Fact] public void Dragging_past_the_opposite_edge_stops_at_min_size(); // Left dx=+1000 → 높이 48, 너비 96, Right 300 고정
[Theory] // window (0,0,200,100), edge 10, corner 22
[InlineData(195, 95, ResizeEdge.BottomRight)] [InlineData(185, 85, ResizeEdge.BottomRight)]
[InlineData(2, 2, ResizeEdge.TopLeft)] [InlineData(100, 2, ResizeEdge.Top)] [InlineData(2, 50, ResizeEdge.Left)]
[InlineData(195, 50, ResizeEdge.Right)] [InlineData(100, 95, ResizeEdge.Bottom)] [InlineData(100, 50, null)]
public void HitTest_finds_the_edge(int x, int y, ResizeEdge? expected);
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build tests/MoniMS.Core.Tests -v q`
Expected: `WidgetPlacement`이 없다는 컴파일 오류

- [ ] **Step 3: 구현** — 위 Interfaces 그대로. 반올림은 `Math.Round`(기본 규칙). `WidgetResize.Rect`는 WPF 코드를 옮기면서 `WMSZ_*` 대신 `ResizeEdge`를 쓴다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet test tests/MoniMS.Core.Tests -v q`
Expected: 전부 통과

- [ ] **Step 5: 커밋** — `Phase 3: add widget placement and resize math to Core`

---

### Task 2: 창 플랫폼 보강 (자석 정렬, 화면 잠금, 강조색, 재시작 알림)

**Files:**
- Modify: `src/MoniMS.Core/Desktop/IWidgetWindowPlatform.cs`, `src/MoniMS.Core/Desktop/IDesktopServices.cs`
- Modify: `src/MoniMS.Platform.Windows/Desktop/WindowsWidgetWindowPlatform.cs`, `Desktop/ThemeService.cs`, `MoniMS.Platform.Windows.csproj`
- Modify: `src/MoniMS.Platform.Linux/NullServices.cs`
- Modify: 테스트 대역 (`tests/MoniMS.Avalonia.Tests/TestDoubles.cs`의 `FakeTheme` 등 `IThemeService` 구현 전부). `FakeTheme`에는 Task 5가 쓰는 `RaiseAccentChanged()`를 더한다
- Modify: `THIRD-PARTY-NOTICES.md`
- Test: `tests/MoniMS.Platform.Windows.Tests/WidgetWindowPlatformTests.cs`, `tests/MoniMS.Platform.Linux.Tests/LinuxPlatformServicesTests.cs`

**Interfaces:**
- Consumes: `WidgetSnap.Offset`, `SnapRect` (Core, 기존)
- Produces:
  ```csharp
  /// <param name="SnapInset">창 가장자리에서 보이는 카드까지의 투명한 여백 (DIP). 자석은 카드끼리 맞춘다.</param>
  public sealed record WidgetWindowOptions(bool Activatable, double SnapInset = 0);

  public interface IWidgetWindowPlatform   // 기존 멤버에 추가
  {
      /// 화면이 잠기거나(true) 풀릴 때(false). 아무 스레드에서나 온다.
      event EventHandler<bool>? SessionLockChanged;
  }

  public interface IThemeService           // 기존 멤버에 추가
  {
      /// OS 강조색이 바뀌었을 수 있을 때. 아무 스레드에서나 온다.
      event EventHandler? AccentColorChanged;
  }
  ```
- `WindowsWidgetWindowPlatform`과 `ThemeService`는 `IDisposable`이 되어 `SystemEvents` 구독을 푼다 (DI 싱글턴이므로 앱 종료 때 풀린다).
- `WindowsWidgetWindowPlatform`에 테스트용 `internal` 생성자 `(Func<long> tickCount)`를 둔다. 공개 생성자는 `Environment.TickCount64`.

- [ ] **Step 1: 실패하는 테스트 작성**

Windows 테스트는 기존처럼 `CreateWindowExW("STATIC", ...)`로 만든 임시 창을 쓴다. 자석 테스트는 두 창을 화면 가운데쯤에 `SW_SHOWNOACTIVATE`로 띄우고, 기대값은 `GetDpiForWindow`로 DIP 상수(간격 6, 가장자리 24, 거리 8)를 픽셀로 바꿔 계산한다.

```csharp
[Fact] public void Moving_near_another_widget_snaps_beside_it();
    // other = (600,400,800,600) Apply. moving의 WM_MOVING 사각형 왼쪽 = other.Right + gap + 3 → 결과 1, 사각형 왼쪽 = other.Right + gap
[Fact] public void Moving_far_from_everything_is_left_alone();       // 결과 null, 사각형 그대로
[Fact] public void Snap_measures_from_the_card_inset();              // other를 SnapInset 8로 Apply → 기준이 8 DIP 안쪽
[Fact] public void Hidden_widgets_are_ignored_by_the_magnet();
[Fact] public void Forgotten_windows_are_ignored_by_the_magnet();
[Fact] public void Repeated_TaskbarCreated_raises_once();
    // 시계를 고정하고 두 번 보내면 이벤트 1번, 시계를 2001 ms 넘기고 보내면 2번째
// Linux
[Fact] public void Null_services_do_not_throw();  // 기존 테스트에 SessionLockChanged, AccentColorChanged 구독·해제 추가
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build MoniMS.sln -v q`
Expected: `SessionLockChanged`·`SnapInset`이 없다는 컴파일 오류

- [ ] **Step 3: 구현**

- `WM_MOVING`(0x0216): `src/MoniMS.App/Interop/WidgetSnapping.cs`의 계산을 옮긴다. 다른 위젯 목록은 `_states`에 있고 `IsWindowVisible`인 창이다. 사각형을 고쳤으면 `1`, 아니면 `null`. `WindowState`에 `SnapInset`을 더한다.
- `TaskbarCreated`: 마지막으로 이벤트를 낸 뒤 2000 ms 안에 온 것은 무시한다 (브로드캐스트가 위젯 창마다 오기 때문). 결과는 그대로 `null`.
- `SessionLockChanged`: `SystemEvents.SessionSwitch`의 `SessionLock`/`SessionUnlock`만.
- `AccentColorChanged`: `ThemeService`에서 `SystemEvents.UserPreferenceChanged`의 `General`, `Color`, `VisualStyle` (WPF `WidgetController.OnUserPreferenceChanged`와 같음).
- `Platform.Windows`에 `Microsoft.Win32.SystemEvents` 10.0.12를 넣고 `THIRD-PARTY-NOTICES.md`에 MIT로 적는다.
- 리눅스 빈 구현의 두 이벤트는 `add {} remove {}`로 둔다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q`
Expected: 경고 0개, 전부 통과

- [ ] **Step 5: 커밋** — `Phase 3: add snapping, session lock and accent events to the window platform`

---

### Task 3: 이미지 불러오기 (SkiaSharp, Windows TIFF)

**Files:**
- Create: `src/MoniMS.Core/Desktop/IFallbackImageDecoder.cs`
- Create: `src/MoniMS.Platform.Windows/Imaging/WicImageDecoder.cs`
- Modify: `src/MoniMS.Platform.Windows/WindowsPlatformServices.cs`, `src/MoniMS.Platform.Linux/NullServices.cs`, `LinuxPlatformServices.cs`
- Create: `src/MoniMS.Avalonia/Imaging/ImageLoader.cs`, `src/MoniMS.Avalonia/Imaging/LoadedImage.cs`
- Modify: `src/MoniMS.Avalonia/MoniMS.Avalonia.csproj` (SkiaSharp 3.119.4), `AppServices.cs`, `Services/ImageWidgetController.cs`, `ViewModels/ImageWidgetViewModel.cs`, `Services/WindowService.cs`
- Test: `tests/MoniMS.Avalonia.Tests/ImageLoaderTests.cs`, `tests/MoniMS.Avalonia.Tests/TestImages.cs`, `tests/MoniMS.Platform.Windows.Tests/WicImageDecoderTests.cs`, 기존 `WindowsPlatformServicesTests`·`LinuxPlatformServicesTests`, 기존 `WidgetControllerTests`·`SettingsTabViewModelTests` (생성자 변경)

**Interfaces:**
- Produces:
  ```csharp
  namespace MoniMS.Core.Desktop;
  /// 미리 곱한 알파의 BGRA (stride = Width*4). 회전(EXIF) 반영, 최대 변 maxSide 이하로 줄인 것.
  public sealed record DecodedPixels(int Width, int Height, byte[] Bgra);
  /// SkiaSharp가 못 읽는 형식(Windows의 TIFF 등)을 OS 기능으로 읽는다. 못 읽으면 null, 예외를 던지지 않는다.
  public interface IFallbackImageDecoder { DecodedPixels? Decode(byte[] data, int maxSide); }

  namespace MoniMS.Avalonia.Imaging;
  public sealed record LoadedImage(IReadOnlyList<Bitmap> Frames, IReadOnlyList<TimeSpan> Delays) : IDisposable
  {
      public Bitmap First { get; }
      public bool IsAnimated { get; }          // Frames.Count > 1
      public double AspectRatio { get; }       // 가로/세로, 높이 0이면 1
      public void Dispose();                   // 프레임 비트맵 해제
  }

  public sealed class ImageLoader(IFallbackImageDecoder fallback, ILogger<ImageLoader> logger)
  {
      public (int Width, int Height)? ReadSize(string path);      // 머리말만, 회전 반영. GIF는 논리 화면 크기
      public LoadedImage? Load(string path);
      public Task<LoadedImage?> LoadAsync(string path);           // Task.Run(Load)
      public Bitmap? LoadThumbnail(string path, int maxSide);     // GIF는 첫 프레임, 회전 반영
      public static LoadedImage? ScaleFrames(LoadedImage image, int width, int height); // 128 MB 넘으면 null, ±1 px이면 image 그대로
  }
  ```
- `ImageWidgetController` 생성자에 `ImageLoader`를 더하고 `ReadSize`를 그것으로 바꾼다. `ImageWidgetViewModel` 생성자에도 `ImageLoader`를 더해 썸네일을 `LoadThumbnail(path, 480)`로 읽는다.
- DI: Windows `IFallbackImageDecoder` → `WicImageDecoder`, 리눅스 → `NullImageDecoder`(항상 null). `ImageLoader`는 싱글턴.

- [ ] **Step 1: 테스트 이미지 도우미 작성**

`TestImages`는 파일을 임시 폴더에 만든다.
- `Png(int w, int h, SKColor color)`, `Jpeg(int w, int h, int orientation)`: SkiaSharp로 인코딩한다. JPEG은 SOI 바로 뒤에 회전값 하나만 든 APP1 `Exif` 세그먼트(빅엔디언 TIFF 머리말, IFD 항목 1개, 태그 0x0112)를 끼워 넣는다. 왼쪽 위 픽셀만 빨간색으로 칠해 회전 방향을 확인할 수 있게 한다.
- `Gif(int w, int h, params GifFrame[] frames)`, `record GifFrame(int Left, int Top, int Width, int Height, int ColorIndex, int DelayCs, int Disposal)`: 색표는 0 빨강, 1 초록, 2 파랑, 3 투명(그래픽 제어 확장의 투명 색). LZW는 압축하지 않는다 (최소 코드 크기 2, 코드 몇 개마다 clear를 넣어 코드 길이를 3비트로 고정).
- `Tiff(int w, int h, SKColor color, int orientation)`: 압축 없는 RGB 스트립 하나짜리 리틀엔디언 TIFF.

- [ ] **Step 2: 실패하는 테스트 작성**

```csharp
// ImageLoaderTests ([AvaloniaFact]: Bitmap에 Skia가 필요하다). fallback은 기본적으로 항상 null인 가짜.
public void Png_loads_as_a_single_frame();                 // 30×20, IsAnimated false, AspectRatio 1.5
public void Jpeg_orientation_6_swaps_size_and_rotates();   // 40×20 원본 → ReadSize (20,40), First 20×40, 빨간 픽셀이 오른쪽 위
public void Orientation_2_mirrors();                       // 빨간 픽셀이 오른쪽 위, 크기 그대로
public void Large_photo_is_limited_to_2048();              // 4000×1000 → 2048×512
public void Gif_frames_are_composited_over_the_previous_one();
    // 4×4: 프레임1 전체 빨강, 프레임2 (0,0,2,4) 초록 → 프레임2의 (3,0)은 빨강, (0,0)은 초록
public void Gif_disposal_2_clears_the_area();              // 프레임1 disposal 2 → 프레임2에서 그 영역 투명
public void Gif_disposal_3_restores_the_previous_canvas();
public void Gif_transparent_pixels_show_the_frame_below();
public void Gif_short_delays_become_100ms();                // DelayCs 0, 1 → 100 ms. DelayCs 5 → 50 ms
public void Single_frame_gif_is_a_still();
public void Gif_with_more_than_1000_frames_keeps_1000();   // 1×1 프레임 1001개
public void Huge_gif_is_scaled_to_the_160MB_budget();      // 2000×2000 프레임 20개 → 프레임 픽셀 합 × 4 ≤ 160 MB
public void Gif_ReadSize_uses_the_logical_screen();        // 논리 화면 10×8, 프레임 2×2 → (10,8)
public void Broken_or_empty_files_return_null_and_log();   // 0바이트, "GIF89a" + 쓰레기, 확장자만 .png인 텍스트 → Load·ReadSize·LoadThumbnail null, 경고 로그
public void Missing_file_returns_null();
public void Unknown_format_asks_the_fallback();            // Tiff 파일, 가짜 fallback이 3×2를 돌려줌 → First 3×2
public void Failing_fallback_returns_null();
public void ScaleFrames_returns_the_same_image_at_the_same_size();
public void ScaleFrames_returns_null_over_the_128MB_budget();
public void Thumbnail_is_rotated_and_limited();            // Jpeg orientation 6, maxSide 10
public void File_is_not_locked_after_loading();            // Load 뒤 File.Delete 성공

// WicImageDecoderTests (Windows)
public void Tiff_decodes_to_premultiplied_bgra();          // 3×2 빨강 → Bgra[0..3] == 0,0,255,255
public void Tiff_orientation_is_applied();                 // orientation 6 → 2×3
public void Large_tiff_is_limited_to_maxSide();
public void Garbage_returns_null();
```

- [ ] **Step 3: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: `ImageLoader`가 없다는 컴파일 오류

- [ ] **Step 4: 구현**

- 정지 이미지: `SKCodec.Create`. 큰 이미지는 `GetScaledDimensions`로 줄여 디코딩할 수 있으면 그렇게 하고, 최대 변이 2048을 넘으면 고품질 샘플링으로 줄인다. `EncodedOrigin` 1~8에 맞게 돌리거나 뒤집는다. 결과는 `Bgra8888` + 미리 곱한 알파로 만들어 `new Bitmap(PixelFormats.Bgra8888, AlphaFormat.Premul, ...)`로 복사한다.
- `SKCodec.Create`가 null이면 `fallback.Decode(bytes, 2048)`를 쓴다.
- GIF: `FrameCount > 1`이면 프레임마다 `FrameInfo[i].RequiredFrame`의 합성 결과 위에 `GetPixels(info, ptr, new SKCodecOptions(i, required))`로 그린다. 뒤 프레임이 `RequiredFrame`으로 가리키는 프레임의 전체 크기 캔버스만 보관하고 나머지는 바로 버린다. 줄임 비율은 WPF와 같다: `min(1, sqrt(160MB / (w*h*4*count)), 2048 / max(w,h))`.
- 지연: `FrameInfo.Duration`이 0~10 ms면 100 ms.
- `WicImageDecoder`: `[ComImport]` WIC 인터페이스(`IWICImagingFactory`, `IWICStream`의 `InitializeFromMemory`, 디코더, 프레임, `IWICMetadataQueryReader`의 `System.Photo.Orientation`, `IWICBitmapFlipRotator`, `IWICBitmapScaler`, `IWICFormatConverter` → `GUID_WICPixelFormat32bppPBGRA`). 모든 예외를 잡아 null. 이 인터페이스들은 이 파일 안에 `internal`로 둔다.
- 실패 로그는 경고 한 줄 (경로, 예외 형식).

- [ ] **Step 5: 통과 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q`
Expected: 경고 0개, 전부 통과

- [ ] **Step 6: 커밋** — `Phase 3: load pictures and GIFs with SkiaSharp and TIFF with WIC`

---

### Task 4: 글자 외곽선과 정보 위젯 view model

**Files:**
- Create: `src/MoniMS.Avalonia/Controls/OutlinedText.cs`
- Create: `src/MoniMS.Avalonia/ViewModels/InfoWidgetViewModel.cs`, `src/MoniMS.Avalonia/ViewModels/SectionViewModels.cs`
- Modify: `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Avalonia.Tests/OutlinedTextTests.cs`, `tests/MoniMS.Avalonia.Tests/InfoWidgetViewModelTests.cs`, `TestDoubles.cs` (`FakeSystemMonitor`)

**Interfaces:**
- Produces:
  ```csharp
  // WPF Controls/OutlinedText와 같은 속성. 글꼴·글자색은 TextElement의 상속 속성을 AddOwner로 받는다.
  public sealed class OutlinedText : Control
  {
      Text, Foreground, FontFamily, FontSize, FontWeight, Stroke (IBrush?), StrokeThickness (double, 0 = 외곽선 없음), TextTrimming
  }

  // WPF WidgetViewModel과 같은 공개 멤버 (Sections, Width, Height, Scale, WindowWidth, WindowHeight, ContentScale, Opacity, IsEditMode, FitToScreen, ApplyLayout)
  public sealed partial class InfoWidgetViewModel(ISystemMonitor monitor) : ObservableObject;

  // WPF SectionViewModels.cs와 같은 클래스 이름·멤버. 다른 점:
  //   GaugeSectionViewModel.LinePoints / AreaPoints: Avalonia Polyline/Polygon의 Points가 받는 형식, 갱신마다 새 목록
  //   코드에서 만드는 문구는 모두 Localizer.Instance
  ```
- 새 리소스 키 (영어 = WPF 문구 / 한국어):
  `Widget.Caption.Build` BUILD/빌드, `Widget.Caption.Cpu` CPU/CPU, `Widget.Caption.Gpu` GPU/GPU, `Widget.Caption.Ram` RAM/RAM, `Widget.Caption.Board` BOARD/보드, `Widget.Caption.Drive` DRIVE/드라이브, `Widget.Caption.Network` NETWORK/네트워크, `Widget.Uptime` Uptime/가동 시간, `Widget.Threads` `{0} threads`/`{0}스레드`, `Widget.SharedMemory` `Shared memory {0} / {1}`/`공유 메모리 {0} / {1}`, `Widget.Vram` `VRAM {0} / {1}`(같음), `Widget.VramUsed` `VRAM {0}`(같음), `Widget.Unavailable` unavailable/사용할 수 없음, `Widget.Offline` offline/오프라인, `Widget.NoIpv4` no IPv4/IPv4 없음, `Widget.Gateway` `{0} · GW {1}`/`{0} · 게이트웨이 {1}`, `Widget.EditHint` `Drag to move · finish from the tray menu`/`끌어서 옮기기 · 트레이 메뉴에서 마치기`, `Image.EditHint` `Drag to move · drag edges to resize`/`끌어서 옮기기 · 가장자리를 끌어 크기 조절`, `Image.Error.LoadFailed` `Could not open '{0}'. It may be damaged or in an unsupported format.`/`'{0}'을(를) 열 수 없습니다. 손상되었거나 지원하지 않는 형식일 수 있습니다.`
- 게이지 제목(`Title`)은 `CPU`, `RAM`, `GPU` 그대로 둔다 (두 언어가 같다).

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
// OutlinedText ([AvaloniaFact])
public void Measures_text_with_the_inherited_font();          // 부모 StackPanel의 FontSize 20 → DesiredSize.Height > 20
public void Trimming_keeps_a_single_line();                   // 긴 글자, 폭 50, CharacterEllipsis → 높이가 한 줄
public void Outline_adds_pixels_around_the_glyphs();
    // 같은 글자를 RenderTargetBitmap에 외곽선 0과 2로 그려 불투명 픽셀 수가 늘어난다
public void Null_or_empty_text_draws_nothing();
public void Text_change_remeasures();

// InfoWidgetViewModel / 구역 (FakeSystemMonitor: StaticInfo, Latest, Raise(snapshot))
public void Sections_follow_the_layout_and_keep_their_history(); // 순서만 바꾸면 같은 인스턴스
public void Snapshot_from_a_background_thread_updates_on_the_ui_thread(); // Task.Run에서 Raise → Dispatcher.UIThread.RunJobs() → PercentText "42%"
public void Gauge_keeps_60_points_aligned_right();             // 61번 Update → 점 60개, 마지막 x 59
public void Missing_percent_shows_dashes();
public void Temperature_is_null_without_a_sensor_and_formatted_with_one();
[Theory] Gpu_detail_covers_shared_vram_and_unavailable;        // WPF GpuDetail의 네 갈래
public void Network_offline_and_gateway_text();
public void Texts_follow_the_language_on_the_next_update();    // Korean 적용 후 Update → "오프라인", "8스레드". finally에서 English
public void FitToScreen_matches_WidgetSizing();                // 1920×1080 @1.0 → WidgetSizing.Fit과 같은 값
public void ApplyLayout_clamps_out_of_range_values();          // Width 5000 → 1200, Scale 9 → 2.5, Opacity -1 → 0
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: `OutlinedText`가 없다는 컴파일 오류

- [ ] **Step 3: 구현**

- `OutlinedText`: WPF 코드와 같은 순서다. `MeasureOverride`에서 `FormattedText`를 만들고(`MaxTextWidth`, 잘라내기면 `MaxLineCount = 1`), `Render`에서 외곽선이 없으면 `DrawText`, 있으면 `BuildGeometry` → 두께 2배·둥근 이음 펜으로 테두리 → 채우기. 이 API가 Avalonia 12에서 동작하지 않으면 **멈추고 알린다** (설계의 중단 조건).
- `InfoWidgetViewModel`은 `Dispatcher.UIThread.Post(..., DispatcherPriority.Background)`로 넘긴다.
- 설정 창 탭에서 쓰는 `Section.*` 키는 그대로 둔다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q; dotnet test tests/MoniMS.Core.Tests -v q`
Expected: 전부 통과 (`Both_languages_have_the_same_keys`, `Placeholders_match_between_languages` 포함)

- [ ] **Step 5: 커밋** — `Phase 3: port outlined text and the info widget view models`

---

### Task 5: 위젯 창 연결과 정보 위젯 창

**Files:**
- Create: `src/MoniMS.Avalonia/Services/WidgetWindowHost.cs`, `src/MoniMS.Avalonia/Services/ScreenAreas.cs`
- Create: `src/MoniMS.Avalonia/Views/InfoWidgetWindow.axaml`, `InfoWidgetWindow.axaml.cs`
- Modify: `src/MoniMS.Avalonia/Services/InfoWidgetController.cs`, `AppServices.cs`, `App.axaml.cs`, `Program.cs`
- Modify: `tests/MoniMS.Avalonia.Tests/NoLiteralTextTests.cs` (허용 목록에 창 제목 `MoniMS Widget`, `MoniMS Image Widget`)
- Test: `tests/MoniMS.Avalonia.Tests/InfoWidgetControllerTests.cs`, `WidgetWindowHostTests.cs`, `TestDoubles.cs` (`FakeWidgetPlatform`, `ListLogger`), 기존 `WidgetControllerTests` (생성자 변경)

**Interfaces:**
- Consumes: Task 1 `WidgetPlacement`, Task 2 `WidgetWindowOptions`·이벤트들, Task 4 `InfoWidgetViewModel`·`OutlinedText`
- Produces:
  ```csharp
  /// 위젯 창 하나를 OS 창 기능에 잇는다. 모든 플랫폼 호출의 예외를 잡아 경고 로그로 남긴다.
  public sealed class WidgetWindowHost : IDisposable
  {
      public WidgetWindowHost(Window window, IWidgetWindowPlatform platform, WidgetWindowOptions options, ILogger logger);
      public nint Handle { get; }            // 못 얻으면 0
      public bool ClickThrough { get; set; } // 바꾸면 바로 SetClickThrough. Opened 때 Apply 뒤 다시 적용
      public bool IsOccluded();              // 실패하면 false
      // Opened마다 Apply. Closed에 Forget과 훅 해제.
      // #if WINDOWS: Win32Properties.AddWndProcHookCallback → ProcessMessage. 결과가 null이면 handled=false로 기본 처리 계속
  }

  public static class ScreenAreas
  {
      public static IReadOnlyList<ScreenArea> From(Screens? screens); // Bounds·WorkingArea는 픽셀 그대로, Scaling, IsPrimary
  }

  public partial class InfoWidgetWindow : Window
  {
      public const double CardMargin = 8;
      public event EventHandler? MovedByUser;
      public void ApplyStyle(WidgetStyle style, Rgb accent, double backgroundOpacity); // WPF WidgetWindow.ApplyStyle의 색 표 그대로
      public void ApplyFont(string? family);  // null/빈 값이면 Program.MonoFont
  }

  public sealed class InfoWidgetController : IWidgetLayoutHost, IDisposable  // 기존 공개 멤버 유지
  {
      public InfoWidgetController(ISettingsStore settings, InfoWidgetViewModel vm, IThemeService theme,
          IWidgetWindowPlatform platform, ILogger<InfoWidgetController> logger);
      public void Initialize();              // 창 생성 + ApplyToWindow
      internal InfoWidgetWindow? Window { get; } // 테스트용
  }
  ```

- [ ] **Step 1: 실패하는 테스트 작성**

`FakeWidgetPlatform`은 호출을 기록하고, `Throw = true`면 모든 메서드가 예외를 던지며, `RaiseDesktopRestarted()`, `RaiseSessionLock(bool)`을 가진다. 컨트롤러 테스트는 임시 폴더의 `SettingsStore`를 쓴다.

```csharp
// WidgetWindowHost ([AvaloniaFact])
public void Apply_runs_on_every_open();                   // Show → Hide → Show 하면 Apply 2번
public void Click_through_is_reapplied_after_apply();
public void Closing_forgets_the_window();
public void Platform_failure_is_logged_and_does_not_throw(); // Throw=true로 Show·ClickThrough·IsOccluded → 예외 없음, 경고 로그, IsOccluded false
public void Empty_screen_list_gives_the_default_primary();  // ScreenAreas.From(null)

// InfoWidgetController ([AvaloniaFact])
public void Initialize_shows_the_window_with_click_through();
public void Hidden_layout_hides_the_window();
public void Edit_mode_turns_click_through_off_and_raises_background_to_35_percent(); // Opacity 0.1 → 배경 알파 0.35 기준
public void First_run_places_the_widget_top_right_of_the_primary_work_area();     // 화면 없음 → 1920×1080 기준 (오른쪽 24 DIP)
public void Saved_position_from_wpf_is_restored();       // Left 100, Top 50 → Position은 ToPixels 결과
public void Moved_by_user_saves_dip_position();          // Position 바꾸고 MovedByUser → Layout.Left·Top == ToDips
public void Window_size_follows_WidgetSizing();
public void Style_and_font_are_applied();                // Light → WidgetBackground 리소스 색, FontFamily
public void Accent_change_restyles_the_window();         // FakeTheme.RaiseAccentChanged → WidgetAccent 색 바뀜
public void Desktop_restart_recreates_the_window_once(); // 이벤트 1번 → 새 Window 인스턴스, 예전 창 닫힘
public void Dispose_closes_the_window_and_unsubscribes();
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: `WidgetWindowHost`가 없다는 컴파일 오류

- [ ] **Step 3: 창 화면 구현**

`src/MoniMS.App/Views/WidgetWindow.xaml`을 옮긴다. 다른 점만:
- 창 속성: Global Constraints의 위젯 창 설정, `Title="MoniMS Widget"`, `Width="478" Height="695"`, `FontSize="12"`(WPF 기본값), `Foreground`는 `WidgetForeground`.
- 글자는 모두 `c:OutlinedText`, 캡션 문구는 `{l:T Widget.Caption.*}`. 온도 줄은 `IsVisible="{Binding TemperatureText, Converter={x:Static ObjectConverters.IsNotNull}}"`.
- `LayoutTransform` → `LayoutTransformControl`. 구역 템플릿은 `DataTemplates`에 `x:DataType`과 함께.
- 디스크 막대는 `ScaleTransform`(`RenderTransformOrigin="0,0.5"`).
- 편집 표시는 `IsVisible="{Binding IsEditMode}"`, 안내는 `{l:T Widget.EditHint}`.
- 편집 모드에서 왼쪽 버튼을 누르면 `BeginMoveDrag(e)`를 부르고 돌아온 뒤 `MovedByUser`. (Windows는 끌기가 끝나야 돌아온다. 리눅스는 Phase 4.)

- [ ] **Step 4: 컨트롤러와 앱 시작 구현**

- `ApplyToWindow`: WPF `WidgetController.ApplyToWindow` 순서 그대로 (view model → 색·글꼴 → 크기 → 위치 → 보이기/숨기기 → 클릭 통과). 위치는 첫 실행이면 주 화면 작업 영역 오른쪽 위(24 DIP 여백), 아니면 `ToPixels` 후 `Clamp(..., 80 * Scale)`. 크기는 창이 있는 화면(`Screens.ScreenFromWindow`, 없으면 주 화면)으로 `FitToScreen` 후 `Width`/`Height`.
- 창 옵션: `new WidgetWindowOptions(Activatable: false, SnapInset: InfoWidgetWindow.CardMargin)`.
- `ScalingChanged`와 `Screens.Changed`: 크기를 다시 맞추고 1.5초 뒤 한 번 더 (WPF와 같음).
- `AccentColorChanged`, `DesktopRestarted`: UI 스레드로 넘긴다. 재시작이면 창을 닫고 새로 만든다. 우리가 닫지 않았는데 창이 닫히면 3초 뒤 다시 만든다.
- `App.Start`: 설정 적용 뒤 `ISystemMonitor.Interval` 설정·`Start()`, `InfoWidgetController.Initialize()`, `ImageWidgetController.Initialize()`(Task 6에서 채움, 지금은 빈 메서드), `desktop.Args`에 `--background`가 없으면 설정 창. 설정 창이 닫히면 `desktop.Shutdown()`. `Program.cs`의 `ShutdownMode`는 `OnExplicitShutdown`.
- DI: `InfoWidgetViewModel` 싱글턴.

- [ ] **Step 5: 통과 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q`
Expected: 경고 0개, 전부 통과

- [ ] **Step 6: 실제 창 확인 (Windows)**

실행 전 설명: 설치된 MoniMS가 꺼지고 그 위젯이 잠시 사라진다. 끝나면 다시 켠다. 메모리의 `manual-test-setup-quirks` 순서를 따른다 (`settings.json` 백업 → `Local\MoniMS.Exit`로 설치된 앱 종료 → 개발 빌드 실행 → 복구).

`dotnet run --project src/MoniMS.Avalonia -- --background`로 띄우고 확인한다.
- 위젯이 보이고, 투명한 곳은 투명하다. 클릭이 아래 바탕화면 아이콘으로 간다.
- 보이지 않거나 검게 나오면 `WS_EX_LAYERED` 때문이다 (세션 1에서 넘긴 확인 항목). 이때는 `WindowsWidgetWindowPlatform.Apply`에서 `GetLayeredWindowAttributes`가 실패하는 창(아무도 레이어드 속성을 정하지 않은 창)에 `SetLayeredWindowAttributes(handle, 0, 255, LWA_ALPHA)`를 부르고, Task 2 테스트 파일에 `New_layered_window_gets_opaque_attributes`를 더해 커밋을 하나 더 만든다. 그래도 안 되면 멈추고 알린다.

- [ ] **Step 7: 커밋** — `Phase 3: show the info widget window`

---

### Task 6: 사진·GIF 위젯 창

**Files:**
- Create: `src/MoniMS.Avalonia/Views/ImageWidgetWindow.axaml`, `ImageWidgetWindow.axaml.cs`
- Modify: `src/MoniMS.Avalonia/Services/ImageWidgetController.cs`, `AppServices.cs`
- Test: `tests/MoniMS.Avalonia.Tests/ImageWidgetWindowTests.cs`, `ImageWidgetControllerTests.cs`, 기존 `WidgetControllerTests` (생성자 변경)

**Interfaces:**
- Consumes: Task 1 `WidgetResize`, `WidgetPlacement`; Task 3 `ImageLoader`, `LoadedImage`; Task 5 `WidgetWindowHost`, `ScreenAreas`
- Produces:
  ```csharp
  public partial class ImageWidgetWindow : Window
  {
      public event EventHandler? MovedOrResized;
      public double AspectRatio { get; }                 // 이미지 없으면 0
      public void ShowImage(LoadedImage? image);         // 예전 이미지와 미리 맞춘 프레임은 이 창이 Dispose
      public void ApplyAppearance(double opacity, double cornerRadius); // 불투명도 0.1~1, 모서리 ≥ 0
      public void SetEditMode(bool enabled, Color accent);
      public void SetPaused(bool paused);                // 화면 잠금
      public Func<bool>? IsCovered { get; set; }          // 가려짐 확인 (편집 모드에서는 부르지 않음)
      internal int FrameIndex { get; }                   // 테스트용
      internal bool IsAnimating { get; }                 // 프레임 타이머가 도는지
  }

  public sealed class ImageWidgetController : IImageWidgetHost, IDisposable  // 기존 공개 멤버 유지
  {
      public ImageWidgetController(ISettingsStore settings, ImageStore store, ImageLoader loader, IThemeService theme,
          IWidgetWindowPlatform platform, ILogger<ImageWidgetController> logger);
      public void Initialize();       // 없는 이미지 경로 정리(WPF와 같음) + 숨긴 창 생성 + ApplyToWindow
      internal Task? PendingLoad { get; }   // 테스트가 기다린다
      internal ImageWidgetWindow? Window { get; }
  }
  ```
- `WorkArea` 속성은 지운다. 사진 크기 맞춤은 창의 `Screens`에서 주 화면 작업 영역(DIP = 픽셀 / 배율)을 쓰고, 화면이 없으면 1920×1080. 테스트용으로 `internal Func<IReadOnlyList<ScreenArea>> ScreensOverride`를 둔다.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
// ImageWidgetWindow ([AvaloniaFact], TestImages의 GIF를 ImageLoader로 읽어 넣는다)
public void Animated_image_starts_with_the_first_delay();  // Show → IsAnimating, 타이머 간격 = Delays[0]
public void Next_frame_uses_its_own_delay();
public void Still_image_does_not_animate();
public void Pause_stops_and_resume_continues_the_same_frame();
public void Covered_window_stops_animation();              // IsCovered = () => true, 확인 주기(500 ms) 실행 후 IsAnimating false
public void Edit_mode_ignores_covering();
public void ShowImage_null_disposes_the_previous_frames(); // LoadedImage.Dispose 확인
public void Edit_mode_shows_the_overlay_with_the_accent();
public void Resize_drag_keeps_the_aspect_ratio();          // 오른쪽 아래 모서리에서 누르고 화면 좌표 +100,+10 이동 → 크기 비율 유지, 놓으면 MovedOrResized

// ImageWidgetController ([AvaloniaFact])
public void No_image_keeps_the_window_hidden();
public void SetImage_shows_the_window_after_loading();     // await PendingLoad
public void SetImage_fits_to_the_primary_work_area();      // ScreensOverride: 1280×720 @1.0 → 너비·높이 ≤ 60%
public void Image_change_during_load_keeps_the_latest();   // 큰 GIF → 바로 PNG로 바꿈 → 보이는 건 PNG, GIF 결과는 Dispose
public void Broken_stored_file_sets_the_error_and_hides(); // ImagePath를 쓰레기 파일로 → Error == Image.Error.LoadFailed 문구, 창 숨김
public void Saved_size_follows_the_image_aspect();         // 저장된 높이가 다르면 Width / AspectRatio로 고쳐 저장
public void Session_lock_pauses_the_animation();           // FakeWidgetPlatform.RaiseSessionLock(true) → IsAnimating false
public void Moved_or_resized_saves_dip_bounds();
public void First_show_centers_on_the_primary_work_area_and_saves_it();
public void Missing_image_file_is_cleared_on_initialize();
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: `ImageWidgetWindow`가 없다는 컴파일 오류

- [ ] **Step 3: 창 구현**

`src/MoniMS.App/Views/ImageWidgetWindow.xaml(.cs)`를 옮긴다. 다른 점만:
- 사진: `Border`(`ClipToBounds`, 모서리) 안의 `Image Stretch="Fill"`. 보간은 사진이면 `HighQuality`, 애니메이션이 창 크기로 맞춰지기 전에는 `LowQuality`, 맞춘 뒤에는 `None`.
- 프레임 타이머 `DispatcherPriority.Render`, 다시 맞추기 250 ms(크기·배율 변경 뒤), 가려짐 확인 500 ms. 다시 맞추기는 `ImageLoader.ScaleFrames`를 백그라운드에서, 버전 번호로 늦은 결과를 버린다.
- 이동: 편집 모드에서 가장자리가 아니면 `BeginMoveDrag(e)` 후 `MovedOrResized`.
- 크기 조절: Win32 메시지 대신 Avalonia 포인터 이벤트로 한다 (리눅스에서도 쓰도록). 화면 좌표는 `PointToScreen`, 창 사각형은 `Position`과 `Bounds × RenderScaling`. 누를 때 `WidgetResize.HitTest`(가장자리 10 DIP, 모서리 22 DIP를 픽셀로), 움직일 때 `WidgetResize.Rect`(최소 48 DIP)로 `Position`·`Width`·`Height`를 정하고, 놓거나 포인터 캡처를 잃으면 끝내고 `MovedOrResized`. 편집 모드에서 가장자리 위에 있으면 그 방향의 크기 조절 커서를 보인다.
- 편집 안내는 `{l:T Image.EditHint}`, 편집 배경 `#40000000`, 강조색으로 테두리·안내·모서리 삼각형.

- [ ] **Step 4: 컨트롤러 구현**

WPF `ImageWidgetController.ApplyToWindow`, `LoadAsync`, `OnSessionSwitch`를 옮긴다. 위치는 Task 5와 같은 변환(가장자리에 남길 크기 48 DIP), 첫 실행은 주 화면 작업 영역 가운데에 놓고 저장한다. 창 옵션은 `new WidgetWindowOptions(false)`. `IsCovered`에는 `host.IsOccluded`를 넣는다. 불러오기 실패 문구는 `Image.Error.LoadFailed`. `Dispose`에서 창과 이미지를 해제한다. `App.Start`가 부르는 `Initialize`를 채운다.

- [ ] **Step 5: 통과 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q`
Expected: 경고 0개, 전부 통과

- [ ] **Step 6: 커밋** — `Phase 3: show the picture and GIF widget window`

---

### Task 7: 실제 앱 비교와 세션 마무리

**Files:**
- Modify: `docs/LINUX_PORT_PLAN.md`, `docs/DEVELOPMENT.md`, `src/MoniMS.Core/Localization/Strings.ko.resx`(검토 결과)
- 스크립트·캡처는 scratchpad 폴더에 둔다.

- [ ] **Step 1: 준비**

실행 전 설명: 설치된 MoniMS를 끄고, `settings.json`을 백업한다. 시험용 사진(JPEG 회전 있음, PNG 투명, GIF 애니메이션, TIFF)은 scratchpad에 만든다.

- [ ] **Step 2: WPF와 나란히 비교 (Windows)**

WPF 개발 빌드와 새 앱을 차례로 `--background`로 실행해 같은 설정에서 캡처한다.
- 정보 위젯: Dark/Light/Glass, 불투명도 0.3(외곽선), 글꼴 바꾸기, 편집 모드, 한국어.
- 사진 위젯: 사진, 투명 PNG, GIF, TIFF, 모서리·불투명도, 편집 모드에서 이동·크기 조절.
- 차이를 표로 남긴다. 글자 픽셀 차이는 허용한다.

- [ ] **Step 3: 메모리·CPU 비교**

같은 조건(정보 위젯 + GIF 위젯, 설정 창 닫힘)에서 각 앱을 띄우고 1분 뒤 개인 메모리와 60초 평균 CPU를 잰다. 새 앱이 눈에 띄게 나쁘면 (예: 메모리 2배 이상, CPU 2배 이상) **멈추고 알린다** (설계의 중단 조건).

- [ ] **Step 4: 바탕화면 동작 확인**

- 클릭 통과: 위젯 위의 바탕화면 아이콘이 클릭된다. 편집 모드에서는 위젯을 끌 수 있다.
- 자석: 두 위젯을 가까이 끌면 붙는다.
- `Win+D`: 위젯이 남고 계속 갱신된다.
- 가려짐: 최대화한 창으로 덮으면 GIF가 멈추고(로그·CPU), 치우면 다시 돈다. 화면 잠금도 같다.
- explorer 재시작 (실행 전 설명, [주의]: 작업 표시줄이 잠깐 사라졌다 돌아온다): 위젯이 몇 초 안에 다시 붙고 창이 위젯마다 한 번만 다시 만들어진다(로그). 그 뒤 `Win+D`도 확인한다 (설계의 미검증 항목).
- 설정 호환: 새 앱에서 옮긴 위치를 WPF 앱이 같은 자리에 띄운다 (반대 방향도).

- [ ] **Step 5: 설정 창 크기 확인**

세션 1에서 넘긴 100%·125% 배율의 설정 창 바깥 크기는 배율을 바꿔야 확인할 수 있다. 시스템 설정을 바꾸는 일이므로 사용자에게 묻고, 하지 않으면 미검증으로 남긴다.

- [ ] **Step 6: WSL 확인**

실행 전 설명: `~/moniMS`에 커밋을 받고 WSLg 창을 띄운다.

```bash
git fetch -q origin && git merge --ff-only -q origin/linux-port
dotnet test tests/MoniMS.Core.Tests -v q
dotnet test tests/MoniMS.Platform.Linux.Tests -v q
dotnet test tests/MoniMS.Avalonia.Tests -v q
dotnet run --project src/MoniMS.Avalonia
```
Expected: 테스트 통과(Windows 전용 WIC 테스트 제외). 정보 위젯이 일반 창으로 뜨고 값이 갱신되며, 사진 탭에서 고른 GIF가 재생된다.

- [ ] **Step 7: 복구**

새 앱을 정상 종료(`Local\MoniMS.Exit`)하고 설치된 MoniMS를 `--background`로 다시 켠다. `settings.json`을 백업과 비교해 다른 점을 보고한다. 시험 중 바꾼 위치·이미지는 백업으로 되돌린다.

- [ ] **Step 8: 문서 갱신**

`LINUX_PORT_PLAN.md` Phase 3에 세션 2 완료, 비교 표, 메모리·CPU 수치, 위 "임시 상태" 표, 세션 1에서 넘긴 항목의 결과, 세션 3·4로 넘길 내용을 적는다. `DEVELOPMENT.md`에 이미지 불러오기(SkiaSharp, Windows TIFF는 WIC)와 위젯 창 구조(`WidgetWindowHost`)를 적는다. 한국어 위젯 문구는 사용자가 검토할 수 있게 목록으로 보고한다.

- [ ] **Step 9: 최종 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q; git status --short`
Expected: 경고 0개, 전부 통과. 남은 변경은 `.gitignore`, `CLAUDE.md`, `.claude/`뿐. WPF 앱도 빌드됨.

- [ ] **Step 10: 커밋** — `Phase 3: finish session 2 and record the comparison`
