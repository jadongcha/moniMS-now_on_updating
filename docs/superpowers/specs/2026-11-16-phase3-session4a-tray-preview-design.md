# Phase 3 세션 4a 설계: 트레이, 알림, 프리셋 미리보기

작성일: 2026-11-16. 상위 설계는 [Phase 3 설계](2026-11-05-phase3-avalonia-design.md), 앞 세션 결과는 [LINUX_PORT_PLAN.md](../../LINUX_PORT_PLAN.md)의 Phase 3 절.

## 세션 4를 둘로 나눔

원래 세션 4(트레이, 프리셋 미리보기, 업데이트, 교체, WPF 삭제, 문서, CI, `release.yml`)가 한 세션에 하기에 커서 사용자와 합의해 둘로 나눈다.

| 세션 | 내용 |
|---|---|
| **4a (이 문서)** | 새 앱에 남은 기능 채우기: 트레이, 종료 흐름, 알림, 화면 오류 안내, 백그라운드 업데이트 확인, 프리셋 미리보기, 넘겨받은 작은 수정 |
| 4b | 교체(`MoniMS.App` 자리로, `MoniMS.exe`), WPF 삭제, `MoniMS.Diagnose`를 `--diagnose`로, 배포 설정(`.pdb` 제외, `--framework`), CI·`release.yml`, 설치 파일로 0.5.3 → 새 버전 업데이트 시험, 문서·`CHANGELOG.md` |

## 목표와 합격 기준

- Windows: 트레이 아이콘·메뉴·더블클릭·알림 풍선이 0.5.3과 같은 항목·동작으로 된다. 설정 창을 닫아도 앱이 계속 돌고, 트레이 Exit로 끝난다. 탐색기를 다시 시작해도 아이콘이 돌아온다.
- 프리셋을 고르면 WPF와 같은 축소 바탕화면 미리보기와 요약 표가 나온다.
- 프리셋 적용 결과, 트레이에서 저장, 업데이트 발견이 알림으로 뜬다. 화면 오류는 앱 안의 오류 창으로 알린다.
- 넘겨받은 수정 5개(아래)가 들어간다.
- 영어·한국어 전환이 트레이 메뉴, 알림, 미리보기에도 적용된다.
- WPF 앱은 그대로 빌드·실행된다. `Core`와 `Platform.Windows`는 Avalonia를 참조하지 않는다. 새 NuGet 패키지 없음.

## 1. 트레이와 종료 흐름

### 방식

Avalonia `TrayIcon`에는 알림 풍선과 더블클릭 이벤트가 없다(세션 1 시험). 그래서 Windows는 Win32로 직접 만들고, 리눅스만 Avalonia `TrayIcon`을 쓴다. 상위 설계의 `ITrayIcon` 결정 그대로다.

### Core

- `TrayMenuItem`: 글자, 체크, 사용 가능, 굵게(머리글), 하위 항목, 구분선 여부, 눌렀을 때 동작(`Action?`).
- `ITrayIcon`:
  - `void Show()` — 아이콘을 보인다.
  - `void Notify(string title, string message, bool warning)` — 알림.
  - `event EventHandler? DoubleClicked`
  - 메뉴는 열 때마다 앱이 준 함수(`Func<IReadOnlyList<TrayMenuItem>>`)를 불러 만든다. 그래서 항상 지금 상태와 언어로 보인다 (0.5.3과 같음).
  - `IDisposable` — 아이콘을 지운다.

### 앱: `TrayMenuBuilder`

WPF `TrayIconService.BuildMenu`를 그대로 옮긴다. 순서와 규칙:

1. "MoniMS" 머리글(굵게, 사용 불가), 구분선
2. Apply preset (하위 메뉴): 저장된 프리셋, 마지막으로 적용한 것에 체크. 적용 중이면 "Applying preset..."이고 사용 불가. 없으면 "(no saved presets)" 사용 불가 항목 하나
3. Save current desktop as preset (이름 `Preset MM-dd HH:mm`, "Preset"만 번역), 구분선
4. Show widget / Show image widget(사진이 없으면 사용 불가) / Show file widget(폴더가 없으면 사용 불가) / Show media widget
5. Edit widgets (move & resize): 네 위젯 중 하나라도 편집 중이면 체크. 켤 때 정보 위젯은 숨겨져 있으면 보이게, 사진·파일 위젯은 사진·폴더가 있을 때만 보이게 하고 편집, 음악 위젯은 보이거나 끌 때만 `SetEditMode` (WPF와 같음). 구분선
6. Settings & presets... / Exit

- 이 OS에서 지원하지 않는 위젯(지금 리눅스의 음악, `SupportsMediaSessions`)의 항목은 숨긴다.
- 문구는 `Strings.resx`(영어는 WPF 문구 그대로)와 `Strings.ko.resx`.
- 메뉴 동작의 예외는 로그와 "Error" 알림으로 처리한다 (WPF `Run`과 같음).
- 컨트롤러는 기존 공개 멤버(`Layout`, `IsEditMode`, `SetEditMode`, `Update`)만 쓴다. `Info`·`Image` 컨트롤러를 `WidgetControllerBase`로 옮기지 않는다 (세션 3에서 넘긴 항목을 이것으로 닫는다).

### Windows: `WindowsTrayIcon` (Platform.Windows)

- UI 스레드에서 숨긴 최상위 창을 하나 만들어 트레이 메시지를 받는다. 메시지 전용 창(`HWND_MESSAGE`)은 탐색기 재시작 때 오는 `TaskbarCreated` 방송을 받지 못하므로 쓰지 않는다. Avalonia가 Windows에서 같은 스레드의 Win32 메시지를 돌리므로 따로 메시지 루프는 없다.
- `Shell_NotifyIcon` + `NOTIFYICON_VERSION_4`. 왼쪽 더블클릭 → `DoubleClicked`, `WM_CONTEXTMENU` → 메뉴.
- 메뉴: `CreatePopupMenu`로 만들고 `TrackPopupMenuEx(TPM_RETURNCMD)`로 띄운다. 띄우기 전 `SetForegroundWindow(숨긴 창)`, 뒤에 `PostMessage(WM_NULL)` (바깥을 누르면 메뉴가 닫히도록). 항목 ID ↔ `TrayMenuItem` 대응표로 동작을 찾는다. 머리글 굵게는 `MFS_DEFAULT`.
- 메뉴 모양은 기본 라이트 메뉴다 (0.5.3의 WinForms 메뉴도 늘 라이트였다). 문서화되지 않은 다크 모드 API는 쓰지 않는다.
- 아이콘: 앱이 `.ico` 바이트를 넘기고, `LookupIconIdFromDirectoryEx` + `CreateIconFromResourceEx`로 지금 DPI의 작은 아이콘 크기(`GetSystemMetricsForDpi(SM_CXSMICON)`)를 고른다.
- 알림: `NIF_INFO` + `NIIF_INFO`/`NIIF_WARNING`. 제목 63자, 내용 255자를 넘으면 자른다.
- `TaskbarCreated`를 받으면 아이콘을 다시 넣는다.
- 실패한 Win32 호출은 로그를 남기고 앱을 멈추지 않는다.

### 리눅스: `AvaloniaTrayIcon` (앱)

- `TrayIcon` + `NativeMenu`. 메뉴가 갱신을 요청할 때(`NeedsUpdate`) 다시 만든다. 클릭 → `DoubleClicked`.
- `Notify`는 로그만 남긴다. 실제 알림은 Phase 4~5 가상 머신에서 다시 본다.

### 종료 흐름 (`App`)

- `RequestExit()` 하나로 모으고, 두 번 불려도 한 번만 끝낸다. 트레이 Exit, 다른 실행의 종료 요청(`ExitRequested`), 리눅스의 설정 창 닫기가 모두 이것을 부른다. 세션 2에서 넘긴 `ManagerClosed` → `Shutdown` 다시 불림 문제를 이것으로 정리한다.
- **Windows:** 설정 창을 닫아도 앱이 계속 돈다. 트레이 더블클릭, "Settings & presets...", 다시 실행이 설정 창을 띄운다.
- **리눅스:** 설정 창을 닫으면 지금처럼 끝난다. GNOME처럼 트레이가 없을 수 있고, 리눅스는 두 번째 실행으로 설정 창을 띄우지 못하기 때문이다 (상위 설계).
- 끝낼 때 트레이 아이콘을 먼저 지우고 서비스를 정리한다 (아이콘이 남지 않도록).
- 위젯 편집 안내 "Drag to move · finish from the tray menu"는 이제 맞는 문구이므로 그대로 둔다.

## 2. 알림과 오류 안내

### `INotifier` (앱)

`Notify(title, message, warning)`. Windows는 트레이 풍선, 리눅스는 로그. 아래 알림은 모두 이것을 거친다.

| 언제 | 제목 / 내용 (영어 = WPF 문구) | 보내는 곳 |
|---|---|---|
| 프리셋 적용 | "Preset applied" / "Applied '{0}'." | `PresetApplier` |
| 문제가 있는 적용 | "Applied '{0}' with issues" / 경고를 줄마다, 경고 아이콘 | `PresetApplier` |
| 트레이에서 적용 실패 | "Error" / 예외 메시지, 경고 아이콘 | 트레이 메뉴 |
| 트레이에서 저장 | "Preset saved" / "Saved as '{0}'. You can rename it in Settings." | 트레이 메뉴 |
| 업데이트 발견 | "Update available" / "MoniMS {0} is ready. Open Settings → General to update." | `UpdateChecker` |

설정 창의 Apply도 같은 `PresetApplier`를 거치므로 풍선이 뜬다 (0.5.3과 같음).

### 백그라운드 업데이트 확인: `UpdateChecker`

- WPF `CheckForUpdatesInBackgroundAsync`를 옮긴다. 시작 뒤 15초, 2분, 10분, 30분에 시도한다. 설치본(`IsSupported`)일 때만 확인한다. 실패하면 다음 시각에 다시, 마지막 실패만 경고 로그. 찾으면 알림 하나를 보내고 끝난다. 앱이 끝나면 조용히 멈춘다.
- 기다리는 함수와 업데이트 확인을 바꿔 끼울 수 있게 해서 실제로 기다리지 않고 테스트한다.

### 화면 오류 안내

- WPF는 `MessageBox`로 "Something went wrong:\n{0}\n\nSee the log folder for details."를 띄웠다. 새 앱은 같은 문구의 **확인 단추 하나짜리 앱 안 오류 창**을 띄운다.
- **한 번에 하나만:** 이미 떠 있으면 새 오류는 로그만 남긴다 (그리는 중 같은 오류가 되풀이될 때 창이 쌓이지 않도록).
- 오류 창을 띄우다 실패하면 로그만 남긴다.

### 소유 창이 없을 때 대화상자 결과 (세션 1에서 넘김)

- 지금은 보이는 창이 없으면 소유 창 없이 띄우고 닫힐 때 `default`를 돌려줘서 "예"와 입력한 글자가 버려진다.
- `ConfirmDialog`·`InputDialog`가 결과를 스스로 갖고, 소유 창 없는 경로가 그 결과를 돌려준다.

## 3. 프리셋 미리보기

설정 → 프리셋에서 프리셋을 고르면 오른쪽에 WPF와 같은 것을 보여 준다: 축소 바탕화면(배경화면, 바탕 색, 아이콘 위치, 위젯 4개, 작업 표시줄 자리) + 강조색 + 저장 항목 요약 표 + 안내. 지금의 `PresetSummary`(이름·항목·안내)를 바꾼다.

### Core: `PresetPreviewLayout`

- 입력: 프리셋, 프리셋 폴더, 현재 주 화면(픽셀 크기, 배율), `IPlatformCapabilities`.
- 출력: 캔버스 크기, 배경화면 파일 경로와 늘이기 방식, 바탕 RGB, 아이콘 위치와 이름, 위젯별 보임·사각형·색과 알파, 사진 위젯 사진 경로·모서리·불투명도, 강조색 RGB(자동이면 없음)와 글자, 요약 줄(라벨, 값).
- WPF `PresetPreviewViewModel.Create`의 규칙을 그대로 옮긴다:
  - 기준 크기: 아이콘 저장 당시 해상도 → 주 모니터 배경화면 정보 → 현재 화면.
  - DIP → 픽셀 비율 = 기준 너비 / 현재 주 화면 DIP 너비. WPF는 `SystemParameters`에서, 새 앱은 `Screens`의 주 화면에서 읽어 넘긴다.
  - 정보 위젯 크기는 `UpgradeLegacySize` + `WidgetSizing.Fit`.
  - 위치가 `NaN`이면 기본 위치: 정보 위젯 오른쪽 위(여백 24), 사진 가운데, 파일 (남는 폭·높이 × 0.3), 음악 오른쪽 아래(작업 표시줄 48 + 여백 24 위).
  - 색: 정보 위젯 Dark `#141820`, Light `#F8FAFC`, Glass 검정 0.4. 파일·음악 Dark `#1F2023`, Light `#F9FAFB`, Glass 검정 0.4. 알파 = 기본 알파 × 불투명도, 최소 0.25.
  - 요약 줄: Wallpaper, Theme, Icons, Widget, Sections, Image, Files, Media, Saved. 값의 규칙과 영어 문구는 WPF와 같다.
- 문구는 리소스로. 설정 창에 이미 있는 번역(구역 이름, 배경화면 위치, 위젯 스타일)은 그것을 쓴다.
- 이 OS에서 지원하지 않는 항목의 줄은 숨긴다. 대응: Wallpaper ↔ `SupportsWallpaper`, Theme ↔ `SupportsThemeColors`, Icons ↔ `SupportsDesktopIcons`, Media ↔ `SupportsMediaSessions` (지금 리눅스는 넷 다 숨김). 숨긴 항목은 축소 바탕화면에서도 그리지 않는다 (배경화면을 숨기면 검은 바탕).

### 앱: `PresetPreviewViewModel`

- 레이아웃을 브러시로 바꿔 바로 보여 준다. **배경화면(640 px)과 사진(480 px) 미리보기는 `ImageLoader.LoadThumbnail`로 백그라운드에서 읽어** 다 되면 채운다. 다 되기 전에 선택이 바뀌면 결과를 버린다.
- 파일이 없거나 깨졌으면 그림 없이 두고, 줄에 "image missing"이 붙는다 (WPF와 같음).
- 언어가 바뀌면 다시 만든다.

### XAML

- WPF의 `Viewbox` + `Grid` + `Canvas` 구조. 아이콘 칸(56×56, 여백 18,6, 모서리 10, `#B3FFFFFF`, 테두리 `#66000000` 2, 툴팁 이름), 위젯 칸(강조색 테두리 6, 글자 "WIDGET"/"FILES"/"MEDIA" 56 굵게 흰색, 모서리 20/16/16), 작업 표시줄 자리(높이 48, `#99101216`)는 크기·색이 같다.
- 세션 3 규칙대로 `ImageBrush` → `Border ClipToBounds` 안의 `Image`, 데이터 트리거 → `IsVisible` 바인딩.
- 안내 문구는 WPF의 "Double-click or press Apply to load. Icons show saved positions only; deleted files are not recreated."와 맞춘다.

## 4. 넘겨받은 작은 수정

| 항목 | 고치는 방법 |
|---|---|
| 아주 큰 PNG·BMP의 순간 메모리 (세션 2) | 해석하면서 줄일 수 있는 형식(JPEG, WebP)은 처음부터 작게 해석한다. 그 밖에는 **1억 화소를 넘으면 깨진 파일처럼 거절**한다(순간 메모리 약 400 MB 이상을 막는다). WPF는 줄이면서 읽어 열 수 있었으므로 이만큼 큰 그림은 열 수 없게 된다 (사용자와 합의). |
| "Show more options"가 Shift를 못 읽음 (세션 3) | 메뉴가 열려 있는 동안 입력은 메뉴 팝업으로 가서 창이 수정 키를 기억하지 못한다. 메뉴의 키·포인터 이벤트에서도 수정 키를 기억해서, 항목을 누를 때 Shift를 누르고 있으면 확장 항목을 보인다 |
| 끌어 놓을 때 자식 요소 위에서 강조가 깜박임 (세션 3) | `DragEnter`도 `DragOver`와 같이 처리한다 |
| 왼쪽·위 가장자리 크기 조절이 끌기 도중 저장 (세션 3) | 다른 가장자리처럼 끌기가 끝날 때만 변경을 알린다 |

하지 않는 것: 도구 모음 단추 2 DIP와 위로 단추 글리프 2 px, 그래프 오른쪽 끝 3 px, `.gitattributes`(사용자가 정함), 세션 3 "minor (deferred)" 정리 목록.

## 테스트

- **Core:** `PresetPreviewLayout`의 기준 크기 우선순위, DIP → 픽셀, 위젯별 기본 위치, `NaN`, 예전 크기 올리기, 스타일 색과 최소 알파, 저장 안 한 항목, 요약 줄(영어·한국어), 지원하지 않는 항목 숨김. 새 리소스 키가 두 언어에 있고 자리표시자가 맞는지는 기존 테스트가 잡는다.
- **앱 (`MoniMS.Avalonia.Tests`):** `TrayMenuBuilder`의 순서·체크·사용 가능·동작·언어 변경, 트레이에서 적용 중 상태, `PresetApplier`·`UpdateChecker`의 알림(가짜 `INotifier`), `UpdateChecker`의 재시도와 멈춤, 오류 창 한 번에 하나, 소유 창 없는 대화상자의 결과, 미리보기 headless 그리기(없는 사진 포함)와 읽는 중 선택 변경, 큰 그림 상한, Shift 메뉴, `DragEnter`, 가장자리 크기 조절 저장 시점.
- **Platform.Windows:** `WindowsTrayIcon`을 만들고 보이고 지우기, 메뉴 ID 대응, 긴 알림 문구 자르기.

## 수동 확인 (Windows)

설치된 MoniMS를 지키는 기존 방법을 따른다: `settings.json`과 `images`를 백업하고 끝나면 똑같이 되돌린다. 설치된 앱을 먼저 끄고 끝나면 `--background`로 다시 켠다. "Windows 시작 시 실행"은 건드리지 않는다.

1. 트레이 아이콘이 뜨고, 더블클릭하면 설정 창, 오른쪽 단추 메뉴의 항목·체크·사용 불가, 한국어·영어 전환
2. 트레이에서 프리셋 적용 → 풍선(정상, 문제 있음), 트레이에서 프리셋 저장
3. 트레이에서 위젯 보이기·숨기기, 함께 편집
4. 설정 창을 닫아도 계속 돎, 다시 실행하면 설정 창, Exit → 아이콘이 사라지고 프로세스가 끝남
5. 탐색기를 다시 시작한 뒤 트레이 아이콘이 돌아오고 메뉴가 됨
6. 프리셋 미리보기를 WPF 0.5.3 캡처와 나란히 비교 (프리셋 2~3개, 사진이 없는 경우 포함)
7. WSL: 창이 뜨고, 설정 창을 닫으면 끝나고, 트레이 오류가 없음. 세션 3에서 PC가 멈춘 적이 있으므로 WSL 창 단계는 사용자에게 묻고 한다.

화면 오류 창과 업데이트 알림은 손으로 일으키기 어려워 테스트로만 확인한다. 실제 업데이트 알림은 4b의 설치 파일 시험에서 본다.

## 끝날 때

- `LINUX_PORT_PLAN.md` Phase 3 절에 세션 4a 결과, 미검증, 4b로 넘길 것을 적고 세션 표를 4a/4b로 고친다.
- `DEVELOPMENT.md`에 새 구조(`ITrayIcon`, `TrayMenuBuilder`, `INotifier`, `UpdateChecker`, `PresetPreviewLayout`)를 적는다.
- `CHANGELOG.md`는 4b에서 고친다 (사용자가 받는 앱은 아직 WPF다).
