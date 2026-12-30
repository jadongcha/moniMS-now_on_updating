# Phase 4 설계: 리눅스 위젯 창 (바탕화면 고정·클릭 통과)

상위 계획: [리눅스 이전 계획](../../LINUX_PORT_PLAN.md)의 Phase 4. 사용자 승인: 2026-12-30 ("진행해").

## 목적

리눅스(KDE Plasma 우선)에서도 위젯 4종이 Windows처럼 바탕화면에 붙어 있게 한다. 지금 리눅스는 위젯 창 기능이 빈 구현(`NullWidgetWindowPlatform`)이라 위젯이 일반 창으로 뜬다: 작업 표시줄에 나오고, 다른 창 위로 올라오고, 클릭을 가로챈다.

## 목표

- 위젯이 다른 창 아래, 바탕화면 위에 있다. 모든 가상 데스크톱에 보이고 작업 표시줄·창 전환기에 나오지 않는다.
- 정보·사진 위젯은 평소 클릭이 통과하고, 편집 모드에서만 잡힌다 (Windows와 같은 규칙. 앱 쪽 `SetClickThrough` 호출은 그대로).
- 편집 모드에서 옮기고 크기를 바꿀 수 있고, 다시 켜도 위치가 그대로다.
- KDE Plasma의 X11 세션과 Wayland 세션 둘 다에서 위 내용을 확인한다.
- 가려짐 감지(GIF 멈춤)는 X11 세션에서만 한다.

## 하지 않는 것

- Wayland에 직접 창 만들기(`Avalonia.Wayland`), wlr layer-shell. Avalonia의 Wayland 백엔드는 12.1에서 실험 단계이고 기본으로 켜지지 않으며, layer-shell을 붙일 길을 찾지 못했다. Wayland 세션에서는 앱이 XWayland로 뜨므로 X11 방식을 그대로 쓴다. Avalonia가 길을 열면 다시 본다.
- GNOME 등 다른 데스크톱에서의 확인과 안내 문구. 이번에는 KDE만 확인하고, 다른 데스크톱은 X11 방식이 되는 만큼만 된다.
- 위젯 자석(끌 때 가지런히 붙기). Windows는 `WM_MOVING`으로 하는데 X11에는 같은 장치가 없다.
- 화면 잠금 감지(`SessionLockChanged`), 바탕화면 셸 재시작(`DesktopRestarted`). 리눅스는 이벤트를 내지 않는다 (plasmashell이 다시 떠도 위젯 창은 그대로다).
- Phase 5·6 내용(배경화면, 테마, 파일 동작, MPRIS).

## 하면 안 되는 것

- Windows에서 지금 되는 것을 깨뜨리지 않는다. `MoniMS.Platform.Windows`와 앱의 Windows 경로는 바꾸지 않는다.
- 새 NuGet 패키지를 넣지 않는다. X11은 `libX11.so.6`, `libXext.so.6`을 직접 부른다 (Avalonia.X11이 이미 쓰는 라이브러리라 따로 설치할 것이 없다).
- X11이 없을 때(헤드리스, 순수 Wayland로 강제) 앱이 죽지 않는다. 위젯 창 기능만 꺼지고 경고 로그를 남긴다.

## 방식

| 방식 | 장점 | 단점 |
|---|---|---|
| **A. X11 힌트를 X11·XWayland 모두에 (고름)** | Avalonia를 그대로 쓴다. 새 패키지 없음. KWin은 XWayland 창에도 EWMH 상태를 적용한다 | KWin이 XWayland 창에서 입력 영역 비우기까지 지키는지는 VM에서 확인해야 한다 |
| B. Wayland 세션은 `Avalonia.Wayland` + layer-shell | Wayland 본래 방식 | 백엔드가 실험 단계, layer-shell 연결 방법이 없음 (창이 처음 뜨기 전에 붙여야 함) |
| C. Wayland 세션은 일반 창 + 안내 | 단순 | KDE Wayland에서 목표를 못 채운다 |

A를 고른 이유: 지금 쓰는 것으로 KDE의 두 세션을 다 노릴 수 있다. A가 XWayland에서 안 되는 부분이 VM에서 드러나면 그 부분만 C처럼(일반 창으로 두기) 물러나고 기록한다.

## 설계

### 구조

- `MoniMS.Platform.Linux/Desktop/X11WidgetWindowPlatform` : `IWidgetWindowPlatform` 구현. `AddLinuxPlatform()`이 `NullWidgetWindowPlatform` 대신 등록한다.
- X11 호출은 좁은 인터페이스(`IX11Display`: 원자 얻기, 속성 쓰기·읽기, 클라이언트 메시지, 입력 모양 설정, 창 위치·크기·지도 상태, Flush) 뒤에 둔다. 실제 구현은 `[LibraryImport]`/`[DllImport]`로 `libX11`·`libXext`를 부르고, 테스트는 가짜로 바꿔 어떤 원자·값을 보냈는지 확인한다. 그래서 테스트는 Windows에서도 돈다 (Platform.Linux 테스트가 이미 그렇다).
- 앱이 넘기는 창 핸들은 Avalonia X11 창의 XID다. 앱과 별도로 `XOpenDisplay(null)`로 연결을 하나 열어 쓴다 (X11에서는 다른 연결이 만든 창의 속성도 바꿀 수 있다). 연결은 처음 쓸 때 열고, 못 열면 기능을 끄고 경고 한 번.
- 호출은 앱처럼 UI 스레드에서 온다. 연결을 여러 스레드가 쓰지 않는다.

### Apply (창이 보일 때마다)

- 이미 보이는 창이므로 `_NET_WM_STATE`는 루트 창에 클라이언트 메시지(`_NET_WM_STATE_ADD`)로 보낸다: `_NET_WM_STATE_BELOW`, `_NET_WM_STATE_STICKY`, `_NET_WM_STATE_SKIP_TASKBAR`, `_NET_WM_STATE_SKIP_PAGER`.
- 창 종류(`_NET_WM_WINDOW_TYPE`)는 VM 시험으로 정한다: 기본안은 Avalonia가 정한 값을 두고 위 상태만 더하는 것, 대안은 `_NET_WM_WINDOW_TYPE_DESKTOP`. 고른 것과 이유를 계획 문서에 적는다.
- 기억된 클릭 통과 상태를 다시 적용한다.

### 클릭 통과

- 켜기: `XShapeCombineRectangles(ShapeInput, 빈 사각형 목록, ShapeSet)`로 입력 영역을 비운다.
- 끄기: `XShapeCombineMask(ShapeInput, None, ShapeSet)`로 입력 영역을 창 전체로 되돌린다.
- 창별로 상태를 기억하고 `Forget`에서 지운다 (Windows 구현과 같은 약속).

### 가려짐 감지

- X11 세션(`XDG_SESSION_TYPE`가 `x11`)에서만. Wayland 세션에서는 XWayland 창만 보이므로 늘 false.
- 루트의 `_NET_CLIENT_LIST_STACKING`에서 위젯 위에 쌓인 창 중, 보이고(`_NET_WM_STATE_HIDDEN` 아님) 같은 데스크톱(또는 sticky)이며 위젯 사각형을 통째로 덮는 창이 하나라도 있으면 true. 사각형 계산은 순수 함수로 두고 테스트한다.

### 편집 모드와 위치 저장

- 앱 쪽 `WidgetEditDrag`는 `PositionChanged`로 놓은 위치를 저장한다. 이것이 X11에서도 오는지 VM에서 확인한다. 오지 않으면 편집 모드 끌기가 끝날 때 `Position`을 읽어 저장하도록 앱 쪽을 고친다 (Windows 경로는 그대로).

### 시험 환경

- VMware의 `Kubuntu-MoniMS` (Kubuntu 26.04.1, 메모리 8 GB, CPU 4개). 빌드·실행은 SSH로 하고 화면은 사용자가 본다.
- 저장소는 git bundle로 옮긴다 (아직 푸시하지 않은 커밋도 옮길 수 있게).

### 테스트

- 화면 없이: `Apply`가 보내는 원자 목록, 클릭 통과 켜기·끄기와 기억, `Forget`, X11 연결을 못 열 때 조용히 꺼짐, 가려짐 사각형 계산, Wayland 세션이면 가려짐이 늘 false.
- VM에서 사용자와 함께 (X11, Wayland 세션 각각): 창 아래·바탕화면 위, 작업 표시줄에 없음, 모든 데스크톱에 보임, 클릭 통과, 편집 모드 이동·크기 조절, 재시작 뒤 위치 유지, 투명 배경, X11에서 가려지면 GIF 멈춤.

## 만드는 사람이 정할 것

- `IX11Display`의 정확한 메서드 모양, 원자 캐시 방식.
- 창 종류 기본안·대안 중 무엇을 쓸지 (VM 결과로).
- `PositionChanged` 대체가 필요할 때의 구현.
