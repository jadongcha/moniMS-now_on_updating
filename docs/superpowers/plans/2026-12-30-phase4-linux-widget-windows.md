# Phase 4 리눅스 위젯 창 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 리눅스에서 위젯 창을 바탕화면 아래층에 붙이고(below·sticky·작업 표시줄 숨김) 클릭 통과·가려짐 감지를 X11로 구현한다.

**Architecture:** `MoniMS.Platform.Linux/Desktop/`에 `IX11Display`(좁은 X11 호출) + 실제 구현 `X11Display`(libX11·libXext P/Invoke) + `X11WidgetWindowPlatform`(`IWidgetWindowPlatform`). 앱은 이미 Avalonia 창의 XID를 넘기므로 앱 쪽은 바꾸지 않는다. 테스트는 가짜 `IX11Display`로 Windows에서도 돈다.

**Tech Stack:** .NET 10, `LibraryImport`(프로젝트에 `AllowUnsafeBlocks` 있음), xUnit v3, Microsoft.Extensions.Logging.Abstractions(Core가 이미 참조).

**Spec:** `docs/superpowers/specs/2026-12-30-phase4-linux-widget-windows-design.md`

**사용자 결정 (2026-12-30):** VM 확인은 사용자가 지금 준비할 수 없어 나중으로 넘긴다. 이 계획은 코드, 화면 없는 테스트, WSL 빌드·테스트까지만 한다. 창 종류(`_NET_WM_WINDOW_TYPE`)는 설계의 기본안(Avalonia가 정한 값 그대로 + 상태만 더함)을 쓰고, VM 확인 때 다시 본다.

## Global Constraints

- 새 NuGet 패키지 없음. `libX11.so.6`, `libXext.so.6`만 부른다.
- Windows 경로(`MoniMS.Platform.Windows`, 앱의 Windows 코드)는 바꾸지 않는다.
- X11을 못 쓰면(라이브러리 없음, `XOpenDisplay` 실패) 죽지 않고 기능만 끈다. 경고 로그는 한 번.
- 코드 주석은 한국어. 사용자에게 보이는 문구는 추가하지 않는다.
- `XSetErrorHandler`를 부르지 않는다: 프로세스 전체에 하나뿐이고 Avalonia.X11이 이미 건다 (덮어쓰면 Avalonia 오류 처리가 바뀐다).
- 핸들 0(창이 아직 없음)에는 X11을 부르지 않는다.
- 커밋은 태스크마다. 푸시는 하지 않는다.

## Review Focus

1. 창이 막 보였지만 아직 창 관리자가 관리하기 전(`Opened` 직후 경쟁): 상태가 빠지지 않아야 한다 → Apply가 `_NET_WM_STATE` 속성에 직접 덧붙이기(append)와 루트로 보내는 클라이언트 메시지를 둘 다 한다. Task 1 테스트가 둘 다 확인.
2. 이미 닫힌 창 번호로 호출(`BadWindow`): Xlib 기본 처리기는 프로세스를 끝낸다 → 오류 처리기를 바꾸지 않고(Avalonia 처리기에 맡김) 닫힌 창은 `Forget`으로 기억에서 지운다. 리뷰에서 확인.
3. libX11이 없는 곳(Windows 테스트, 헤드리스): 등록된 구현을 그대로 불러도 예외 없이 아무것도 안 한다 → 기존 `NullServicesTests`의 호출 묶음이 실제 구현으로 돌며 통과해야 한다.
4. Wayland 세션: 가려짐은 늘 false이고 X11 목록을 읽지 않는다 → Task 2 테스트.
5. 다른 데스크톱에 있거나 최소화된 창: 가린 것으로 치지 않는다 → 보이지 않는 창(맵 안 됨)은 `GetFrameRect`가 null, `_NET_WM_STATE_HIDDEN`은 건너뜀. Task 2 테스트.

---

### Task 1: X11 바탕화면 고정과 클릭 통과

**Files:**
- Create: `src/MoniMS.Platform.Linux/Desktop/IX11Display.cs`, `src/MoniMS.Platform.Linux/Desktop/X11Display.cs`, `src/MoniMS.Platform.Linux/Desktop/X11WidgetWindowPlatform.cs`
- Modify: `src/MoniMS.Platform.Linux/LinuxPlatformServices.cs` (등록), `src/MoniMS.Platform.Linux/NullServices.cs` (`NullWidgetWindowPlatform` 삭제)
- Test: `tests/MoniMS.Platform.Linux.Tests/X11WidgetWindowPlatformTests.cs`, `tests/MoniMS.Platform.Linux.Tests/FakeX11Display.cs`, `tests/MoniMS.Platform.Linux.Tests/LinuxPlatformServicesTests.cs`

**Interfaces:**
- Produces:
  - `internal readonly record struct X11Rect(int X, int Y, int Width, int Height)`
  - `internal interface IX11Display : IDisposable` — `nint InternAtom(string name)`, `void AppendAtoms(nint window, nint property, IReadOnlyList<nint> atoms)` (XA_ATOM, `PropModeAppend`), `void SendNetWmState(nint window, bool add, nint first, nint second)` (루트에 `_NET_WM_STATE` 클라이언트 메시지, source 1, `SubstructureRedirect|SubstructureNotify`), `void SetInputShapeEmpty(nint window)`, `void ResetInputShape(nint window)`, `IReadOnlyList<nint> GetRootWindowList(nint property)`, `IReadOnlyList<nint> GetAtoms(nint window, nint property)`, `X11Rect? GetFrameRect(nint window)` (맵되어 보일 때만, 루트 좌표), `void Flush()`
  - `internal sealed class X11Display : IX11Display` — `static X11Display? TryOpen(ILogger logger)`
  - `public sealed class X11WidgetWindowPlatform : IWidgetWindowPlatform` — 생성자 `internal X11WidgetWindowPlatform(Func<IX11Display?> open, Func<string?> sessionType)`, DI용 `public X11WidgetWindowPlatform(ILogger<X11WidgetWindowPlatform> logger)`

- [ ] **Step 1: 가짜와 실패하는 테스트**

`FakeX11Display`는 원자를 이름→번호(1부터)로 나눠 주고, 호출을 `List<string>`에 `"append 42 _NET_WM_STATE BELOW,STICKY,SKIP_TASKBAR,SKIP_PAGER"`처럼 원자 이름으로 기록한다. 테스트:

```csharp
[Fact] public void Apply_appends_the_states_and_asks_the_window_manager()
// Apply(42, new(false)) 뒤 기록 ==
// ["append 42 _NET_WM_STATE _NET_WM_STATE_BELOW,_NET_WM_STATE_STICKY,_NET_WM_STATE_SKIP_TASKBAR,_NET_WM_STATE_SKIP_PAGER",
//  "state 42 add _NET_WM_STATE_BELOW,_NET_WM_STATE_STICKY",
//  "state 42 add _NET_WM_STATE_SKIP_TASKBAR,_NET_WM_STATE_SKIP_PAGER",
//  "flush"]
[Fact] public void Click_through_empties_the_input_shape_and_restores_it()
// SetClickThrough(42,true) → "shape-empty 42","flush" / SetClickThrough(42,false) → "shape-reset 42","flush"
[Fact] public void Apply_reapplies_remembered_click_through_until_forgotten()
// SetClickThrough(42,true); 기록 비움; Apply → 끝에서 둘째가 "shape-empty 42"; Forget(42); 기록 비움; Apply → "shape-empty" 없음
[Fact] public void Handle_zero_is_ignored()   // Apply(0,..), SetClickThrough(0,true), IsOccluded(0) → 기록 비어 있음, IsOccluded false
[Fact] public void Without_a_display_everything_is_a_no_op()
// open이 null을 돌려주는 팩토리(호출 횟수 셈): Apply·SetClickThrough·IsOccluded·Forget 각각 두 번 → 예외 없음, open 호출 1번
[Fact] public void ProcessMessage_is_not_used() // ProcessMessage(42,0,0,0) == null
```

`LinuxPlatformServicesTests`: `AddLinuxPlatform`으로 만든 공급자에서 `IWidgetWindowPlatform`이 `X11WidgetWindowPlatform`이다.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Platform.Linux.Tests --filter "FullyQualifiedName~X11WidgetWindowPlatformTests|FullyQualifiedName~LinuxPlatformServicesTests"` → 컴파일 실패 또는 FAIL.

- [ ] **Step 3: 구현**
  - `X11WidgetWindowPlatform`: 처음 쓰는 순간 `open()`을 한 번만 부르고 결과(없으면 null)를 기억. 원자는 처음 쓸 때 얻어 필드에 둔다. 클릭 통과 상태는 `Dictionary<nint,bool>`. 이벤트 둘은 빈 add/remove. `IsOccluded`는 Task 2 전까지 false. `Dispose`는 하지 않는다 (싱글턴, 앱 종료와 함께).
  - `X11Display.TryOpen`: `XOpenDisplay(null)`; `DllNotFoundException`/`EntryPointNotFoundException`이나 0이면 `logger.LogWarning("X11 is not available; widget windows stay normal windows")` 후 null. 루트는 `XDefaultRootWindow`. 입력 모양은 `XShapeCombineRectangles(display, w, ShapeInput=2, 0, 0, null, 0, ShapeSet=0, Unsorted=0)` / `XShapeCombineMask(display, w, ShapeInput, 0, 0, None=0, ShapeSet)`. 목록은 `XGetWindowProperty`(형식 XA_WINDOW=33 / XA_ATOM=4, 32비트 항목은 C `long` = 64비트로 읽음) 뒤 `XFree`. `GetFrameRect`: `XGetWindowAttributes`의 `map_state == IsViewable(2)`일 때 `XTranslateCoordinates`로 루트 좌표 + 폭·높이, 아니면 null. 구조체 크기와 필드 순서는 Xlib 헤더(64비트) 그대로.
  - `AddLinuxPlatform`: `services.AddSingleton<IWidgetWindowPlatform, X11WidgetWindowPlatform>()`; `NullWidgetWindowPlatform` 삭제.

- [ ] **Step 4: 통과 확인** — 위 필터 PASS, 그리고 `dotnet test tests/MoniMS.Platform.Linux.Tests` 전체 PASS (`NullServicesTests`의 위젯 창 호출 묶음이 실제 구현으로 Windows에서 예외 없이 돈다).

- [ ] **Step 5: 커밋** — `Phase 4: pin widget windows below other windows on X11`

### Task 2: 가려짐 감지 (X11 세션만)

**Files:**
- Modify: `src/MoniMS.Platform.Linux/Desktop/X11WidgetWindowPlatform.cs`
- Test: `tests/MoniMS.Platform.Linux.Tests/X11WidgetWindowPlatformTests.cs`, `FakeX11Display.cs` (쌓임 목록·상태·사각형을 미리 넣을 수 있게)

**Interfaces:**
- Consumes: Task 1의 `IX11Display.GetRootWindowList`, `GetAtoms`, `GetFrameRect`
- Produces: `internal static bool Covers(X11Rect outer, X11Rect inner)`

- [ ] **Step 1: 실패하는 테스트**

```csharp
[Theory]
[InlineData(0, 0, 100, 100, 10, 10, 50, 50, true)]
[InlineData(10, 10, 50, 50, 10, 10, 50, 50, true)]   // 딱 맞음
[InlineData(11, 10, 50, 50, 10, 10, 50, 50, false)]  // 1픽셀 모자람
[InlineData(0, 0, 100, 40, 10, 10, 50, 50, false)]
public void Covers_needs_the_whole_rectangle(...)
[Fact] public void Window_above_that_covers_the_widget_occludes_it()
// session "x11", 쌓임 [42(위젯), 7], 7의 사각형이 위젯을 덮음 → true
[Fact] public void Window_below_the_widget_does_not_occlude()    // 쌓임 [7, 42] → false
[Fact] public void Hidden_or_unmapped_windows_do_not_occlude()  // 7은 _NET_WM_STATE_HIDDEN, 8은 사각형 null → false
[Fact] public void Widget_missing_from_the_stack_is_not_occluded() // 쌓임에 42 없음 → false
[Fact] public void Wayland_session_never_reads_the_stack()      // session "wayland" → false, 기록에 목록 읽기 없음
```

- [ ] **Step 2: 실패 확인** — 필터 `FullyQualifiedName~X11WidgetWindowPlatformTests` → FAIL.

- [ ] **Step 3: 구현** — `sessionType()`이 `"x11"`(대소문자 무시)일 때만. `_NET_CLIENT_LIST_STACKING`(아래→위) 에서 위젯 뒤의 창마다: `_NET_WM_STATE`에 `_NET_WM_STATE_HIDDEN`이 있으면 건너뜀, `GetFrameRect`가 null이면 건너뜀, `Covers`면 true. 위젯 자신의 사각형도 `GetFrameRect`(null이면 false).

- [ ] **Step 4: 통과 확인** — 필터 PASS, `dotnet test tests/MoniMS.Platform.Linux.Tests` PASS.

- [ ] **Step 5: 커밋** — `Phase 4: detect covered widgets on X11 sessions`

### Task 3: WSL 확인과 문서

**Files:**
- Modify: `docs/LINUX_PORT_PLAN.md`, `docs/DEVELOPMENT.md`

- [ ] **Step 1: Windows 전체** — `dotnet build MoniMS.sln` 경고 0, `dotnet test` 전부 PASS.
- [ ] **Step 2: WSL** — `~/moniMS`에서 `git fetch` 후 이 브랜치 HEAD로 체크아웃(분리), `dotnet build src/MoniMS.App` 경고 0, `dotnet test tests/MoniMS.Core.Tests`, `tests/MoniMS.Platform.Linux.Tests`, `tests/MoniMS.App.Tests` PASS. 창은 띄우지 않는다 (세션 3에 WSL 창으로 PC가 멈춘 일).
- [ ] **Step 3: 문서**
  - `LINUX_PORT_PLAN.md` Phase 4: X11 줄은 "코드 완료, VM 미검증", Wayland 줄은 설계대로 "XWayland로 X11 방식, layer-shell은 Avalonia가 열 때까지 미룸"으로 고치고, 결과 절(커밋, 테스트 수, 미검증: VM의 X11·Wayland 세션 전체 확인 목록, 창 종류 결정, `PositionChanged`)과 VM 준비 상태(Kubuntu-MoniMS 26.04.1 설치됨, SSH 미설정, 사용자가 할 두 단계)를 적는다.
  - `DEVELOPMENT.md` 프로젝트 구조의 Platform.Linux에 `Desktop/` 줄, 동작 원리 표에 "리눅스 위젯 창" 줄.
- [ ] **Step 4: 커밋** — `Phase 4: record the Linux widget window code and what is left to check`
