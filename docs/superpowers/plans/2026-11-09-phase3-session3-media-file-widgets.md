# Phase 3 세션 3 구현 계획: 음악 위젯, 파일 위젯

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 새 Avalonia 앱에서 음악 위젯과 파일 위젯이 WPF 앱과 같은 모양·동작으로 바탕화면에 뜬다.

**Architecture:** 세션 1의 창 없는 컨트롤러(`MediaWidgetController`, `FileWidgetController`)에 Avalonia 창을 붙인다. WPF `ShellFiles`·`ShellIcons`·`ShellContextMenu`는 Core의 새 인터페이스(`IFileShell`, `IFileIconSource`) 뒤로 옮겨 Platform.Windows에 두고, 리눅스는 빈 구현이다. 파일 동작과 메뉴 구성은 창에서 분리해 화면 없이 테스트한다.

**Tech Stack:** .NET 10, Avalonia 12.1.5, CommunityToolkit.Mvvm 8.4.2, Win32/COM 셸 API, xUnit v3, Avalonia.Headless.XUnit 12.1.5. 새 패키지 없음.

**Spec:** `docs/superpowers/specs/2026-11-05-phase3-avalonia-design.md` (세션 3 행, "셸 기능"), 앞 세션 결과: `docs/LINUX_PORT_PLAN.md` Phase 3 절. **옮길 원본:** `src/MoniMS.App/`의 `ViewModels/MediaWidgetViewModel.cs`, `Views/MediaWidgetWindow.xaml(.cs)`, `ViewModels/FileWidgetViewModel.cs`, `Views/FileWidgetWindow.xaml(.cs)`, `Interop/Shell*.cs`. 규칙·색·문구는 원본 그대로이고, 이 계획은 달라지는 것만 적는다.

## Global Constraints

- 코드 주석은 한국어. 화면 문구는 `Strings.resx`(영어, WPF 문구와 똑같이)와 `Strings.ko.resx`(한국어)에 넣는다. 진단·로그는 영어.
- WPF 앱(`src/MoniMS.App`)은 고치지 않는다. 세션 끝까지 빌드·실행되어야 한다.
- `Core`와 `Platform.Windows`는 Avalonia를 참조하지 않는다.
- 새 NuGet 패키지를 넣지 않는다.
- 설정 파일 호환: `Left`, `Top`, `Width`, `Height`는 WPF와 같은 **DIP**로 저장한다. 창 위치(픽셀)와는 `WidgetPlacement`로만 바꾼다.
- 위젯 창: 장식 없음, 투명 배경, 작업 표시줄에 없음, 보일 때 활성화 안 함, 크기 조절 불가, 맨 위 아님. 기본 창 스타일의 배경·글자색·글꼴 크기는 창에서 직접 덮어쓴다.
- 글꼴: 두 위젯 모두 `FontFamily="Segoe UI Variable Text, Segoe UI"`, `FontSize="12.5"`. 아이콘 글꼴은 `Segoe Fluent Icons, Segoe MDL2 Assets`이고 창 리소스 한 곳에서만 정한다. 글리프 값은 WPF와 같다 (코드에는 `\uE768`처럼 이스케이프로 쓴다).
- 파일을 실제로 지우거나 옮기는 자동 테스트는 임시 폴더 안에서만 한다.
- 커밋은 태스크마다. 파일을 지정해 스테이징하고 `.gitignore`, `CLAUDE.md`, `.claude/`는 넣지 않는다. 커밋 직전에 한국어 설명과 등급을 적는다. 푸시하지 않는다.
- 저장소 밖을 바꾸는 명령과 설치된 MoniMS를 끄는 실행은 직전에 한국어로 설명한다 (CLAUDE.md 형식).
- `CHANGELOG.md`는 고치지 않는다. 사용자가 받는 앱은 아직 WPF다.

## WPF와 달라지는 것 (Avalonia 12.1.5 API를 패키지에서 확인함)

| WPF | 새 앱 | 이유 |
|---|---|---|
| `ColumnDefinition Width="{Binding}"` | 확장자 칸을 `DockPanel.Dock="Right"` + `Width` 바인딩, `ExtensionColumn`은 `double` | `ColumnDefinition`은 트리 밖이라 DataContext 바인딩이 안 된다 |
| `ImageBrush ImageSource="{Binding Art}"` | `Border ClipToBounds` 안의 `Image Stretch="UniformToFill"` | 브러시도 트리 밖이다 (세션 2와 같은 처리) |
| `Width="{Binding ActualHeight, Self}"` | `Width="{Binding $self.Bounds.Height}"` | |
| `DataTrigger`(`IsDropTarget`, `IsHidden`, `Exists`) | `DataTemplate` 안의 `Border Classes.drop="{Binding IsDropTarget}"`, 줄의 `Opacity="{Binding RowOpacity}"` | 컨테이너 테마에는 데이터 트리거가 없다 |
| `IsVisibleChanged`로 이름 상자 초점 | `BeginRename`이 `Post(Input)` 뒤 `ContainerFromItem(item)`에서 `TextBox`를 찾아 글자·선택·초점을 넣는다 | Avalonia에 해당 이벤트가 없다 |
| `TextSearch.TextPath="Name"` | `IsTextSearchEnabled="True"` + `FileItemViewModel.ToString() => Name` | 항목 문자열로 찾는다 |
| `SelectionMode="Extended"` | `SelectionMode="Multiple"` | Ctrl·Shift 선택 |
| `ContextMenuOpening` | `ContextRequested` + 코드에서 만든 `ContextMenu`를 `Open(control)` | 메뉴 키는 `TryGetPosition`이 false |
| `Keyboard.Modifiers` | 창이 터널링 `PointerPressed/Released`·`KeyDown/Up`에서 `_modifiers`를 기억 | 전역 상태가 없다 |
| `Key.System` | `e.Key` + `e.KeyModifiers`, 폴더 이동 키는 터널링 `KeyDown` | |
| 메뉴 `InputGestureText` | `MenuItem.InputGesture = KeyGesture.Parse(...)` (표시만, `HotKey`는 쓰지 않음) | |
| `Slider IsMoveToPointEnabled` | 기본 동작이다. 대신 **막대를 누른 채 끌어도 값이 계속 바뀐다** → 시간 막대는 터널링 `PointerPressed`에서 `BeginSeek`, `PointerReleased`·`PointerCaptureLost`에서 `EndSeek` | 끄는 동안 매번 옮기지 않도록 |
| `DragDrop.DoDragDrop(element, DataObject, ...)` | `DragDrop.DoDragDropAsync(저장해 둔 PointerPressedEventArgs, DataTransfer, effects)`, 파일은 `StorageProvider.TryGetFileFromPathAsync`/`TryGetFolderFromPathAsync`로 얻은 `IStorageItem` | 12의 API. `IStorageItem`은 직접 구현하지 않는다 |
| `e.AllowedEffects`/`e.Effects` | `e.DragEffects`를 읽어 허용 동작을 보고 결과를 다시 쓴다 | |
| `e.Data.GetData(FileDrop)` | `e.DataTransfer.TryGetFiles()` → `TryGetLocalPath()`. 경로가 없는 항목이 있으면 받지 않는다 | |
| `ItemsControl.ContainerFromElement` | `list.GetVisualsAt(e.GetPosition(list))`에서 `ListBoxItem` 조상 | 끌기 이벤트의 `Source`에 기대지 않는다 |
| WPF `Clipboard` | Win32 클립보드를 `IFileShell` 안에서 직접 | `Preferred DropEffect`를 쓰고, Phase 6 구현과 경계를 맞춘다 |
| `MessageBox` | `IDialogService.ConfirmAsync` (await) | 설정 창이 닫혀 있어도 활성 창인 위젯이 소유 창이 된다 |
| `Dispatcher.BeginInvoke` | `Dispatcher.UIThread.Post` | |

타이머(`DispatcherTimer`)는 처음 쓸 때 만든다. 기존 `[Fact]` 테스트가 UI 스레드 밖에서 컨트롤러를 만들기 때문이다.

## 세션 3의 임시 상태

| 항목 | 이번 세션 | 해결 |
|---|---|---|
| 리눅스 아이콘 글꼴 | Segoe 글꼴이 없어 도구 모음 글리프가 네모로 보인다 (파일 위젯은 켤 수 있고, 음악 위젯은 켤 수 없다) | Phase 6 |
| 리눅스 파일 동작 | `SupportsFileActions=false`: 폴더 보기·이동·정렬만 된다. 열기, 복사, 삭제, 이름 바꾸기, 끌어 놓기, 관련 메뉴와 단축키는 숨기거나 무시한다 | Phase 6 |
| `Info`·`Image` 컨트롤러 | 새 `WidgetControllerBase`로 옮기지 않는다 (동작 중인 코드라 이번 범위 밖) | 세션 4에서 판단 |

## Review Focus

1. **보고 있던 폴더가 사라짐, 연결이 끊긴 네트워크 드라이브:** 멈추지 않고 목록 자리에 안내가 뜬다. 왼쪽 목록은 흐려진다. (Task 6 `Missing_folder_shows_a_message_and_clears_the_list`)
2. **이름 바꾸기 도중 확인 창:** 확인 창이 뜨며 초점을 잃어도 이름이 두 번 바뀌거나 창이 두 개 뜨지 않는다. (Task 8 `Rename_is_not_committed_twice_while_the_prompt_is_open`)
3. **explorer 재시작이나 창 닫힘:** 재생 세션 구독 수가 맞고, 저장 대기 중이던 폴더 이동이 사라지지 않는다. (Task 5 `Recreating_the_window_keeps_acquire_and_release_balanced`, Task 7 `Dispose_saves_a_pending_folder_change`)
4. **늦게 끝난 비동기 작업:** 곡이나 폴더를 빠르게 바꾸면 마지막 것만 보이고 버린 비트맵은 해제된다. 깨진 앨범 아트는 앱을 죽이지 않는다. (Task 4 `Late_art_is_discarded_and_disposed`, `Corrupt_art_shows_no_picture`, Task 6 `Late_load_of_an_old_folder_is_ignored`)
5. **밖에서 오는 이상한 입력:** 경로 없는 항목(가상 파일)을 끌어 오거나 다른 프로그램이 클립보드를 잠가도 파일이 건드려지지 않고 상태 표시줄에 안내만 뜬다. (Task 2 `DropFiles_decode_rejects_garbage`, Task 8 `Busy_clipboard_shows_an_error`, Task 10 `Items_without_a_local_path_are_refused`)

---

### Task 1: Core 인터페이스와 리눅스 빈 구현

**Files:**
- Create: `src/MoniMS.Core/Files/IFileShell.cs`, `src/MoniMS.Core/Files/IFileIconSource.cs`
- Modify: `src/MoniMS.Core/Files/FolderReader.cs`, `src/MoniMS.Core/Presets/WidgetResize.cs`, `src/MoniMS.Core/IPlatformCapabilities.cs`, `src/MoniMS.Platform.Windows/WindowsPlatformCapabilities.cs`, `src/MoniMS.Platform.Linux/LinuxPlatformCapabilities.cs`, `src/MoniMS.Platform.Linux/NullServices.cs`, `src/MoniMS.Platform.Linux/LinuxPlatformServices.cs`, `tests/MoniMS.Avalonia.Tests/TestDoubles.cs`
- Test: `tests/MoniMS.Core.Tests/FileWidgetTests.cs`, `tests/MoniMS.Core.Tests/WidgetResizeTests.cs`, `tests/MoniMS.Platform.Linux.Tests/NullServicesTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace MoniMS.Core.Files;

  /// 파일 관리자 보기 설정.
  public readonly record struct FileViewSettings(bool ShowHidden, bool ShowProtected, bool ConfirmRecycle);

  /// 파일 위젯의 OS 동작. 실패는 예외로, 사용자가 취소하면 OperationCanceledException.
  public interface IFileShell
  {
      FileViewSettings GetViewSettings();
      Task OpenAsync(string path, nint owner);
      Task OpenWithAsync(string path, nint owner);
      Task OpenFolderAsync(string folder);           // WPF OpenInExplorer
      Task RevealAsync(string path);                 // WPF ShowInExplorer
      Task<bool> TransferAsync(IReadOnlyList<string> sources, string targetFolder, TransferAction action, nint owner);
      Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently, nint owner);
      /// <exception cref="IOException">이미 있음, 사용 중 등 (메시지는 번역됨)</exception>
      string Rename(string path, string newName);
      /// 클립보드 호출은 IOException으로 실패한다 (다른 프로그램이 잠금).
      void SetClipboard(IReadOnlyList<string> paths, bool cut);
      (IReadOnlyList<string> Paths, bool Cut) GetClipboard();
      bool ClipboardHasFiles();
      void ClearClipboardIfStill(IReadOnlyList<string> paths);
      void CopyPaths(IEnumerable<string> paths);
      /// x, y는 화면 픽셀. handleVerb가 true면 OS에 넘기지 않는다.
      void ShowItemsMenu(nint owner, IReadOnlyList<string> paths, int x, int y, bool extended, Func<string, bool>? handleVerb);
      void ShowFolderMenu(nint owner, string folder, int x, int y, bool extended);
      void ShowProperties(nint owner, IReadOnlyList<string> paths);
  }

  /// <param name="Native">구현만 아는 값 (Windows: 파일 속성).</param>
  public sealed record FileIconRequest(string Key, string Path, bool PerFile, int Native);

  public interface IFileIconSource : IDisposable
  {
      FileIconRequest CreateRequest(string path, bool isFolder, FileAttributes attributes);
      /// 전용 스레드에서 읽는다. 실패하거나 끝나는 중이면 null.
      Task<DecodedPixels?> LoadAsync(FileIconRequest request);
      Task<string> GetDisplayNameAsync(string path);
  }
  ```
  `FolderReader.FolderName(string path)`: 경로의 마지막 부분, 드라이브 루트면 경로 그대로 (WPF `ShellIcons.FolderName`).
  `WidgetResize.FreeRect(SnapRect start, ResizeEdge edge, int dx, int dy, int minWidth, int minHeight)`: WPF `ResizeRect` 규칙.
  `IPlatformCapabilities.SupportsFileActions`: Windows true, 리눅스 false.
  `TestDoubles`: `FakeFileShell`(호출을 `Calls`에 기록, `ClipboardPaths`/`ClipboardCut`, `Throw`로 지정한 예외), `FakeFileIcons`(1×1 픽셀 또는 null, `Loads` 수), `FakeCapabilities.SupportsFileActions`.

- [ ] **Step 1: 시작 기준 확인** — Run: `dotnet build MoniMS.sln -v q` 뒤 `dotnet test`. Expected: 전부 통과. 프로젝트별 통과 수를 기록한다.

- [ ] **Step 2: 실패하는 테스트 작성**

```csharp
// OS마다 경로가 다르므로 Path.Combine과 Path.GetPathRoot로 만든다
[Fact] public void FolderName_returns_the_last_part_without_the_trailing_separator(); // <temp>/Work/ → "Work"
[Fact] public void FolderName_of_a_root_is_the_root();                                // Path.GetPathRoot(현재 폴더) 그대로
// start (100,100,400,300), min 260×130
[Fact] public void FreeRect_right_edge_moves_only_right();   // Right dx=+50 → (100,100,450,300)
[Fact] public void FreeRect_stops_at_the_minimum_keeping_the_opposite_edge(); // Left dx=+1000 → Left 140, Right 400
[Fact] public void FreeRect_corner_moves_both_axes();        // TopLeft dx=-10 dy=-20 → (90,80,400,300)
// 리눅스 빈 구현
[Fact] public void Null_file_shell_reports_defaults_and_does_nothing(); // GetViewSettings == (false,false,true), TransferAsync false, ClipboardHasFiles false
[Fact] public void Null_icon_source_has_no_icons_and_uses_the_folder_name();
[Fact] public void Linux_has_no_file_actions();              // SupportsFileActions == false
```

- [ ] **Step 3: 실패 확인** — Run: `dotnet build tests/MoniMS.Core.Tests -v q`. Expected: `FreeRect`가 없다는 컴파일 오류.

- [ ] **Step 4: 구현** — Interfaces 그대로. `NullFileShell.Rename`은 `PlatformNotSupportedException`(기능이 숨겨져 불리지 않는다), 나머지는 빈 동작. `NullFileIconSource.GetDisplayNameAsync`는 `FolderReader.FolderName`.

- [ ] **Step 5: 통과 확인** — Run: `dotnet test tests/MoniMS.Core.Tests -v q` 뒤 `dotnet build MoniMS.sln -v q`. Expected: 통과. (WSL 확인은 Task 11)

- [ ] **Step 6: 커밋** — `Phase 3: add the file shell interfaces and free resize math`

---

### Task 2: Windows 셸 구현

**Files:**
- Create: `src/MoniMS.Platform.Windows/Files/WindowsFileShell.cs`, `Files/FileClipboard.cs`, `Files/WindowsFileIconSource.cs`, `Files/IconPixels.cs`, `Files/ShellContextMenu.cs`
- Modify: `src/MoniMS.Platform.Windows/Desktop/WindowsWidgetWindowPlatform.cs`, `src/MoniMS.Platform.Windows/WindowsPlatformServices.cs`, `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Platform.Windows.Tests/WindowsFileShellTests.cs`

**Interfaces:**
- Consumes: Task 1의 `IFileShell`, `IFileIconSource`.
- Produces: DI 등록 `IFileShell → WindowsFileShell`, `IFileIconSource → WindowsFileIconSource`.
  ```csharp
  internal static class FileClipboard   // 순수 함수만 테스트한다. 실제 클립보드는 사용자 것이므로 자동 테스트에서 건드리지 않는다
  {
      public static byte[] EncodeDropFiles(IReadOnlyList<string> paths);      // DROPFILES(fWide=1) + 이중 NUL 목록
      public static IReadOnlyList<string> DecodeDropFiles(byte[] data);       // 유니코드·ANSI, 잘못된 데이터면 빈 목록
      public static bool IsCut(int preferredEffect);                          // (e & Move) != 0 && (e & Copy) == 0
  }
  internal static class IconPixels
  {
      public static void Premultiply(byte[] bgra);
      public static void ApplyMaskIfOpaqueMissing(byte[] bgra, byte[] andMask32); // 알파가 전부 0이면 마스크로 만든다
  }
  ```

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[Fact] public void DropFiles_round_trip_keeps_unicode_paths();        // ["C:\\한글\\a.txt", "C:\\b c\\d.txt"]
[Fact] public void DropFiles_decode_reads_an_ansi_list();             // fWide=0
[Fact] public void DropFiles_decode_rejects_garbage();                // [], 4바이트, pFiles가 범위 밖, NUL 없음 → 빈 목록
[Theory] [InlineData(2, true)] [InlineData(5, false)] [InlineData(3, false)]
public void Only_a_pure_move_effect_is_a_cut(int effect, bool cut);
[Fact] public void Rename_changes_only_case();                        // a.txt → A.txt, 디렉터리 항목이 A.txt
[Fact] public void Rename_to_an_existing_name_throws_a_translated_IOException(); // 메시지 == Localizer "File.Error.Exists"
[Fact] public void Rename_of_a_missing_item_throws_a_translated_IOException();
[Fact] public void Premultiply_scales_colors_by_alpha();
[Fact] public void Mask_is_used_only_when_every_alpha_is_zero();
[Fact] public void Plain_files_share_one_icon_per_extension();        // a.txt, b.TXT 같은 Key, PerFile=false
[Fact] public void Executables_and_system_folders_have_their_own_icon();
[Fact] public async Task A_folder_icon_has_square_pixels();           // LoadAsync → Width==Height>0, 길이 W*H*4
[Fact] public void Menu_messages_are_ignored_when_no_menu_is_open();  // ProcessMessage(WM_DRAWITEM) == null
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Platform.Windows.Tests -v q`. Expected: `FileClipboard`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — WPF `Interop/Shell*.cs`를 옮기되:
  - `RunSta`는 `Task`를 돌려주는 도우미 (`RunContinuationsAsynchronously`). `Application.Current.Dispatcher`를 쓰지 않는다. 취소(`1223`, `0x800704C7`)는 `OperationCanceledException`.
  - 클립보드: `OpenClipboard(0)`를 30 ms 간격으로 5번 시도하고 실패하면 `IOException`. `SetClipboardData`가 성공하기 전에는 `GlobalAlloc` 메모리를 직접 해제. `CF_HDROP`, 등록 형식 `Preferred DropEffect`(복사는 5, 잘라내기는 2), `CF_UNICODETEXT`.
  - 아이콘: `SHGetFileInfoW` 플래그는 WPF와 같고, `GetIconInfo` + `GetDIBits`로 32bpp top-down BGRA를 읽어 미리 곱한 알파의 `DecodedPixels`로 돌려준다. `hbmColor`·`hbmMask`·`hIcon`을 모두 해제한다.
  - `Keyboard.Modifiers` → `GetKeyState(VK_CONTROL/VK_SHIFT)`.
  - `Rename` 문구는 `Localizer`의 새 키 `File.Error.Exists`({0}), `File.Error.InUse`, `File.Error.RenameDenied`, `File.Error.Gone`.
  - `WindowsWidgetWindowPlatform.ProcessMessage` 맨 앞에서 `ShellContextMenu.HandleMessage`를 부르고, 처리했으면 그 결과를 돌려준다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet test tests/MoniMS.Platform.Windows.Tests -v q` 뒤 `dotnet test tests/MoniMS.Core.Tests -v q`. Expected: 통과 (번역 키 일치 테스트 포함).

- [ ] **Step 5: 커밋** — `Phase 3: move the shell file actions and icons behind interfaces`

---

### Task 3: 위젯 창 공통 부품

**Files:**
- Create: `src/MoniMS.Avalonia/Services/WidgetControllerBase.cs`, `src/MoniMS.Avalonia/Views/WidgetEditDrag.cs`, `src/MoniMS.Avalonia/Views/WidgetBrushes.cs`
- Modify: `src/MoniMS.Avalonia/Views/ImageWidgetWindow.axaml.cs`
- Test: `tests/MoniMS.Avalonia.Tests/WidgetControllerBaseTests.cs`, `tests/MoniMS.Avalonia.Tests/WidgetBrushesTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  /// 편집 모드의 이동·크기 조절. ImageWidgetWindow의 코드를 옮긴 것 (가장자리 10 DIP, 모서리 22 DIP).
  internal sealed class WidgetEditDrag : IDisposable
  {
      /// resize: (시작 사각형, 변, dx, dy, 배율) → 새 사각형
      public WidgetEditDrag(Window window, Func<SnapRect, ResizeEdge, int, int, double, SnapRect> resize);
      public event EventHandler? Finished;
      public bool IsEditMode { get; set; }          // 끄면 진행 중인 조절을 끝내고 커서를 지운다
      public StandardCursorType? EdgeCursor { get; }
      public void OnPressed(PointerPressedEventArgs e);
      public void OnMoved(PointerEventArgs e);
      public void OnReleased(PointerReleasedEventArgs e);
      public void OnCaptureLost();
  }

  /// 위젯 창 하나의 생명주기. Initialize 전에는 창을 만들지 않는다.
  public abstract class WidgetControllerBase<TWindow> : IDisposable where TWindow : Window
  {
      protected WidgetControllerBase(IWidgetWindowPlatform platform, IThemeService theme, WidgetWindowOptions options, ILogger logger);
      protected TWindow? Window { get; }
      protected WidgetWindowHost? Host { get; }
      protected bool IsInitialized { get; }
      protected abstract TWindow CreateWindowCore();
      protected abstract void ApplyToWindow();
      protected virtual void OnWindowGone();        // 창이 사라짐 (view model 멈추기)
      protected TWindow EnsureWindow();
      protected IReadOnlyList<ScreenArea> CurrentScreens();
      protected void PlaceWindow(double left, double top);   // ToPixels + Clamp(KeepVisible 80 DIP)
      protected void Safe(Action action, string what);
      public void Initialize();
      internal Func<IReadOnlyList<ScreenArea>>? ScreensOverride { get; set; }
      internal TimeSpan RecreateDelay { get; set; }          // 기본 3초
      public virtual void Dispose();
  }

  internal static class WidgetBrushes
  {
      public static Color ScaleAlpha(Color c, double factor);
      public static Color CardBackground(string hex, double opacity);   // 결과 알파가 0이면 1 (WPF 규칙)
      public static Color CardBorder(string hex, double opacity);       // Max(opacity, 0.3)
      public static void Set(Window window, string key, Color color);
  }
  ```
  재생성·닫힘·강조색·화면 변경 흐름은 `InfoWidgetController`와 같다.

- [ ] **Step 1: 실패하는 테스트 작성** (창 하나를 만드는 테스트용 파생 클래스 사용)

```csharp
[AvaloniaFact] public void Nothing_is_created_before_Initialize();
[AvaloniaFact] public void Unexpected_close_recreates_the_window_after_the_delay(); // RecreateDelay = 1 ms, Dispatcher 돌린 뒤 새 창, OnWindowGone 1번
[AvaloniaFact] public void Desktop_restart_replaces_the_window_once();
[AvaloniaFact] public void App_shutdown_close_does_not_recreate();
[AvaloniaFact] public void Accent_change_reapplies_the_window();
[AvaloniaFact] public void Dispose_unsubscribes_and_closes();   // AccentSubscribers == 0, DesktopRestartedSubscribers == 0
[AvaloniaFact] public void PlaceWindow_keeps_part_of_the_window_on_screen();
[Fact] public void Fully_transparent_card_keeps_alpha_one();    // CardBackground("#FF1F2023", 0).A == 1
[Fact] public void Card_border_never_fades_below_30_percent();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `WidgetControllerBase`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — `WidgetEditDrag`는 `ImageWidgetWindow`의 이동·크기 조절 코드를 옮긴다. `ImageWidgetWindow`는 비율을 지키는 `WidgetResize.Rect`를 넘기고 `EdgeCursor`는 그대로 내보낸다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`. Expected: 새 테스트와 기존 `ImageWidgetWindowTests` 통과.

- [ ] **Step 5: 커밋** — `Phase 3: share the widget edit drag and window lifecycle`

---

### Task 4: 음악 위젯 view model

**Files:**
- Create: `src/MoniMS.Avalonia/ViewModels/MediaWidgetViewModel.cs`
- Modify: `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`, `tests/MoniMS.Avalonia.Tests/TestDoubles.cs`
- Test: `tests/MoniMS.Avalonia.Tests/MediaWidgetViewModelTests.cs`

**Interfaces:**
- Consumes: `IMediaSessionSource`, `IAudioVolumeControl`.
- Produces: WPF와 같은 공개 멤버 (`HasMedia`, `Title`, `Subtitle`, `AppName`, `CanSwitch`, `SwitchToolTip`, `Art`(`Bitmap?`), `IsPlaying`, `CanPlayPause`, `CanNext`, `CanPrevious`, `HasTimeline`, `PositionText`, `DurationText`, `Progress`, `CanSeek`, `SeekToolTip`, `VolumeLevel`, `IsMuted`, `VolumeAvailable`, `VolumeToolTip`, `IsCovered`, `PlayPauseGlyph`, `PlayPauseToolTip`, `VolumeGlyph`, `SetActive`, `SetVolumeTarget`, `BeginSeek`, `EndSeek`, `RefreshVolume`, `NudgeVolume`, 명령 `PlayPauseCommand`, `NextCommand`, `PreviousCommand`, `SwitchSessionCommand`, `ToggleMuteCommand`). 테스트용 `internal void Tick()`(시계 한 번), `internal Task? PendingArt`.
- `TestDoubles`: `FakeMedia`의 `Current`를 설정 가능하게 하고 `SeekCalls`·`PlayPauses`를 기록한다. 새 `FakeVolume`(`App`, `System` 상태, `Sets` 기록).

새 문구 키 (영어는 WPF `MediaWidgetViewModel.cs`와 `MediaWidgetWindow.xaml` 그대로):
`Media.Widget.Empty.Title`, `.Empty.Hint`, `.Empty.Unavailable`, `.Play`, `.Pause`, `.Previous`, `.Next`, `.Mute`, `.Position`, `.Volume`, `.SwitchPlayer`, `.Seek.Hint`, `.Seek.Denied`({0}), `.SwitchTo`({0}), `.Volume.System`, `.Volume.App`({0}), `.Volume.Unsupported`({0}), `.Volume.NoSound`({0}). 편집 안내는 `Image.EditHint`를 쓴다.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[AvaloniaFact] public void Empty_state_shows_the_hint_or_unavailable_text();
[AvaloniaFact] public void Title_falls_back_to_the_app_name_and_subtitle_skips_duplicates(); // Artist==Album이면 한 번만
[AvaloniaFact] public void SetActive_acquires_once_and_release_is_balanced();
[AvaloniaFact] public void Clock_moves_progress_without_seeking();              // Tick 뒤 SeekCalls 0
[AvaloniaFact] public void Pressing_the_bar_seeks_once_on_release();            // BeginSeek, Progress 여러 번, EndSeek → SeekCalls 1
[AvaloniaFact] public void Releasing_without_moving_does_not_seek();
[AvaloniaFact] public void Clock_does_not_fight_the_pointer_while_seeking();
[AvaloniaFact] public void App_target_uses_the_app_volume_and_system_target_the_system_volume();
[AvaloniaFact] public void Raising_the_volume_unmutes();
[AvaloniaFact] public void Wheel_moves_two_per_notch_and_stops_at_the_ends();
[AvaloniaFact] public void Volume_tooltip_explains_why_it_is_unavailable();     // ProcessNames 없음, 소리 세션 없음
[AvaloniaFact] public async Task Late_art_is_discarded_and_disposed();          // 곡 A 디코딩 중 곡 B → Art는 B, A는 해제
[AvaloniaFact] public async Task Replaced_art_is_disposed_after_the_swap();
[AvaloniaFact] public async Task Corrupt_art_shows_no_picture();                // 바이트 [1,2,3] → Art null, 예외 없음
[AvaloniaFact] public void Language_change_rewrites_the_empty_text();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `MediaWidgetViewModel`이 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — WPF 코드를 옮긴다. 앨범 아트는 `Bitmap.DecodeToWidth(stream, 256)`을 `Task.Run`에서 실행한다. `Localizer.LanguageChanged`를 구독하고 `Dispose`에서 푼다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`, `dotnet test tests/MoniMS.Core.Tests -v q`. Expected: 통과.

- [ ] **Step 5: 커밋** — `Phase 3: port the media widget view model`

---

### Task 5: 음악 위젯 창과 컨트롤러

**Files:**
- Create: `src/MoniMS.Avalonia/Views/MediaWidgetWindow.axaml`, `.axaml.cs`
- Modify: `src/MoniMS.Avalonia/Services/MediaWidgetController.cs`, `src/MoniMS.Avalonia/AppServices.cs`, `src/MoniMS.Avalonia/App.axaml.cs`, `tests/MoniMS.Avalonia.Tests/TestDoubles.cs`, `NoLiteralTextTests.cs`, `WidgetControllerTests.cs`, `ManagerViewModelTests.cs`, `ManagerWindowTests.cs`
- Test: `tests/MoniMS.Avalonia.Tests/MediaWidgetWindowTests.cs`

**Interfaces:**
- Consumes: `WidgetControllerBase<T>`, `WidgetEditDrag`, `WidgetBrushes`, `MediaWidgetViewModel`, `IPlatformCapabilities`.
- Produces:
  ```csharp
  public sealed class MediaWidgetController : WidgetControllerBase<MediaWidgetWindow>, IMediaWidgetHost
  {
      public MediaWidgetController(ISettingsStore settings, IThemeService theme, MediaWidgetViewModel vm,
          IWidgetWindowPlatform platform, IPlatformCapabilities capabilities, ILogger<MediaWidgetController> logger);
      // 기존 공개 멤버 유지: LayoutChanged, Layout, IsEditMode, GetCurrentLayout, ApplyLayout, Update, SetEditMode
  }
  public partial class MediaWidgetWindow : Window
  {
      public MediaWidgetWindow(MediaWidgetViewModel vm);
      public event EventHandler? MovedOrResized;
      public void ApplyStyle(WidgetStyle style, Color accent, double backgroundOpacity);
      public void SetEditMode(bool enabled);
  }
  ```
  `TestControllers.Media(settings)`: 가짜로 채운 컨트롤러. 테스트의 `new MediaWidgetController(...)`를 모두 이것으로 바꾼다.

창 규칙: `WidgetWindowOptions(Activatable: false)`, 클릭 통과 아님. 처음 위치는 주 화면 작업 영역 오른쪽 아래(24 DIP 여백). 크기는 `MinWidth`·`MinHeight` 이상. 색은 `Mw*` 리소스로 WPF `ApplyStyle` 표 그대로이고, 강조색은 `layout.AccentColor`가 올바른 형식이면 그 색, 아니면 시스템 강조색이다. 슬라이더는 창의 `Styles`에서 `Slider.volume:horizontal`, `Slider.seek:horizontal`로 템플릿을 덮어쓴다 (`Styles.axaml`과 같은 방식, 채운 부분은 `PART_DecreaseButton`의 4 px 막대). `AutomationProperties.Name`은 WPF와 같은 의미의 번역 문구.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[AvaloniaFact] public void Hidden_layout_creates_no_window_and_does_not_watch_media();
[AvaloniaFact] public void Showing_places_the_first_run_window_at_the_bottom_right();
[AvaloniaFact] public void Saved_position_from_wpf_is_restored();                 // DIP → 픽셀
[AvaloniaFact] public void Hiding_stops_watching_media();
[AvaloniaFact] public void Unsupported_platform_never_shows_the_widget();         // SupportsMediaSessions=false, Visible=true
[AvaloniaFact] public void Moving_saves_dips();                                   // MovedOrResized 뒤 Layout과 저장 파일
[AvaloniaFact] public void Widget_is_pinned_without_click_through_or_activation(); // Applied.Activatable=false, ClickThrough false
[AvaloniaFact] public void Recreating_the_window_keeps_acquire_and_release_balanced(); // 재시작 뒤 Acquired - Released == 1
[AvaloniaFact] public void Style_table_matches_wpf();                             // Dark·Light·Glass의 배경, 글자색
[AvaloniaFact] public void Light_accent_gets_black_text();                        // luminance > 0.7
[AvaloniaFact] public void Wheel_changes_the_volume_but_not_in_edit_mode();
[AvaloniaFact] public void Edit_overlay_covers_the_buttons();                     // 편집 모드 클릭 시 PlayPause 0번
[AvaloniaFact] public void Pressing_and_dragging_the_time_bar_seeks_once();       // 실제 포인터 입력 (window.MouseDown/MouseMove/MouseUp)
[AvaloniaFact] public void Entering_the_widget_rereads_the_volume();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `MediaWidgetWindow`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — 위 Interfaces와 "WPF와 달라지는 것" 표대로 옮긴다. `AppServices`에 `MediaWidgetViewModel`을 등록하고, `App.Start`에서 사진 위젯 다음에 `Initialize()`를 부른다. `IsCovered = host.IsOccluded`. `NoLiteralTextTests.Allowed`에 `"MoniMS Media Widget"`을 더한다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet build MoniMS.sln -v q` 뒤 `dotnet test`. Expected: 전부 통과.

- [ ] **Step 5: 커밋** — `Phase 3: show the media widget window`

---

### Task 6: 아이콘 캐시와 파일 위젯 view model

**Files:**
- Create: `src/MoniMS.Avalonia/Services/FileIconCache.cs`, `src/MoniMS.Avalonia/ViewModels/FileWidgetViewModel.cs`, `src/MoniMS.Avalonia/ViewModels/FileItemViewModel.cs`
- Modify: `src/MoniMS.Avalonia/ViewModels/FileWidgetSettingsViewModel.cs`(기존 `SidebarFolderViewModel` 확장), `src/MoniMS.Avalonia/Views/ManagerWindow.axaml`, `src/MoniMS.Avalonia/Services/WindowService.cs`, `src/MoniMS.Avalonia/AppServices.cs`, `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Avalonia.Tests/FileIconCacheTests.cs`, `FileWidgetViewModelTests.cs`, `SettingsTabViewModelTests.cs`

**Interfaces:**
- Consumes: `IFileIconSource`, `IFileShell.GetViewSettings`, `IFileNameComparer`, `FolderReader`, `FileTransferRules`.
- Produces:
  ```csharp
  public sealed class FileIconCache(IFileIconSource source)
  {
      /// 있으면 바로, 없으면 null을 돌려주고 읽은 뒤 UI 스레드에서 loaded. UI 스레드 전용.
      public Bitmap? Get(string path, bool isFolder, FileAttributes attributes, Action<Bitmap?> loaded);
      public Task<string> GetDisplayNameAsync(string path);
  }
  public sealed partial class FileItemViewModel : ObservableObject
  {
      // Entry, Path, Name, DisplayName, Extension, IsFolder, IsHidden, Icon(첫 읽기에 요청), IsRenaming, IsDropTarget, internal Update
      public double RowOpacity { get; }      // 숨김 0.6, 아니면 1
      public override string ToString();     // Name
  }
  public sealed partial class SidebarFolderViewModel // 기존에 추가
  {
      public SidebarFolderViewModel(string path, FileIconCache? icons = null);
      public Bitmap? Icon { get; }           // 있는 폴더만, 확인 뒤에 요청
      [ObservableProperty] bool IsDropTarget;
      public double RowOpacity { get; }      // Exists면 1, 아니면 0.5
      // Name은 관찰 가능 속성이 되고 표시 이름을 나중에 받는다
  }
  public sealed record BreadcrumbViewModel(string Name, string Path, bool IsFirst);
  public sealed class ItemsLoadedEventArgs(IReadOnlyList<string> select, bool rename, bool sameFolder) : EventArgs;
  public sealed partial class FileWidgetViewModel : ObservableObject, IDisposable
  {
      public FileWidgetViewModel(FileIconCache icons, IFileShell shell, IFileNameComparer names, ILogger<FileWidgetViewModel> logger);
      // WPF와 같은 공개 멤버: Folders, Items, CurrentPath, CurrentRoot, Breadcrumbs, Message, Error, SelectedCount, SortBy,
      // SortDescending, NameSortGlyph, ExtensionSortGlyph, ExtensionColumnWidth, ListWidth, StatusText, StateChanged, ItemsLoaded,
      // SetFolders, SetActive, ApplyView, Navigate, GoBack, GoForward, GoUp, Refresh, Sort, SetSort, ResizeExtensionColumn,
      // CommitColumnWidth, ReloadAndSelectAsync, ShowError (와 Command들)
      public double ExtensionColumn { get; } // WPF 식과 같은 값
      public FileIconCache Icons { get; }
      internal Task? PendingLoad { get; }
      internal bool IsWatching { get; }
  }
  ```

새 문구 키 (영어는 WPF `FileWidgetViewModel.cs` 그대로): `File.Status.One`, `File.Status.Many`({0}), `File.Status.SelectedOne`, `File.Status.SelectedMany`({0}), `File.Message.Denied`, `File.Message.NotFound`, `File.Message.Empty`, `File.Error.BadPath`({0}). `Message`는 키를 기억해 언어가 바뀌면 다시 읽는다 (예외 문구는 그대로 둔다).

`UpdateLocation`의 드라이브 표시 이름은 UI 스레드에서 바로 읽지 않는다. 먼저 `FolderName`을 보여 주고 `GetDisplayNameAsync` 결과가 오면 같은 폴더일 때만 바꾼다 (네트워크 드라이브에서 멈추지 않도록).

- [ ] **Step 1: 실패하는 테스트 작성** (임시 폴더의 진짜 파일 + `FakeFileIcons`, `FakeFileShell`)

```csharp
[AvaloniaFact] public async Task Same_extension_loads_one_icon();                 // Loads == 1, 대기자 2명 모두 콜백
[AvaloniaFact] public async Task Null_icons_are_remembered();
[AvaloniaFact] public async Task Per_file_cache_is_emptied_past_its_limit_without_disposing(); // 2000개 넘게, 이전 비트맵 여전히 유효
[AvaloniaFact] public async Task Folder_contents_are_sorted_folders_first();
[AvaloniaFact] public async Task Reload_keeps_rows_and_adds_only_new_ones();      // 같은 줄 객체 유지
[AvaloniaFact] public async Task Missing_folder_shows_a_message_and_clears_the_list();
[AvaloniaFact] public async Task Late_load_of_an_old_folder_is_ignored();
[AvaloniaFact] public async Task Empty_folder_says_so();
[AvaloniaFact] public async Task File_changes_are_noticed_while_active();         // 파일 생성 뒤 목록에 나타날 때까지 대기(최대 5초)
[AvaloniaFact] public void Hidden_widget_stops_watching();
[AvaloniaFact] public async Task Back_forward_and_up_keep_history_and_select_the_child();
[AvaloniaFact] public async Task SetFolders_follows_a_preset_folder();
[AvaloniaFact] public async Task Removing_the_open_root_moves_to_the_first_folder();
[AvaloniaFact] public void Extension_column_shrinks_on_a_narrow_list();           // Min(100, Max(40, ListWidth*.35))
[AvaloniaFact] public void Breadcrumbs_start_at_the_sidebar_folder();
[AvaloniaFact] public void Invalid_path_shows_an_error_instead_of_throwing();
[AvaloniaFact] public void Status_text_counts_items_and_selection();
[AvaloniaFact] public void Language_change_rewrites_status_and_message();
[AvaloniaFact] public async Task Sidebar_row_dims_when_the_folder_is_missing();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `FileIconCache`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — WPF 코드를 옮긴다. 비트맵은 `ImageLoader`와 같은 방식 (`new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, ...)`). 캐시를 비울 때 비트맵을 `Dispose`하지 않는다 (아직 줄에서 쓰는 중일 수 있다). 설정 탭 폴더 목록에 16×16 아이콘을 더하고 "폴더 아이콘은 없다" 주석을 지운다. `FileWidgetSettingsViewModel` 생성자 끝에 `FileIconCache? icons = null`을 더하고 `WindowService`가 넘긴다 (기존 테스트는 그대로 컴파일된다). `AppServices`에 `FileIconCache`와 `FileWidgetViewModel`을 등록한다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`, `dotnet test tests/MoniMS.Core.Tests -v q`. Expected: 통과.

- [ ] **Step 5: 커밋** — `Phase 3: port the file widget view model and icon cache`

---

### Task 7: 파일 위젯 창 (보기)과 컨트롤러

**Files:**
- Create: `src/MoniMS.Avalonia/Views/FileWidgetWindow.axaml`, `.axaml.cs`
- Modify: `src/MoniMS.Avalonia/Services/FileWidgetController.cs`, `src/MoniMS.Avalonia/App.axaml.cs`, `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`, `tests/MoniMS.Avalonia.Tests/TestDoubles.cs`, `NoLiteralTextTests.cs`, 컨트롤러를 만드는 테스트들
- Test: `tests/MoniMS.Avalonia.Tests/FileWidgetWindowTests.cs`

**Interfaces:**
- Consumes: `WidgetControllerBase<T>`, `WidgetEditDrag`, `WidgetBrushes`, `FileWidgetViewModel`.
- Produces:
  ```csharp
  /// FileWidgetActions가 왼쪽 목록을 고칠 때 쓴다.
  public interface IFileSidebar
  {
      void AddFolders(IEnumerable<string> folders);
      void RemoveFolder(string folder);
      bool ContainsFolder(string folder);
  }
  public sealed class FileWidgetController : WidgetControllerBase<FileWidgetWindow>, IFileWidgetHost, IFileSidebar
  {
      public FileWidgetController(ISettingsStore settings, IThemeService theme, FileWidgetViewModel vm, IFileShell shell,
          IDialogService dialogs, IPlatformCapabilities capabilities, IWidgetWindowPlatform platform, ILogger<FileWidgetController> logger);
      // 기존 공개 멤버 유지
  }
  public partial class FileWidgetWindow : Window
  {
      public event EventHandler? MovedOrResized;
      public void ApplyStyle(WidgetStyle style, Color accent, double backgroundOpacity);
      public void SetEditMode(bool enabled);
      internal IReadOnlyList<FileItemViewModel> SelectedItems();  // 목록 순서
  }
  ```
  `TestControllers.Files(settings)`: 가짜로 채운 컨트롤러.

창 규칙: `WidgetWindowOptions(Activatable: true)`, 클릭 통과 아님. 처음 위치는 작업 영역의 30% 지점(WPF 식). 폴더 이동·정렬·열 너비 저장은 2초 모아서 한 번만 (`Dispose` 때 남은 것을 저장). 스크롤바 색은 창 리소스에서 `StrongStrokeBrush`, `SubtleTextBrush`, `AccentBrush`를 덮어쓴다. 문구 키: `File.Tool.Back(.Tip)`, `Forward`, `Up`, `Refresh`, `File.AddFolder(.Tip)`, `File.List.Folders`, `File.List.Files`, `File.Column.Name`, `File.Column.Extension`, `File.Column.SortName`, `File.Column.SortExtension`, `File.Column.DragTip`.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[AvaloniaFact] public void No_folders_means_no_window();
[AvaloniaFact] public void Widget_is_activatable_and_not_click_through();
[AvaloniaFact] public void First_run_position_matches_wpf();
[AvaloniaFact] public void Saved_position_from_wpf_is_restored();
[AvaloniaFact] public async Task Navigating_saves_once_after_the_delay();         // 저장 지연을 짧게 바꿔 파일 쓰기 1번
[AvaloniaFact] public async Task Dispose_saves_a_pending_folder_change();
[AvaloniaFact] public void Style_table_matches_wpf();
[AvaloniaFact] public async Task Rows_show_name_and_extension_columns();
[AvaloniaFact] public async Task Large_folder_creates_only_visible_rows();        // 파일 2000개, ListBoxItem < 100
[AvaloniaFact] public async Task Long_breadcrumb_scrolls_to_the_current_folder();
[AvaloniaFact] public void Dragging_the_column_grip_changes_the_width_and_saves();
[AvaloniaFact] public void Edit_mode_blocks_the_list();
[AvaloniaFact] public async Task Resizing_keeps_the_minimum_size();
[AvaloniaFact] public async Task Language_change_updates_visible_text();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `FileWidgetWindow`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — 표대로 XAML을 옮긴다. 줄 템플릿은 `Height="26"`, 왼쪽 목록 줄은 `Height="28"`, 왼쪽 열은 `3*`(96~170), 오른쪽 열은 `7*`로 WPF와 같다. `ListBox`는 기본 `VirtualizingStackPanel`을 쓴다. `App.Start`에서 음악 위젯 다음에 `Initialize()`. `NoLiteralTextTests.Allowed`에 `"MoniMS File Widget"`을 더한다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet build MoniMS.sln -v q` 뒤 `dotnet test`. Expected: 전부 통과.

- [ ] **Step 5: 커밋** — `Phase 3: show the file widget window`

---

### Task 8: 파일 동작, 마우스, 키보드, 이름 바꾸기

**Files:**
- Create: `src/MoniMS.Avalonia/Services/FileWidgetActions.cs`, `src/MoniMS.Avalonia/Views/FileWidgetWindow.Input.cs`
- Modify: `src/MoniMS.Avalonia/Views/FileWidgetWindow.axaml(.cs)`, `src/MoniMS.Avalonia/Services/FileWidgetController.cs`, `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Avalonia.Tests/FileWidgetActionsTests.cs`, `FileWidgetInputTests.cs`

**Interfaces:**
- Consumes: `IFileShell`, `IDialogService`, `IFileSidebar`, `FileWidgetViewModel`.
- Produces:
  ```csharp
  public enum RenameOutcome { Finished, KeepEditing }

  /// 파일 동작. 창과 분리해서 화면 없이 테스트한다. 실패는 상태 표시줄로 보내고 밖으로 던지지 않는다.
  public sealed class FileWidgetActions(FileWidgetViewModel vm, IFileShell shell, IDialogService dialogs,
      IFileSidebar sidebar, IPlatformCapabilities capabilities, Func<nint> owner)
  {
      public const int ConfirmOpenCount = 15;
      public IFileSidebar Sidebar { get; }
      public bool CanAct { get; }                               // capabilities.SupportsFileActions
      public Task OpenAsync(IReadOnlyList<FileItemViewModel> items);
      public Task OpenWithAsync(FileItemViewModel item);
      public Task OpenFolderAsync(string folder);
      public Task RevealAsync(string path);
      public void Copy(IReadOnlyList<FileItemViewModel> items, bool cut);
      public void CopyAsPath(IEnumerable<string> paths);
      public bool ClipboardHasFiles();
      public Task PasteAsync(string? targetFolder);
      public Task DeleteAsync(IReadOnlyList<FileItemViewModel> items, bool permanently);
      public Task NewFolderAsync();
      public Task AddFoldersAsync();
      public void ShowProperties(IReadOnlyList<string> paths);
      /// Enter면 잘못된 이름은 계속 고치게 하고, 초점을 잃었으면 취소한다.
      public Task<RenameOutcome> CommitRenameAsync(FileItemViewModel item, string text, bool fromEnter);
      public Task TransferAsync(IReadOnlyList<string> paths, string target, TransferAction action);
      public void Run(Action action);                           // 예외를 상태 표시줄로
  }
  ```

문구 키: `File.Error.Clipboard`({0}), `File.Error.IntoItself`, `File.Error.NewFolder`({0}), `File.Confirm.OpenMany`({0}), `File.Confirm.Extension`, `File.Rename.Name`. 취소(`OperationCanceledException`)는 조용히 넘어간다. 잡는 예외: `IOException`, `UnauthorizedAccessException`, `InvalidOperationException`, `ArgumentException`, `ExternalException`(`COMException`, `Win32Exception` 포함). `CanAct`가 false면 폴더 이동 외의 동작은 아무것도 하지 않는다.

입력 규칙은 WPF `FileWidgetWindow.xaml.cs`의 "마우스", "키보드", "이름 바꾸기" 절 그대로다. 여러 개 선택한 항목을 수정 키 없이 누르면 터널링 `PointerPressed`에서 처리된 것으로 막아 선택을 유지하고, 끌지 않고 놓으면 그 항목만 선택한다. 창이 `Deactivated`되면 이름 바꾸기를 초점 잃음으로 확정한다. `_renameBusy`는 `await`를 지나는 동안 내내 유지한다.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
// FileWidgetActionsTests
[AvaloniaFact] public async Task Single_folder_opens_inside_the_widget();
[AvaloniaFact] public async Task More_than_15_items_ask_first();                  // 거절하면 Open 0번, 15개면 묻지 않음
[AvaloniaFact] public async Task Mixed_selection_opens_folders_in_the_file_manager();
[AvaloniaFact] public async Task Paste_of_a_cut_clears_the_clipboard_after_success();
[AvaloniaFact] public async Task Pasting_a_folder_into_itself_explains_why();
[AvaloniaFact] public void Busy_clipboard_shows_an_error();                       // SetClipboard가 IOException → Error에 문구
[AvaloniaFact] public async Task User_cancel_is_silent();                         // OperationCanceledException → Error null
[AvaloniaFact] public async Task New_folder_is_unique_and_starts_rename();        // ItemsLoaded Rename=true, 임시 폴더
[AvaloniaFact] public async Task Same_name_ends_rename_without_touching_the_file();
[AvaloniaFact] public async Task Invalid_name_keeps_editing_on_enter_and_cancels_on_focus_loss();
[AvaloniaFact] public async Task Changing_the_extension_asks_first();
[AvaloniaFact] public async Task Actions_do_nothing_without_platform_support();   // CanAct=false → shell 호출 0
// FileWidgetInputTests (window.MouseDown / KeyPress)
[AvaloniaFact] public async Task Double_click_opens_the_item();
[AvaloniaFact] public async Task Pressing_empty_space_clears_the_selection();
[AvaloniaFact] public async Task Pressing_one_of_many_selected_keeps_them_until_release();
[AvaloniaFact] public async Task Ctrl_A_selects_all_and_status_counts_them();
[AvaloniaFact] public async Task Typing_jumps_to_a_matching_name();
[AvaloniaFact] public async Task Shortcuts_call_the_actions();                    // Enter, F2, Del, Shift+Del, Ctrl+C/X/V, Ctrl+Shift+C/N, F5, Ctrl+R, Alt+Enter, Backspace
[AvaloniaFact] public async Task Alt_arrows_navigate_even_with_focus_in_the_list();
[AvaloniaFact] public async Task Mouse_back_and_forward_buttons_navigate();
[AvaloniaFact] public async Task Rename_box_selects_the_name_without_the_extension();
[AvaloniaFact] public async Task Escape_cancels_rename();
[AvaloniaFact] public async Task Rename_is_not_committed_twice_while_the_prompt_is_open(); // 확인 대기 중 LostFocus·Deactivated → 묻기 1번, Rename 1번
[AvaloniaFact] public async Task Shortcuts_are_ignored_while_renaming_and_in_edit_mode();
```

`FakeDialogs`는 대기 중인 질문을 테스트가 나중에 답할 수 있게 `ConfirmGate`(`TaskCompletionSource<bool>?`)를 추가한다.

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `FileWidgetActions`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — 위 규칙대로. 컨트롤러가 생성자에서 `FileWidgetActions`를 만들고 (`owner`는 `() => Host?.Handle ?? 0`) 창에 넘긴다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`. Expected: 통과.

- [ ] **Step 5: 커밋** — `Phase 3: add file actions, keyboard and rename to the file widget`

---

### Task 9: 우클릭 메뉴

**Files:**
- Create: `src/MoniMS.Avalonia/Services/FileMenuBuilder.cs`, `src/MoniMS.Avalonia/Views/FileWidgetWindow.Menu.cs`
- Modify: `src/MoniMS.Avalonia/Views/FileWidgetWindow.axaml`, `src/MoniMS.Core/Localization/Strings.resx`, `Strings.ko.resx`
- Test: `tests/MoniMS.Avalonia.Tests/FileMenuBuilderTests.cs`, `FileWidgetMenuTests.cs`

**Interfaces:**
- Consumes: `FileWidgetActions`, `FileWidgetViewModel`.
- Produces:
  ```csharp
  /// 메뉴 한 줄. Run이 null이고 Children도 없으면 구분선이다.
  public sealed record FileMenuEntry(string Text, string Glyph, Action? Run, string? Gesture = null, bool Enabled = true,
      bool Bold = false, bool? Checked = null, IReadOnlyList<FileMenuEntry>? Children = null)
  {
      public static readonly FileMenuEntry Separator;
  }
  public sealed class FileMenuBuilder(FileWidgetViewModel vm, FileWidgetActions actions)
  {
      /// beginRename, showClassic은 창이 맡는 동작이다.
      public IReadOnlyList<FileMenuEntry> ForItems(IReadOnlyList<FileItemViewModel> items, Action<FileItemViewModel> beginRename, Action showClassic);
      public IReadOnlyList<FileMenuEntry> ForBackground(Action newFolder, Action showClassic);
      public IReadOnlyList<FileMenuEntry> ForSidebar(SidebarFolderViewModel folder);
      public IReadOnlyList<FileMenuEntry> ForSidebarBackground();
  }
  ```

항목·순서·아이콘·단축키 표시는 WPF `BuildItemMenu`, `BuildBackgroundMenu`, `BuildSidebarMenu`, `BuildSidebarBackgroundMenu`와 같다. 문구 키는 `File.Menu.Open`, `OpenWith`, `OpenInExplorer`, `ShowInExplorer`, `Cut`, `Copy`, `PasteIntoFolder`, `Paste`, `CopyAsPath`, `Rename`, `Delete`, `RemoveFromSidebar`, `AddToSidebar`, `Properties`, `ShowMore`, `SortBy`, `Sort.Name`, `Sort.Extension`, `Sort.Ascending`, `Sort.Descending`, `Refresh`, `NewFolder`, `AddFolder`. `CanAct`가 false면 폴더 열기, Sort by, Refresh, 왼쪽 목록 항목만 남긴다.

창의 메뉴는 `Window.Styles`에서 모양을 맞춘다 (`Fw*` 색, 모서리 8, 패딩 4, 최소 너비 220, 줄 높이 30). Shift를 누른 채 열면 OS 메뉴를 바로 띄운다. OS 메뉴 동사 `rename`은 위젯 안의 이름 바꾸기로 돌린다. OS 메뉴는 Avalonia 메뉴가 닫힌 뒤 `Post(Input)`로 연다.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[AvaloniaFact] public void Single_file_menu_matches_wpf();                        // 글자 순서 전체 비교, Rename 켜짐, Open with 있음
[AvaloniaFact] public void Single_folder_menu_offers_paste_and_sidebar();
[AvaloniaFact] public void Multiple_items_disable_rename();
[AvaloniaFact] public void Paste_is_disabled_without_files_on_the_clipboard();
[AvaloniaFact] public void Sort_submenu_checks_the_current_order();
[AvaloniaFact] public void Background_menu_is_disabled_on_an_unreadable_folder();
[AvaloniaFact] public void Missing_sidebar_folder_only_allows_remove();
[AvaloniaFact] public void Linux_menu_keeps_only_browsing();
[AvaloniaFact] public async Task Right_click_selects_the_item_and_opens_the_menu();
[AvaloniaFact] public async Task Right_click_on_a_selected_item_keeps_the_selection();
[AvaloniaFact] public async Task Shift_right_click_opens_the_os_menu_at_the_pointer();   // ShowItemsMenu의 x, y는 화면 픽셀
[AvaloniaFact] public async Task Os_rename_verb_starts_the_inline_rename();
[AvaloniaFact] public void Edit_mode_shows_no_menu();
[AvaloniaFact] public void Rename_box_keeps_its_own_menu();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `FileMenuBuilder`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현** — 위 규칙대로. `FileMenuEntry`를 `MenuItem`으로 바꾸는 코드는 `FileWidgetWindow.Menu.cs` 한 곳에 둔다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet test tests/MoniMS.Avalonia.Tests -v q`. Expected: 통과.

- [ ] **Step 5: 커밋** — `Phase 3: add context menus to the file widget`

---

### Task 10: 끌어 놓기

**Files:**
- Create: `src/MoniMS.Avalonia/Views/FileWidgetWindow.Drop.cs`
- Modify: `src/MoniMS.Avalonia/Views/FileWidgetWindow.axaml(.cs)`, `src/MoniMS.Avalonia/Views/FileWidgetWindow.Input.cs`
- Test: `tests/MoniMS.Avalonia.Tests/FileWidgetDropTests.cs`

**Interfaces:**
- Consumes: `FileTransferRules.ForDrop`, `FileWidgetActions.TransferAsync`.
- Produces (테스트용 순수 판단):
  ```csharp
  /// 보내는 쪽이 허락한 동작 안에서 복사·이동을 정한다 (WPF DropAction 규칙).
  internal static TransferAction RestrictToAllowed(TransferAction action, DragDropEffects allowed);
  /// 모든 항목에 로컬 경로가 있으면 그 경로들, 하나라도 없으면 null.
  internal static IReadOnlyList<string>? LocalPaths(IEnumerable<IStorageItem>? items);
  ```

놓을 곳은 WPF `DropTargetAt`: 폴더 줄이면 그 폴더, 왼쪽 목록이면 있는 폴더, 나머지는 안내가 없을 때 지금 폴더. 끌기는 `Math.Abs` 거리가 임계값(가로·세로 각 4 DIP, WPF 기본값)을 넘으면 시작하고 허용 동작은 `Copy | Move | Link`다. 놓은 뒤 결과는 `Copy`로 알린다 (보내는 쪽이 원본을 지우지 않도록). `CanAct`가 false면 끌기를 시작하지 않고 `DragDrop.AllowDrop`도 끈다.

**이 태스크의 위험:** `DoDragDropAsync`는 `PointerPressedEventArgs`를 받는데 WPF처럼 임계값을 넘은 뒤 부른다. Step 3에서 저장해 둔 인자로 실제 창에서 끌기가 시작되는지 먼저 확인한다. 안 되면 멈추고 알린다.

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
[Theory] // (규칙 동작, 허용, 결과)
[InlineData(TransferAction.Move, DragDropEffects.Copy, TransferAction.Copy)]
[InlineData(TransferAction.Move, DragDropEffects.Link, TransferAction.None)]
[InlineData(TransferAction.Copy, DragDropEffects.Move, TransferAction.None)]
[InlineData(TransferAction.Move, DragDropEffects.Move, TransferAction.Move)]
public void Allowed_effects_limit_the_action(TransferAction action, DragDropEffects allowed, TransferAction expected);
[Fact] public void Items_without_a_local_path_are_refused();
[AvaloniaFact] public async Task Drop_on_a_folder_row_targets_that_folder();      // 헤드리스 DragDrop(점, 효과, 데이터) 사용
[AvaloniaFact] public async Task Drop_on_empty_space_targets_the_current_folder();
[AvaloniaFact] public async Task Drop_on_a_missing_sidebar_folder_is_refused();
[AvaloniaFact] public async Task Drop_on_an_unreadable_folder_is_refused();       // Message가 있음
[AvaloniaFact] public async Task Hovering_highlights_only_one_target();
[AvaloniaFact] public async Task Leaving_clears_the_highlight();
[AvaloniaFact] public async Task Drop_is_ignored_in_edit_mode();
[AvaloniaFact] public async Task Small_movement_does_not_start_a_drag();
```

- [ ] **Step 2: 실패 확인** — Run: `dotnet build tests/MoniMS.Avalonia.Tests -v q`. Expected: `RestrictToAllowed`가 없다는 컴파일 오류.

- [ ] **Step 3: 구현과 끌기 시작 확인** — 위 규칙대로 구현하고, 임시 폴더를 연 실제 창에서 파일을 탐색기로 끌어 시작 여부만 본다. 이 확인은 Task 11의 시험 환경 절차를 따른다.

- [ ] **Step 4: 통과 확인** — Run: `dotnet build MoniMS.sln -v q` 뒤 `dotnet test`. Expected: 전부 통과.

- [ ] **Step 5: 커밋** — `Phase 3: add drag and drop to the file widget`

---

### Task 11: 실제 앱 확인과 문서

**Files:**
- Modify: `docs/LINUX_PORT_PLAN.md`, `docs/DEVELOPMENT.md`
- Test: 없음 (수동 확인과 기록)

- [ ] **Step 1: 전체 빌드·테스트** — Run: `dotnet build MoniMS.sln -v q` 뒤 `dotnet test`. Expected: 전부 통과. 프로젝트별 통과 수를 적는다.

- [ ] **Step 2: 시험 환경 준비 (사용자 확인 후)** — `%APPDATA%\MoniMS\settings.json`과 `images` 폴더를 백업하고 설치된 앱을 `Local\MoniMS.Exit`로 끈다. 시험 앱이 DLL을 잠그므로 빌드 전에는 시험 앱을 끈다. 임시 `.ps1`은 ASCII로만 쓴다 (PowerShell 5.1). 파일 위젯에는 스크래치 폴더의 시험용 폴더만 추가하고, **파일을 바꾸는 시험은 그 폴더 안에서만** 한다. "Start with Windows"는 건드리지 않는다.

- [ ] **Step 3: 음악 위젯 확인 (사용자와 함께)** — Spotify와 브라우저 YouTube 각각: 곡·앨범 아트·시간 표시, 재생·이전·다음, 시간 막대 누르기·끌기, 앱 음량·Windows 음량·음소거, 휠 음량, 앱 전환, 음악 위젯 클릭이 활성 창의 포커스를 뺏지 않는지.

- [ ] **Step 4: 파일 위젯 확인** — 열기, 연결 프로그램, 탐색기에서 보기, 복사·잘라내기·붙여넣기(탐색기와 양방향), 휴지통, Shift+Del, 이름 바꾸기, 확장자 변경 확인 창, 새 폴더, 안에서 끌기, 탐색기와 양방향 끌기, 셸 메뉴와 "새로 만들기" 하위 메뉴, 속성, 키보드 입력, 한글 이름, 앞뒤 버튼. 메뉴·툴팁·확인 창이 위젯보다 위에 뜨는지 본다.

- [ ] **Step 5: 공통 확인** — WPF 창과 나란히 캡처해(위젯은 맨 아래에 있으므로 배율을 인식하는 스크립트에서 `PrintWindow(hwnd, hdc, 2)`) Dark·Light·Glass와 불투명도 0을 비교하고, 간격은 눈대중 대신 픽셀로 잰다. 편집 모드 이동·크기 조절·자석, `Win+D`, explorer 재시작(사용자 확인 후), 재시작 뒤 위치 유지, 세션 2에서 미검증으로 남긴 끌기 항목을 함께 본다.

- [ ] **Step 6: 되돌리기** — 시험 앱을 끄고 `settings.json`·`images`를 바이트까지 같게 되돌린 뒤 설치된 앱을 `--background`로 다시 켠다. 시험용 폴더를 지운다.

- [ ] **Step 7: WSL2 확인** — `~/moniMS`에서 `git fetch` 후 브랜치를 맞추고 Core·Linux·Avalonia 테스트를 돌린다. 파일 위젯이 뜨고 폴더 이동·정렬이 되며 파일 동작 메뉴가 숨겨지는지 본다. 음악 위젯은 켤 수 없어야 한다.

- [ ] **Step 8: 문서 갱신** — `LINUX_PORT_PLAN.md` Phase 3에 세션 3 완료, 달라진 점(위 표), 비교 결과, 임시 상태, 미검증, 세션 4로 넘길 내용을 적는다. `DEVELOPMENT.md`에 새 구조(`IFileShell`, `IFileIconSource`, `WidgetControllerBase`, `FileWidgetActions`)를 적는다. 새 한국어 문구는 사용자가 검토하도록 목록으로 보고한다.

- [ ] **Step 9: 커밋** — `Phase 3: finish session 3 and record the results`
