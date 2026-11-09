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
- Phase 3: 앱에 `AddLinuxPlatform()` 연결, 진단 명령을 `MoniMS --diagnose`로 옮기기, 위젯 기본 높이 다시 보기. `StaticInfo`는 UI 스레드에서 처음 읽힐 수 있는데 리눅스는 `pci.ids`와 NVML을 읽으므로 시작이 느려지지 않는지 확인
- Phase 5·6: `IPlatformCapabilities`의 리눅스 구현

### Phase 3. UI를 Avalonia로 이전 + 언어 변경
- [ ] Avalonia 12.1.5 프로젝트로 새 앱(`MoniMS.App`을 교체), MVVM·DI·CommunityToolkit 유지
- [ ] 순서: 설정 창 → 정보 위젯 → 사진 위젯(GIF 포함) → 음악 위젯 → 파일 위젯 → 트레이 → 미리보기
- [ ] 문구를 `.resx`(영어 기본, 한국어)로 옮기면서 화면을 이전. 설정 → General에 Language(System / English / 한국어), 바꾸면 바로 적용
- [ ] JetBrains Mono 내장, 라이트/다크, 위젯 스타일(Dark/Light/Glass), 화면 비율 크기(`WidgetSizing`) 유지
- [ ] Windows 전용 창 기능(바탕화면 고정, 클릭 통과, 가려짐 감지, Shell 메뉴)은 Platform.Windows에서 창 핸들을 받는 인터페이스로 (Platform.Windows는 Avalonia를 모르고, 앱이 `TryGetPlatformHandle()`로 얻은 핸들을 넘긴다)
- [ ] WPF·WinForms 참조 제거
- [ ] 완료 조건: Windows에서 0.5.3의 모든 기능이 같은 모양·동작으로 됨 (DEVELOPMENT.md의 기능 목록으로 확인)

설계: [Phase 3 설계](superpowers/specs/2026-11-05-phase3-avalonia-design.md). 세션 4개로 나눠 진행한다 (추정이며, 끝나지 않으면 다음 세션으로 넘긴다).

| 세션 | 내용 |
|---|---|
| 1 | 앱 뼈대, DI, 창 인터페이스, 언어, 테마, 설정 창 |
| 2 | 정보 위젯, 사진 위젯, GIF |
| 3 | 음악 위젯, 파일 위젯 |
| 4 | 트레이, 프리셋 미리보기, 업데이트, 교체, WPF 삭제, 문서, CI, `release.yml` |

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

### Phase 4. 리눅스 위젯 창 (바탕화면 고정·클릭 통과)
- [ ] X11: 창 타입 DESKTOP 또는 BELOW + sticky + skip taskbar/pager, XShape로 입력 영역 비우기(편집 모드에서는 되돌림)
- [ ] Wayland: layer-shell 지원 컴포지터면 background/bottom 레이어 + anchor/margin으로 위치 저장. 미지원(GNOME)이면 일반 창 + 설정 창에 안내
- [ ] 가려짐 감지: X11만, 아니면 끔
- [ ] 완료 조건: KDE Plasma(X11, Wayland 둘 다)에서 위젯이 창 아래·바탕화면 위에 고정, 클릭 통과, 편집 모드에서 이동·크기 조절, 재시작 후 위치 유지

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
