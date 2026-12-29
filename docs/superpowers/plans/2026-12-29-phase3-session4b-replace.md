# Phase 3 세션 4b: 새 앱으로 교체 — 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 새 Avalonia 앱을 `src/MoniMS.App`(`MoniMS.exe`)으로 만들고 WPF 앱과 `MoniMS.Diagnose`를 지운 뒤, 배포 설정을 바꾸고 0.5.3에서 업데이트되는지 이 PC 안에서 시험한다.

**Architecture:** 동작은 바꾸지 않고 이름·경로만 옮긴다. 예외는 둘: 예전 빌드 넘겨받기가 이름이 정확히 `MoniMS`인 프로세스만 찾고, `Program.Main`이 Avalonia 전에 `--diagnose`를 처리한다. 업데이트 시험은 커밋하지 않는 시험 복사본(로컬 피드, 패키지 이름 `MoniMSTest`)으로 한다.

**Tech Stack:** C# / .NET 10, Avalonia 12.1.5, xUnit v3 + Avalonia.Headless, Velopack 1.2.161 (`vpk`), GitHub Actions.

**Spec:** [docs/superpowers/specs/2026-12-29-phase3-session4b-replace-design.md](../specs/2026-12-29-phase3-session4b-replace-design.md)

## Global Constraints

- 코드 주석은 한국어, 사용자에게 보이는 UI 문구는 영어(리소스). 진단 출력은 영어(리소스 아님).
- 새 NuGet 패키지 없음. `Core`·`Platform.Windows`는 Avalonia를 참조하지 않는다.
- 바꾸지 않는 이름: 데이터 폴더(`AppPaths`), 로그 폴더, 뮤텍스·이벤트 이름(`Local\MoniMS.Activate`, `Local\MoniMS.Exit` 등), 자동 실행 등록 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 값 `MoniMS`.
- 단계마다 `dotnet build MoniMS.sln`(경고 0개)과 `dotnet test`를 돌리고 결과(프로젝트별 개수)를 보고한다. 시작 기준: Core 241, Platform.Windows 127, Platform.Linux 134, Avalonia 477.
- 커밋은 단계마다, 메시지는 영어, 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. 푸시·태그·릴리스·`main` 병합은 하지 않는다.
- 사용자가 바꿔 둔 `.gitignore`, `CLAUDE.md`, `.claude/`는 커밋에 넣지 않는다 (`git add -A` 금지, 파일을 지정).
- 저장소 밖을 바꾸는 명령(설치, 레지스트리, 프로세스 종료, 파일 삭제)과 `git commit`은 실행 직전에 한국어로 무엇·되돌리기·등급([안전]/[주의]/[위험])을 한 줄씩 설명한다. 확인 명령과 바꾸는 명령은 따로 실행한다.
- 개발 빌드가 실행 중이면 DLL이 잠기므로 빌드 전에 끈다. 실행 확인 전에는 사용자가 매일 쓰는 설치본을 `Local\MoniMS.Exit`로 끄고, 끝나면 `%LOCALAPPDATA%\MoniMS\current\MoniMS.exe --background`로 다시 켠다.
- scratch `.ps1`은 ASCII만, 스크래치 폴더(`%TEMP%\claude\s\823150122825\scratchpad`)에 둔다.

## Review Focus

1. 0.5.3에서 업데이트한 뒤 로그인 자동 실행: Run 값의 경로(`...\current\MoniMS.exe --background`)가 그대로 맞아서 새 앱이 뜬다 → Task 7 Step 6에서 확인.
2. 설치된 MoniMS가 돌고 있을 때 `MoniMS.exe --diagnose`: 실행 중인 앱을 끄거나 설정 창을 띄우지 않는다 → Task 4 Step 1의 순서 테스트 + Task 7 Step 7.
3. 어셈블리 이름이 바뀐 뒤 글꼴·아이콘: `avares://MoniMS/...`가 실제로 있어야 한다 (없으면 조용히 다른 글꼴로 넘어간다) → Task 3 Step 1의 자산 테스트.
4. 출력을 파일로 넘긴 `MoniMS.exe --diagnose > out.txt`(Windows): 부모 콘솔에 붙지 않고 파일에 쓴다 → Task 7 Step 7.
5. 개발·테스트 실행 파일(`MoniMS.App.Tests.exe` 등)이 실행 중인 MoniMS에 꺼지지 않고, 반대로 그것들을 끄지도 않는다 → Task 1 테스트.

---

### Task 1: 넘겨받기는 이름이 정확히 `MoniMS`인 프로세스만

**Files:**
- Modify: `src/MoniMS.Avalonia/Services/SingleInstance.cs` (`SingleInstance` 정적 클래스, `NamedEventInstance.TakeOverOlderInstance`)
- Test: `tests/MoniMS.Avalonia.Tests/SingleInstanceTests.cs`

**Interfaces:**
- Produces: `internal static bool SingleInstance.IsMoniMSProcess(string processName)` — 모든 OS에서 컴파일된다 (`#if` 밖).

- [ ] **Step 1: 실패하는 테스트**

```csharp
[Theory]
[InlineData("MoniMS", true)]
[InlineData("moniMS", true)]
[InlineData("MONIMS", true)]
[InlineData("MoniMS.Avalonia", false)]
[InlineData("MoniMS.App.Tests", false)]
[InlineData("MoniMS.Diagnose", false)]
[InlineData("MoniMSx", false)]
[InlineData("", false)]
public void Only_the_exact_app_name_counts_as_an_older_build(string name, bool expected) =>
    Assert.Equal(expected, SingleInstance.IsMoniMSProcess(name));
```

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.Avalonia.Tests --filter "FullyQualifiedName~SingleInstanceTests"` → 빌드 오류(`IsMoniMSProcess` 없음).
- [ ] **Step 3: 구현** — `string.Equals(processName, "MoniMS", StringComparison.OrdinalIgnoreCase)`. `TakeOverOlderInstance`의 `StartsWith("MoniMS", ...)`를 이 함수로 바꾸고, 주석의 "프로세스 이름 앞부분(MoniMS)… WPF 앱과 이 앱이 서로를 찾는다"를 "교체 뒤 실행 파일 이름은 MoniMS.exe 하나다. 테스트·도구 실행 파일은 건드리지 않는다"로 고친다.
- [ ] **Step 4: 통과 확인** — 같은 명령 → 통과. 이어서 `dotnet build MoniMS.sln`(경고 0개), `dotnet test` 전체.
- [ ] **Step 5: 커밋** — `Phase 3: take over only processes named exactly MoniMS`

### Task 2: 자산 옮기기와 WPF 앱 삭제

**Files:**
- Move: `src/MoniMS.App/Assets/moniMS.ico`, `src/MoniMS.App/Assets/Fonts/*` → `src/MoniMS.Avalonia/Assets/` (같은 하위 구조)
- Modify: `src/MoniMS.Avalonia/MoniMS.Avalonia.csproj` (링크 4줄 → 일반 항목), `tests/MoniMS.Platform.Windows.Tests/MoniMS.Platform.Windows.Tests.csproj` (아이콘 링크 경로)
- Delete: `src/MoniMS.App/` 전체 (WPF), `MoniMS.sln`의 `MoniMS.App` 항목(`{5280B8BC-...}`)과 그 구성 줄

**Interfaces:**
- Produces: 새 앱 폴더 안의 `Assets/moniMS.ico`, `Assets/Fonts/JetBrainsMono-Regular.ttf`, `Assets/Fonts/JetBrainsMono-Bold.ttf`, `Assets/Fonts/JetBrainsMono-OFL.txt`.

- [ ] **Step 1: `git mv`로 자산 옮기기** — 이력을 남기려고 복사가 아니라 `git mv`.
- [ ] **Step 2: csproj 고치기** — `<ApplicationIcon>Assets\moniMS.ico</ApplicationIcon>`, `<AvaloniaResource Include="Assets\Fonts\*.ttf" />`, `<AvaloniaResource Include="Assets\moniMS.ico" />`, `<None Include="Assets\Fonts\JetBrainsMono-OFL.txt" CopyToOutputDirectory="PreserveNewest" />`. "교체 때 이 프로젝트로 옮긴다" 주석은 지운다. 리소스 경로(`avares://MoniMS.Avalonia/Assets/...`)는 그대로 맞다.
- [ ] **Step 3: WPF 지우기** — `git rm -r src/MoniMS.App`, 솔루션에서 `dotnet sln MoniMS.sln remove src/MoniMS.App/MoniMS.App.csproj`. 지우기 전에 `[위험]` 설명을 한다 (git으로 되돌릴 수 있음, 설계에서 승인된 기능 제거).
- [ ] **Step 4: 확인** — `dotnet build MoniMS.sln` 경고 0개, `dotnet test` 개수가 Task 1 뒤와 같다. `git grep -n "MoniMS.App\\\\Assets"`가 비어 있다.
- [ ] **Step 5: 커밋** — `Phase 3: move the shared assets into the new app and remove the WPF app`

### Task 3: `MoniMS.Avalonia` → `MoniMS.App`

**Files:**
- Move: `src/MoniMS.Avalonia/` → `src/MoniMS.App/`, `MoniMS.Avalonia.csproj` → `MoniMS.App.csproj`; `tests/MoniMS.Avalonia.Tests/` → `tests/MoniMS.App.Tests/`, `MoniMS.Avalonia.Tests.csproj` → `MoniMS.App.Tests.csproj`
- Modify: 모든 `.cs`·`.axaml`(네임스페이스, `using`, `x:Class`, `xmlns:...="using:MoniMS.Avalonia..."`), `Program.MonoFont`, `Services/AppIcon.cs`, csproj의 `AssemblyName`/`RootNamespace`/`InternalsVisibleTo`/`ProjectReference`, `tests/.../NoLiteralTextTests.cs`의 `"MoniMS.Avalonia"` 경로, `MoniMS.sln`(경로·이름, GUID 유지)
- Test: `tests/MoniMS.App.Tests/AppAssetsTests.cs` (새 파일)

**Interfaces:**
- Produces: 어셈블리 `MoniMS`(`MoniMS.exe`), 루트 네임스페이스 `MoniMS.App`, 테스트 어셈블리 `MoniMS.App.Tests`, `Program.MonoFont == "avares://MoniMS/Assets/Fonts#JetBrains Mono"`, `AppIcon`의 URI `avares://MoniMS/Assets/moniMS.ico`.

- [ ] **Step 1: 자산 테스트 쓰기 (이름을 바꾸기 전, 지금 이름으로 통과해야 함)** — headless 테스트로 `AssetLoader.Exists(new Uri("avares://<어셈블리>/Assets/moniMS.ico"))`, 같은 방식으로 두 `.ttf`, 그리고 `AppIcon.ReadBytes().Length > 0`. 어셈블리 이름은 `typeof(Program).Assembly.GetName().Name`으로 얻고, 별도로 `Assert.StartsWith($"avares://{name}/", Program.MonoFont)`. 지금 통과하는지 확인한다.
- [ ] **Step 2: 폴더·프로젝트 옮기기** — `git mv` 두 번 + csproj 이름 바꾸기. 솔루션은 `dotnet sln remove` 뒤 `dotnet sln add`가 아니라 `.sln` 텍스트를 고쳐 GUID를 유지한다.
- [ ] **Step 3: 이름 바꾸기** — csproj: `<AssemblyName>MoniMS</AssemblyName>`, `<RootNamespace>MoniMS.App</RootNamespace>`, `<InternalsVisibleTo Include="MoniMS.App.Tests" />`. 테스트 csproj의 `ProjectReference`를 `..\..\src\MoniMS.App\MoniMS.App.csproj`로. 코드의 `MoniMS.Avalonia` → `MoniMS.App`(네임스페이스·`using`·`x:Class`·`using:`), `avares://MoniMS.Avalonia/` → `avares://MoniMS/`. 정규식 치환 뒤 빌드 오류를 보고 `App`/`Avalonia.*` 모호한 곳만 손으로 고친다 (예: `global::Avalonia.`).
- [ ] **Step 4: 확인** — `git grep -n "MoniMS\.Avalonia" -- src tests MoniMS.sln .github *.ps1`가 비어 있다. `dotnet build MoniMS.sln` 경고 0개, `dotnet test` 전체(App 테스트 개수 = 앞 단계 Avalonia 개수 + 자산 테스트). `src/MoniMS.App/bin/Debug/net10.0-windows/MoniMS.exe`가 생긴다.
- [ ] **Step 5: 실행 확인** — 매일 쓰는 설치본을 끄고, 설정 백업(`%APPDATA%\MoniMS` 전체) 뒤 `dotnet run --project src/MoniMS.App`. 설정 창이 JetBrains Mono로 뜨고, 위젯과 트레이 아이콘이 보이고, `%APPDATA%\MoniMS\logs`에 오늘 로그가 경고 없이 쌓인다. 트레이 Exit로 끄고 설정 폴더를 백업과 같게 되돌린 뒤 설치본을 다시 켠다.
- [ ] **Step 6: 커밋** — `Phase 3: rename the new app to MoniMS.App (MoniMS.exe)`

### Task 4: `MoniMS --diagnose`

**Files:**
- Create: `src/MoniMS.App/Services/DiagnoseCommand.cs`, `src/MoniMS.App/Services/WindowsConsole.cs` (`#if WINDOWS` 안)
- Modify: `src/MoniMS.App/Program.cs`
- Delete: `src/MoniMS.Diagnose/`, `MoniMS.sln` 항목
- Test: `tests/MoniMS.App.Tests/DiagnoseCommandTests.cs`

**Interfaces:**
- Consumes: `ISystemMonitor`(`StaticInfo`, `SnapshotUpdated`, `Start`, `Stop`), `DiagnosticReport.Build(StaticSystemInfo, SystemSnapshot)`, 테스트의 `FakeSystemMonitor.Raise(SystemSnapshot)`.
- Produces:
  - `public static bool DiagnoseCommand.IsRequested(IReadOnlyList<string> args)`
  - `public static Task<int> DiagnoseCommand.RunAsync(ISystemMonitor monitor, TextWriter output, TextWriter error, TimeSpan timeout)`
  - `public static int DiagnoseCommand.Run()` — 서비스를 만들고 콘솔을 준비하고 `RunAsync(..., Console.Out, Console.Error, TimeSpan.FromSeconds(5))`.
  - `internal static bool WindowsConsole.PrepareOutput()` — 출력할 곳이 있으면 true.

- [ ] **Step 1: 실패하는 테스트**

```csharp
[Theory]
[InlineData(new[] { "--diagnose" }, true)]
[InlineData(new[] { "--DIAGNOSE" }, true)]
[InlineData(new[] { "--background", "--diagnose" }, true)]
[InlineData(new[] { "--background" }, false)]
[InlineData(new string[0], false)]
public void Diagnose_is_requested_only_by_its_flag(string[] args, bool expected);

[Fact] public async Task Writes_the_report_from_the_second_snapshot()
// RunAsync를 시작하고 Raise(첫째: CPU 11), Raise(둘째: CPU 42) → 결과 0,
// output == DiagnosticReport.Build(monitor.StaticInfo, 둘째), error는 비어 있음.

[Fact] public async Task Times_out_with_an_error_and_exit_code_1()
// Raise를 한 번만, timeout 50 ms → 결과 1, output 비어 있음, error가 "Timed out:"으로 시작.
// 문구는 Diagnose 그대로 "Timed out: system info could not be read within 5 seconds." (Run이 늘 5초를 쓰므로 고정 문구).

[Fact] public void Program_handles_diagnose_before_starting_the_app()
// Program.cs 원문을 읽어 "DiagnoseCommand.IsRequested"가 "VelopackApp.Build()" 뒤, "SingleInstance"·"BuildAvaloniaApp()" 호출 앞에 있는지 문자열 위치로 확인 (Review Focus 2).
```

스냅샷은 `InfoWidgetControllerTests`의 `new SystemSnapshot(...)` 모양을 따른다.

- [ ] **Step 2: 실패 확인** — `dotnet test tests/MoniMS.App.Tests --filter "FullyQualifiedName~DiagnoseCommandTests"` → 빌드 오류.
- [ ] **Step 3: `DiagnoseCommand` 구현** — `MoniMS.Diagnose/Program.cs`의 흐름 그대로: 구독 → `Start()` → 두 번째 스냅샷을 `TaskCompletionSource(RunContinuationsAsynchronously)`로 기다림 → `WaitAsync(timeout)` → 출력, 끝나면 `Stop()`. `Run()`의 서비스: `new ServiceCollection().AddLogging()`(공급자 없음, 로그 파일 없음) + `#if WINDOWS` `AddWindowsPlatform()` / `#else` `AddLinuxPlatform()` + `AddSingleton<ISystemMonitor, SystemMonitor>()`. Windows에서는 `WindowsConsole.PrepareOutput()`이 false면 0을 돌려주고 끝낸다.
- [ ] **Step 4: `WindowsConsole.PrepareOutput` 구현** — `GetStdHandle(STD_OUTPUT_HANDLE)`이 유효하면(파이프·파일로 넘김) 그대로 true. 아니면 `AttachConsole(ATTACH_PARENT_PROCESS = -1)` 결과를 돌려준다. `Console`을 이 호출 전에 건드리지 않는다 (.NET이 표준 핸들을 처음 쓸 때 읽기 때문). P/Invoke는 이 파일 안에 `[LibraryImport]`로.
- [ ] **Step 5: `Program.Main` 연결** — `VelopackApp...Run()` 바로 뒤: `if (DiagnoseCommand.IsRequested(args)) { Environment.ExitCode = DiagnoseCommand.Run(); return; }`. `Main`의 반환형은 그대로 둔다 (`void`).
- [ ] **Step 6: 통과 확인** — 같은 필터 → 통과. `dotnet run --project src/MoniMS.App -- --diagnose | Out-String` → OS·CPU·메모리·디스크 줄이 나온다.
- [ ] **Step 7: Diagnose 지우기** — `git rm -r src/MoniMS.Diagnose`, `dotnet sln MoniMS.sln remove ...`. `[위험]` 설명 후. 빌드 경고 0개, `dotnet test` 전체.
- [ ] **Step 8: 커밋** — `Phase 3: move the diagnostic report into MoniMS --diagnose`

### Task 5: 배포 설정

**Files:**
- Modify: `src/MoniMS.App/MoniMS.App.csproj`, `.github/workflows/release.yml`, (경로가 다를 때만) `.github/workflows/ci.yml`

- [ ] **Step 1: 지금 상태 재기** — `dotnet publish src/MoniMS.App -c Release -r win-x64 --self-contained false -o <scratch>/publish-before`. 파일 수·크기·`*.pdb` 목록·`MoniMS.runtimeconfig.json`의 `frameworks`를 적어 둔다.
- [ ] **Step 2: `.pdb` 빼기** — Release에서 디버그 기호를 만들지 않는 속성을 `Directory.Build.props`나 앱 csproj에 넣는다 (예: `Condition="'$(Configuration)' == 'Release'"` 아래 `DebugType=none`). 라이브러리 프로젝트의 `.pdb`도 배포본에서 빠져야 한다. Debug 빌드는 그대로 `.pdb`가 있어야 한다.
- [ ] **Step 3: 다시 재기** — 같은 publish를 `publish-after`로. 기대: `*.pdb` 0개, `MoniMS.exe` 있음, `runtimeconfig.json`의 프레임워크가 `Microsoft.NETCore.App`만 (Desktop 없음). 크기 차이를 적는다.
- [ ] **Step 4: `release.yml`** — `--framework net10.0-x64-desktop` → `--framework net10.0-x64-runtime`. `dotnet publish src/MoniMS.App/MoniMS.App.csproj`와 `--icon src/MoniMS.App/Assets/moniMS.ico`가 실제 경로와 맞는지 확인. 파일은 UTF-8로 저장하고 기존 한국어 주석이 깨지지 않게 한다 (편집 뒤 `git diff`가 그 줄만 보여야 한다).
- [ ] **Step 5: `ci.yml`** — 솔루션 빌드·테스트라 바꿀 것이 없을 것이다. 확인만.
- [ ] **Step 6: 확인** — `dotnet build MoniMS.sln` 경고 0개, `dotnet test -c Release` 전체 통과 (CI와 같은 구성).
- [ ] **Step 7: 커밋** — `Phase 3: ship without .pdb files and require only the .NET runtime`

### Task 6: WSL 확인 (창 없음)

- [ ] **Step 1:** WSL `~/moniMS`에서 `git fetch origin && git checkout --detach origin/<지금 브랜치 HEAD>` (origin은 Windows 저장소).
- [ ] **Step 2:** `dotnet build src/MoniMS.App` 경고 0개. `dotnet test tests/MoniMS.Core.Tests`, `tests/MoniMS.Platform.Linux.Tests`, `tests/MoniMS.App.Tests` 통과 (개수 보고).
- [ ] **Step 3:** `dotnet run --project src/MoniMS.App -- --diagnose` → 세션 2의 Diagnose와 같은 줄이 나온다 (창이 뜨지 않는다).
- [ ] **Step 4:** 실패가 있으면 Windows 쪽에서 고치고 커밋한 뒤 다시. 창을 띄우는 확인은 하지 않는다.

### Task 7: 업데이트 시험 (사용자와 함께)

모든 파일은 `<scratch>/update-test/` 아래. 저장소에 커밋하지 않는다.

- [ ] **Step 1: `vpk` 설치를 묻기** — `dotnet tool install -g vpk --version 1.2.161`. `[주의]`(되돌리기: `dotnet tool uninstall -g vpk`). 사용자가 허락할 때만.
- [ ] **Step 2: 시험 복사본** — `git worktree add <scratch>/update-test/old v0.5.3`, `git worktree add <scratch>/update-test/new HEAD`. 두 복사본의 `UpdateService` 생성자에서 `new UpdateManager(new GithubSource(RepositoryUrl, null, false))`만 `new UpdateManager(@"<scratch>\update-test\feed")`로 바꾼다. `RepositoryUrl` 검사(`/OWNER/`)는 그대로 통과한다.
- [ ] **Step 3: 패키지 만들기** — 각 복사본을 `dotnet publish ... -c Release -r win-x64 --self-contained false -p:Version=<v>` 후 `vpk pack --packId MoniMSTest --packTitle "MoniMS Test" --packVersion <v> --packDir <publish> --mainExe MoniMS.exe --icon <ico> --framework <fw> -o <feed>`. 여기서는 0.5.3만 만든다: `<v>=0.5.3`, `<fw>=net10.0-x64-desktop`. 새 앱은 `<fw>=net10.0-x64-runtime`으로 Step 5에서 `0.6.0`, Step 6에서 `0.6.1`을 같은 피드 폴더에 만든다 (앞 버전이 있으면 `vpk`가 차이 패키지도 만든다).
- [ ] **Step 4: 백업 스크립트** — 확인 명령과 바꾸는 명령을 나눈다. 백업: `%APPDATA%\MoniMS` 전체 복사(로그 포함, 되돌릴 때는 로그를 빼고 비교), `reg export "HKCU\Software\Microsoft\Windows\CurrentVersion\Run"` 또는 `MoniMS` 값만 읽어 저장. 매일 쓰는 앱을 `Local\MoniMS.Exit`로 끄기 (`[주의]`, 되돌리기: 다시 켜기).
- [ ] **Step 5: 0.5.3 설치 → 0.6.0** — `<feed>`의 `MoniMSTest-win-Setup.exe` 실행 (`[주의]`, 되돌리기: 제거 + Run 값 복원). 0.5.3 WPF가 뜨면 그다음 0.6.0을 피드에 만들고 설정 창 업데이트에서 찾기·설치. 재시작 뒤 새 앱이 뜨는지, 설정 창의 버전, 위젯 위치·프리셋 목록·사진이 그대로인지 (캡처와 `settings.json` 비교).
- [ ] **Step 6: 0.6.0 → 0.6.1과 자동 실행** — 피드에 0.6.1을 만들고 새 앱의 백그라운드 확인(15초)에서 트레이 알림이 뜨는지 (사용자가 눈으로 확인), 설정 창에서 설치 → 0.6.1로 재시작. `%LOCALAPPDATA%\MoniMSTest\current`에 `*.pdb`와 WPF DLL(`PresentationFramework*`, `System.Windows.Forms*`)이 없는지. Run 값은 시험 앱이 건드리지 않았으므로 백업과 같아야 한다 (Review Focus 1은 실행 파일 이름·위치가 같다는 것으로 확인: `MoniMSTest\current\MoniMS.exe`가 있는지).
- [ ] **Step 7: 진단** — 설치본에서 `& "$env:LOCALAPPDATA\MoniMSTest\current\MoniMS.exe" --diagnose | Out-String`, 그리고 `... --diagnose > <scratch>\diag.txt` 뒤 파일 내용. 둘 다 시험 앱이 실행 중인 상태에서 하고, 시험 앱이 그대로 살아 있는지(프로세스 ID 같음) 확인 (Review Focus 2·4).
- [ ] **Step 8: 기능 훑기** — `DEVELOPMENT.md`의 기능 목록으로 확인표를 만들어 사용자에게 보여 주고, 사용자가 트레이 메뉴 등 직접 할 것을 한다. 세션 1~4a에서 본 항목은 "열리는지/동작하는지"만.
- [ ] **Step 9: 정리** — 시험 앱 끄기 → 시험판 제거(`[위험]`: 시험판 폴더 삭제, 제거 콜백이 Run의 `MoniMS`를 지움) → Run 값 복원과 비교 → `%APPDATA%\MoniMS`를 백업과 같게(로그 제외) 되돌리고 비교 → `git worktree remove` 두 개 → 매일 쓰는 앱을 `--background`로 켜기. 시험판 바로가기("MoniMS Test")가 남지 않았는지.

### Task 8: 문서와 CHANGELOG

**Files:**
- Modify: `CHANGELOG.md`, `README.md`, `README.ko.md`, `docs/DEVELOPMENT.md`, `THIRD-PARTY-NOTICES.md`, `docs/LINUX_PORT_PLAN.md`

- [ ] **Step 1: CHANGELOG** — 파일 맨 위와 `git log -1`을 먼저 본다. `## [Unreleased]` 바로 아래 기존 `### Changed`("New MoniMS logo")에 이어서, 영어로 사용자 관점에서:
  - Changed: MoniMS is rebuilt on a new cross-platform UI, the first step toward Linux support. Widgets, presets and settings work as before, and your settings are kept.
  - Changed: MoniMS now needs only the .NET 10 Runtime instead of the .NET 10 Desktop Runtime (the setup installs it if missing).
  - Changed: the tray menu always uses the light style. PNG and BMP pictures larger than 100 megapixels can't be opened.
  - Added: Language setting in Settings → General (System, English, 한국어). It applies right away.
  - Added: `MoniMS --diagnose` prints the system information MoniMS reads.
  - Fixed: paste, new folder and drag and drop now work in an empty folder in the file widget.
  문장은 다듬어도 되지만 항목은 빼지 않는다.
- [ ] **Step 2: README 둘** — 런타임 문구(Desktop Runtime → .NET 10 Runtime), 언어 설정 한 줄.
- [ ] **Step 3: DEVELOPMENT.md** — 실행 명령에서 WPF·`MoniMS.Avalonia` 줄 정리, "두 앱의 공존" 절 삭제(개발 실행에서 "Start with Windows"가 꺼지는 설명은 남긴다), 리눅스 명령의 Diagnose → `dotnet run --project src/MoniMS.App -- --diagnose`, Windows에서 `MoniMS.exe --diagnose | Out-String` 설명, 구조도에서 WPF·Diagnose 줄 삭제와 새 앱 줄(`src/MoniMS.App`), 릴리스 방법의 `--framework net10.0-x64-runtime`과 `.pdb` 없음, Desktop Runtime 문구.
- [ ] **Step 4: THIRD-PARTY-NOTICES** — `.NET / WPF` 줄 → `.NET`, Runtime (installed separately). JetBrains Mono 경로 `src/MoniMS.App/Assets/Fonts/JetBrainsMono-OFL.txt`(실제 위치 확인). Avalonia 설명에서 "for the new app (`MoniMS.Avalonia`)" → "UI framework".
- [ ] **Step 5: LINUX_PORT_PLAN.md** — Phase 3 체크박스(해당하는 것만 체크, Linux 관련은 Phase 4~), Phase 2 "진단 명령을 `MoniMS --diagnose`로" 완료 표시, 세션 4b 완료 절: 커밋 범위, 한 일, publish 크기 비교, 업데이트 시험 결과, 테스트 개수(Windows·WSL), **미검증**(새 PC에서 Setup.exe가 일반 런타임 설치, GitHub에서 업데이트 찾기, 설정 창 100%·125%), 다음으로 넘길 것(4a에서 넘긴 작은 수정 목록 그대로, 이번에 새로 생긴 것).
- [ ] **Step 6: 확인** — `git grep -n "MoniMS\.Avalonia\|MoniMS\.Diagnose\|Desktop Runtime\|net10.0-x64-desktop" -- . ":!docs/superpowers"`가 지난 세션 기록 말고는 비어 있다.
- [ ] **Step 7: 커밋** — `Phase 3: finish session 4b and record the results`

### Task 9: 마무리 검토

- [ ] **Step 1:** 이번 세션 커밋 전체에 대한 검토 (`superpowers:requesting-code-review`), 지적 사항을 고치고 커밋.
- [ ] **Step 2:** 최종 `dotnet build MoniMS.sln`(경고 0개), `dotnet test`(프로젝트별 개수)를 다시 돌려 보고. 사용자에게 한국어로 결과·미검증·다음 할 일을 보고하고, 푸시·릴리스는 사용자가 정한다고 알린다.
