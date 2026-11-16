# Phase 3 세션 4a 구현 계획: 트레이, 알림, 프리셋 미리보기

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 새 Avalonia 앱에 트레이, 알림, 화면 오류 안내, 백그라운드 업데이트 확인, 프리셋 미리보기를 넣고 넘겨받은 작은 수정 4개를 한다.

**Architecture:** Core에 트레이 계약(`ITrayIcon`, `TrayMenuItem`)과 미리보기 계산(`PresetPreviewLayout`)을 둔다. Windows 트레이는 Platform.Windows의 Win32 구현, 리눅스는 앱의 Avalonia `TrayIcon` 구현이다. 메뉴 구성(`TrayMenuBuilder`), 알림(`INotifier`), 업데이트 확인(`UpdateChecker`), 오류 안내(`UiErrorReporter`)는 앱에 두고 가짜로 바꿔 끼워 화면 없이 테스트한다.

**Tech Stack:** .NET 10, Avalonia 12.1.5, CommunityToolkit.Mvvm 8.4.2, Win32 (`Shell_NotifyIcon`, `TrackPopupMenuEx`), SkiaSharp, xUnit v3, Avalonia.Headless.XUnit 12.1.5. 새 패키지 없음.

**Spec:** `docs/superpowers/specs/2026-11-16-phase3-session4a-tray-preview-design.md`. **옮길 원본:** `src/MoniMS.App/Services/TrayIconService.cs`, `src/MoniMS.App/App.xaml.cs`(`CheckForUpdatesInBackgroundAsync`, `OnDispatcherUnhandledException`), `src/MoniMS.App/ViewModels/PresetPreviewViewModel.cs`, `src/MoniMS.App/Views/ManagerWindow.xaml`(미리보기 절). 규칙·색·크기·영어 문구는 원본 그대로이고, 이 계획은 정한 것과 달라지는 것만 적는다.

## Global Constraints

- 코드 주석은 한국어. 화면 문구는 `src/MoniMS.Core/Localization/Strings.resx`(영어, WPF 문구와 똑같이)와 `Strings.ko.resx`(한국어)에 넣는다. 로그는 영어. 새 한국어 문구는 세션 끝에 사용자가 검토하도록 목록으로 보고한다.
- WPF 앱(`src/MoniMS.App`)은 고치지 않는다. 세션 끝까지 빌드·실행되어야 한다.
- `Core`와 `Platform.Windows`는 Avalonia를 참조하지 않는다. 새 NuGet 패키지를 넣지 않는다.
- OS별 등록은 `AppServices.cs`의 `#if WINDOWS` 안에서. 리눅스 빌드에서 Windows 코드를 부르지 않는다.
- 테스트가 실제 알림 풍선이나 트레이 아이콘을 사용자 화면에 띄우지 않는다 (`WindowsTrayIcon.Show`/`Notify`는 수동 확인).
- 커밋은 태스크마다. 파일을 지정해 스테이징하고 `.gitignore`, `CLAUDE.md`, `.claude/`는 넣지 않는다. 커밋 직전에 한국어 설명과 등급(CLAUDE.md 형식)을 적는다. 푸시하지 않는다.
- 개발 빌드를 실행하면 설치된 MoniMS가 꺼진다. 앱 실행은 Task 10(컨트롤러)에서만 한다. 테스트는 앱을 띄우지 않으므로 해도 된다.
- `CHANGELOG.md`는 고치지 않는다 (4b에서).
- 단계마다 `dotnet build MoniMS.sln`이 경고 0개, 오류 0개여야 한다.

## Review Focus

1. 프리셋 이름에 `&`가 있으면 Win32 메뉴가 밑줄 문자로 먹는다 → 이름 그대로 보여야 한다 (Task 2 `EscapeMenuText` 테스트).
2. 화면 정보가 없을 때(headless, `Screens` null, 크기 0) 미리보기 → 1920×1080, 배율 1로 계산하고 예외가 없어야 한다 (Task 6 테스트).
3. 업데이트 확인을 기다리는 중 앱이 끝남 → 경고 로그·알림 없이 조용히 멈춰야 한다 (Task 1 테스트).
4. 같은 화면 오류가 되풀이되는 중 오류 창이 이미 떠 있음 → 창은 하나, 나머지는 로그 (Task 5 테스트).
5. 위치가 `NaN`이고 사진 파일이 지워진 프리셋의 미리보기 → 기본 위치에 그리고 "image missing", 예외 없음 (Task 6·7 테스트).

---

### Task 1: 알림 인터페이스, 프리셋 적용 알림, 업데이트 확인

**Files:**
- Create: `src/MoniMS.Avalonia/Services/INotifier.cs`, `src/MoniMS.Avalonia/Services/UpdateChecker.cs`
- Modify: `src/MoniMS.Avalonia/Services/PresetApplier.cs`, `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`, `tests/MoniMS.Avalonia.Tests/TestDoubles.cs`, `tests/MoniMS.Avalonia.Tests/PresetApplierTests.cs`, `PresetApplier`를 직접 만드는 다른 테스트
- Test: `tests/MoniMS.Avalonia.Tests/PresetApplierTests.cs`, `tests/MoniMS.Avalonia.Tests/UpdateCheckerTests.cs`

**Interfaces:**
- Produces:
  - `public interface INotifier { void Notify(string title, string message, bool warning = false); }`
  - `PresetApplier(PresetService presets, ISettingsStore settings, INotifier notifier, ILogger<PresetApplier> logger)`, 새 `public bool IsApplying { get; }`
  - `public sealed class UpdateChecker(Func<CancellationToken, Task<string?>> check, INotifier notifier, ILogger<UpdateChecker> logger, Func<TimeSpan, CancellationToken, Task>? delay = null)` + `public static IReadOnlyList<TimeSpan> Delays` + `public Task RunAsync(CancellationToken cancellation)`. `check`는 새 버전 문자열 또는 null(없음·지원 안 함)을 돌려준다.
  - 테스트 더블 `FakeNotifier : INotifier` (`List<(string Title, string Message, bool Warning)> Sent`)
  - 리소스 키 (영어 / 한국어):
    - `Notify.PresetApplied.Title` "Preset applied" / "프리셋 적용됨"
    - `Notify.PresetApplied` "Applied '{0}'." / "'{0}'을(를) 적용했습니다."
    - `Notify.PresetIssues.Title` "Applied '{0}' with issues" / "'{0}' 적용 중 문제가 있었습니다"
    - `Notify.Update.Title` "Update available" / "업데이트 있음"
    - `Notify.Update` "MoniMS {0} is ready. Open Settings → General to update." / "MoniMS {0}을(를) 받을 수 있습니다. 설정 → 일반에서 업데이트하세요."

- [ ] **Step 1: 실패하는 테스트**
  - `PresetApplierTests`: `Apply_notifies_success` — 경고 없는 적용 뒤 `Sent`가 하나이고 `("Preset applied", "Applied 'X'.", false)` (영어로 `Localizer.Instance.Apply(AppLanguage.English)` 한 뒤). `Apply_with_warnings_notifies_each_warning_on_its_own_line` — 경고 2개면 제목 `"Applied 'X' with issues"`, 내용 `"w1\nw2"`, warning true. `IsApplying_is_true_only_while_applying` — 기존 `Gate` 패턴으로 적용 중 true, 끝나면 false.
  - `UpdateCheckerTests` (가짜 `delay`는 기다린 시간을 기록하고 바로 끝난다):
    - `Waits_15s_2m_10m_30m_between_failures` — `check`가 늘 예외 → 기록된 지연이 `[15s, 2m, 10m, 30m]`, 알림 0개.
    - `Stops_after_the_first_answer` — 첫 시도 null → `check` 호출 1번, 알림 0개.
    - `Notifies_once_when_an_update_is_found` — 두 번째 시도에 `"1.2.3"` → 알림 하나 `("Update available", "MoniMS 1.2.3 is ready. Open Settings → General to update.", false)`, `check` 호출 2번.
    - `Stops_quietly_when_cancelled` — 첫 지연에서 취소 → `RunAsync`가 예외 없이 끝남, `check` 0번, 알림 0개.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter "FullyQualifiedName~PresetApplierTests|FullyQualifiedName~UpdateCheckerTests"` → 컴파일 오류(`INotifier`, `UpdateChecker` 없음).

- [ ] **Step 3: 구현**
  - `PresetApplier`: 로그는 그대로 두고 알림을 더한다. 문구는 `Localizer.Instance.Format`.
  - `UpdateChecker.RunAsync`: WPF `CheckForUpdatesInBackgroundAsync`와 같은 흐름. 시도 전 `delay(Delays[i], ct)`. 성공(null 포함)이면 끝. 예외는 마지막 시도에서만 `LogWarning`, 그 전은 `LogInformation`. `OperationCanceledException`(취소)은 조용히 끝. 기본 `delay`는 `Task.Delay(t, ct)`.
  - `PresetApplier`를 만드는 기존 테스트(`ManagerViewModelTests` 등)에 `new FakeNotifier()`를 넘긴다.

- [ ] **Step 4: 통과 확인** — 같은 명령 → PASS. 이어서 `dotnet test tests/MoniMS.Avalonia.Tests` → 전부 PASS (리소스 키 두 언어 테스트 포함: `dotnet test tests/MoniMS.Core.Tests --filter FullyQualifiedName~Localizer`).

- [ ] **Step 5: 커밋** — `Phase 3: notify preset results and add the background update check`

---

### Task 2: Core 트레이 계약과 Windows 트레이 아이콘

**Files:**
- Create: `src/MoniMS.Core/Tray/TrayMenuItem.cs`, `src/MoniMS.Core/Tray/ITrayIcon.cs`, `src/MoniMS.Platform.Windows/Tray/WindowsTrayIcon.cs`, `src/MoniMS.Platform.Windows/Tray/TrayNative.cs`(이 클래스만 쓰는 P/Invoke; 기존 `Interop/NativeMethods.cs`처럼 `LibraryImport`)
- Test: `tests/MoniMS.Platform.Windows.Tests/WindowsTrayIconTests.cs`

**Interfaces:**
- Produces (Core, 네임스페이스 `MoniMS.Core.Tray`):
  ```csharp
  public sealed record TrayMenuItem(string Text, Action? Click = null, bool IsChecked = false, bool IsEnabled = true,
      bool IsBold = false, IReadOnlyList<TrayMenuItem>? Children = null)
  {
      public bool IsSeparator { get; init; }
      public static TrayMenuItem Separator { get; } = new("") { IsSeparator = true };
  }

  public interface ITrayIcon : IDisposable
  {
      /// 메뉴를 열 때마다 부른다. null이면 메뉴를 띄우지 않는다.
      Func<IReadOnlyList<TrayMenuItem>>? MenuProvider { get; set; }
      event EventHandler? DoubleClicked;
      void Show();
      void Notify(string title, string message, bool warning);
  }
  ```
- Produces (Windows): `public sealed class WindowsTrayIcon(byte[] icoBytes, string tooltip, ILogger<WindowsTrayIcon>? logger = null) : ITrayIcon`, 테스트용 `internal static string EscapeMenuText(string text)`, `internal static string Truncate(string text, int max)`, `internal IReadOnlyDictionary<int, Action> BuildMenu(IReadOnlyList<TrayMenuItem> items, out nint menu)`(하위 메뉴까지 ID 1부터, 동작 없는 항목은 표에 없음; 호출한 쪽이 `DestroyMenu`), `internal nint WindowHandle`.

- [ ] **Step 1: 실패하는 테스트** (`WindowsTrayIconTests`, 아이콘 바이트는 `src/MoniMS.App/Assets/moniMS.ico`를 읽거나 테스트 csproj에 복사)
  - `EscapeMenuText_doubles_ampersands` — `"A & B"` → `"A && B"`.
  - `Truncate_keeps_short_text_and_cuts_long_text` — 63자 한도에서 63자는 그대로, 100자는 길이 63이고 원문 앞부분.
  - `BuildMenu_maps_ids_to_actions_including_submenus` — 머리글(동작 없음), 하위 메뉴 2개 항목, 구분선, Exit → 표에 동작 3개, ID가 겹치지 않고, 각 ID의 동작을 부르면 해당 항목의 동작이 불린다.
  - `Disabled_items_have_no_action_id` — `IsEnabled=false` 항목의 동작은 표에 없다.
  - `Create_and_dispose_destroys_the_window` — 만든 뒤 `IsWindow(WindowHandle)` true, `Dispose` 뒤 false. `Show`는 부르지 않는다.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Platform.Windows.Tests --filter FullyQualifiedName~WindowsTrayIconTests` → 컴파일 오류.

- [ ] **Step 3: 구현** (스펙 1절 "Windows: `WindowsTrayIcon`" 그대로)
  - 숨긴 최상위 창: 창 클래스 `MoniMS.TrayWindow`, `WS_POPUP`, 보이지 않음. `HWND_MESSAGE`는 쓰지 않는다 (`TaskbarCreated` 방송을 못 받음). 창 프로시저 대리자는 필드로 붙잡아 둔다.
  - `Show`: `NIM_ADD`(`NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP`, 콜백 `WM_APP + 1`) 뒤 `NIM_SETVERSION`(`NOTIFYICON_VERSION_4`). `RegisterWindowMessage("TaskbarCreated")`를 받으면 보인 상태일 때 다시 `Show`.
  - 콜백: `LOWORD(lParam)`이 `WM_LBUTTONDBLCLK`면 `DoubleClicked`, `WM_CONTEXTMENU`면 `wParam`의 x·y(부호 있는 16비트)에서 메뉴.
  - 메뉴: `MenuProvider` 결과로 `BuildMenu` → `SetForegroundWindow(hwnd)` → `TrackPopupMenuEx(TPM_RETURNCMD | TPM_RIGHTBUTTON)` → `PostMessage(hwnd, WM_NULL)` → `DestroyMenu` → 고른 ID의 동작 호출. 체크 `MFS_CHECKED`, 사용 불가 `MFS_DISABLED`, 굵게 `MFS_DEFAULT`, 구분선 `MFT_SEPARATOR`, 하위 메뉴 `MF_POPUP`. 글자는 `EscapeMenuText`.
  - 아이콘: `LookupIconIdFromDirectoryEx(bytes, true, cx, cy, LR_DEFAULTCOLOR)` + `CreateIconFromResourceEx`, `cx = cy = GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem())`. 실패하면 `LoadIcon(IDI_APPLICATION)`.
  - `Notify`: `NIF_INFO`, `szInfoTitle`은 `Truncate(title, 63)`, `szInfo`는 `Truncate(message, 255)`, `NIIF_INFO`/`NIIF_WARNING`. 보이기 전이면 로그만.
  - 툴팁은 `Truncate(tooltip, 127)`. Win32 호출 실패는 `logger`에 경고, 예외를 던지지 않는다. `Dispose`: `NIM_DELETE`, `DestroyIcon`, `DestroyWindow`, `UnregisterClass`.

- [ ] **Step 4: 통과 확인** — 같은 명령 → PASS. `dotnet build MoniMS.sln` 경고 0.

- [ ] **Step 5: 커밋** — `Phase 3: add the tray contract and the Windows tray icon`

---

### Task 3: 트레이 메뉴 구성

**Files:**
- Create: `src/MoniMS.Core/Presets/PresetPartsSupport.cs`, `src/MoniMS.Avalonia/Services/TrayWidgets.cs`, `src/MoniMS.Avalonia/Services/TrayMenuBuilder.cs`
- Modify: `src/MoniMS.Avalonia/ViewModels/ManagerViewModel.cs` (`SupportedParts`를 `PresetPartsSupport.For`로), `Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Avalonia.Tests/TrayMenuBuilderTests.cs`, `tests/MoniMS.Core.Tests/MiscTests.cs`(`PresetPartsSupport`)

**Interfaces:**
- Consumes: `TrayMenuItem` (Task 2), `INotifier`, `PresetApplier.IsApplying`, `PresetApplier.ApplyAsync` (Task 1)
- Produces:
  - `public static class PresetPartsSupport { public static PresetParts For(IPlatformCapabilities caps); }` — 지금 `ManagerViewModel.SupportedParts`와 같은 규칙.
  - `public sealed record TrayWidget(Func<bool> IsVisible, Func<bool> IsAvailable, Func<bool> IsEditMode, Action<bool> SetVisible, Action<bool> SetEditMode)`
  - `public sealed record TrayWidgets(TrayWidget Info, TrayWidget Image, TrayWidget Files, TrayWidget Media) { public static TrayWidgets From(InfoWidgetController info, ImageWidgetController image, FileWidgetController files, MediaWidgetController media); }` — `IsAvailable`: 정보·음악 true, 사진 `Layout.HasImage`, 파일 `Layout.HasFolders`. `SetVisible(v)` = `Update(l => l.Visible = v)`.
  - `public sealed class TrayMenuBuilder(PresetService presets, PresetApplier applier, ISettingsStore settings, TrayWidgets widgets, IPlatformCapabilities capabilities, INotifier notifier, Action showSettings, Action exit, ILogger<TrayMenuBuilder> logger)`:
    - `public IReadOnlyList<TrayMenuItem> Build()`
    - `internal Task ApplyFromTrayAsync(Preset preset)` (메뉴 항목의 동작이 부른다)
    - `internal Func<DateTime> Now { get; init; } = () => DateTime.Now`
  - 리소스 키 (영어 / 한국어):
    - `Tray.ApplyPreset` "Apply preset" / "프리셋 적용"
    - `Tray.Applying` "Applying preset..." / "프리셋 적용 중..."
    - `Tray.NoPresets` "(no saved presets)" / "(저장된 프리셋 없음)"
    - `Tray.SavePreset` "Save current desktop as preset" / "현재 바탕화면을 프리셋으로 저장"
    - `Tray.PresetName` "Preset {0}" / "프리셋 {0}"
    - `Tray.ShowWidget` "Show widget" / "정보 위젯 표시"
    - `Tray.ShowImage` "Show image widget" / "사진 위젯 표시"
    - `Tray.ShowFiles` "Show file widget" / "파일 위젯 표시"
    - `Tray.ShowMedia` "Show media widget" / "음악 위젯 표시"
    - `Tray.EditWidgets` "Edit widgets (move & resize)" / "위젯 편집 (이동·크기 조절)"
    - `Tray.Settings` "Settings & presets..." / "설정 및 프리셋..."
    - `Tray.Exit` "Exit" / "끝내기"
    - `Notify.PresetSaved.Title` "Preset saved" / "프리셋 저장됨"
    - `Notify.PresetSaved` "Saved as '{0}'. You can rename it in Settings." / "'{0}'(으)로 저장했습니다. 설정에서 이름을 바꿀 수 있습니다."
    - `Notify.Error.Title` "Error" / "오류"
  - 머리글 "MoniMS"는 앱 이름이라 번역하지 않는다 (상수).

- [ ] **Step 1: 실패하는 테스트** (`TrayMenuBuilderTests`, 가짜 위젯은 상태를 담은 작은 클래스로 `TrayWidget`을 만든다. `PresetService`는 `PresetApplierTests`의 가짜들로)
  - `Builds_the_wpf_order` — 글자 순서: `MoniMS`(굵게, 사용 불가), 구분선, Apply preset, Save current desktop as preset, 구분선, Show widget, Show image widget, Show file widget, Show media widget, Edit widgets (move & resize), 구분선, Settings & presets..., Exit.
  - `Preset_submenu_checks_the_last_applied` — 프리셋 2개, `LastAppliedPresetId`가 두 번째 → 두 번째만 체크.
  - `Empty_preset_list_shows_a_disabled_placeholder` — 하위 항목 하나 "(no saved presets)", 사용 불가.
  - `Applying_disables_the_preset_menu` — 적용 중(Gate) 메뉴: "Applying preset...", 사용 불가.
  - `Image_and_file_items_are_disabled_until_available` — 사진 없음 → Show image widget 사용 불가·체크 없음(보임 상태가 true여도).
  - `Toggle_flips_visibility` — Show widget(보임) 동작 → `SetVisible(false)`.
  - `Edit_on_shows_hidden_widgets_and_enables_edit_like_wpf` — 정보 숨김, 사진 있음·숨김, 파일 없음, 음악 숨김 상태에서 Edit 동작 → 정보 `SetVisible(true)`+`SetEditMode(true)`, 사진 `SetVisible(true)`+`SetEditMode(true)`, 파일 호출 없음, 음악 `SetEditMode` 호출 없음.
  - `Edit_off_turns_off_every_widget` — 음악 편집 중 → 끄면 네 위젯 모두 `SetEditMode(false)`(파일은 사용 가능할 때만).
  - `Media_item_is_hidden_when_media_is_unsupported` — `SupportsMediaSessions=false` → Show media widget 없음, Edit에서 음악 호출 없음.
  - `Save_captures_supported_parts_and_notifies` — `Now`를 11-16 14:30으로 → 저장된 프리셋 이름 "Preset 11-16 14:30", 알림 `("Preset saved", "Saved as 'Preset 11-16 14:30'. You can rename it in Settings.")`.
  - `Apply_failure_notifies_an_error` — 적용이 예외 → 알림 제목 "Error", 내용 예외 메시지, warning true. 예외가 밖으로 나오지 않는다.
  - `Rebuilds_text_after_a_language_change` — 한국어로 바꾸고 `Build()` → "프리셋 적용", "끝내기".
  - `Settings_and_exit_call_the_given_actions`.
  - Core `PresetPartsSupport_matches_capabilities` — 모두 지원 → `All`과 같은 값, 리눅스 값 → `Widget | ImageWidget | FileWidget`.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter FullyQualifiedName~TrayMenuBuilderTests` → 컴파일 오류.

- [ ] **Step 3: 구현** — WPF `TrayIconService.BuildMenu`/`ApplyPresetAsync`/`Run`의 규칙 그대로 (스펙 1절 "앱: `TrayMenuBuilder`"). 메뉴 동작의 예외는 `LogError` + `Notify(Notify.Error.Title, ex.Message, true)`. 저장은 `presets.Capture(name, PresetPartsSupport.For(capabilities))`. 이름의 날짜는 `MM-dd HH:mm`(InvariantCulture). `ManagerViewModel.SupportedParts`는 `PresetPartsSupport.For(_capabilities)`를 부른다.

- [ ] **Step 4: 통과 확인** — 같은 명령, 그리고 `dotnet test tests/MoniMS.Avalonia.Tests`, `dotnet test tests/MoniMS.Core.Tests` → PASS.

- [ ] **Step 5: 커밋** — `Phase 3: build the tray menu like the WPF app`

---

### Task 4: 트레이 연결과 종료 흐름

**Files:**
- Create: `src/MoniMS.Avalonia/Services/AppExit.cs`, `src/MoniMS.Avalonia/Services/TrayNotifier.cs`, `src/MoniMS.Avalonia/Services/TrayService.cs`, `src/MoniMS.Avalonia/Services/AvaloniaTrayIcon.cs`, `src/MoniMS.Avalonia/Services/AppIcon.cs`
- Modify: `src/MoniMS.Avalonia/AppServices.cs`, `src/MoniMS.Avalonia/App.axaml.cs`, `src/MoniMS.Avalonia/Services/WindowService.cs`(주석)
- Test: `tests/MoniMS.Avalonia.Tests/AppExitTests.cs`, `tests/MoniMS.Avalonia.Tests/TrayServiceTests.cs`, `tests/MoniMS.Avalonia.Tests/AppTests.cs`

**Interfaces:**
- Consumes: `ITrayIcon`, `WindowsTrayIcon` (Task 2), `TrayMenuBuilder`, `TrayWidgets` (Task 3), `INotifier`, `UpdateChecker` (Task 1)
- Produces:
  - `public sealed class AppExit { public event EventHandler? Requested; public bool IsRequested { get; } public void Request(); }` — 처음 한 번만 `Requested`.
  - `public sealed class TrayNotifier(ITrayIcon icon, ILogger<TrayNotifier> logger) : INotifier` — 로그(warning이면 Warning, 아니면 Information)를 남기고 UI 스레드에서 `icon.Notify` (`Dispatcher.UIThread.CheckAccess()`가 아니면 `Post`).
  - `public sealed class TrayService(ITrayIcon icon, TrayMenuBuilder builder, WindowService windows) : IDisposable` — `Show()`: `MenuProvider = builder.Build`, `DoubleClicked → windows.ShowManager()`, `icon.Show()`. `Dispose`: 구독을 풀고 `icon.Dispose()`.
  - `public sealed class AvaloniaTrayIcon(ILogger<AvaloniaTrayIcon> logger) : ITrayIcon` — `TrayIcon` + `NativeMenu`(`NeedsUpdate`에서 다시 만듦), `Clicked → DoubleClicked`, `Notify`는 로그만.
  - `public static class AppIcon { public static byte[] ReadBytes(); }` — `avares://MoniMS.Avalonia/Assets/moniMS.ico`.

- [ ] **Step 1: 실패하는 테스트**
  - `AppExitTests.Request_raises_once` — `Request()` 두 번 → `Requested` 1번, `IsRequested` true.
  - `TrayServiceTests` (가짜 `ITrayIcon`이 `MenuProvider`, 구독 수, `Show`/`Dispose` 호출을 기록): `Show_sets_the_menu_and_shows_the_icon`, `Dispose_unsubscribes_and_disposes_the_icon`.
  - `AppTests`: 기존 DI 시험에 `TrayService`, `INotifier`, `UpdateChecker`, `AppExit`, `ITrayIcon`이 풀리는지 추가 (Windows 빌드는 `WindowsTrayIcon`, `Show`는 부르지 않는다).

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter "FullyQualifiedName~AppExitTests|FullyQualifiedName~TrayServiceTests|FullyQualifiedName~AppTests"` → 컴파일 오류.

- [ ] **Step 3: 구현**
  - `AppServices`: `AppExit`, `TrayNotifier`(`INotifier`), `TrayWidgets`(`From`으로), `TrayMenuBuilder`(공장: `showSettings = () => sp.GetRequiredService<WindowService>().ShowManager()`, `exit = sp.GetRequiredService<AppExit>().Request`), `TrayService`, `UpdateChecker`(공장: `check = async ct => updates.IsSupported ? (await updates.CheckAsync())?.TargetFullRelease.Version.ToString() : null`). `ITrayIcon`은 `#if WINDOWS` `new WindowsTrayIcon(AppIcon.ReadBytes(), "MoniMS", logger)`, 아니면 `AvaloniaTrayIcon`.
  - `App.Start`: 컨트롤러 초기화 뒤 `TrayService.Show()`. `AppExit.Requested → desktop.Shutdown()`. `ExitRequested → AppExit.Request()`. **Windows는 `ManagerClosed`를 구독하지 않는다.** 리눅스(`!OperatingSystem.IsWindows()`)만 `ManagerClosed → AppExit.Request()`. `UpdateChecker.RunAsync(_stopping.Token)`을 기다리지 않고 시작한다 (`_stopping`은 `CancellationTokenSource`).
  - `App.Stop`: `_stopping.Cancel()` → `TrayService.Dispose()`(아이콘 먼저) → `_services.Dispose()`.
  - `WindowService.ManagerClosed` 주석을 "리눅스는 이때 앱을 끝낸다"로.

- [ ] **Step 4: 통과 확인** — 같은 명령, 그리고 `dotnet test tests/MoniMS.Avalonia.Tests` → PASS. `dotnet build MoniMS.sln` 경고 0.

- [ ] **Step 5: 커밋** — `Phase 3: show the tray and keep running when Settings closes`

---

### Task 5: 화면 오류 안내와 소유 창 없는 대화상자

**Files:**
- Create: `src/MoniMS.Avalonia/Services/UiErrorReporter.cs`
- Modify: `src/MoniMS.Avalonia/Services/IDialogService.cs`, `DialogService.cs`, `src/MoniMS.Avalonia/Views/ConfirmDialog.axaml(.cs)`, `InputDialog.axaml.cs`, `src/MoniMS.Avalonia/App.axaml.cs`, `AppServices.cs`, `Strings.resx`, `Strings.ko.resx`, `tests/MoniMS.Avalonia.Tests/TestDoubles.cs`(`FakeDialogs.ShowErrorAsync`)
- Test: `tests/MoniMS.Avalonia.Tests/UiErrorReporterTests.cs`, `tests/MoniMS.Avalonia.Tests/DialogServiceTests.cs`

**Interfaces:**
- Produces:
  - `IDialogService.Task ShowErrorAsync(string message)` — 확인 단추 하나.
  - `ConfirmDialog(string message, bool warning, bool okOnly = false)`: `okOnly`면 아니요 단추를 숨기고 예 단추 글자가 `Dialog.Ok`. `public bool Result { get; private set; }`. `InputDialog.Result`(`string?`).
  - `internal static Task<T?> DialogService.ShowAsync<T>(Window dialog, Window? owner, Func<T?> result)` — 소유 창이 없으면 `Show()`하고 닫힐 때 `result()`를 돌려준다.
  - `public sealed class UiErrorReporter(IDialogService dialogs, ILogger<UiErrorReporter> logger) { public void Report(Exception ex); }`
  - 리소스 `Error.Unexpected` "Something went wrong:\n{0}\n\nSee the log folder for details." / "문제가 생겼습니다:\n{0}\n\n자세한 내용은 로그 폴더를 보세요."

- [ ] **Step 1: 실패하는 테스트**
  - `DialogServiceTests.Ownerless_confirm_returns_the_clicked_answer` (`[AvaloniaFact]`) — `ConfirmDialog` + owner null로 `ShowAsync` 시작, 예 단추 클릭(`YesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))`) → 결과 true. `Ownerless_input_returns_the_text` — "abc" 입력, 확인 → "abc".
  - `DialogServiceTests.OkOnly_dialog_hides_no` — `NoButton.IsVisible` false.
  - `UiErrorReporterTests.Shows_the_message_with_the_wpf_text` — 영어에서 `Report(new InvalidOperationException("boom"))` → `FakeDialogs` 오류 메시지가 `"Something went wrong:\nboom\n\nSee the log folder for details."`.
  - `UiErrorReporterTests.Only_one_dialog_at_a_time` — 첫 오류 창을 Gate로 열어 둔 채 두 번 더 `Report` → 오류 창 1번, 창을 닫은 뒤 `Report` → 2번.
  - `UiErrorReporterTests.Dialog_failure_is_only_logged` — `ShowErrorAsync`가 예외 → `Report`가 예외를 던지지 않고 다음 `Report`에 창을 다시 띄운다.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter "FullyQualifiedName~DialogServiceTests|FullyQualifiedName~UiErrorReporterTests"` → 컴파일 오류.

- [ ] **Step 3: 구현** — `Report`는 항상 `LogError(ex, "UI exception")`. 열려 있으면 그만. 아니면 플래그를 세우고 `ShowErrorAsync` → `finally`에서 내린다. 예외는 경고 로그. `App`의 `Dispatcher.UIThread.UnhandledException`이 `Report`를 부르고 `e.Handled = true`. `ConfirmAsync`/`AskTextAsync`가 `ShowAsync(dialog, FindOwner(), () => dialog.Result)`를 쓴다.

- [ ] **Step 4: 통과 확인** — 같은 명령, 그리고 `dotnet test tests/MoniMS.Avalonia.Tests` → PASS.

- [ ] **Step 5: 커밋** — `Phase 3: show UI errors and keep ownerless dialog answers`

---

### Task 6: 미리보기 계산 (Core)

**Files:**
- Create: `src/MoniMS.Core/Presets/PresetPreviewLayout.cs`
- Modify: `Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Core.Tests/PresetPreviewLayoutTests.cs`

**Interfaces:**
- Produces (네임스페이스 `MoniMS.Core.Presets`):
  ```csharp
  public sealed record PreviewScreen(double PixelWidth, double PixelHeight, double Scaling);
  public enum PreviewStretch { UniformToFill, Uniform, Fill, None }
  public sealed record PreviewRect(double Left, double Top, double Width, double Height);
  public sealed record PreviewBox(PreviewRect Rect, Rgb Color, double Alpha);
  public sealed record PreviewPicture(PreviewRect Rect, string File, double CornerRadius, double Opacity);
  public sealed record PreviewIcon(double X, double Y, string Name);
  public sealed record PreviewRow(string Label, string Value);
  public sealed record PresetPreviewLayout(
      string Name, double CanvasWidth, double CanvasHeight,
      string? WallpaperFile, PreviewStretch WallpaperStretch, Rgb Background,
      IReadOnlyList<PreviewIcon> Icons, PreviewBox? Widget, PreviewPicture? Image, PreviewBox? Files, PreviewBox? Media,
      Rgb? Accent, string AccentText, IReadOnlyList<PreviewRow> Rows)
  {
      public static PresetPreviewLayout Create(Preset preset, string presetDirectory, PreviewScreen screen, IPlatformCapabilities capabilities);
  }
  ```
  `WallpaperFile`·`PreviewPicture.File`은 프리셋 폴더 안의 전체 경로이고 파일이 있을 때만 값이 있다.
- 리소스 키 (영어 / 한국어):
  - 줄 라벨 `Preview.Wallpaper` "Wallpaper"/"배경화면", `Preview.Theme` "Theme"/"테마", `Preview.Icons` "Icons"/"아이콘", `Preview.Widget` "Widget"/"정보 위젯", `Preview.Sections` "Sections"/"항목", `Preview.Image` "Image"/"사진", `Preview.Files` "Files"/"파일", `Preview.Media` "Media"/"음악", `Preview.Saved` "Saved"/"저장", `Preview.Accent` "Accent"/"강조색"
  - 값 `Preview.NotSaved` "not saved"/"저장 안 함", `Preview.Hidden` "hidden"/"숨김", `Preview.ImageMissing` "image missing"/"사진 없음", `Preview.None` "none"/"없음", `Preview.NoFolders` "no folders"/"폴더 없음", `Preview.Monitors` "{0} monitor(s)"/"모니터 {0}개", `Preview.ThemeValue` "apps {0} · system {1}"/"앱 {0} · 시스템 {1}", `Preview.Light` "light"/"밝게", `Preview.Dark` "dark"/"어둡게", `Preview.Transparency` "transparency"/"투명 효과", `Preview.AccentAuto` "auto (from wallpaper)"/"자동 (배경화면에서)", `Preview.IconCount` "{0} positions"/"위치 {0}개", `Preview.Background` "bg {0}"/"배경 {0}", `Preview.AppVolume` "app volume"/"앱 음량", `Preview.SystemVolume` "Windows volume"/"Windows 음량"
  - `WallpaperPosition.<값>` — `WallpaperPosition` 열거형의 모든 값. 영어는 열거형 이름 그대로(WPF 표시와 같음), 한국어는 Windows 개인 설정 화면의 이름(채우기, 맞춤, 확대, 바둑판식, 가운데, 스팬).
  - 위젯 스타일은 기존 `WidgetStyle.*`, 구역 이름은 기존 `Section.*`를 쓴다.

- [ ] **Step 1: 실패하는 테스트** (`PresetPreviewLayoutTests`, 임시 폴더에 프리셋 파일을 만든다. 영어로 놓고 시작, 한국어 시험은 끝에 영어로 되돌린다)
  - `Canvas_uses_icon_resolution_first` — 아이콘 3840×2160, 배경화면 모니터 1920×1080 → 3840×2160. `Canvas_falls_back_to_the_primary_wallpaper_monitor`, `Canvas_falls_back_to_the_current_screen`.
  - `Unknown_screen_uses_1920x1080` — `PreviewScreen(0, 0, 0)`, 정보 없는 프리셋 → 캔버스 1920×1080, 예외 없음. (Review Focus 2)
  - `Widget_positions_scale_from_dip_to_pixels` — 현재 화면 2880×1800 배율 1.75, 캔버스 2880×1800, 파일 위젯 Left 100 DIP → `Rect.Left` 175.
  - `NaN_positions_use_the_wpf_defaults` — 정보 위젯 오른쪽 위(`width - w - 24*scale`, `24*scale`), 사진 가운데, 파일 `(width - w) * 0.3`, 음악 `width - w - 24*scale`, `height - 48*scale - h - 24*scale`.
  - `Info_widget_size_uses_legacy_upgrade_and_fit` — WPF와 같은 값 (`UpgradeLegacySize` 뒤 `WidgetSizing.Fit` 결과 × 비율).
  - `Colors_follow_style_with_minimum_alpha` — 정보 Dark `#141820` 알파 1×불투명도, Glass 검정 0.4×0.5=0.2 → 0.25, 파일 Light `#F9FAFB`.
  - `Missing_picture_file_reports_image_missing` — 사진 위젯 보임, 파일 없음 → `Image` null, Image 줄 값 끝이 " · image missing". 위치 `NaN`이어도 예외 없음. (Review Focus 5)
  - `Hidden_widgets_are_not_drawn_but_listed` — 파일 위젯 `Visible=false` → `Files` null, 줄 "names · hidden".
  - `Unsaved_parts_say_not_saved` — 모든 항목 null → 줄 값이 모두 "not saved", Saved 줄은 `yyyy-MM-dd HH:mm`.
  - `Unsupported_parts_are_hidden` — 리눅스 능력 → Wallpaper·Theme·Icons·Media 줄이 없고 아이콘·음악 상자도 없음, 배경화면 파일 null, 바탕 검정.
  - `Rows_are_translated` — 한국어 → Wallpaper 줄 라벨 "배경화면", 값에 "모니터 1개".
  - `Wallpaper_stretch_maps_like_wpf` — Fit→Uniform, Stretch→Fill, Center/Tile→None, 그 밖→UniformToFill.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Core.Tests --filter FullyQualifiedName~PresetPreviewLayoutTests` → 컴파일 오류.

- [ ] **Step 3: 구현** — WPF `PresetPreviewViewModel.Create`의 규칙과 줄 값 형식을 그대로 옮긴다 (스펙 3절). DIP→픽셀 비율 = 캔버스 너비 / (현재 화면 픽셀 너비 / 배율). 화면 정보가 0이면 1920×1080, 배율 1. 글꼴이 비면 "JetBrains Mono". 지원하지 않는 항목은 줄과 그림 모두 빼고, 배경화면을 빼면 바탕 검정.

- [ ] **Step 4: 통과 확인** — `dotnet test tests/MoniMS.Core.Tests` → PASS (리소스 두 언어 테스트 포함).

- [ ] **Step 5: 커밋** — `Phase 3: compute the preset preview in Core`

---

### Task 7: 미리보기 화면

**Files:**
- Create: `src/MoniMS.Avalonia/ViewModels/PresetPreviewViewModel.cs`
- Modify: `src/MoniMS.Avalonia/ViewModels/ManagerViewModel.cs`, `src/MoniMS.Avalonia/Views/ManagerWindow.axaml`, `src/MoniMS.Avalonia/Services/WindowService.cs`, 기존 `PresetSummary`·`SummaryName`·`SummaryParts`를 쓰는 테스트
- Test: `tests/MoniMS.Avalonia.Tests/PresetPreviewViewModelTests.cs`, `tests/MoniMS.Avalonia.Tests/ManagerWindowTests.cs`

**Interfaces:**
- Consumes: `PresetPreviewLayout`, `PreviewScreen` (Task 6), `ImageLoader.LoadThumbnail(string, int)`
- Produces:
  - `public sealed partial class PresetPreviewViewModel : ObservableObject` — 생성자 `(PresetPreviewLayout layout, ImageLoader loader)`, `public Task LoadImagesAsync()`(배경화면 640, 사진 480을 `Task.Run`으로 읽고 UI 스레드에서 `WallpaperImage`·`ImagePicture`를 채운다). 바인딩용 속성: `Name`, `CanvasWidth/Height`, `WallpaperImage`(`Bitmap?`), `WallpaperStretch`(Avalonia `Stretch`), `DesktopBackground`, `Icons`, `HasWidget`+`WidgetLeft/Top/Width/Height`+`WidgetBrush`, `HasImage`+`ImageLeft/Top/Width/Height`+`ImageCornerRadius`+`ImageOpacity`+`ImagePicture`, `HasFiles`…`FilesBrush`, `HasMedia`…`MediaBrush`, `AccentSwatch`(`IBrush?`), `AccentText`, `Rows`. `HasImage`는 레이아웃에 사진이 있으면 true(그림이 오기 전에도 자리를 그린다).
  - `ManagerViewModel`: `public PresetPreviewViewModel? Preview`. `SelectedPreset`·언어가 바뀌면 다시 만들고 `LoadImagesAsync`를 기다리지 않고 시작. 생성자에 `ImageLoader`와 `Func<PreviewScreen>`을 더한다 (`WindowService`가 창의 `Screens.Primary`에서 `Bounds` 픽셀 크기와 `Scaling`을 넘기고, 없으면 `new PreviewScreen(0, 0, 0)`). 프리셋 폴더는 `PresetService.GetDirectory`.

- [ ] **Step 1: 실패하는 테스트**
  - `PresetPreviewViewModelTests.Shows_layout_before_images_load` (`[AvaloniaFact]`) — 배경화면 파일이 있는 레이아웃 → 만든 직후 `WallpaperImage` null, `LoadImagesAsync` 뒤 not null.
  - `Missing_files_leave_images_empty` — 파일이 없는 레이아웃 → `LoadImagesAsync` 뒤에도 null, 예외 없음.
  - `ManagerWindowTests.Selecting_a_preset_renders_the_preview` — 사진 위젯 파일이 지워지고 위치 `NaN`인 프리셋을 골라 창을 그림(`CaptureRenderedFrame`) → 예외 없음, `Preview.Rows`에 "image missing". (Review Focus 5)
  - `ManagerWindowTests.Changing_selection_replaces_the_preview` — A를 고르고 B를 고르면 `Preview.Name`이 B, A의 `LoadImagesAsync`가 늦게 끝나도 `Preview`는 B.
  - `ManagerWindowTests.Language_change_rebuilds_the_preview` — 한국어로 → 줄 라벨 "배경화면".

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter "FullyQualifiedName~PresetPreview|FullyQualifiedName~ManagerWindowTests"` → 컴파일 오류.

- [ ] **Step 3: 구현** — `ManagerWindow.axaml`의 `PresetSummary`를 WPF 미리보기 구조로 바꾼다 (스펙 3절 "XAML"의 크기·색 그대로, 이름 `PresetPreview`). 세션 3 규칙: `ImageBrush` → `Border ClipToBounds` 안의 `Image Stretch="Fill"`, `Visibility` 변환기 → `IsVisible`. 아이콘은 `ItemsControl` + `Canvas` 패널, 위치는 `ContentPresenter`에 `Canvas.Left/Top` 바인딩. 위젯 상자의 강조색 테두리는 `{DynamicResource AccentBrush}`(앱의 기존 리소스 이름을 확인해서 쓴다). 문구는 `{l:T ...}`이고 안내는 기존 `Presets.Summary.Hint`. 자동화 이름(`Name`)은 `NoLiteralTextTests`를 통과해야 한다.

- [ ] **Step 4: 통과 확인** — `dotnet test tests/MoniMS.Avalonia.Tests` → PASS.

- [ ] **Step 5: 커밋** — `Phase 3: show the preset preview like the WPF app`

---

### Task 8: 큰 그림 상한

**Files:**
- Modify: `src/MoniMS.Avalonia/Imaging/ImageLoader.cs`
- Test: `tests/MoniMS.Avalonia.Tests/ImageLoaderTests.cs`

**Interfaces:**
- Produces: `internal long MaxDecodePixels { get; init; } = 100_000_000;`

- [ ] **Step 1: 실패하는 테스트** (`TestImages`로 만든 그림)
  - `Png_over_the_pixel_cap_is_refused` — `MaxDecodePixels = 1_000_000`, 1200×1000 PNG → `Load` null, `LoadThumbnail(path, 640)` null.
  - `Png_under_the_cap_loads` — 같은 상한, 1000×1000 PNG → not null.
  - `Jpeg_over_the_cap_loads_by_decoding_smaller` — `MaxDecodePixels = 5_000_000`, 2400×2400 JPEG → `Load` not null (해석하면서 줄여서 상한 아래).

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter FullyQualifiedName~ImageLoaderTests` → 첫 시험 FAIL(지금은 읽힘) 또는 컴파일 오류.

- [ ] **Step 3: 구현** — `DecodeStill`이 정한 해석 크기(`target`)의 화소 수가 상한을 넘으면 픽셀을 만들기 전에 null. 실패 로그 사유는 `"image too large ({w}x{h})"`. `DecodeStill`을 static에서 인스턴스로 바꾸거나 상한을 인자로 넘긴다.

- [ ] **Step 4: 통과 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter FullyQualifiedName~ImageLoader` → PASS.

- [ ] **Step 5: 커밋** — `Phase 3: refuse images too large to decode at once`

---

### Task 9: 파일 위젯과 편집 끌기의 작은 수정

**Files:**
- Modify: `src/MoniMS.Avalonia/Views/FileWidgetWindow.Menu.cs`, `src/MoniMS.Avalonia/Views/FileWidgetWindow.Drop.cs`, `src/MoniMS.Avalonia/Views/WidgetEditDrag.cs`
- Test: `tests/MoniMS.Avalonia.Tests/FileWidgetMenuTests.cs`, `FileWidgetDropTests.cs`, `WidgetControllerBaseTests.cs` 또는 `WidgetMoveSaveTests.cs`(가장자리 크기 조절 시험이 있는 곳)

- [ ] **Step 1: 실패하는 테스트**
  - `FileWidgetMenuTests.Show_more_options_reads_shift_pressed_inside_the_menu` — Shift 없이 항목 메뉴를 연다 → 열린 메뉴에 Shift `KeyDown`을 올린 뒤 "Show more options" 항목 동작 → 가짜 셸의 메뉴 요청이 `extended: true`. 같은 시험에서 Shift `KeyUp` 뒤라면 `false`.
  - `FileWidgetDropTests.DragEnter_highlights_like_DragOver` — 폴더 줄 위로 `DragEnter`만 올림 → 그 줄 강조, `DragEffects`가 `DragOver`와 같다.
  - `Left_edge_resize_reports_change_only_on_release` — 편집 모드, 왼쪽 가장자리를 눌러 두 번 움직임 → `Changed` 0번, 놓으면 1번.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter "FullyQualifiedName~FileWidgetMenuTests|FullyQualifiedName~FileWidgetDropTests|FullyQualifiedName~Left_edge"` → 새 시험 FAIL.

- [ ] **Step 3: 구현**
  - 메뉴: `OpenMenu`에서 만든 `ContextMenu`에 터널링 `PointerPressed/Released`, `KeyDown/Up` 처리기(`handledEventsToo: true`)를 붙여 `_modifiers = e.KeyModifiers`. "Show more options" 동작은 지금처럼 `ShiftHeld`를 누를 때 읽는다.
  - 끌어 놓기: `list.AddHandler(DragDrop.DragEnterEvent, OnDragOver)`.
  - `WidgetEditDrag.OnPositionChanged`: `_editMode && _resizeEdge is null`일 때만 `Changed`.

- [ ] **Step 4: 통과 확인** — `dotnet test tests/MoniMS.Avalonia.Tests` → PASS.

- [ ] **Step 5: 커밋** — `Phase 3: fix Show more options shift, drag enter and edge resize saves`

---

### Task 10: 수동 확인과 문서 (컨트롤러가 한다)

이 태스크는 서브에이전트에게 맡기지 않는다. 앱을 실행하고 사용자와 함께 확인한다.

- [ ] **Step 1: 전체 확인** — `dotnet build MoniMS.sln`(경고 0), `dotnet test`(전부 PASS, 프로젝트별 개수 기록). WSL `~/moniMS`에 `git fetch` 후 Core·Linux·Avalonia 테스트.
- [ ] **Step 2: 준비** — 메모리 `manual-test-setup-quirks`대로: 실행 직전 한국어 설명·등급, `%APPDATA%\MoniMS\settings.json`과 `images` 백업, 설치된 앱을 `Local\MoniMS.Exit`로 끈다.
- [ ] **Step 3: 확인표** — 스펙 "수동 확인" 1~6. 6번은 0.5.3을 다시 켜서 같은 프리셋의 미리보기를 캡처해 나란히 비교한다(프리셋 2~3개, 사진 없는 경우 포함). 사용자가 직접 해야 하는 항목(메뉴 클릭, 풍선 보기)은 목록으로 드린다.
- [ ] **Step 4: 정리** — 설정·`images`를 백업과 바이트까지 같게 되돌리고 설치된 앱을 `--background`로 켠다.
- [ ] **Step 5: WSL** — 스펙 7번. 실행 전에 사용자에게 묻는다.
- [ ] **Step 6: 문서** — `LINUX_PORT_PLAN.md` Phase 3: 세션 표를 4a/4b로, 세션 4a 완료(결과, 미검증, 4b로 넘길 것). 세션 1·2·3의 "세션 4로 넘길 것" 중 이번에 닫은 것 표시. `DEVELOPMENT.md` 구조에 `ITrayIcon`/`WindowsTrayIcon`/`AvaloniaTrayIcon`, `TrayMenuBuilder`, `INotifier`, `UpdateChecker`, `UiErrorReporter`, `PresetPreviewLayout`. 새 한국어 문구 목록을 사용자에게 보고.
- [ ] **Step 7: 커밋** — `Phase 3: finish session 4a and record the results`
