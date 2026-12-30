# 리눅스 지원 계획 (Linux port plan)

MoniMS를 Windows와 리눅스에서 같이 돌아가게 만드는 작업 계획입니다. 단계(Phase)마다 Claude Code 세션 하나로 진행하고, 끝나면 이 문서의 체크박스를 갱신합니다.

기준 버전: 0.5.3 (2026-10-14)

## 목표와 원칙

- **목표:** 리눅스(X11 + KDE Plasma 우선)에서 정보·사진·파일·음악 위젯, 프리셋, 트레이, 자동 업데이트가 동작한다. Windows 기능은 하나도 잃지 않는다.
- **UI는 하나로:** WPF를 **Avalonia**로 옮기고 Windows도 Avalonia로 통일한다. WPF와 Avalonia를 동시에 유지하지 않는다. 단, Phase 3 동안만은 옮기는 중에도 Windows 앱이 계속 돌아가야 하므로 둘이 공존하고, 교체 때 WPF를 지운다.
- **OS별 코드는 인터페이스 뒤로:** 공통 로직은 `MoniMS.Core`(`net10.0`), Windows 전용은 `MoniMS.Platform.Windows`(`net10.0-windows`), 리눅스 전용은 `MoniMS.Platform.Linux`(`net10.0`)에 둔다. 앱은 실행 중인 OS에 맞는 구현을 DI로 등록한다.
- **단계마다 Windows가 그대로 동작해야 한다.** 각 단계 끝에 Windows에서 빌드·테스트·실행 확인.
- **리눅스에서 안 되는 기능은 숨긴다.** 오류를 내거나 빈 화면을 보여 주지 않고, 설정 창에서 "Not available on Linux" 같은 안내와 함께 비활성화한다.
- 작업 브랜치: `linux-port`. 단계마다 커밋. 릴리스와 `main` 병합은 모든 단계가 끝나고 사람이 직접 한다.

## 리눅스 화면 방식에 따른 제약

| 환경 | 바탕화면 고정·클릭 통과 | 위젯 위치 지정 |
|---|---|---|
| X11 (모든 데스크톱) | 가능: `_NET_WM_WINDOW_TYPE_DESKTOP` 또는 `_NET_WM_STATE_BELOW` + skip taskbar/pager, 입력 영역은 XShape로 비움 | 가능 |
| Wayland + KDE / Hyprland / Sway | 가능: wlr **layer-shell** (background/bottom 레이어), 입력 영역 비우기 | 화면 가장자리 기준 anchor + margin으로 |
| Wayland + GNOME | 불가 (layer-shell 미지원) | 불가 → 일반 창으로 띄우고 안내 |

## 바꿔야 할 부분 (0.5.3 기준)

| 영역 | 지금 (Windows) | 리눅스 대안 | 난이도 | 단계 |
|---|---|---|---|---|
| 프로젝트 구조 | 전부 `net10.0-windows` | Core `net10.0` + Platform.Windows / Platform.Linux | 중 | 1 |
| CPU 사용률 | `SystemInfo/CpuUsageProvider` (성능 카운터) | `/proc/stat` | 하 | 2 |
| 메모리 | `GlobalMemoryStatusEx` | `/proc/meminfo` | 하 | 2 |
| GPU 사용률 | `SystemInfo/GpuUsageProvider` (GPU Engine 카운터) | AMD `/sys/class/drm/card*/device/gpu_busy_percent`, NVIDIA NVML(`libnvidia-ml.so`), Intel은 없으면 "N/A" | 상 | 2 |
| 하드웨어·OS 정보 | `SystemInfo/StaticInfoReader` (레지스트리) | `/etc/os-release`, `/proc/cpuinfo`, `/sys/class/dmi/id/*`, `/sys/class/drm` | 하 | 2 |
| 디스크·네트워크·가동 시간 | .NET 기본 API | 거의 그대로, 가상 파일시스템(tmpfs, squashfs, overlay 등) 걸러내기 | 하 | 2 |
| **온도·팬 (새 기능)** | 없음 | 리눅스 `/sys/class/hwmon` (권한 불필요) / Windows LibreHardwareMonitor (관리자 권한) | 중 | 2, 8 |
| 위젯 고정·클릭 통과 | `App/Interop/DesktopPinning` (Progman, `WS_EX_TRANSPARENT`) | X11 창 속성 + XShape / Wayland layer-shell | **상** | 4 |
| 모니터·배율 | `App/Interop/MonitorMetrics` | Avalonia `Screens` API | 하 | 3 |
| 위젯 자석 정렬 | `App/Interop/WidgetSnapping` | 계산은 Core로 옮겨 재사용, 창 좌표만 Avalonia | 중 | 3 |
| 가려지면 GIF 멈춤 | `App/Interop/Occlusion` (DWM) | X11만 가능, Wayland는 기능 끔 | 중 | 4 |
| 배경화면 | `Desktop/WallpaperService` (`IDesktopWallpaper` COM) | GNOME `gsettings`, KDE D-Bus(`org.kde.PlasmaShell.evaluateScript`), XFCE `xfconf-query` | 중 | 5 |
| 다크 모드·강조색 | `Desktop/ThemeService` (레지스트리) | GNOME `org.gnome.desktop.interface color-scheme`/`accent-color`, KDE `plasma-apply-colorscheme` | 중 | 5 |
| 바탕화면 아이콘 배치 | `Desktop/DesktopIconService` (ListView) | **리눅스에서는 지원 안 함** (프리셋 항목 숨김) | — | 5 |
| 파일 위젯 | `App/Interop/ShellContextMenu`, `ShellFiles`, `ShellIcons` | 우클릭 메뉴 직접 구현, freedesktop 아이콘 테마 + shared-mime-info, `gio trash`, `xdg-open`, `text/uri-list` 끌어 놓기 | 상 | 6 |
| 음악 위젯 | `Media/MediaSessions` (WinRT GSMTC), `Media/AudioVolume` (Core Audio) | MPRIS (D-Bus, Tmds.DBus), 앱별 음량은 PipeWire/PulseAudio (`pactl`) | 중 | 6 |
| 트레이 아이콘 | `App/Services/TrayIconService` (WinForms `NotifyIcon`) | Avalonia `TrayIcon` (GNOME은 AppIndicator 확장 필요) | 하 | 3 |
| 라이트/다크 창 | `App/Services/UiThemeManager` (DWM) | Avalonia `RequestedThemeVariant` | 하 | 3 |
| 시작 시 자동 실행 | `Settings/StartupRegistration` (Run 키) | `~/.config/autostart/moniMS.desktop` | 하 | 5 |
| 데이터 폴더 | `AppPaths` (`%APPDATA%\MoniMS`) | `Environment.SpecialFolder.ApplicationData` → `~/.config/MoniMS` | 하 | 1 |
| 배포·업데이트 | Velopack Setup.exe | Velopack AppImage (`vpk pack` on Linux), release.yml에 Ubuntu 작업 추가 | 중 | 7 |
| 테스트 | 테스트 프로젝트 `net10.0-windows`, Windows 경로 테스트 13개 | Core 테스트 `net10.0`, OS 전용 테스트 분리 | 하 | 1 |
| **언어 변경 (새 기능)** | UI 문구가 XAML·코드에 영어로 직접 | `.resx` 리소스(en, ko) + 실행 중 전환 | 중 | 3 |

## 테스트 환경

| 환경 | 쓰는 단계 | 용도 | 한계 |
|---|---|---|---|
| WSL2 (Ubuntu 24.04 + WSLg) | 1~3 | 빌드·테스트, 창이 뜨는지 확인 | 실제 바탕화면 셸 없음 |
| VMware Workstation Pro + Kubuntu VM | 4~ | KDE Plasma에서 위젯 고정·클릭 통과, X11·Wayland 확인 | 실제 GPU·센서 값 없음 |

- **WSL2 준비:** .NET SDK는 `~/.dotnet`에 사용자 설치(`dotnet-install.sh --channel 10.0`)해서 Windows와 SDK 대역을 맞춘다. PATH는 `~/.profile`에 있으므로 명령을 바깥에서 실행할 때는 `bash -l`을 쓴다.
- **WSL2 저장소 위치:** `~/moniMS`(ext4)에 클론해서 쓴다. `/mnt/c`에서 직접 빌드하면 Windows 쪽 `bin/`·`obj/`와 충돌하고 느리다. `origin`은 Windows 쪽 저장소이고, 커밋은 `git fetch`로 받는다.
- **VM 준비:** Phase 4 시작 때 설치한다. X11과 Wayland를 둘 다 시험해야 하므로 두 세션을 모두 쓸 수 있는 Kubuntu 버전을 그때 골라 여기에 적는다.
- **남는 한계:** 두 환경 모두 실제 GPU 사용률과 온도·팬 값을 읽기 어렵다. Phase 2의 파서는 가짜 `/proc`, `/sys`로 테스트하고, 실제 값 확인은 실제 리눅스 PC가 생기기 전까지 미검증으로 표시한다.

## 단계

### Phase 0. 준비
- [x] `linux-port` 브랜치 생성
- [x] 리눅스 테스트 환경 정하기: 빠른 확인은 WSL2(Ubuntu, WSLg), 실제 바탕화면 동작은 VM 또는 실제 PC (KDE Plasma 권장) → 아래 "테스트 환경" 참고

### Phase 1. 구조 분리 (동작 변화 없음)
- [x] `MoniMS.Core`를 `net10.0`으로. Windows API를 쓰는 코드(`Interop/`, `Desktop/*Service`, `SystemInfo/*Provider`, `StaticInfoReader`, `Media/MediaSessions`·`AudioVolume`·`MediaApps`의 Windows 부분, `Settings/StartupRegistration`)를 새 `MoniMS.Platform.Windows`로 이동
- [x] Core에 인터페이스 정의 (예: `ICpuUsageSource`, `IGpuUsageSource`, `IMemoryInfoSource`, `IStaticInfoSource`, `ISensorSource`(온도·팬, 이번엔 빈 구현), `IMediaSessionSource`, `IAudioVolumeControl`, `IStartupRegistration`). 기존 `IWallpaperService`, `IThemeService`, `IDesktopIconService`는 유지
- [x] 각 기능이 지원되는지 알려 주는 `IPlatformCapabilities` (예: `SupportsDesktopIcons`, `SupportsPerAppVolume`)
- [x] App의 DI 등록을 OS별로 (`OperatingSystem.IsWindows()`)
- [x] 테스트: OS 무관 테스트는 `MoniMS.Core.Tests`(`net10.0`), Windows 전용은 `MoniMS.Platform.Windows.Tests`
- [x] 완료 조건: Windows에서 `dotnet build`·`dotnet test` 통과, 앱 실행 시 0.5.3과 똑같이 동작. 리눅스에서 `dotnet build src/MoniMS.Core` 와 `dotnet test tests/MoniMS.Core.Tests` 통과

위 목록 말고 Phase 1에서 함께 고친 Windows 의존:
- 파일 이름 정렬: `StrCmpLogicalW` 호출을 `IFileNameComparer`로 분리. Windows는 `ShellNameComparer`(같은 함수), 다른 OS용 `NaturalNameComparer`는 Core에 있음
- `PresetService`: `SetApartmentState`를 Windows에서만 호출 (리눅스에서는 예외가 남)
- `SystemMonitor.ReadDisks`: `UnauthorizedAccessException`이 나는 드라이브도 건너뜀 (리눅스의 권한 없는 마운트 때문에 측정이 멈추지 않도록). Windows에도 적용되는, 이 단계의 유일한 동작 변경이다. 전에는 그런 드라이브가 있으면 디스크를 읽는 틱의 정보가 통째로 빠졌다

뒤 단계로 넘긴 것:
- Phase 2 (완료): `SystemMonitor`에 `ISensorSource` 연결
- Phase 6: `FileTransferRules`의 대소문자 무시 경로 비교와 `SameDrive`, `FolderReader.ValidateName`의 Windows 규칙(예약 이름 등)을 리눅스에 맞게 처리

### Phase 2. 리눅스 시스템 정보 + 온도
- [x] `MoniMS.Platform.Linux` 프로젝트: CPU(`/proc/stat`), 메모리(`/proc/meminfo`), GPU(AMD sysfs, NVIDIA NVML, 없으면 null), 정적 정보, 디스크 필터
- [x] 온도·팬 `ISensorSource`: 리눅스 `/sys/class/hwmon/hwmon*/temp*_input`·`temp*_label`·`fan*_input` (coretemp, k10temp, amdgpu, nvme 등). CPU 패키지 온도와 GPU 온도를 골라내는 규칙
- [x] 모든 파서는 루트 경로를 인자로 받아 가짜 `/proc`, `/sys` 폴더로 테스트
- [x] 정보 위젯에 온도 줄 추가 (지원 안 되면 숨김). 이 단계에서는 WPF UI에 최소한으로
- [x] 완료 조건: 리눅스(WSL2 포함)에서 콘솔 진단 명령(`MoniMS --diagnose` 같은)이나 테스트로 값 확인. Windows 동작 그대로

위 목록과 달라진 점:
- 진단 명령은 `MoniMS --diagnose`가 아니라 별도 콘솔 프로젝트 `src/MoniMS.Diagnose`다. WPF 앱은 리눅스에서 실행되지 않기 때문이다. 실행: `dotnet run --project src/MoniMS.Diagnose`
- 디스크 목록도 OS마다 달라서 `IDiskSource`를 새로 만들었다. Windows 쪽 코드는 `SystemMonitor`에서 `WindowsDiskSource`로 그대로 옮겼다
- GPU 절전 규칙을 추가했다. 자는 GPU의 값을 읽지 않고, 절전을 쓰는 NVIDIA 카드(`power/control`이 `auto`)는 NVML 연결을 읽을 때마다 닫는다

WSL2에서 확인한 것: OS, 커널, CPU 이름, CPU 사용률(`/proc/stat` 직접 계산과 비교), 메모리, 디스크(`df`와 비교, `/`만 표시), 네트워크, 가동 시간(`/proc/uptime`과 비교), 실제 심볼릭 링크 폴더 열거, GPU·보드·센서가 없을 때의 표시.

**미검증** (실제 리눅스 PC가 생기면 진단 명령으로 확인):
- 실제 GPU 사용률과 VRAM, `pci.ids`의 실제 GPU 이름
- 실제 온도·팬 값과 CPU·GPU 대표 온도 선택 규칙. 지금은 일반적으로 알려진 드라이버 이름과 라벨로 만든 가짜 폴더로만 테스트했고, 실제 기기의 출력과 비교한 적이 없다
- NVML 호출 전체. 진짜 `libnvidia-ml.so.1`로 실행한 적이 없고, 라이브러리가 없을 때의 동작만 확인했다
- GPU 절전 규칙. 노트북의 외장 GPU로 확인한 적이 없다

온도 줄의 모양은 임시 가짜 값으로 Windows에서 확인했다. 드라이브 3개일 때 위젯 높이 안에 들어오고, 드라이브가 더 많으면 넘칠 수 있다. Windows는 센서가 없어서 지금은 줄이 나타나지 않는다.

뒤 단계로 넘긴 것:
- Phase 3: 앱에 `AddLinuxPlatform()` 연결, 진단 명령을 `MoniMS --diagnose`로 옮기기, 위젯 기본 높이 다시 보기. `StaticInfo`는 UI 스레드에서 처음 읽힐 수 있는데 리눅스는 `pci.ids`와 NVML을 읽으므로 시작이 느려지지 않는지 확인 (연결과 `--diagnose`는 Phase 3에서 했다)
- Phase 5·6: `IPlatformCapabilities`의 리눅스 구현

### Phase 3. UI를 Avalonia로 이전 + 언어 변경
- [x] Avalonia 12.1.5 프로젝트로 새 앱(`MoniMS.App`을 교체), MVVM·DI·CommunityToolkit 유지
- [x] 순서: 설정 창 → 정보 위젯 → 사진 위젯(GIF 포함) → 음악 위젯 → 파일 위젯 → 트레이 → 미리보기
- [x] 문구를 `.resx`(영어 기본, 한국어)로 옮기면서 화면을 이전. 설정 → General에 Language(System / English / 한국어), 바꾸면 바로 적용
- [x] JetBrains Mono 내장, 라이트/다크, 위젯 스타일(Dark/Light/Glass), 화면 비율 크기(`WidgetSizing`) 유지
- [x] Windows 전용 창 기능(바탕화면 고정, 클릭 통과, 가려짐 감지, Shell 메뉴)은 Platform.Windows에서 창 핸들을 받는 인터페이스로 (Platform.Windows는 Avalonia를 모르고, 앱이 `TryGetPlatformHandle()`로 얻은 핸들을 넘긴다)
- [x] WPF·WinForms 참조 제거
- [x] 완료 조건: Windows에서 0.5.3의 모든 기능이 같은 모양·동작으로 됨 (DEVELOPMENT.md의 기능 목록으로 확인)

설계: [Phase 3 설계](superpowers/specs/2026-11-05-phase3-avalonia-design.md). 세션 4개로 나눠 진행한다 (추정이며, 끝나지 않으면 다음 세션으로 넘긴다).

| 세션 | 내용 |
|---|---|
| 1 | 앱 뼈대, DI, 창 인터페이스, 언어, 테마, 설정 창 |
| 2 | 정보 위젯, 사진 위젯, GIF |
| 3 | 음악 위젯, 파일 위젯 |
| 4a | 트레이, 알림, 화면 오류 창, 프리셋 미리보기, 큰 그림 상한, 세션 3에서 넘긴 작은 수정 |
| 4b | 새 앱으로 `MoniMS.App`·`MoniMS.exe` 교체, WPF 삭제, `MoniMS.Diagnose`를 `--diagnose`로 합치기, CI·`release.yml`, 0.5.3에서 설치 파일 업데이트 시험, 문서·CHANGELOG |

**세션 1 완료** (커밋 범위: `6318bc9` 이후 세션 1 커밋 전부, 최종 검토 수정 포함)
- Core 언어 기능과 리소스
- `IWidgetWindowPlatform`과 Windows 구현, 리눅스 빈 구현
- Avalonia 앱 뼈대 (단일 실행, 소프트웨어 렌더링, JetBrains Mono)
- 공통 스타일
- 창 없는 위젯 컨트롤러
- 설정 창 6개 탭과 언어 바로 전환

실제 화면 비교 결과 (Windows, 175%, 다크)
- 탭 6개의 배치와 색이 WPF와 맞는다. 다음 차이를 고쳤다: 색 고르기 버튼, 탭 안 강조색 글자, WPF식 슬라이더, 창 바깥 크기 820×600, 위젯 스타일 이름 번역, 탭 접근성 이름.
- 일부러 다르게 둔 점: 프리셋 미리보기는 이름·항목·안내만 (세션 4), 폴더 아이콘 없음 (세션 3), 더블클릭은 항목 위에서만 적용, 리눅스에서 안 되는 항목과 아이콘 경고 숨김, 색 표 팝업 페이드 없음.

실제 앱에서 확인한 것 (Windows)
- 설치된 앱을 정상 종료하고 넘겨받는다.
- 같은 빌드를 두 번째로 실행하면 바로 끝난다.
- 예전 WPF 빌드를 실행하면 새 앱 창을 띄우고 끝난다.
- 시스템 언어가 한국어면 한국어로 시작하고, 실행 중 언어 전환이 바로 적용·저장된다.
- 임시 프리셋을 저장(체크 뺀 항목 제외)·적용·삭제(확인 창)했다.

WSL2 확인
- Windows·WSL 모두 Core 192, Linux 130 테스트 통과. Avalonia는 최종 검토 수정 뒤 Windows에서 112 (WSL은 수정 전 102 확인). 창이 뜨고, 리눅스에서 안 되는 항목이 숨겨진다.
- `LANG=ko_KR.UTF-8`이면 한국어로 시작한다. 다만 WSL에 한글 글꼴이 없어 한글과 "＋"가 네모로 보인다. 한글 글꼴이 있는 리눅스에서 대체 글꼴로 보이는지는 **미검증**이고, Phase 4 KDE 가상 머신에서 확인한다.
- 데이터 폴더 버그를 찾아 고쳤다: `~/.config`가 없으면 데이터 폴더가 현재 폴더 기준 상대 경로 `MoniMS`가 되던 문제 (`AppPaths`).

세션 2로 넘길 것
- 위젯 창을 띄우는 쪽이 창 기능 실패를 로그로 남긴다.
- 탐색기 재시작 알림이 창마다 와도 한 번만 다시 만든다.
- 위젯 창은 기본 창 스타일(배경·글자색·글꼴 크기)을 직접 덮어쓴다.
- 사진 위젯의 `WorkArea`를 실제 화면으로 연결한다.
- `WindowsWidgetWindowPlatform.Apply`가 항상 `WS_EX_LAYERED`를 더하는데, 실제 Avalonia 위젯 창이 그대로 그려지는지 확인한다 (WPF는 `AllowsTransparency`로 이미 layered였다).
- 사진 위젯 `WorkArea`가 아직 1920×1080 기본값이라, 지금 사진을 고르면 그 기준 크기가 공유 설정에 저장된다 (세션 2에서 실제 화면 연결).
- 사진 크기 읽기의 EXIF 회전과 실패 로그.
- `Win32Properties` 훅이 null을 돌려주면 기본 처리를 계속한다.
- 창 크기 806×564는 175%에서 잰 값이므로 100%·125%에서 바깥 크기를 확인한다.

세션 4로 넘길 것
- 대화상자의 소유 창이 없을 때 결과가 버려지는 문제
- 화면 오류 시 사용자에게 보이는 알림 (WPF는 메시지 상자)
- 새 앱 테스트 실행 파일과 진단 프로그램이 "예전 빌드 넘겨받기"에 걸리는 이름 문제 (교체 때)

알려진 작은 차이
- 리눅스 파일 선택기에서 사진 확장자가 대소문자를 구분할 수 있다.
- 탐색기 재시작 뒤 `Win+D`는 미검증이다. → 세션 2에서 확인함 (아래).

**세션 2 완료** (계획: [세션 2 계획](superpowers/plans/2026-11-07-phase3-session2-info-image-widgets.md), 커밋 `b4a9eeb` 이후 세션 2 커밋 전부)
- Core: WPF가 저장한 DIP 위치 ↔ Avalonia 픽셀 변환(`WidgetPlacement`), 비율을 지키는 크기 조절 계산(`WidgetResize`)
- 창 플랫폼: 위젯 자석(`WM_MOVING`), 화면 잠금·강조색 변경 알림(`SystemEvents`), 탐색기 재시작 알림을 2초 안에 한 번만, 레이어드 창에 불투명 속성 넣기
- 사진 불러오기: SkiaSharp `SKCodec` (EXIF 회전, GIF 합성, WPF와 같은 크기·메모리 규칙). TIFF는 Windows에서만 WIC로 읽는다 (리눅스는 "열 수 없음" 안내)
- 글자 외곽선(`OutlinedText`), 정보 위젯 view model과 위젯 문구의 영어·한국어
- 위젯 창 연결(`WidgetWindowHost`), 정보 위젯 창, 사진·GIF 위젯 창. 사진 크기 조절은 포인터 이벤트로 직접 한다 (리눅스에서도 쓰도록)

실제 앱 비교 (Windows 11, 2880×1800 175%, 정보 위젯 + 사진 위젯, 설정 창 닫음, 1분 뒤 1분 평균)

| 조건 | WPF 0.5.3 설치본 | 새 앱 (Debug 빌드) |
|---|---|---|
| 정지 사진: CPU / 개인 메모리 | 0.31% / 86.9 MB | 0.49% / 62.3 MB |
| GIF 12프레임: CPU / 개인 메모리 | 0.54% / 96.6 MB | 0.54% / 69.2 MB |

- 모양: 정보 위젯 배치·색·글꼴과 사진 위젯 크기·둥근 모서리가 같다. 그래프 오른쪽 끝은 아직 3 px 덜 찬다 (175%, WPF 903 px, 새 앱 900 px. Canvas에 `UseLayoutRounding="False"`를 넣기 전에는 897 px). 선은 WPF보다 조금 얇아 보인다. Skia가 약 0.36 px 가로선을 더 옅게 안티앨리어싱하기 때문이고, 마크업과 선 굵기 값은 WPF와 같다.
- 비교 범위: 사용자의 현재 설정(정보 위젯 스타일·투명도, 한국어 UI)으로만 비교했다.
- 바탕화면: `Win+D` 뒤에도 남는다. 클릭은 아래 바탕화면(Progman)으로 간다. 탐색기 재시작 뒤 두 위젯이 각각 한 번만 다시 만들어지고, 그 뒤 `Win+D`·클릭 통과도 그대로다.
- 설정 파일: 새 앱을 돌려도 `"language"` 한 줄 외에는 바뀌지 않았다. 시험 뒤 `settings.json`과 `images` 폴더를 백업으로 되돌렸다.

세션 1에서 넘긴 항목의 결과
- 창 기능 실패 로그: `WidgetWindowHost`가 모든 플랫폼 호출의 예외를 경고로 남긴다.
- 탐색기 재시작 알림 중복: 플랫폼이 2초 안의 알림을 한 번으로 줄인다. 실제로 위젯마다 한 번씩 다시 만들어졌다.
- 위젯 창이 기본 창 스타일을 직접 덮어쓴다.
- 사진 위젯 `WorkArea`: 지웠다. 주 화면 작업 영역을 창의 `Screens`에서 읽는다.
- `WS_EX_LAYERED`: **그대로는 위젯이 보이지 않았다.** 레이어드 속성이 없는 창에 불투명 속성(`SetLayeredWindowAttributes` 255)을 넣어 고쳤다.
- 사진 크기 읽기의 EXIF 회전과 실패 로그: 넣었다.
- `Win32Properties` 훅이 null을 돌려주면 기본 처리를 계속한다.
- 설정 창 100%·125% 바깥 크기: 배율을 바꿔야 해서 하지 않았다 (사용자와 합의). 교체(세션 4) 때 확인한다.

WSL2 확인
- Core 212, Linux 131, Avalonia 214 테스트 통과. 새 앱은 리눅스에서 오류 없이 빌드된다 (솔루션 전체 빌드의 오류 2개는 기존처럼 Windows 전용 CsWinRT 단계).
- 정보 위젯이 일반 창으로 뜨고 값이 갱신된다. 카드 바깥이 검게 나오는 것은 WSLg에 창 투명 처리가 없어서다 (Phase 4).

세션 2의 임시 상태
- 트레이가 없다. 설정 창을 닫으면 앱이 끝나고, `--background`면 위젯만 띄운다 (세션 4).
- 정보 위젯 편집 안내가 WPF 문구 그대로 "트레이 메뉴에서 마치기"다 (세션 4).

**미검증**
- 편집 모드에서 직접 끌어서 하는 자석 정렬과 사진 위젯 왼쪽·위 가장자리 크기 조절 (떨림 가능성). 실제로 끌어 보지 않았고, 자석 계산은 Windows 테스트로만 확인했다.
- 두 위젯을 실제로 끌어 옮긴 뒤 WPF 앱과 새 앱이 설정 파일을 주고받는 왕복 (끌어 보지 않았다).
- 정보 위젯의 어두운·밝은·유리 스타일, 투명도 0.3 외곽선, 글꼴 변경, 편집 모드의 실제 모습 (현재 설정으로만 비교했다).
- 창이 GIF를 가릴 때(최대화) 재생 멈춤과 화면 잠금 때 멈춤 (테스트로만 확인했다).
- 배율이 다른 모니터로 옮길 때의 크기 다시 맞추기 (두 번째 모니터가 있어야 한다).
- WSL에서 GIF 재생 화면 (리눅스에서 GIF 해석 테스트는 통과).

알려진 작은 차이
- 아주 큰 PNG·BMP(예: 20000×20000)는 줄이기 전에 원래 크기로 해석해서 순간 메모리가 크다. WPF는 줄이면서 읽었다.
- 리눅스에서는 TIFF를 열 수 없다.

세션 3·4로 넘길 것
- 설정 창이 닫힐 때의 종료 처리가 앱 종료 중에 다시 불릴 수 있다 (`ManagerClosed` → `Shutdown`). 세션 4 트레이에서 종료 흐름을 다시 만들 때 정리한다.
- 그래프 오른쪽 끝의 남은 3 px. `Viewbox` 안쪽 컨테이너도 크기를 올림해서 Canvas가 가운데로 밀리는 것으로 보인다 (미확인). `UseLayoutRounding="False"`를 Canvas 대신 `Viewbox`에 두고 픽셀로 재 본다.
- 교체(세션 4) 전에 아주 큰 PNG·BMP를 줄이면서 읽게 하거나 픽셀 수 상한을 둔다.
- 다음 수동 확인 때 위 **미검증**의 끌기 항목(자석, 왼쪽·위 크기 조절, WPF와의 설정 왕복)을 함께 본다.
  → 세션 3에서 일부 확인함: 직접 끌어 옮기기는 됨(저장 시점 버그를 찾아 고침). 자석, 왼쪽·위 크기 조절, 설정 왕복은 아직이다.

**세션 3 완료** (계획: [세션 3 계획](superpowers/plans/2026-11-09-phase3-session3-media-file-widgets.md), 커밋 `f00b531`부터 `0489371`까지)
- Core: 파일 위젯의 셸 기능을 `IFileShell`(열기, 복사·이동·삭제, 클립보드, 속성, 관련 메뉴)과 `IFileIconSource`(아이콘 픽셀)로 뒤집었다. 위젯 크기 조절 계산에 `WidgetResize.FreeRect` 추가
- Platform.Windows: `WindowsFileShell`, `WindowsFileIconSource`. 클립보드는 `Preferred DropEffect`를 쓰고, 클립보드 전용 메시지 창을 소유 창으로 쓴다
- 새 앱 공통: `WidgetControllerBase`(창 만들기·닫기·설정 반영), `WidgetEditDrag`(편집 모드 끌기·크기 조절), `DelayedSave`(끝난 뒤 저장). 사진 위젯 창이 이쪽으로 옮겨 갔다. `Info`·`Image` 컨트롤러는 그대로 둔다
- 음악 위젯: `MediaWidgetViewModel`, `MediaWidgetWindow`, `MediaWidgetController` (재생·이전·다음, 시간 막대, 음량·음소거와 휠, 플레이어 전환, 앱별 음량)
- 파일 위젯: `FileWidgetViewModel`, `FileIconCache`, `FileWidgetActions`(열기, 복사·잘라내기·붙여넣기, 이름 바꾸기, 새 폴더, 삭제), `FileMenuBuilder`(오른쪽 단추 메뉴), `FileWidgetWindow`(Input·Menu·Drop으로 나눈 partial)와 끌어 놓기
- 리눅스: `IFileShell`·`IFileIconSource`의 빈 구현과 `SupportsFileActions=false`. 폴더 보기·이동·정렬만 되고 나머지는 숨기거나 무시한다

WPF와 일부러 다르게 한 점
- 구조: 데이터 트리거 대신 `DataTemplate` 안의 클래스·`Opacity` 바인딩, `ColumnDefinition` 바인딩 대신 확장자 칸 `Width` 바인딩, `ImageBrush` 대신 `Image`, `ContextMenuOpening` 대신 `ContextRequested`와 코드에서 만든 메뉴, `Keyboard.Modifiers` 대신 창이 키·포인터 이벤트에서 기억한 수정 키, `MessageBox` 대신 `IDialogService`
- 시간 막대: Avalonia 슬라이더는 누른 채 끌면 값이 계속 바뀌어서, 누를 때 `BeginSeek`, 뗄 때 `EndSeek`로 한 번만 옮긴다
- 끌어 놓기: `DoDragDropAsync`와 `IStorageItem`을 쓴다. 경로가 없는 항목이 섞인 끌기는 받지 않는다
- 폴더가 비어 있어도 붙여넣기·새 폴더·끌어 놓기가 된다. 0.5.3은 빈 폴더에서 이 셋이 막히는 버그가 있었고, 한 줄로 고칠 수 있어서 같이 고쳤다
- 메뉴의 Delete 단축키 표시가 "Delete"다 (WPF는 "Del")
- 도구 모음 단추 폭이 WPF보다 약 2 DIP 넓다 (아래)

실제 앱 비교 (Windows 11, 2880×1800 175%, 설정은 같게 해서 0.5.3과 새 앱을 캡처)
- 위치와 크기가 같다: 음악 위젯 630×281 (1142, 644), 파일 위젯 775×612 (997, 22).
- 음악 위젯은 모양이 같다.
- 파일 위젯은 처음에 도구 모음 단추가 약 35 DIP(WPF 30)이라 주소 상자가 213 px에서 시작했다(WPF 179 px). 정렬 화살표도 "Name" 바로 옆(323 px)에 있었다(WPF는 칸 오른쪽 끝, 565 px). 고친 뒤 화살표는 565 px로 같아졌고, 주소 상자는 183 px로 WPF보다 4 px(약 2 DIP) 오른쪽이다. 위로 단추 글리프도 2 px 오른쪽이다. 글리프·글자 그리는 배율 차이로 보고 고치지 않았다.
- 한국어 UI(시스템 언어)가 나온다. 탐색기와 같은 파일 아이콘이 나온다.
- 사용자가 확인표 1~17번과 19번을 직접 돌렸고 문제가 없었다. 음악: Spotify·YouTube 재생, 시간 막대, 음량, 음소거, 휠, 플레이어 전환, 초점. 파일: 이동, 열기, 연결 프로그램, 복사·잘라내기·붙여넣기(탐색기와 양쪽), 이름 바꾸기와 확장자 확인, 새 폴더, 삭제와 Shift+Del, 메뉴와 OS 메뉴, 끌어 놓기 양쪽, 빈 폴더, 설정 창 슬라이더. 그날 새 앱 로그에 경고·오류가 없다.
- 탐색기를 다시 시작하면 위젯 4개가 한 번씩 다시 만들어지고 같은 자리에 남는다. `Win+D`에서도 위젯이 보인다.
- 시험 뒤 `settings.json`과 `images`를 백업과 같게 되돌리고 설치된 앱을 다시 켰다.

실제 앱에서 찾아 고친 버그
- 편집 모드에서 위젯을 끌어 옮긴 뒤 편집을 끄면 엉뚱한 곳으로 갔다. 파일 위젯이 (997, 22)에 있는데 저장된 위치는 끌기 전의 (510, 227)이었다. 원인은 Avalonia 12의 Win32 `BeginMoveDrag`가 운영체제의 이동이 끝나기 전에 돌아오는데, `WidgetEditDrag`와 정보 위젯 창이 돌아온 직후 저장해서다. 네 위젯 모두 해당된다.
- `0489371`에서 끌기가 끝날 때(`DelayedSave`) 저장하도록 고쳤고, 사용자가 이동·크기 조절이 놓은 자리에 남는 것을 확인했다.
- 세션 2의 **미검증** 중 "직접 끌어 옮기기"는 이것으로 확인됐다. 두 번째 모니터는 아니다. 자석 정렬, 왼쪽·위 가장자리 크기 조절의 떨림, WPF와의 설정 왕복은 따로 보지 않았다.

테스트 (모두 통과)
- Windows (`0489371`): Core 217, Platform.Windows 118, Platform.Linux 134, Avalonia 422
- WSL2 (`d9c60dc`): Core 217, Linux 134, Avalonia 400. 여기서 숨김 파일 시험이 Windows에서만 되던 것을 찾아 고쳤다(점으로 시작하는 이름). 앱 코드는 그대로다.
- 솔루션 빌드는 경고 0개다.

WSL2 창 확인 (WSLg, `0489371`)
- 파일 위젯이 `~/moniMS`를 보여 준다. 점 파일은 숨겨진다. 도구 모음 글리프는 네모다 (아이콘 글꼴, Phase 6). 카드 바깥이 검은 것은 세션 2와 같다 (WSLg에 투명 처리가 없음).
- 음악 위젯은 `Visible=true`여도 나타나지 않는다 (리눅스에서 지원하지 않음). 정보 위젯은 뜬다.

세션 3의 임시 상태

| 항목 | 이번 세션 | 해결 |
|---|---|---|
| 리눅스 아이콘 글꼴 | Segoe 글꼴이 없어 도구 모음 글리프가 네모로 보인다. 파일 위젯은 켤 수 있고, 음악 위젯은 켤 수 없다 | Phase 6 |
| 리눅스 파일 동작 | `SupportsFileActions=false`: 폴더 보기·이동·정렬만 된다. 열기, 복사, 삭제, 이름 바꾸기, 끌어 놓기, 관련 메뉴와 단축키는 숨기거나 무시한다 | Phase 6 |
| `Info`·`Image` 컨트롤러 | 새 `WidgetControllerBase`로 옮기지 않았다 (동작하는 코드라 이번 범위 밖) | 세션 4에서 판단 |

**미검증**
- 두 번째 모니터나 배율이 다른 모니터로 위젯을 옮기는 경우 (모니터가 하나뿐이었다)
- WSL 실제 창에서 오른쪽 단추 메뉴가 숨겨지는지 (테스트로만 확인했다)
- 팝업(메뉴·대화 상자) 모서리가 둥글게 나오는지는 확인표 결과에 따로 적히지 않았다
- 편집 모드 중 창 `Show`·배율 변경, 끌기를 놓은 뒤 마지막 자석 정렬, 창을 코드로 옮길 때 `PositionChanged`가 바로 오는지 (Win32)
- 메뉴가 열려 있는 동안 Backspace·F5·Ctrl+V가 동작하지 않는지, 긴 폴더에서 Ctrl+Shift+N의 이름 상자 초점, "Show more options"의 확장 항목 (결과에 따로 없음)
- 위 세션 2의 자석 정렬, 왼쪽·위 크기 조절, WPF와의 설정 왕복

관찰해 둘 것 (MoniMS 버그로 보지 않음)
- 정리하는 중(WSL 프로세스를 끄고 앱을 다시 켜던 때) PC가 한 번 멈췄다. 정지 코드 0x139 `KERNEL_SECURITY_CHECK_FAILURE`(매개변수 0x1D), 덤프는 `C:\WINDOWS\Minidump\111626-14031-01.dmp`. 커널·드라이버 쪽 오류이고 사용자 모드 .NET 앱이 직접 일으키는 종류가 아니다. 다만 드라이버를 건드려 일으켰을 가능성은 배제하지 못한다. 사용자가 덤프 분석은 하지 않기로 했다. 새 앱을 켜고 끌 때나 WSL을 쓸 때 다시 생기는지 지켜본다.

세션 4로 넘길 것
- "Show more options"가 Shift를 팝업 안에서 읽어서, Shift를 누르고 열어도 확장 항목이 안 나올 수 있다 (`FileWidgetWindow.Menu.cs`)
- 끌어 놓을 때 `DragEnter`를 처리하지 않아 자식 요소를 지날 때 강조가 깜박일 수 있다
- 왼쪽·위 가장자리 크기 조절이 `Changed`를 매 단계 올려서 끌기 도중에도 저장이 걸린다 (`0489371` 이후). 이 경우 테스트가 없다
- 도구 모음 단추 폭 2 DIP 차이와 위로 단추 글리프 2 px
- 설정 창 슬라이더 클릭 이동은 확인표 19번에서 문제가 없었다. 그대로 닫는다
- 새로 받은 Windows 저장소(CRLF)에서 `.resx` 줄 끝 시험 2개가 실패한다. 이전부터 있던 저장소 전체 문제이고, `.gitattributes`를 둘지는 사용자가 정한다
- `Info`·`Image` 컨트롤러를 `WidgetControllerBase`로 옮길지
- 작은 정리 거리는 `.superpowers/sdd/2026-11-09-phase3-session3-media-file-widgets/progress.md`의 "minor (deferred)"에 모아 두었다 (클립보드 오류 처리, `MediaWidgetViewModel` 정리, 몇몇 시험 보강 등)

Phase 6으로 넘길 것
- 리눅스에서 `a`와 `A`처럼 대소문자만 다른 이름이 한 폴더에 있으면 `FileWidgetViewModel`의 `ToDictionary`(대소문자 무시)가 예외를 던져 그 폴더가 새로고침되지 않는다. 대소문자를 구분하는 파일 시스템에서만 생긴다
- 리눅스 아이콘 글꼴 (Segoe 글꼴 없음)
- 리눅스 파일 동작 (열기, 복사·이동·삭제, 클립보드, 끌어 놓기, 관련 메뉴)과 `IFileShell` 구현
- X11에서 `PositionChanged`로 편집 모드 이동을 저장할 수 있는지

**세션 4a 완료** (설계: [세션 4a 설계](superpowers/specs/2026-11-16-phase3-session4a-tray-preview-design.md), 계획: [세션 4a 계획](superpowers/plans/2026-11-16-phase3-session4a-tray-preview.md), 커밋 `a23065a`부터 `9901cac`까지)
- Core: 트레이 약속(`ITrayIcon`, `TrayMenuItem`), 프리셋 항목 지원 여부(`PresetPartsSupport`), 프리셋 미리보기 계산(`PresetPreviewLayout`). 화면 없이 계산하고 테스트한다
- Platform.Windows: `WindowsTrayIcon` (`Shell_NotifyIcon` 버전 4, 숨긴 창과 정적 `WndProc`, `TaskbarCreated`로 탐색기 재시작 뒤 다시 넣기, 메뉴는 `TrackPopupMenuEx`, 메뉴 글자의 `&` 이스케이프)
- 새 앱: `TrayMenuBuilder`(WPF와 같은 순서·체크·사용 불가), `TrayService`, 리눅스용 `AvaloniaTrayIcon`, `INotifier`/`TrayNotifier`, `PresetApplier`, 백그라운드 업데이트 확인 `UpdateChecker`(15초·2분·10분·30분), 업데이트 재시작 전에 트레이 아이콘 지우기, 하나만 뜨는 화면 오류 창 `UiErrorReporter`, 소유 창 없는 대화상자의 결과 유지
- 종료 흐름: Windows에서는 설정 창을 닫아도 트레이에서 계속 돈다. 리눅스는 설정 창을 닫으면 끝난다 (트레이가 확실하지 않음). 끝낼 때는 `AppExit` 한 곳에서 한 번만, 트레이 아이콘을 먼저 지운다
- 프리셋 미리보기: WPF처럼 축소 바탕화면(배경화면, 바탕 색, 아이콘, 위젯 4개, 작업 표시줄 자리) + 강조색 + 요약 표. 그림은 UI 스레드 밖에서 읽고, 파일이 없거나 깨졌으면 "사진 없음"
- 해석하면서 줄일 수 없는 그림(PNG·BMP 등)이 1억 화소를 넘으면 거절한다 (`ImageLoader.MaxDecodePixels`). JPEG·WebP는 처음부터 작게 읽는다
- 세션 3에서 넘긴 수정: 메뉴가 열린 뒤 누른 Shift도 "Show more options"가 읽는다, `DragEnter`도 `DragOver`처럼 처리, 왼쪽·위 가장자리 크기 조절은 놓을 때 한 번만 저장
- 테스트: 언어를 바꾸는 테스트가 UI 스레드가 아닌 곳에서 바꾸면, 앞 테스트의 아직 수거되지 않은 창 바인딩이 다른 스레드에서 갱신되어 가끔 한꺼번에 실패했다 (리눅스에서 13개). 테스트 도우미 `TestLanguage`가 headless UI 스레드에서 바꾼다

WPF와 일부러 다르게 한 점
- 트레이 메뉴는 Win32 메뉴라 라이트 모양만 있다
- 미리보기 강조색 줄은 이 OS가 테마 색을 못 바꾸면(리눅스) 숨긴다
- 1억 화소를 넘는 PNG·BMP는 열 수 없다 (WPF는 줄이면서 열었다. 사용자와 합의)

실제 앱 확인 (Windows 11, 2880×1800 175%, 한국어, Debug 빌드)
- 트레이 메뉴의 순서·체크·사용 가능 상태가 WPF와 같다
- 사용자가 직접 확인: 아이콘에 마우스를 올리면 "MoniMS", 위젯 보이기·숨기기, 프리셋 저장 알림, 프리셋 적용 알림, 알림 뒤에도 안내 문구가 남음, 위젯 편집 켜고 끄기, 더블클릭으로 설정 창, 끝내기 → 아이콘이 사라지고 프로세스가 끝남
- 설정 창을 닫아도 계속 돌고, 다시 실행하면 새 프로세스는 바로 끝나고 기존 앱의 설정 창이 뜬다
- 탐색기를 다시 시작하면 트레이 아이콘이 다시 들어가고("Taskbar was recreated") 위젯 4개가 한 번씩 다시 만들어지며 메뉴도 열린다
- 프리셋 3개의 미리보기가 배경화면, 아이콘, 위젯 칸, 사진(GIF 포함), 강조색, 요약 표까지 그려진다
- 시험 뒤 `settings.json`을 백업과 같게 되돌리고, 시험으로 저장한 프리셋은 치웠고, 설치된 앱을 `--background`로 다시 켰다

테스트 (모두 통과)
- Windows (`9901cac`): Core 241, Platform.Windows 127, Platform.Linux 134, Avalonia 477. 솔루션 빌드 경고 0개
- WSL2 (`9901cac`): 새 앱 빌드 경고 0개. Core 241, Linux 134, Avalonia 477 (Avalonia는 8번 연속 통과)

**미검증**
- 파일 위젯 메뉴가 열린 뒤 Shift를 누르고 "Show more options"를 누를 때 확장 항목이 나오는지 (사용자가 차이를 구분하기 어려웠다. headless 테스트로만 확인)
- 프리셋 미리보기를 WPF 0.5.3 캡처와 나란히 비교 (0.5.3 캡처가 없어 새 앱 화면만 봤다)
- 로그인 직후 `--background` 자동 실행에서 트레이 우클릭 메뉴 (`NIM_ADD`가 늦게 성공하는 경우 대비 코드만 넣었다)
- 화면 오류 창과 업데이트 알림의 실제 모습 (테스트로만 확인. 업데이트 알림은 4b 설치 파일 시험에서 본다)
- WSL 창 확인: 사용자와 상의해 건너뛰었다 (세션 3에 PC가 멈춘 일 때문). 리눅스 트레이(SNI, D-Bus 메뉴의 `_`)는 Phase 4~5 가상 머신에서 본다

세션 4b로 넘길 것
- `ConfirmAsync`·`AskTextAsync`는 아직 아무 보이는 창(위젯일 수 있음)을 소유 창으로 고른다. 트레이에서 시작하는 확인 창이 생기면 오류 창처럼 설정 창만 소유 창으로 쓴다
- 프리셋 적용·이름 바꾸기·덮어쓰기 뒤 목록을 다시 읽을 때 미리보기가 두 번 만들어져 그림이 잠깐 깜박인다
- GIF의 논리 화면이 아주 크면 합성용 캔버스가 원래 크기로 만들어진다 (상한 밖, 이전부터 있던 것)
- `DialogServiceTests.OkOnly_dialog_hides_no`가 대화상자를 닫지 않는다
- 세션 3에서 넘긴 것 중 남은 것: 도구 모음 단추 폭 2 DIP, `Info`·`Image` 컨트롤러를 `WidgetControllerBase`로 옮길지
- `.resx` 줄 끝 시험: GitHub CI(Windows, CRLF로 받음)에서 실제로 실패해서 고쳤다. `.gitattributes`가 `*.resx`를 어디서든 LF로 받게 한다. CRLF로 받은 복사본에서 Core 241, Platform.Windows 127, Platform.Linux 134, Avalonia 477 모두 통과
- 작은 정리 거리는 `.superpowers/sdd/2026-11-16-phase3-session4a-tray-preview/progress.md`의 "minor (deferred)"에 있다 (트레이 Win32 호출 로그, `NIN_KEYSELECT`, DPI 변경 뒤 아이콘 크기, `Stop` 두 번 호출 대비 등)

**세션 4b 완료** (설계: [세션 4b 설계](superpowers/specs/2026-12-29-phase3-session4b-replace-design.md), 계획: [세션 4b 계획](superpowers/plans/2026-12-29-phase3-session4b-replace.md), 커밋 `7f6c5a9`부터 이 기록까지)
- 새 앱이 `src/MoniMS.App`(`MoniMS.App.csproj`, 실행 파일 `MoniMS.exe`, 리소스 주소 `avares://MoniMS/`)를 넘겨받았다. 테스트 프로젝트는 `tests/MoniMS.App.Tests`. WPF 앱과 WinForms·WPF 참조는 지웠다. 아이콘과 JetBrains Mono는 새 앱의 `Assets`로 옮겼다
- 단일 실행 넘겨받기는 이름이 정확히 `MoniMS`인 프로세스만 본다 (`SingleInstance.IsMoniMSProcess`). 테스트 실행기 같은 `MoniMS.*` 프로세스는 건드리지 않는다
- `MoniMS.Diagnose`를 지우고 `MoniMS --diagnose`로 합쳤다 (`DiagnoseCommand`). 창을 띄우지 않고, 두 번째 측정까지 기다려 보고서를 쓰고 끝난다. 5초 안에 못 읽으면 종료 코드 1. Windows에서는 표준 출력이 있으면 그대로 쓰고, 없으면 부모 콘솔에 붙는다 (`WindowsConsole`). Velopack 처리 바로 뒤, Avalonia 시작 전에 확인한다
- 배포: `.pdb`를 빼고(`ExcludeSymbolsFromPublish`) `release.yml`의 `--framework`를 `net10.0-x64-runtime`으로. 배포 폴더가 58개 150.5 MB(`.pdb` 5개 100.6 MB)에서 53개 49.9 MB로 줄었다. `runtimeconfig.json`의 프레임워크는 `Microsoft.NETCore.App` 하나
- `.resx` 줄 끝: `.gitattributes`로 LF 고정 (GitHub CI 실패를 고침)

설치 파일 업데이트 시험 (Windows 11, 로컬 피드, 따로 설치한 `MoniMSTest`. 아무것도 GitHub에 올리지 않았다)
- 0.5.3(WPF, Desktop Runtime) 설치 → 설정 → General → Check for updates → "0.6.0" → Update & restart → 새 앱 0.6.0이 같은 위치에 위젯 4개로 떴다. `settings.json`은 `language` 한 줄만 늘었다. 설치 폴더에 `.pdb`와 WPF DLL이 없다
- 새 앱을 `--background`로 켜면 15초 뒤 업데이트 알림이 Windows 알림으로 나간다 (로그와 Windows 알림 기록이 같은 시각). 첫 알림은 사용자가 못 봤고, 다시 띄운 알림은 보았다
- 새 앱 안에서 0.6.0 → 0.6.1 업데이트, 델타 패키지 포함
- 설치된 `MoniMS.exe --diagnose`: 파이프, 파일, 사용자의 PowerShell 창 모두 보고서가 나오고, 실행 중인 앱은 그대로
- 사용자가 직접 확인: 트레이 아이콘 하나, 메뉴, 위젯 숨기기·보이기, 위젯 편집, 더블클릭으로 설정 창(탭 6개, 라이트/다크), 음악·파일 위젯
- 시험 뒤 `MoniMSTest`를 제거하고, 제거가 지운 자동 실행 값(`Run\MoniMS`)을 백업대로 되돌리고, `%APPDATA%\MoniMS`를 백업과 같게(로그 빼고) 되돌린 뒤 설치된 0.5.3을 다시 켰다
- 참고: 파일로 받은 진단 출력은 시스템 ANSI 코드 페이지(한국어 Windows는 949)로 쓰인다. 한국어 어댑터 이름이 깨져 보이면 출력을 읽는 쪽의 인코딩 문제다

테스트 (모두 통과)
- Windows (`845619e`): Core 241, Platform.Windows 127, Platform.Linux 134, App 498. 솔루션 빌드 경고 0개 (Debug, Release)
- WSL2 (`845619e`): 새 앱 빌드 경고 0개. Core 241, Linux 134, App 498. `--diagnose`가 창 없이 Ubuntu 보고서를 낸다

**미검증**
- 깨끗한 PC에서 설치 프로그램이 .NET 10 Runtime을 설치하는지 (이 PC에는 이미 있다)
- GitHub Releases를 업데이트 원본으로 쓰는 실제 업데이트 (로컬 피드로만 시험했다)
- 설정 창의 100%·125% 배율 모양 (사용자와 합의해 건너뜀)

뒤 단계로 넘길 것
- 세션 4a에서 넘긴 작은 수정 목록(위 "세션 4b로 넘길 것")은 그대로 남아 있다

세션 4b 뒤 정리 (같은 날)
- `--diagnose`의 시간 초과 문구가 실제 대기 시간을 쓰고, 값을 읽다 실패하면 스택 추적 대신 "Diagnose failed: …" 한 줄과 종료 코드 1로 끝난다. 먼저 닫힌 파이프는 .NET이 Windows 콘솔 쓰기에서 조용히 넘긴다
- 설치본 시험에서 트레이 끝내기 뒤에도 시험 앱이 돌고 있던 일: Release 빌드(0.6.2)를 켜고 트레이 메뉴의 끝내기를 고르니 바로 "MoniMS stopped"가 남고 프로세스와 아이콘이 사라졌다. 끝내기가 실제로 눌리지 않았던 것으로 본다

세션 4a에서 넘긴 수정 (2026-12-30)
- 고침: 목록을 다시 읽을 때(이름 바꾸기·덮어쓰기·적용·언어 변경) 미리보기가 사라졌다가 빈 그림으로 다시 그려지던 깜박임. 지금 미리보기를 두고 새 미리보기의 그림을 다 읽은 뒤 바꿔 끼운다
- 고침: 움직이는 GIF도 논리 화면이 1억 화소를 넘으면 캔버스를 잡기 전에 거절한다 (GIF 화면은 최대 65535×65535)
- 고침: 백그라운드 업데이트 확인에서 알림을 못 띄워도 다시 확인하지 않는다 (알림이 두 번 갈 수 있었다)
- 고침: 앱 종료 정리(`App.Stop`)가 두 번 불려도 한 번만 한다
- 그대로 둠: 트레이 메뉴를 채우다 예외가 나면 메뉴 핸들이 남는 것. 예외가 날 곳이 메모리 부족뿐이다
- 그대로 둠: 프리셋 JSON을 손으로 고쳐 배경화면 경로에 다른 폴더를 넣으면 미리보기가 그 파일을 읽는 것. 실제 적용(`WallpaperService`)도 같은 방식이라 미리보기만 바꾸면 둘이 달라진다
- 그대로 둠: `ConfirmAsync`·`AskTextAsync`의 소유 창. 트레이에서 여는 확인 창이 아직 없다
- 그대로 둠: `Info`·`Image` 컨트롤러를 `WidgetControllerBase`로 옮기기 (구조 변경이라 따로 정한다), 도구 모음 단추 폭 2 DIP
- 이미 없음: `PresetApplier`의 띄어쓰기 실수 (파일이 정리되며 사라짐). `OkOnly_dialog_hides_no`는 대화상자를 띄우지 않아 닫을 것이 없다
- 테스트 (Windows): Core 241, Platform.Windows 127, Platform.Linux 134, App 505

### Phase 4. 리눅스 위젯 창 (바탕화면 고정·클릭 통과)
- [ ] X11: 창 타입 DESKTOP 또는 BELOW + sticky + skip taskbar/pager, XShape로 입력 영역 비우기(편집 모드에서는 되돌림) — 코드 완료(BELOW 방식), VM 미검증
- [ ] Wayland: ~~layer-shell~~ → XWayland로 X11 방식을 그대로 쓴다. Avalonia의 Wayland 백엔드는 12.1에서 실험 단계이고 layer-shell을 붙일 길이 없어서, Avalonia가 길을 열 때까지 미룬다. GNOME 안내도 그때 — VM 미검증
- [ ] 가려짐 감지: X11만, 아니면 끔 — 코드 완료, VM 미검증
- [ ] 완료 조건: KDE Plasma(X11, Wayland 둘 다)에서 위젯이 창 아래·바탕화면 위에 고정, 클릭 통과, 편집 모드에서 이동·크기 조절, 재시작 후 위치 유지


설계: [Phase 4 설계](superpowers/specs/2026-12-30-phase4-linux-widget-windows-design.md), 계획: [Phase 4 계획](superpowers/plans/2026-12-30-phase4-linux-widget-windows.md)

**Phase 4 코드 완료 (2026-12-30, VM 확인 전)**
- `MoniMS.Platform.Linux/Desktop/`: `X11WidgetWindowPlatform`(위젯 창), `IX11Display`(좁은 X11 호출), `X11Display`(libX11·libXext, 새 패키지 없음). `NullWidgetWindowPlatform`은 지웠다
- 창이 보일 때마다 `_NET_WM_STATE`에 BELOW·STICKY·SKIP_TASKBAR·SKIP_PAGER를 속성으로 덧붙이고, 루트로 같은 요청 메시지도 보낸다 (창 관리자가 관리하기 전·후 모두 대비). 창 종류는 Avalonia가 정한 값 그대로
- 클릭 통과는 XShape 입력 영역 비우기/되돌리기. 창별 상태를 기억해 다시 보일 때 적용
- 가려짐 감지는 `XDG_SESSION_TYPE=x11`일 때만: `_NET_CLIENT_LIST_STACKING`에서 위젯 위의 창 하나가 통째로 덮으면 가려짐 (최소화·다른 데스크톱 창 제외)
- X 오류 처리: Xlib 기본 처리기는 오류가 나면 프로세스를 끝낸다. WSL에서 테스트가 가짜 창 번호로 부르자 실제로 테스트 프로세스가 죽었다. 우리 처리기를 앞에 끼워 우리 연결의 오류만 삼키고 나머지는 원래 처리기(Avalonia)로 넘긴다
- X11을 못 쓰면(라이브러리 없음, 디스플레이 없음) 경고 한 번 남기고 위젯은 일반 창으로 둔다
- 테스트: Windows Core 241, Platform.Windows 127, Platform.Linux 150, App 505. WSL2(`b2930a8`) 새 앱 빌드 경고 0개, Core 241, Linux 150(진짜 X 서버로 네 번), App 505

**미검증 (VM에서 볼 것, X11·Wayland 세션 각각)**
- 위젯이 창 아래·바탕화면 위에 있고, 작업 표시줄·창 전환기에 없고, 모든 데스크톱에 보이는지
- 정보·사진 위젯 클릭 통과, 편집 모드에서 잡히는지, 이동·크기 조절, 다시 켠 뒤 위치 유지 (`PositionChanged`가 X11에서 오는지)
- 투명 배경, X11 세션에서 가려지면 GIF가 멈추는지
- KWin이 XWayland 창에서도 BELOW와 입력 영역 비우기를 지키는지. 안 되면 창 종류 `_NET_WM_WINDOW_TYPE_DESKTOP`을 시험한다
- 한글 글꼴(Phase 3에서 넘김), 리눅스 트레이

**VM 준비 상태:** VMware의 `Kubuntu-MoniMS`(Kubuntu 26.04.1, 메모리 8 GB, CPU 4개)는 설치되어 있고 일시 중지해 두었다. VMware가 프로그램이 보낸 키 입력을 받지 않아 SSH는 아직 없다. 사용자가 할 일: VM 터미널에서 `sudo apt install -y openssh-server`와 `hostname -I`, Windows PowerShell에서 `~/.ssh/monims_vm.pub`를 VM의 `~/.ssh/authorized_keys`에 등록 (명령은 2026-12-30 대화에 있다)

### Phase 5. 리눅스 바탕화면 기능
- [ ] 배경화면: GNOME, KDE, XFCE 구현 + 감지 (`XDG_CURRENT_DESKTOP`). 모르는 데스크톱은 기능 숨김
- [ ] 다크 모드·강조색: GNOME, KDE
- [ ] 바탕화면 아이콘 배치: 리눅스에서는 숨김 (프리셋 저장·미리보기 포함)
- [ ] 자동 실행: `~/.config/autostart/moniMS.desktop`
- [ ] 완료 조건: 프리셋 저장·적용이 리눅스에서 지원되는 항목만으로 동작

### Phase 6. 리눅스 파일·음악 위젯
- [ ] 파일 위젯: 아이콘(freedesktop 아이콘 테마 + MIME), 열기(`xdg-open`), 휴지통(`gio trash`), 복사·이동·이름 바꾸기·새 폴더, 끌어 놓기, 우클릭 메뉴(직접 구현), 숨김 파일(`.`으로 시작)
- [ ] 음악 위젯: MPRIS로 지금 곡·앨범 아트·재생 위치·조작·탐색, 앱별 음량은 PipeWire/PulseAudio, 안 되면 전체 음량
- [ ] 완료 조건: Spotify·Firefox/Chrome의 YouTube로 확인

### Phase 7. 배포
- [ ] Velopack 리눅스 패키지(AppImage), `release.yml`에 `ubuntu-latest` 작업 추가, `ci.yml`도 리눅스 빌드·테스트
- [ ] README/README.ko/DEVELOPMENT/THIRD-PARTY-NOTICES 갱신 (Avalonia, Tmds.DBus 등 라이선스)
- [ ] 완료 조건: 태그 하나로 Windows Setup.exe와 리눅스 AppImage가 함께 올라감

### Phase 8. Windows 온도 (선택)
- [ ] LibreHardwareMonitorLib(MPL 2.0)로 CPU·GPU 온도와 팬. 관리자 권한이 필요하므로 켜는 옵션 + 안내, 실패하면 숨김
- [ ] THIRD-PARTY-NOTICES에 추가

## 추가 기능 후보 (위 단계 이후)

경고 알림(온도·디스크), 배터리 위젯, 프로세스 Top 5, 프리셋 자동 전환(시간대·모니터·단축키), 일정·할 일 위젯.
