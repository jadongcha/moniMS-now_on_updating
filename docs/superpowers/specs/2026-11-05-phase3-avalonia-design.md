# Phase 3 설계: UI를 Avalonia로 이전 + 언어 변경

작성일: 2026-11-05. 전체 계획은 [LINUX_PORT_PLAN.md](../../LINUX_PORT_PLAN.md)의 Phase 3.

## 목표와 합격 기준

WPF 앱을 Avalonia 앱으로 바꾸고, 영어·한국어 전환을 넣는다.

**합격 기준**
- Windows에서 0.5.3의 모든 기능이 `DEVELOPMENT.md` 기능 목록대로 동작한다.
- 배치, 색, 동작이 같으면 "같은 모양"으로 본다. 글자를 그리는 엔진이 바뀌므로 글자의 픽셀 차이는 허용한다.
- 설정 → General에서 Language(System / English / 한국어)를 바꾸면 재시작 없이 모든 화면에 적용된다.
- 기존 `settings.json`과 프리셋을 그대로 읽는다.
- WSL2에서 새 앱의 창이 뜬다. 리눅스 위젯 고정 등은 Phase 4 이후다.
- WPF·WinForms 참조가 저장소에서 사라진다.

## 계획 문서와 달라진 결정

| 항목 | 계획 문서 | 이 설계 | 이유 |
|---|---|---|---|
| Avalonia 버전 | 11 | **12.1.5** | 새 코드라 나중에 11에서 12로 옮기는 일을 피한다. 시험에서 필요한 동작을 확인했다 |
| Windows 창 기능 위치 | Platform.Windows의 Avalonia용 구현 | **Platform.Windows는 Avalonia를 모른다.** 창 핸들을 받는 인터페이스 | Phase 4의 X11 구현도 같은 인터페이스를 쓴다 |
| 세션 수 | 단계마다 세션 하나 | **세션 4개** | 앱 코드가 약 9,000줄이다 |
| WPF와 Avalonia 공존 | 동시에 유지하지 않음 | **이번 단계 동안만 공존** | 옮기는 동안 Windows 앱이 계속 돌아가야 한다 |

## 시험 결과 (2026-11-05, Avalonia 12.1.5, 버린 코드)

이 설계의 근거다.

| 항목 | 결과 | 설계에 준 영향 |
|---|---|---|
| 투명 창, 한글 표시 | 됨 (기본·소프트웨어 렌더링) | |
| 클릭 통과 (`WS_EX_LAYERED` + `WS_EX_TRANSPARENT`) | 됨 | 지금 방식 유지 |
| Progman 소유, 맨 아래 유지, 포커스 안 뺏음 | 됨. 메시지는 `Win32Properties.AddWndProcHookCallback` | 지금 방식 유지 |
| `Win+D` | 남음. 내용도 계속 갱신됨 | |
| 탐색기 재시작 | `TaskbarCreated` 도착. 기존 창은 사라진 Progman에 묶인 채 살아 있음. 새 창을 만들어 새 Progman에 붙이면 정상 | 재시작 때 창을 다시 만드는 지금 방식 유지 |
| 숨겼다 다시 보이기 | **확장 스타일과 소유자가 풀리고 `Opened`가 다시 옴.** 다시 적용하면 복구됨 | 보일 때마다 다시 적용 |
| 편집 모드의 투명 여백 | 마우스를 받음 | 그대로 둔다 (아래 "알려진 차이") |
| `TrayIcon` | 알림 풍선, 더블클릭 이벤트 없음 | Windows는 Win32로 직접 구현 |
| 소프트웨어 렌더링 | 시험 창 기준 개인 메모리 25.4 MB (기본 83.6 MB), GPU 드라이버 안 올림 | 소프트웨어 사용 |
| 배포 크기 | 압축 전 약 22 MB (지금 5.7 MB), GPU 라이브러리 포함 시 약 27 MB. `.pdb` 약 100 MB는 빼야 함 | 교체 때 처리 |

**시험하지 못한 것 (해당 세션에서 확인)**
- 실제 위젯의 메모리·CPU 비교 (시험 창은 글자 몇 개짜리 창이라 비교 근거가 아니다)
- 탐색기 재시작 뒤 `Win+D`
- 트레이 전체
- 글자 외곽선 (`FormattedText` 도형 함수)
- 글꼴 대체 동작

## 프로젝트 구조

```
src/MoniMS.Avalonia          새 앱. 교체 때 MoniMS.App 자리로 옮긴다
src/MoniMS.App               WPF 앱. 교체 때 지운다
src/MoniMS.Core              net10.0. 언어 리소스, 창 인터페이스 추가
src/MoniMS.Platform.Windows  Avalonia를 참조하지 않는다
src/MoniMS.Platform.Linux    Phase 3에서 필요한 빈 구현 추가
tests/MoniMS.Avalonia.Tests  ViewModel, 이미지, 화면 생성 테스트
```

- **빌드 대상:** 새 앱은 Windows에서 빌드하면 `net10.0-windows` + Platform.Windows, 리눅스에서 빌드하면 `net10.0` + Platform.Linux다. csproj에서 `IsOSPlatform`으로 나누고, OS별 등록 코드는 `#if WINDOWS`로 나눈다.
- **실행 파일 이름:** 공존 중에는 `MoniMS.Avalonia.exe`, 교체 후 `MoniMS.exe`.
- **공존 규칙:** 두 앱은 같은 데이터 폴더와 같은 단일 실행 잠금을 쓴다. 지금의 "예전 빌드 넘겨받기" 규칙이 프로세스 이름 앞부분(`MoniMS`)으로 찾으므로, 새 앱을 켜면 그보다 먼저 시작한 앱이 꺼진다.
- **새 패키지:** `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `SkiaSharp`, `Avalonia.Headless`(테스트), `Microsoft.Win32.SystemEvents`. 버전은 모두 고정하고 `THIRD-PARTY-NOTICES.md`에 적는다. `CommunityToolkit.Mvvm`, DI, Velopack은 그대로 쓴다.

## OS별 창 기능

Core에 창 핸들을 받는 인터페이스를 둔다.

```csharp
public interface IWidgetWindowPlatform
{
    /// 위젯 창으로 설정한다. Show할 때마다 부른다 (숨겼다 보이면 OS 쪽 설정이 풀린다).
    void Apply(nint handle, WidgetWindowOptions options);

    void SetClickThrough(nint handle, bool enabled);

    /// OS 창 메시지 처리. 처리했으면 결과를 돌려준다. 메시지가 없는 OS의 구현은 null만 돌려준다.
    nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam);

    /// 다른 창에 완전히 가려졌는지.
    bool IsOccluded(nint handle);

    /// 바탕화면이 다시 만들어졌을 때 (Windows: explorer 재시작).
    event EventHandler? DesktopRestarted;
}
```

- **Windows 구현:** 지금의 `DesktopPinning`, `Occlusion`, `WidgetSnapping`의 Win32 부분을 Platform.Windows로 옮기고, 핸들만 받게 고친다. `WM_WINDOWPOSCHANGING`, `WM_STYLECHANGING`, `WM_MOVING`, `TaskbarCreated`는 `ProcessMessage`에서 처리한다.
- **앱의 역할:** `TryGetPlatformHandle()`로 핸들을 얻고, `Win32Properties.AddWndProcHookCallback`으로 메시지를 넘긴다. `Win32Properties`는 Windows 외에서 동작하지 않을 수 있으므로 등록은 `#if WINDOWS` 안에 둔다.
- **`Opened`:** 숨겼다 보일 때 다시 오므로 생성 시 한 번만 할 일은 여기에 두지 않는다.
- **자석 정렬:** 계산은 이미 Core의 `WidgetSnap`에 있다. 창 좌표를 고치는 부분만 Windows 구현이 맡는다.
- **화면 크기·배율:** `MonitorMetrics`를 Avalonia `Screens`로 바꾸고, 크기 계산은 Core의 `WidgetSizing`을 그대로 쓴다.
- **셸 기능:** `ShellFiles`, `ShellIcons`, `ShellContextMenu`도 Platform.Windows로 옮긴다. 아이콘은 BGRA 픽셀 데이터로 돌려주고 앱이 Avalonia 비트맵으로 바꾼다. 우클릭 메뉴는 핸들, 경로, 화면 좌표를 받는다.
- **시스템 변경 알림:** `SystemEvents.UserPreferenceChanged`는 Platform.Windows의 `IThemeService`가 이벤트로 알리고, 해상도·배율 변경은 Avalonia `Screens.Changed`를 쓴다.

## 렌더링

Windows는 `Win32RenderingMode.Software` + `Win32CompositionMode.RedirectionSurface`, 리눅스는 소프트웨어 모드로 시작한다. 지금 위젯과 같은 방식이고 GPU 드라이버를 올리지 않는다. 이 설정은 앱 전체에 적용되는 것으로 보이므로 설정 창도 소프트웨어로 그려진다. 세션 1에서 설정 창이 눈에 띄게 느리면 멈추고 알린다.

## 화면별 교체

| 지금 | 새 앱 |
|---|---|
| XAML 창 | Avalonia XAML. 컴파일된 바인딩(12의 기본값)을 쓴다 |
| `Styles.xaml`, `Light.xaml`, `Dark.xaml` | Avalonia 스타일과 테마 사전. 색 값은 그대로 |
| `UiThemeManager` (DWM) | `RequestedThemeVariant` |
| `OutlinedText` | `FormattedText`의 도형으로 다시 작성. 되지 않으면 세션 2에서 멈추고 알린다 |
| `ImageLoader` | SkiaSharp `SKCodec`. 머리말 크기 읽기, EXIF 회전, 프레임 합성, 최대 변 2048, 프레임 1000개, 메모리 160 MB, 지연 규칙(0~10ms → 100ms)을 유지 |
| WinForms 트레이 | `ITrayIcon`. Windows는 `Shell_NotifyIcon` + Win32 메뉴, 리눅스는 Avalonia `TrayIcon` |
| `MessageBox` | 앱 안의 확인 창 |
| 파일·폴더 대화상자 | `StorageProvider` |
| ViewModel의 WPF 형식 (`Brush`, `ImageSource`, `Dispatcher`, `PointCollection`) | Avalonia 형식 |
| `InputDialog` | Avalonia 창 |

- **글꼴:** JetBrains Mono를 `avares://`로 내장한다. 정보 위젯 글꼴 선택과 프리셋 저장은 유지한다.
- **위젯 스타일:** Dark, Light, Glass와 색 값, 배경 불투명도, 외곽선 규칙은 `WidgetWindow.ApplyStyle`과 같다.
- **Velopack:** 무엇보다 먼저 실행하는 순서와, 제거할 때 자동 실행을 지우는 동작을 유지한다.

## 언어

- **리소스:** `src/MoniMS.Core/Localization/Strings.resx`(영어, 기본)와 `Strings.ko.resx`. UI 문구와 Core의 사용자 문구(프리셋 경고, 파일 이름 오류, 가동 시간, 온도 줄)를 모두 옮긴다. 진단 출력과 로그는 영어로 둔다.
- **전환:** Core의 `Localizer`가 현재 언어와 변경 이벤트를 갖고, 리소스는 이 언어를 지정해서 읽는다 (스레드의 `CurrentUICulture`에 기대지 않는다). 앱이 언어를 정하기 전까지는 영어다. 새 앱은 시작할 때 설정을 적용하고, `System`이면 시스템 언어(`CurrentUICulture`)가 `ko`로 시작할 때 한국어, 그 외에는 영어다. 없는 키는 영어로 표시한다.
- **XAML:** 인덱서 바인딩으로 쓰고, 언어가 바뀌면 `Item[]` 변경을 알려 다시 그린다.
- **코드에서 만든 문구:** ViewModel은 변경 이벤트를 받아 다시 계산한다. 트레이 메뉴는 다시 만든다.
- **설정:** `AppSettings.Language`에 `System`, `English`, `Korean`을 저장하고 기본값은 `System`이다. 값을 더하기만 하므로 `version`은 올리지 않는다. 설치된 0.5.3의 프리셋 파일에는 영향이 없다.
- **WPF 앱:** 언어를 정하지 않으므로 공존 중에도 영어로 동작한다. 기존 테스트도 한국어 Windows에서 영어를 기대한 그대로 통과한다.
- **한글 글꼴:** JetBrains Mono에 한글이 없으므로 Windows는 맑은 고딕, 리눅스는 시스템 글꼴로 넘어가게 한다.
- **번역:** Claude가 쓰고 사용자가 검토한다.

## 리눅스 (이번 범위)

- 아직 구현이 없는 서비스는 `AddLinuxPlatform()`에 빈 구현을 등록한다: 배경화면, 테마, 바탕화면 아이콘, 음악 세션, 음량, 자동 실행, 창 플랫폼. 파일 이름 비교는 기존 `NaturalNameComparer`를 쓴다.
- 파일 위젯의 셸 기능처럼 인터페이스가 없는 부분은 새 인터페이스 뒤로 옮기고 리눅스는 빈 구현으로 둔다.
- `LinuxPlatformCapabilities`를 만들고, 안 되는 기능은 설정 창에서 숨긴다.
- **단일 실행:** 이름 있는 `EventWaitHandle`은 리눅스에서 쓸 수 없는 것으로 보여 세션 1에서 확인한다. 리눅스는 데이터 폴더의 잠금 파일로 중복 실행만 막고, 두 번째 실행은 조용히 끝낸다. 실행 중인 창을 띄우는 기능은 Phase 5 이후다.
- `MoniMS.Diagnose`는 교체 때 `MoniMS --diagnose`로 합치고 지운다.

## 진행

세션이 끝날 때마다 Windows 빌드·테스트가 통과하고 WPF 앱이 계속 실행되어야 한다.

| 세션 | 내용 | 끝났을 때 확인 |
|---|---|---|
| 1 | 앱 뼈대, DI, `IWidgetWindowPlatform`, 언어, 테마, 설정 창 | 언어 바로 전환, WPF 설정 창과 나란히 비교, WSL에서 창 뜸 |
| 2 | 정보 위젯, 사진 위젯, GIF | 메모리·CPU를 WPF와 비교, 클릭 통과, `Win+D`, 탐색기 재시작 |
| 3 | 음악 위젯, 파일 위젯 | Spotify·YouTube, 복사·이동·휴지통·이름 바꾸기·끌어 놓기·셸 메뉴 |
| 4 | 트레이, 프리셋 미리보기, 업데이트, 교체, WPF 삭제, 문서, CI, `release.yml` | `DEVELOPMENT.md` 기능 목록 전체, 설치 파일과 0.5.3에서 업데이트 |

세션 수는 추정이다. 세션 안에서 끝나지 않으면 다음 세션으로 넘기고, 순서는 바꾸지 않는다.

**교체 때 하는 일**
- 새 앱을 `src/MoniMS.App`으로 옮기고 이름을 `MoniMS`로 바꾼다.
- 배포 설정을 고친다: 배포본에서 `.pdb`를 빼고, `release.yml`과 `DEVELOPMENT.md`의 `--framework`를 Desktop Runtime(`net10.0-x64-desktop`)에서 일반 .NET Runtime으로 바꾼다. 정확한 값은 Velopack으로 확인한다. `PublishReadyToRun`은 유지한다.
- `THIRD-PARTY-NOTICES.md`에서 WPF를 뺀다.
- `README`, `DEVELOPMENT.md`, `LINUX_PORT_PLAN.md`, `CHANGELOG.md`를 고친다.

## 테스트

- **새 테스트 프로젝트 `tests/MoniMS.Avalonia.Tests`:**
  - ViewModel: 위젯 값 표시, 온도 줄, 언어 변경 시 다시 계산
  - `ImageLoader`: 테스트 안에서 만든 작은 이미지로 EXIF 회전, GIF 합성, 지연 규칙, 손상 파일
  - `Avalonia.Headless`: 모든 창이 오류 없이 만들어지는지
- **Core 테스트:**
  - 모든 키가 두 언어에 있는지, 자리표시자(`{0}`)가 일치하는지
  - 언어 선택 규칙, 없는 키의 처리
- **Platform.Windows 테스트:** 옮긴 코드의 기존 테스트 유지, 핸들을 받는 부분은 임시 창으로 시험한다.
- **수동 확인:** 세션마다 위 표의 항목. 화면은 WPF 앱과 캡처를 나란히 비교한다.

테스트가 없는 XAML 모양은 수동 확인에 의존한다.

## 오류 처리

- 창 플랫폼 호출이 실패해도 앱은 멈추지 않고 로그를 남긴다. 위젯이 일반 창처럼 보일 수는 있다.
- 없는 번역은 영어로 보여 준다.
- 이미지 디코딩 실패는 지금처럼 null을 돌려준다.
- `settings.json`의 모르는 언어 값은 `System`으로 본다.

## 알려진 차이와 위험

- **편집 모드의 투명 여백:** 창 가장자리 8 DIP의 투명한 부분도 마우스를 받는다. 편집 모드에서만 나타나고 끌어 옮기기에 지장이 없어서 그대로 둔다.
- **글자 렌더링:** WPF와 픽셀 단위로 같지 않다.
- **배포 크기:** 압축 전 약 4배가 된다. 리눅스로 가려면 피할 수 없다.
- **메모리·CPU:** 실제 위젯으로 재기 전에는 모른다. 세션 2에서 지금 앱보다 크게 나빠지면 멈추고 알린다.
- **업데이트:** `--framework` 값이 바뀌면 이미 설치한 사용자의 업데이트 경로가 달라질 수 있어서 세션 4에서 실제 설치 파일로 시험한다.
- **파일 위젯:** 약 1,600줄이고 셸과 긴밀하게 묶여 있어 가장 오래 걸릴 수 있다.

## 하지 않는 것

- 새 기능. 언어 변경과 Phase 2의 온도 줄 외에는 0.5.3과 같게 만든다.
- 위젯 기본 높이 변경.
- 리눅스 위젯 고정, 배경화면, 음악, 파일 위젯 (Phase 4~6).
- 리눅스 CI와 AppImage (Phase 7).
- WPF 앱의 번역.
