# Phase 3 세션 1 구현 계획: 앱 뼈대, 언어, 설정 창

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** WPF 앱을 그대로 둔 채, Avalonia 12 새 앱에서 설정 창 전체가 영어·한국어로 동작하게 만든다.

**Architecture:** `src/MoniMS.Avalonia`를 새로 만들고 Core와 OS별 Platform 프로젝트를 참조한다. 위젯 창은 세션 2·3에서 만들므로, 이번에는 위젯 컨트롤러를 **창 없이 상태만 다루는 클래스**로 만들고 다음 세션에서 같은 클래스에 창을 붙인다. 언어는 Core의 `Localizer`가 맡는다.

**Tech Stack:** .NET 10, Avalonia 12.1.5, CommunityToolkit.Mvvm 8.4.2, Velopack 1.2.161, `.resx`, xUnit, Avalonia.Headless.XUnit 12.1.5

**Spec:** `docs/superpowers/specs/2026-11-05-phase3-avalonia-design.md`

## Global Constraints

- 코드 주석은 한국어. UI 문구는 리소스(`Strings.resx` 영어, `Strings.ko.resx` 한국어).
- WPF 앱(`src/MoniMS.App`)은 고치지 않는다. 세션 끝까지 빌드되고 실행되어야 한다. 예외: Core 생성자·인터페이스 변경에 꼭 필요한 부분.
- `Platform.Windows`와 `Core`는 Avalonia를 참조하지 않는다.
- 패키지 버전은 고정한다. Avalonia 계열은 모두 `12.1.5`.
- 런타임에 쓰는 새 패키지는 `THIRD-PARTY-NOTICES.md`에 적는다. 테스트 전용 패키지는 배포되지 않으므로 적지 않는다.
- 렌더링: Windows `Win32RenderingMode.Software` + `Win32CompositionMode.RedirectionSurface`, 리눅스 소프트웨어 모드.
- 색 값은 `Themes/Light.xaml`, `Dark.xaml`을 그대로 쓴다. 창 크기 820×600, 크기 조절 불가(최소화만 가능), 글꼴 크기 13.
- 커밋은 태스크마다. 파일을 지정해 스테이징하고 `.gitignore`, `CLAUDE.md`, `.claude/`는 넣지 않는다. 커밋 직전에 한국어 설명과 등급을 적는다. 푸시하지 않는다.
- 저장소 밖을 바꾸는 명령과 설치된 MoniMS를 끄는 실행은 직전에 한국어로 설명한다.
- `CHANGELOG.md`는 이번 세션에 고치지 않는다. 사용자가 받는 앱은 아직 WPF다.

## 세션 1의 임시 상태 (뒤 세션에서 해결)

| 항목 | 이번 세션 | 해결 |
|---|---|---|
| 위젯 창 | 없음. 컨트롤러는 설정 저장과 변경 이벤트만 처리 | 세션 2·3 |
| 트레이 | 없음. 설정 창을 닫으면 앱이 끝남. `--background`도 창 없이 실행하지 않고 그대로 설정 창을 띄움 | 세션 4 |
| 프리셋 미리보기 | 이름, 저장 항목, 안내 문구만 표시 | 세션 4 |
| 프리셋 적용 알림 | 로그에만 남김 | 세션 4 |
| 사진 탭 썸네일 | `Bitmap.DecodeToWidth`. EXIF 회전 없음 | 세션 2 |
| 파일 탭 폴더 아이콘 | 표시 안 함 | 세션 3 |
| `MoniMS.Diagnose` | 그대로 둠 | 세션 4 |

## Review Focus

테스트가 없으면 사용자를 가장 먼저 곤란하게 할 경우들이다. 각 줄의 테스트는 담당 태스크에 들어 있다.

1. **`settings.json`의 모르는 언어 값** (`"language": "Klingon"`, 숫자, null): 다른 설정이 초기화되면 안 되고 언어만 System으로 본다. (Task 1)
2. **언어를 바꿀 때 입력 중인 내용:** 프리셋 이름 입력란, 선택한 프리셋, 현재 탭이 유지되어야 한다. (Task 6, 7)
3. **시스템 언어가 비어 있는 리눅스** (`LANG=C`, 지금 WSL): 오류 없이 영어. (Task 1)
4. **번역 실수** (빠진 키, `{0}` 누락, 프리셋 이름에 `{0}`이 든 경우): 예외 없이 표시되어야 한다. (Task 1, 6)
5. **리눅스에서 안 되는 항목:** 프리셋 저장에서 숨겨진 항목이 저장 내용에 들어가면 안 된다. 예전에 체크된 값이 남아 있어도 마찬가지다. (Task 6)

---

### Task 1: 계획 문서 갱신과 Core 언어 기능

**Files:**
- Modify: `docs/LINUX_PORT_PLAN.md`
- Create: `src/MoniMS.Core/Localization/Localizer.cs`, `AppLanguage.cs`, `Strings.resx`, `Strings.ko.resx`
- Modify: `src/MoniMS.Core/MoniMS.Core.csproj`, `Settings/AppSettings.cs`, `SystemInfo/Format.cs`, `Presets/PresetService.cs`, `Files/FolderReader.cs`
- Test: `tests/MoniMS.Core.Tests/LocalizerTests.cs`, `SettingsStoreLanguageTests`(같은 파일)

**Interfaces:**
- Produces:
  ```csharp
  public enum AppLanguage { System, English, Korean }

  public sealed class Localizer : INotifyPropertyChanged
  {
      public static Localizer Instance { get; }      // 앱 전체가 쓰는 것. 기본은 영어
      public Localizer();                            // 테스트용
      public AppLanguage Language { get; }
      public CultureInfo Culture { get; }            // en 또는 ko
      public string this[string key] { get; }        // 없는 키는 영어, 그것도 없으면 키 자체
      public string Format(string key, params object?[] args);
      public void Apply(AppLanguage language, CultureInfo? systemCulture = null);
      public event EventHandler? LanguageChanged;    // PropertyChanged("Item[]")도 함께
      public static AppLanguage Parse(string? value); // 모르면 System
  }
  ```
- `AppSettings.Language`: `string`, 기본값 `"System"`. 열거형이 아니라 문자열이라서 모르는 값 때문에 설정 파일 전체가 `JsonException`으로 초기화되는 일이 없다.

- [ ] **Step 1: `LINUX_PORT_PLAN.md` 고치기**

Phase 3 절의 "Avalonia 11"을 12.1.5로 바꾸고, 원칙의 "동시에 유지하지 않는다"에 이번 단계 공존 예외를 적고, 세션 4개 표와 설계 문서 링크를 넣는다. Platform.Windows 줄은 "창 핸들을 받는 인터페이스로"로 바꾼다. 체크박스는 건드리지 않는다.

- [ ] **Step 2: 실패하는 테스트 작성**

```csharp
[Theory]
[InlineData("ko-KR", "ko")] [InlineData("ko", "ko")] [InlineData("en-US", "en")]
[InlineData("ja-JP", "en")] [InlineData("", "en")] // "" = LANG=C
public void System_language_is_korean_only_for_ko(string system, string expected)
{
    var l = new Localizer();
    l.Apply(AppLanguage.System, CultureInfo.GetCultureInfo(system));
    Assert.Equal(expected, l.Culture.TwoLetterISOLanguageName is "ko" ? "ko" : "en");
}

[Fact] public void Default_is_english_even_on_a_korean_system();     // new Localizer()["Common.Yes"] == "Yes"
[Fact] public void Missing_key_returns_the_key();                    // l["No.Such.Key"] == "No.Such.Key"
[Fact] public void Apply_raises_LanguageChanged_and_indexer_change(); // PropertyName == "Item[]"
[Fact] public void Format_does_not_parse_braces_in_arguments();      // Format("Preset.MissingFolders", "a{0}b") 에 "a{0}b" 포함
[Theory] [InlineData("Klingon")] [InlineData(null)] [InlineData("")]
public void Unknown_language_parses_as_system(string? v);
[Fact] public void Both_languages_have_the_same_keys();              // ResourceManager.GetResourceSet 비교, 값이 비어 있지 않음
[Fact] public void Placeholders_match_between_languages();           // 정규식 \{\d+\} 집합 비교
[Fact] public void Settings_with_an_unknown_language_keep_other_values();
    // {"language":"Klingon","uiTheme":"Dark"} 저장 후 SettingsStore로 읽어 UiTheme == Dark, .broken 파일 없음
[Fact] public void Settings_with_a_non_string_language_keep_other_values();
    // {"language":5,...} 도 초기화되면 안 된다
[Fact] public void Uptime_is_translated();                           // 한국어: "1일, 2시간, 3분" (Localizer.Instance를 쓰므로 비병렬 컬렉션)
[Fact] public void Temperature_line_is_translated();                 // 한국어: "온도 58°C"
```

- [ ] **Step 3: 실패 확인**

Run: `dotnet build tests/MoniMS.Core.Tests -v q`
Expected: `Localizer`가 없다는 컴파일 오류

- [ ] **Step 4: 구현**

- `Strings.resx`는 `EmbeddedResource`로 넣고 `ResourceManager`를 `Culture`를 지정해 읽는다 (`CurrentUICulture`에 기대지 않는다). 키는 `영역.이름` 형식이다.
- `language`가 숫자일 때도 초기화되지 않도록 `AppSettings.Language`에 문자열이 아니면 null로 읽는 작은 `JsonConverter<string?>`를 단다.
- 이번 태스크에 옮기는 Core 문구: `Format.Uptime`, `Format.TemperatureLine`, `PresetService`의 `warnings.Add`와 항목 이름, `FolderReader.ValidateName`의 오류, 새 폴더 이름. 영어 값은 지금 문자열과 똑같이 둔다. 한국어 Uptime 단위는 단수·복수 구분 없이 `일`, `시간`, `분`이다.
- 공통 키 `Common.Yes`(`Yes`/`예`), `Common.No`(`No`/`아니요`)를 함께 넣는다. `PresetService`의 폴더 누락 경고 키는 `Preset.MissingFolders`이고 인자는 `{0}` 폴더 수다.
- `DiagnosticReport`와 로그는 옮기지 않는다.

- [ ] **Step 5: 통과 확인**

Run: `dotnet test MoniMS.sln -v q`
Expected: 기존 테스트를 포함해 전부 통과. 기존 영어 문자열 테스트가 고치지 않고 통과해야 한다.

- [ ] **Step 6: 커밋** — `Phase 3: add the localizer and move Core text to resources`

---

### Task 2: 창 인터페이스와 OS별 구현

**Files:**
- Create: `src/MoniMS.Core/Desktop/IWidgetWindowPlatform.cs`
- Modify: `src/MoniMS.Core/IPlatformCapabilities.cs`
- Create: `src/MoniMS.Platform.Windows/Desktop/WindowsWidgetWindowPlatform.cs`
- Modify: `src/MoniMS.Platform.Windows/WindowsPlatformCapabilities.cs`, `WindowsPlatformServices.cs`
- Create: `src/MoniMS.Platform.Linux/LinuxPlatformCapabilities.cs`, `NullServices.cs`
- Modify: `src/MoniMS.Platform.Linux/LinuxPlatformServices.cs`
- Test: `tests/MoniMS.Platform.Windows.Tests/WidgetWindowPlatformTests.cs`, 기존 `WindowsPlatformServicesTests.cs`, `tests/MoniMS.Platform.Linux.Tests/LinuxPlatformServicesTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record WidgetWindowOptions(bool Activatable);

  public interface IWidgetWindowPlatform
  {
      void Apply(nint handle, WidgetWindowOptions options);   // Show할 때마다 부른다
      void SetClickThrough(nint handle, bool enabled);
      nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam); // null = 기본 처리 계속
      bool IsOccluded(nint handle);
      void Forget(nint handle);                               // 창이 닫힐 때
      event EventHandler? DesktopRestarted;
  }

  public interface IPlatformCapabilities
  {
      bool SupportsDesktopIcons { get; }
      bool SupportsPerAppVolume { get; }
      bool SupportsWallpaper { get; }          // 새로 추가
      bool SupportsThemeColors { get; }        // 새로 추가
      bool SupportsMediaSessions { get; }      // 새로 추가
      bool SupportsStartupRegistration { get; } // 새로 추가
  }
  ```
- `AddLinuxPlatform`은 이제 `IPlatformCapabilities`, `IWallpaperService`, `IThemeService`, `IDesktopIconService`, `IMediaSessionSource`, `IAudioVolumeControl`, `IStartupRegistration`, `IWidgetWindowPlatform`, `IFileNameComparer`(`NaturalNameComparer`)도 등록한다.

- [ ] **Step 1: 실패하는 테스트 작성**

Windows 테스트는 `CreateWindowExW("STATIC", ...)`로 만든 숨은 임시 창을 쓴다.

```csharp
[Fact] public void Apply_sets_tool_window_layered_and_noactivate();    // ex 비트, WS_EX_APPWINDOW 없음
[Fact] public void Activatable_window_has_no_noactivate();
[Fact] public void SetClickThrough_toggles_transparent_and_keeps_layered();
[Fact] public void Apply_again_restores_lost_styles();                 // 스타일을 지운 뒤 Apply → 복구 (시험에서 찾은 숨김→보임 문제)
[Fact] public void Apply_again_keeps_the_click_through_state();
[Fact] public void Style_change_message_keeps_the_wanted_style();      // WM_STYLECHANGING의 styleNew가 강제됨
[Fact] public void Position_change_message_forces_bottom();            // SWP_NOZORDER 없으면 hwndInsertAfter == 1
[Fact] public void Position_change_without_zorder_is_left_alone();
[Fact] public void TaskbarCreated_raises_DesktopRestarted();
[Fact] public void Other_messages_return_null();
[Fact] public void Forget_clears_the_state();                          // Forget 뒤 Apply는 클릭 통과 꺼짐

// Linux
[Theory] 위 서비스 전부 GetRequiredService로 null 아님
[Fact] public void Linux_capabilities_are_all_off_for_now();
[Fact] public void Null_services_do_not_throw();  // 테마 GetAccentColor == #60A5FA, 시작 프로그램 IsEnabled false, 세션 빈 목록, IsAvailable false
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build MoniMS.sln -v q`
Expected: `IWidgetWindowPlatform`이 없다는 컴파일 오류

- [ ] **Step 3: 구현**

- Win32 동작은 `src/MoniMS.App/Interop/DesktopPinning.cs`와 `Occlusion.cs`를 그대로 옮겨 쓰되 `Window` 대신 핸들을 받는다. WPF 쪽 파일은 지우지 않는다.
- Progman은 `DesktopWindowFinder.Progman`을 쓴다.
- 자석 정렬(`WM_MOVING`)은 세션 2에서 더한다.
- 리눅스 빈 구현: `Capture`류는 비어 있는 값, `Apply`류는 아무것도 하지 않고, `GetAccentColor`는 `#60A5FA`, 음량 `Get*`은 null, `Set*`은 false다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet test MoniMS.sln -v q`
Expected: 전부 통과. `Windows_supports_every_capability`에 새 항목 4개를 더해 통과.

- [ ] **Step 5: 커밋** — `Phase 3: add the widget window interface and Linux placeholders`

---

### Task 3: 앱 뼈대

**Files:**
- Create: `src/MoniMS.Avalonia/MoniMS.Avalonia.csproj`, `Program.cs`, `App.axaml`, `App.axaml.cs`, `AppServices.cs`, `app.manifest`, `Logging/FileLogger.cs`, `Services/SingleInstance.cs`, `Localization/T.cs`, `Themes/Tokens.axaml`, `Services/WindowService.cs`, `Views/ManagerWindow.axaml(.cs)`
- Create: `tests/MoniMS.Avalonia.Tests/MoniMS.Avalonia.Tests.csproj`, `TestApp.cs`, `LocalizationBindingTests.cs`, `SingleInstanceTests.cs`
- Modify: `MoniMS.sln`, `THIRD-PARTY-NOTICES.md`

**Interfaces:**
- Consumes: `Localizer` (Task 1), `IWidgetWindowPlatform`, `AddLinuxPlatform` (Task 2)
- Produces:
  ```csharp
  // XAML: Text="{l:T Presets.Title}". 언어가 바뀌면 다시 그려진다
  public sealed class T(string key) : MarkupExtension;

  public interface ISingleInstance : IDisposable
  {
      bool TryAcquire();                   // false면 이미 실행 중
      event EventHandler? ActivateRequested;
      event EventHandler? ExitRequested;
  }
  internal sealed class LockFileInstance(string path) : ISingleInstance;  // 리눅스
  internal sealed class NamedEventInstance : ISingleInstance;             // Windows, #if WINDOWS

  public static IServiceCollection AddMoniMSApp(this IServiceCollection services);
  ```

- [ ] **Step 1: 프로젝트 파일 작성**

- `TargetFramework`: `IsOSPlatform('Windows')`이면 `net10.0-windows`, 아니면 `net10.0`. Platform 프로젝트 참조도 같은 조건으로 나눈다. `AssemblyName`은 `MoniMS.Avalonia`, `RootNamespace`는 `MoniMS.Avalonia`, `OutputType`은 `WinExe`.
- 글꼴과 아이콘은 복사하지 않고 `..\MoniMS.App\Assets`를 `AvaloniaResource`의 `Link`로 쓴다. 교체 때 함께 옮긴다.
- 패키지: `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `CommunityToolkit.Mvvm` 8.4.2, `Microsoft.Extensions.DependencyInjection`·`Logging` 10.0.12, `Velopack` 1.2.161. 새 앱의 테스트 프로젝트는 `Avalonia.Headless.XUnit` 12.1.5가 요구하는 `xunit.v3` 계열과 `xunit.runner.visualstudio`를 쓰고, `xunit.v3`의 요구대로 `OutputType`을 `Exe`로 둔다 (이 프로젝트만). 빌드 대상은 앱과 같은 조건으로 나눈다.
- `THIRD-PARTY-NOTICES.md`에 Avalonia(SkiaSharp, HarfBuzzSharp, ANGLE 포함, MIT)를 추가한다. 각 라이선스는 패키지 정보로 확인해 적는다.
- `dotnet sln add`로 두 프로젝트를 `src`, `tests` 폴더에 넣는다.

- [ ] **Step 2: 실패하는 테스트 작성**

```csharp
[AvaloniaFact] public void T_shows_the_current_language();
    // TextBlock에 T("Common.Yes")를 적용해 "Yes" 확인
[AvaloniaFact] public void T_updates_when_the_language_changes();
    // Localizer.Instance.Apply(Korean) 후 "예", 테스트 끝에 English로 되돌림
[Fact] public void Lock_file_allows_only_one_instance();
[Fact] public void Lock_file_can_be_taken_again_after_dispose();
[Fact] public void Lock_file_survives_a_stale_file_from_a_crash();  // 파일만 남아 있으면 잠글 수 있음
```

- [ ] **Step 3: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: `T`가 없다는 컴파일 오류

- [ ] **Step 4: 구현**

- `T.ProvideValue`는 `Localizer.Instance`를 소스로 하는 `[key]` 인덱서 바인딩을 돌려준다. 키에 점이 있어 경로 해석이 안 되면 `Localizer`에 값 변환 없이 키를 받는 다중 바인딩으로 바꾼다. 테스트가 통과하는 쪽을 쓴다.
- `Program.Main`: 맨 먼저 `VelopackApp.Build()`와 제거 콜백(`IStartupRegistration.Set(false, "")`, WPF `Program.cs`와 같음). `#if WINDOWS`로 나눈다. 그다음 Avalonia를 시작한다. 렌더링은 Global Constraints대로다.
- `App`: 단일 실행 → 설정 로드 → `Localizer.Instance.Apply(Localizer.Parse(settings.Language))` → 테마(`RequestedThemeVariant`) → `WindowService.ShowManager()`. `ShutdownMode`는 `OnLastWindowClose`.
- `NamedEventInstance`: 이름은 WPF와 같다(`Local\MoniMS.SingleInstance`, `.Activate`, `.Exit`). `App.xaml.cs`의 `TakeOverOlderInstance`를 그대로 옮긴다.
- `Tokens.axaml`: `Light.xaml`, `Dark.xaml`의 키와 색을 `ThemeDictionaries`로 옮긴다.
- 한글 글꼴: 앱 기본 글꼴에 `avares://...#JetBrains Mono`를 쓰고, `FontManagerOptions.FontFallbacks`에 Windows는 `Malgun Gothic`을 넣는다. 리눅스는 시스템 글꼴에 맡긴다.
- `ManagerWindow`는 이번 태스크에서 제목과 빈 내용만 있다. `AddMoniMSApp`은 `#if WINDOWS`로 `AddWindowsPlatform`, 아니면 `AddLinuxPlatform`을 부른다.

- [ ] **Step 5: 통과 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q`
Expected: 경고 0개, 전부 통과

- [ ] **Step 6: 커밋** — `Phase 3: add the Avalonia app skeleton`

- [ ] **Step 7: WSL에서 빌드 확인**

Run (WSL, `~/moniMS`, 커밋을 받은 뒤): `dotnet build src/MoniMS.Avalonia -v q; dotnet test tests/MoniMS.Avalonia.Tests -v q`
Expected: 통과. 이름 있는 이벤트를 쓰는 코드가 리눅스에서 컴파일되지 않거나 실행되지 않는지 여기서 드러난다. 실패하면 고쳐서 커밋을 하나 더 만든다.

---

### Task 4: 공통 스타일

**Files:**
- Create: `src/MoniMS.Avalonia/Themes/Styles.axaml`
- Modify: `src/MoniMS.Avalonia/App.axaml`
- Test: `tests/MoniMS.Avalonia.Tests/ThemeTests.cs`

**Interfaces:**
- Produces: 스타일 클래스 `title`, `section-title`, `hint`, `card`, `primary`, `danger`, `toggle-switch`, `clean`. 사용 예: `<Border Classes="card">`, `<Button Classes="primary">`.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[AvaloniaTheory] [InlineData("Light")] [InlineData("Dark")]
public void Every_color_token_exists_in_both_themes(string variant);
    // AccentBrush, AccentHoverBrush, OnAccentBrush, SurfaceBrush, CardBrush, InputBrush, StrokeBrush,
    // StrongStrokeBrush, TextBrush, SubtleTextBrush, HoverBrush, SelectedBrush, DangerBrush, SwitchOffBrush
[AvaloniaFact] public void Light_accent_matches_the_wpf_value();   // #2563EB
[AvaloniaFact] public void Primary_button_uses_the_accent_brush();
[AvaloniaFact] public void Card_has_padding_16_and_radius_8();
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet test tests/MoniMS.Avalonia.Tests --filter ThemeTests -v q`
Expected: `card` 스타일이 없어 실패

- [ ] **Step 3: 구현**

`src/MoniMS.App/Themes/Styles.xaml`을 Avalonia 스타일로 옮긴다. 대상은 Button, TextBox, CheckBox, ToggleButton(스위치, 0.15초 이동), ComboBox, TabItem, ListBox, ScrollBar(8 px 둥근 막대, 화살표 없음)다. 크기, 여백, 모서리, 색 토큰, 비활성 불투명도 0.45는 WPF 값 그대로 둔다. Avalonia에 없는 트리거는 의사 클래스(`:pointerover`, `:checked`, `:disabled`, `:selected`)로 바꾼다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`
Expected: 전부 통과

- [ ] **Step 5: 커밋** — `Phase 3: port the shared styles and color tokens`

---

### Task 5: 상태 컨트롤러와 서비스

**Files:**
- Create: `src/MoniMS.Avalonia/Services/InfoWidgetController.cs`, `ImageWidgetController.cs`, `FileWidgetController.cs`, `MediaWidgetController.cs`, `PresetApplier.cs`, `UpdateService.cs`, `IDialogService.cs`, `DialogService.cs`
- Create: `src/MoniMS.Avalonia/Views/ConfirmDialog.axaml(.cs)`, `InputDialog.axaml(.cs)`
- Modify: `src/MoniMS.Avalonia/AppServices.cs`
- Test: `tests/MoniMS.Avalonia.Tests/WidgetControllerTests.cs`, `PresetApplierTests.cs`

**Interfaces:**
- Consumes: `ISettingsStore`, `PresetService`, `ImageStore`, `IWidgetLayoutHost`, `IImageWidgetHost`, `IFileWidgetHost`, `IMediaWidgetHost`
- Produces:
  ```csharp
  // 네 컨트롤러 공통 (Layout 형식만 다름). 공개 멤버 이름은 WPF 컨트롤러와 같다.
  public event EventHandler? LayoutChanged;
  public TLayout Layout { get; }
  public bool IsEditMode { get; }
  public void Update(Action<TLayout> change);
  public void SetEditMode(bool enabled);
  public TLayout GetCurrentLayout();
  public void ApplyLayout(TLayout layout);
  // 사진: SetImage(string), RemoveImage(), SetWidth(double), string? Error
  // 파일: AddFolders(IEnumerable<string>), RemoveFolder(string), ContainsFolder(string)

  public sealed class PresetApplier
  {
      public Task<bool> ApplyAsync(Preset preset); // 이미 적용 중이면 false, 적용하면 LastAppliedPresetId 저장
  }

  public interface IDialogService
  {
      Task<bool> ConfirmAsync(string message, bool warning = false);
      Task<string?> AskTextAsync(string title, string label, string initial);
      Task<string?> PickImageAsync();
      Task<IReadOnlyList<string>> PickFoldersAsync();
  }
  ```

- [ ] **Step 1: 실패하는 테스트 작성**

임시 폴더의 `SettingsStore`를 쓴다.

```csharp
[Fact] public void Update_saves_and_raises_LayoutChanged();              // 네 컨트롤러 각각
[Fact] public void ApplyLayout_upgrades_legacy_widget_size();
[Fact] public void GetCurrentLayout_returns_a_copy();
[Fact] public void SetEditMode_raises_LayoutChanged_without_saving();
[Fact] public void SetImage_copies_into_the_store_and_RemoveImage_clears();
[Fact] public void SetWidth_keeps_the_aspect_ratio();                    // WPF ImageWidgetController.SetWidth와 같은 계산
[Fact] public void AddFolders_skips_duplicates();
[Fact] public void RemoveFolder_ignores_case_like_the_wpf_app();
[Fact] public async Task Second_apply_while_applying_returns_false();
[Fact] public async Task Apply_records_the_last_applied_preset();
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: 컨트롤러가 없다는 컴파일 오류

- [ ] **Step 3: 구현**

- 각 컨트롤러의 저장 로직은 `src/MoniMS.App/Services`의 같은 이름 클래스에서 창 코드만 빼고 옮긴다. 정보 위젯은 WPF의 `WidgetController`에 해당한다. `ApplyToWindow`는 세션 2·3에서 채울 빈 `private` 메서드로 남긴다.
- `ImageWidgetController.SetWidth`에는 사진 비율 계산이 있으니 그대로 옮긴다.
- `PresetApplier`의 알림은 `ILogger`로만 남긴다 (세션 4에서 트레이로).
- `DialogService`는 `StorageProvider`와 `ConfirmDialog`, `InputDialog`를 쓴다. 파일 필터는 `ImageStore.SupportedExtensions`다. 제목과 문구는 모두 리소스다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`
Expected: 전부 통과

- [ ] **Step 5: 커밋** — `Phase 3: add state-only widget controllers and app services`

---

### Task 6: ViewModel

**Files:**
- Create: `src/MoniMS.Avalonia/ViewModels/ManagerViewModel.cs`, `ImageWidgetViewModel.cs`, `FileWidgetSettingsViewModel.cs`, `MediaWidgetSettingsViewModel.cs`, `ColorPickerViewModel.cs`
- Test: `tests/MoniMS.Avalonia.Tests/ManagerViewModelTests.cs`, `ColorPickerViewModelTests.cs`, `SettingsTabViewModelTests.cs`

**Interfaces:**
- Consumes: Task 5의 컨트롤러·`PresetApplier`·`IDialogService`, `IPlatformCapabilities`, `Localizer`
- Produces: `ManagerViewModel`의 공개 멤버는 WPF와 같고, 아래가 다르거나 새로 생긴다.
  ```csharp
  public IReadOnlyList<LanguageOption> Languages { get; }  // System, English, 한국어. 표시 이름은 항상 그 언어로
  public LanguageOption SelectedLanguage { get; set; }     // 바꾸면 Localizer.Apply + settings.Save
  public bool ShowWallpaperOption { get; }   // capabilities.SupportsWallpaper
  public bool ShowThemeOption { get; }       // SupportsThemeColors
  public bool ShowIconsOption { get; }       // SupportsDesktopIcons
  public bool ShowStartupOption { get; }     // SupportsStartupRegistration
  public bool ShowMediaOption { get; }       // SupportsMediaSessions
  public bool HasPreview => SelectedPreset is not null;    // Preview 대신
  public sealed record LanguageOption(AppLanguage Value, string DisplayName);
  ```
  명령은 `async` 대화상자를 쓰므로 `OverwriteAsync`, `RenameAsync`, `DeleteAsync`, `ChooseImageAsync`, `AddFolderAsync`가 된다.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[Fact] public void Changing_language_applies_and_saves();         // SelectedLanguage=Korean → Localizer 한국어, settings.Language=="Korean"
[Fact] public void Changing_language_keeps_typed_name_and_selection();
[Fact] public void Parts_text_and_section_names_follow_the_language();
[Fact] public void Unsupported_parts_are_never_saved();
    // 모든 Supports*=false, IncludeWallpaper=true 그대로 SaveNew → Capture에 Wallpaper·Theme·Icons 없음
[Fact] public void Save_with_nothing_selected_shows_the_message();
[Fact] public void Preset_name_with_braces_is_shown_as_typed();   // "a{0}b" 저장 후 Status에 그대로
[Fact] public async Task Declined_confirm_does_not_delete();
[Fact] public async Task Empty_rename_keeps_the_name();
[Fact] public void Moving_a_section_saves_the_new_order();
[Fact] public void Hidden_sections_are_kept_in_the_list_but_not_saved_as_enabled();
[Fact] public void Dark_switch_saves_the_theme();
[Fact] public void Layout_changed_elsewhere_updates_checkboxes_without_saving_again();
[Fact] public void Detach_unsubscribes_everything();              // 언어 변경 이벤트 포함
// 색 고르기: WPF 동작 그대로
[Fact] public void Choosing_a_swatch_closes_and_reports_the_hex();
[Fact] public void Turning_off_accent_starts_from_the_accent_color();
[Fact] public void Color_not_in_the_palette_shows_custom();
// 음악 탭
[Fact] public void Players_text_is_translated_and_lists_sessions();
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`
Expected: `ManagerViewModel`이 없다는 컴파일 오류

- [ ] **Step 3: 구현**

- WPF의 같은 파일을 옮기면서 `Brush`는 Avalonia의 `IBrush`로, `MessageBox`와 대화상자는 `IDialogService`로, `Application.Current.Dispatcher`는 `Dispatcher.UIThread`로, 글꼴 목록은 `FontManager.Current.SystemFonts`로 바꾼다.
- 코드 안 문구는 모두 `Localizer.Instance`로 읽는다. 값이 고정되는 속성(`SectionToggleViewModel.DisplayName`, `VolumeTargets`, `PartsText`, `Status` 등)은 `LanguageChanged`에서 다시 계산한다. `Status`처럼 이미 표시된 메시지는 비우지 않고 다음 동작까지 이전 언어로 둔다.
- `SelectedParts`는 지원 안 되는 항목을 뺀 값을 쓴다.
- `OpenDataFolder`는 `#if WINDOWS` `explorer.exe`, 아니면 `xdg-open`이다.
- `MaxWidth`는 `Screens`에서 구하지 않고 생성자 인자로 받아 테스트할 수 있게 한다. 앱에서는 가상 화면 너비를 넘긴다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`
Expected: 전부 통과

- [ ] **Step 5: 커밋** — `Phase 3: port the settings view models with language switching`

---

### Task 7: 설정 창 화면

**Files:**
- Modify: `src/MoniMS.Avalonia/Views/ManagerWindow.axaml(.cs)`
- Create: `src/MoniMS.Avalonia/Views/ColorPickerView.axaml(.cs)`
- Test: `tests/MoniMS.Avalonia.Tests/ManagerWindowTests.cs`, `NoLiteralTextTests.cs`

**Interfaces:**
- Consumes: Task 6의 `ManagerViewModel`과 탭 ViewModel, Task 4의 스타일 클래스, Task 3의 `{l:T 키}`

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[AvaloniaFact] public void Window_opens_with_six_tabs_in_order();
    // Presets, Info widget, Image widget, File widget, Media widget, General
[AvaloniaFact] public void Switching_language_updates_open_tabs_and_keeps_the_selected_tab();
    // General 선택 → 한국어 → 선택 유지, 탭 머리글이 한국어
[AvaloniaFact] public void Typed_preset_name_survives_a_language_change();
[AvaloniaFact] public void Unsupported_options_are_hidden();     // 모든 Supports*=false면 아이콘·배경화면·시작 프로그램 항목이 안 보임
[AvaloniaFact] public void Selecting_a_preset_shows_summary_instead_of_save_form();
[AvaloniaFact] public void Double_click_on_a_preset_applies_it();
[Fact] public void Views_have_no_literal_ui_text();
    // Views/*.axaml에서 Text, Content, Header, Title, ToolTip.Tip, Watermark에 글자로 시작하는 값이 있으면 실패.
    // 허용 목록: "MoniMS", "▲", "▼"
```

- [ ] **Step 2: 실패 확인**

Run: `dotnet test tests/MoniMS.Avalonia.Tests --filter "ManagerWindowTests|NoLiteralTextTests" -v q`
Expected: 탭이 없어 실패

- [ ] **Step 3: 구현**

`src/MoniMS.App/Views/ManagerWindow.xaml`의 배치를 탭별로 그대로 옮긴다. 다른 점은 아래뿐이다.
- 문구는 모두 `{l:T 키}`다. 영어 값은 WPF 문구와 똑같이 `Strings.resx`에 넣고, 한국어 값은 `Strings.ko.resx`에 함께 넣는다.
- 프리셋 탭 오른쪽 패널은 `HasPreview`일 때 이름, 저장 항목(`PartsText`), 지금과 같은 안내 문구만 보여 준다.
- General 탭 맨 위에 Language `ComboBox`를 추가한다 (`Languages`, `SelectedLanguage`).
- `Start with Windows`는 `ShowStartupOption`일 때만 보인다.
- 사진 탭 썸네일은 ViewModel에서 `Bitmap.DecodeToWidth(stream, 480)`으로 읽고, 실패하면 null이다.
- 파일 탭 폴더 항목에는 아이콘 없이 이름과 경로만 표시한다.
- 안내 문구의 "Windows"가 리눅스에 맞지 않는 부분은 그대로 두고 Phase 5·6에서 고친다.

- [ ] **Step 4: 통과 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q`
Expected: 경고 0개, 전부 통과

- [ ] **Step 5: 커밋** — `Phase 3: port the settings window`

---

### Task 8: 번역 검토와 세션 마무리

**Files:**
- Modify: `src/MoniMS.Core/Localization/Strings.ko.resx`, `docs/LINUX_PORT_PLAN.md`, `docs/DEVELOPMENT.md`
- 스크립트는 저장소 밖 임시 폴더에 둔다.

- [ ] **Step 1: Windows에서 나란히 비교**

실행 전 설명: 설치된 MoniMS가 꺼지고 위젯이 사라진다. 확인이 끝나면 다시 실행한다. `settings.json`을 먼저 백업한다.

1. WPF 빌드와 새 앱을 차례로 실행해 탭 6개를 각각 캡처한다.
2. 배치, 색, 글꼴, 크기를 비교해 차이를 표로 남긴다.
3. 라이트·다크 전환, 영어·한국어 전환을 각각 확인한다.

Expected: 스위치 전환이 눈에 띄게 끊기지 않는다. 눈에 띄게 느리면 멈추고 사용자에게 알린다 (설계의 중단 조건).

- [ ] **Step 2: 한국어 화면 검토**

문구가 잘리거나 넘치는 곳을 고친다. 고칠 때 WPF 값인 영어 배치를 바꾸지 않는다. 번역은 사용자가 검토할 수 있게 목록으로 보고한다.

- [ ] **Step 3: 동작 확인**

- 설치된 앱이 켜진 상태에서 새 앱 실행 → 설치된 앱이 정상 종료된다.
- 새 앱이 켜진 상태에서 WPF 개발 빌드를 다시 실행 → 예전 빌드 규칙대로 동작한다.
- 새 앱을 한 번 더 실행 → 기존 설정 창이 앞으로 온다.
- 설정을 바꾼 뒤 WPF 앱을 실행 → 같은 값을 읽는다. `language`도 Core 모델을 쓰므로 유지된다.
- 프리셋 저장, 이름 변경, 삭제, 적용: 임시 프리셋으로 시험한 뒤 지운다.

- [ ] **Step 4: WSL에서 창 확인**

실행 전 설명: `~/moniMS`에 커밋을 받고 WSLg 창을 띄운다.

Run (WSL):
```bash
git fetch -q origin && git merge --ff-only -q origin/linux-port
dotnet test tests/MoniMS.Core.Tests -v q
dotnet test tests/MoniMS.Platform.Linux.Tests -v q
dotnet test tests/MoniMS.Avalonia.Tests -v q
dotnet run --project src/MoniMS.Avalonia                     # 영어 (LANG=C.UTF-8)
LANG=ko_KR.UTF-8 dotnet run --project src/MoniMS.Avalonia    # 한국어
```
Expected: 테스트 통과. 설정 창이 뜨고, 첫 실행은 영어, 두 번째는 한국어(`LANG=ko_KR.UTF-8`)다. General에서 한국어를 직접 골라도 바로 바뀐다. 아이콘, 배경화면, 테마, 시작 프로그램 항목이 숨겨져 있다. 한글이 네모로 나오면 WSL에 한글 글꼴이 없는 것이므로, 설치하지 말고 결과를 보고한다.

`LANGUAGE` 환경 변수는 처리하지 않는다 (사용자와 합의, Phase 4에서 다시 본다).

- [ ] **Step 5: 복구**

새 앱을 정상 종료하고 설치된 MoniMS를 `--background`로 다시 실행한다. `settings.json`을 백업과 비교한다. 언어 값이 추가된 것 외에 달라진 점이 있으면 보고한다.

- [ ] **Step 6: 문서 갱신**

`LINUX_PORT_PLAN.md` Phase 3에 세션 1 완료, 비교 결과, 위 "임시 상태" 표를 적는다. 다음 세션으로 넘길 내용도 적는다. `DEVELOPMENT.md` 구조에 `MoniMS.Avalonia`와 공존 규칙을 추가한다.

- [ ] **Step 7: 최종 확인**

Run: `dotnet build MoniMS.sln -v q; dotnet test MoniMS.sln --no-build -v q; git status --short`
Expected: 경고 0개, 전부 통과. 남은 변경은 `.gitignore`, `CLAUDE.md`, `.claude/`뿐. WPF 앱도 빌드됨.

- [ ] **Step 8: 커밋** — `Phase 3: finish session 1 and record the comparison`
