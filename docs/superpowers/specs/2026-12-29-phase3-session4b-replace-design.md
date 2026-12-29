# Phase 3 세션 4b 설계: 새 앱으로 교체

작성일: 2026-12-29. 상위 설계는 [Phase 3 설계](2026-11-05-phase3-avalonia-design.md)의 "교체 때 하는 일", 앞 세션 결과는 [LINUX_PORT_PLAN.md](../../LINUX_PORT_PLAN.md)의 Phase 3 절(세션 4a 완료).

## 왜 하는가

세션 1~4a에서 새 Avalonia 앱이 0.5.3의 모든 화면과 기능을 갖췄다. 지금은 WPF 앱과 새 앱이 함께 있어서 사용자가 받는 앱은 여전히 WPF다. 이번 세션에서 새 앱을 `MoniMS.exe`로 만들어 WPF 앱 자리를 차지하게 하고, WPF를 지워서 Phase 3을 끝낸다. 그래야 Phase 4(리눅스 위젯 창)부터 앱 하나만 고치면 된다.

## 목표와 합격 기준

- `src/MoniMS.App`이 새 Avalonia 앱이고, 실행 파일은 `MoniMS.exe`다. WPF·WinForms 코드와 참조가 저장소에 없다.
- `MoniMS --diagnose`가 Windows와 리눅스에서 시스템 정보를 출력한다. `src/MoniMS.Diagnose`는 없다.
- `release.yml`로 만든 설치 파일이 일반 .NET Runtime만 요구하고(`net10.0-x64-runtime`), 배포본에 `.pdb`가 없다.
- 0.5.3 설치본이 새 버전으로 업데이트되고(알림 → 다운로드 → 재시작), 설정이 그대로 남는다. 새 버전도 그다음 버전으로 업데이트된다. (아래 "업데이트 시험", 이 PC 안에서만)
- Windows에서 `dotnet build MoniMS.sln` 경고 0개, `dotnet test` 모두 통과. WSL에서 새 앱·Core·Linux 테스트 통과.
- 문서·`CHANGELOG.md`·`THIRD-PARTY-NOTICES.md`가 새 앱 기준이다.

## 하지 않는 것

- 4a에서 넘긴 작은 수정(미리보기 깜박임, 소유 창 고르기, 큰 GIF 캔버스, `DialogServiceTests` 정리, 도구 모음 2 DIP, `Info`·`Image` 컨트롤러 옮기기, progress.md의 minor 목록)은 하지 않는다. 사용자와 합의했다. `LINUX_PORT_PLAN.md`에 다음 단계로 넘긴다고 적는다.
- 리눅스 CI 작업, AppImage는 Phase 7.
- 실제 GitHub 릴리스, 태그, `main` 병합은 하지 않는다 (사람이 한다).
- 앱 동작을 바꾸지 않는다. 아래 "넘겨받기 이름"과 `--diagnose` 말고는 이름·경로만 바뀐다.

## 피할 것 (기술적으로 돼도 실패로 본다)

- 기존 사용자가 업데이트 뒤 설정·위치·프리셋·사진을 잃는 것.
- 기존 사용자의 "Windows 시작 시 실행"이 업데이트 뒤 풀리는 것. 등록 값은 `HKCU\...\Run`의 `MoniMS` = `"...\current\MoniMS.exe" --background`이고, 실행 파일 이름과 위치가 같으므로 그대로 유지돼야 한다.
- 시험 중 사용자가 매일 쓰는 설치본(`%LOCALAPPDATA%\MoniMS`)이나 그 자동 실행 등록이 바뀌는 것.

## 방식 (고려한 것과 고른 것)

### 업데이트 시험

| 방식 | 내용 | 장단점 |
|---|---|---|
| **A. 이 PC 안에서만 (사용자가 고름)** | 시험용 복사본에서 업데이트 확인 장소를 GitHub 대신 로컬 폴더로 바꾸고, 패키지 이름 `MoniMSTest`로 설치해 업데이트한다 | 밖으로 아무것도 안 나간다. GitHub에서 찾는 부분(0.5.x부터 같은 코드)만 빼고 다 본다 |
| B. 시험용 공개 GitHub 저장소 | 실제처럼 GitHub 릴리스로 시험 | 가장 실제와 같지만 저장소와 릴리스가 인터넷에 남는다 |
| C. 업데이트 파일만 직접 적용 | `Update.exe`에 패키지를 넘겨 적용 | 알림·다운로드를 못 본다 |

### 코드 이름

| 방식 | 장단점 |
|---|---|
| **폴더·프로젝트·어셈블리·네임스페이스 모두 `MoniMS.App`으로 (내 판단)** | 파일 116개 정도를 기계적으로 고친다. 이후 이름이 실제와 맞다 |
| 폴더·어셈블리만 바꾸고 네임스페이스는 `MoniMS.Avalonia`로 둠 | 고칠 곳은 적지만 지운 앱 이름이 코드에 남아 헷갈린다 |

### `--diagnose`

| 방식 | 장단점 |
|---|---|
| **앱의 `Program.Main`에서 Avalonia를 띄우기 전에 처리 (내 판단)** | 실행 파일 하나. Windows는 창 앱이라 부모 콘솔에 붙어서 출력한다 |
| 콘솔 프로젝트를 남기고 배포에 포함 | 실행 파일이 둘이 되고 넘겨받기 규칙과 또 엮인다 |

## 설계

### 1. 넘겨받기 이름 (교체 전에 먼저)

`SingleInstance.cs`의 예전 빌드 찾기는 지금 이름이 `MoniMS`로 *시작하는* 프로세스를 모두 찾는다. 교체 뒤에는 WPF 앱 이름(`MoniMS`)과 새 앱 이름이 같으므로, 프로세스 이름이 정확히 `MoniMS`(대소문자 무시)인 것만 찾는다. 그래야 `MoniMS.App.Tests.exe` 같은 테스트 실행 파일이나 다른 도구가 꺼지지 않는다.

- 걸러내는 규칙을 순수 함수로 빼서 테스트한다 (`MoniMS` → 예, `MoniMS.App.Tests`·`MoniMS.Avalonia`·`moniMSx` → 아니오, `moniMS` → 예).
- 공존 기간은 이 커밋으로 끝난다. 이 커밋 뒤의 개발 빌드(`MoniMS.Avalonia.exe`)는 설치된 WPF 앱을 넘겨받지 못하므로 교체 커밋까지 붙여서 진행한다.

### 2. 교체

순서대로, 단계마다 빌드·테스트하고 커밋한다.

1. **자산 옮기기:** `src/MoniMS.App/Assets`(아이콘, JetBrains Mono, OFL 문서)를 `git mv`로 새 앱 쪽 `Assets`로 옮기고, 새 앱 csproj의 `..\MoniMS.App\Assets` 링크를 일반 항목으로 바꾼다. `MoniMS.Platform.Windows.Tests.csproj`의 아이콘 링크도 고친다.
2. **WPF 지우기:** `src/MoniMS.App`(WPF)를 지우고 솔루션에서 뺀다. 기능 제거라서 CLAUDE.md에 따라 이 설계 승인으로 확인받은 것으로 본다.
3. **새 앱 옮기기:** `src/MoniMS.Avalonia` → `src/MoniMS.App`, `MoniMS.Avalonia.csproj` → `MoniMS.App.csproj`, `AssemblyName` = `MoniMS`, `RootNamespace`·네임스페이스·`x:Class`·`using:`·`clr-namespace:` = `MoniMS.App...`, `avares://MoniMS.Avalonia/` → `avares://MoniMS/`. 테스트도 `tests/MoniMS.Avalonia.Tests` → `tests/MoniMS.App.Tests`(`InternalsVisibleTo`, `NoLiteralTextTests`의 경로 포함). 솔루션 항목을 고친다 (GUID는 유지).
   - 네임스페이스 `MoniMS.App` 안의 `App` 클래스와 `Avalonia.*` 참조가 모호해지는 곳은 빌드 오류를 보고 고친다. 0.5.3 WPF도 `MoniMS.App.App`이었다.
   - 로그 파일 이름, 데이터 폴더, 단일 실행 잠금·이벤트 이름, 자동 실행 등록 이름은 바꾸지 않는다 (기존 사용자 호환).
4. 남은 `MoniMS.Avalonia` 문자열을 저장소 전체에서 찾아 없앤다 (지난 계획·설계 문서는 기록이므로 그대로 둔다).

### 3. `--diagnose`

- `Program.Main`: `VelopackApp...Run()` 바로 뒤에 인자에 `--diagnose`가 있으면 진단을 실행하고 종료 코드를 돌려준다. Avalonia, 단일 실행 잠금, 넘겨받기, 로그 파일은 건드리지 않는다 (실행 중인 MoniMS가 그대로 남는다).
- 진단 본문은 `MoniMS.Diagnose/Program.cs`를 옮긴다: OS에 맞는 플랫폼 등록(`AddWindowsPlatform`/`AddLinuxPlatform`, 앱의 등록 코드 재사용) + `SystemMonitor`, 두 번째 스냅샷을 기다려 Core의 `DiagnosticReport.Build`로 출력, 5초 넘으면 오류 메시지와 1. 이제 Windows에서도 돈다.
- 테스트할 수 있게 진단 실행을 작은 클래스로 뺀다: 모니터(`ISystemMonitor`)와 `TextWriter`를 받아 두 번째 스냅샷을 쓰고, 시간 초과를 처리한다. 가짜 모니터로 "두 번째 값을 쓴다", "시간이 넘으면 1" 을 테스트한다. 인자 판단(`--diagnose`, 대소문자)도 테스트한다.
- Windows 콘솔: 표준 출력이 이미 연결돼 있으면(파이프·파일로 넘김) 그대로 쓴다. 아니면 `AttachConsole(ATTACH_PARENT_PROCESS)`로 부모 콘솔에 붙는다. 붙을 콘솔도 없으면(탐색기에서 더블클릭) 조용히 끝낸다. 창 앱이라 PowerShell이 기다리지 않으므로 문서에는 `MoniMS.exe --diagnose | Out-String`처럼 파이프로 쓰라고 적는다.
- 출력 문구는 지금처럼 영어(진단용, 리소스 아님)다.
- `src/MoniMS.Diagnose`를 지우고 솔루션에서 뺀다.

### 4. 배포 설정

- 새 앱 csproj: Release에서 `.pdb`를 만들지 않는다(`DebugType=none` 등, 정확한 속성은 빌더가 publish 결과로 확인). 라이브러리 프로젝트의 `.pdb`도 배포본에 없어야 한다.
- `release.yml`: `--framework net10.0-x64-desktop` → `net10.0-x64-runtime`. 프로젝트 경로·아이콘 경로는 이름이 같으므로 실제 위치만 확인한다. 테스트 단계는 그대로.
- `ci.yml`: 솔루션 빌드·테스트 그대로. 경로만 확인.
- `release.ps1`은 경로가 없어서 바꿀 것이 없을 것이다. 바꾸게 되면 UTF-8 with BOM으로 저장한다.
- `dotnet publish src/MoniMS.App -c Release -r win-x64 --self-contained false -o publish` 결과의 크기와 파일 목록(`.pdb` 없음, `MoniMS.exe` 있음, `MoniMS.runtimeconfig.json`의 프레임워크가 `Microsoft.NETCore.App`만)을 확인해서 결과에 적는다.

### 5. 업데이트 시험 (A, 사용자와 함께, 이 PC 안에서만)

준비 (모두 스크래치 폴더, 저장소에 커밋하지 않음)
- `v0.5.3` 태그와 교체가 끝난 커밋을 각각 git worktree로 꺼낸다.
- 두 복사본 모두 `UpdateService`의 `new UpdateManager(new GithubSource(...))` 한 줄만 로컬 피드 폴더 경로(`new UpdateManager(<feed 폴더>)`)로 바꾼다. 이 수정은 시험 복사본에만 있다.
- `vpk`(1.2.161)는 이미 설치돼 있으면 쓰고, 없으면 사용자에게 설치를 물어본다 (`dotnet tool install -g vpk --version 1.2.161`).
- 패키지 이름 `MoniMSTest`, 제목 `MoniMS Test`로 같은 피드 폴더에 만든다: 0.5.3 → `0.5.3` (예전 방식 `net10.0-x64-desktop`), 새 앱 → `0.6.0`과 `0.6.1` (`net10.0-x64-runtime`). 버전 번호는 시험용이고 실제 릴리스 번호와 상관없다.

이 PC의 매일 쓰는 설치본 보호 (메모리 `manual-test-setup-quirks`대로)
- 시작 전 백업: 데이터 폴더 `%APPDATA%\MoniMS` 전체(설정, 사진, 프리셋. 사진을 바꾸면 앱이 예전 사본을 지우므로 `settings.json`만으로는 부족하다), `HKCU\...\Run`의 `MoniMS` 값. (내 판단: 폴더 전체를 백업하면 빠뜨릴 것이 없다)
- 매일 쓰는 앱은 `Local\MoniMS.Exit` 이벤트로 끈다 (시험 앱이 같은 단일 실행 잠금을 쓴다).
- 시험 앱에서 "Start with Windows"를 건드리지 않는다 (같은 `MoniMS` 등록 값을 쓴다).
- 시험판 제거(`MoniMSTest`의 `Update.exe --uninstall` 또는 설정 → 앱)는 제거 직전 콜백이 `MoniMS` 자동 실행 등록을 지운다. 제거 뒤 백업한 값으로 되돌린다.
- 끝나면 설정·사진·프리셋을 백업과 바이트 단위로 같게 되돌리고, 매일 쓰는 앱을 `--background`로 다시 켜고, Run 값이 백업과 같은지 확인한다.

시험 순서
1. `MoniMSTest` 0.5.3 Setup.exe로 설치 → 0.5.3 WPF가 뜨는지.
2. 피드에 0.6.0을 올린 상태에서 0.5.3이 업데이트를 찾는지(백그라운드 확인 또는 설정 창), 설치 → 재시작 뒤 새 앱(0.6.0)이 뜨는지. 설정·위젯 위치·프리셋이 그대로인지, 버전 표시.
3. 피드에 0.6.1을 올리고 새 앱의 업데이트 알림(트레이 알림)과 설정 창 업데이트 → 0.6.1로 재시작. (4a의 미검증 "업데이트 알림의 실제 모습")
4. 설치 폴더(`%LOCALAPPDATA%\MoniMSTest\current`)에 `.pdb`가 없는지, WPF DLL이 남지 않았는지.
5. `MoniMS.exe --diagnose | Out-String`이 값을 출력하는지 (설치본과 개발 빌드).
6. 같은 설치본으로 `DEVELOPMENT.md` 기능 목록을 빠르게 훑는다. 세션 1~4a에서 확인한 항목은 짧게 보고, 확인표는 계획에서 만든다. 트레이 메뉴를 누르는 것처럼 자동으로 못 하는 것은 사용자가 한다.

설정 창의 100%·125% 배율 바깥 크기(세션 2에서 "교체 때"로 미룬 것)는 이번에도 보지 않고 미검증으로 남긴다 (사용자와 합의, 디스플레이 배율을 바꿔야 해서).

이 PC에는 이미 .NET Runtime이 있어서, 새로 설치하는 사람의 PC에서 Setup.exe가 일반 런타임을 깔아 주는지는 **미검증**으로 남긴다. GitHub에서 업데이트를 찾는 부분도 이 시험에서 빠진다 (0.5.x와 같은 코드).

### 6. WSL 확인

WSL에서 새 앱·Core·Linux 테스트와 `dotnet run --project src/MoniMS.App -- --diagnose`(창 없음)를 돌린다. 창을 띄우는 확인은 하지 않는다 (세션 3에서 PC가 멈춘 일 때문, 4a와 같음). 하게 되면 먼저 사용자에게 묻는다.

### 7. 문서

- `CHANGELOG.md`: `## [Unreleased]` 바로 아래에 영어로, 사용자 관점에서 (메모리 `changelog-unreleased-anchor`대로 파일 맨 위와 `git log -1`을 먼저 본다). 들어갈 것:
  - 앱을 새 UI로 다시 만들었다 (리눅스 지원의 첫걸음). 위젯·프리셋·설정은 그대로이고 설정이 유지된다.
  - 설정 → General의 Language (System / English / 한국어), 바로 적용.
  - .NET 10 Desktop Runtime 대신 .NET 10 Runtime만 있으면 된다 (없으면 설치 프로그램이 설치).
  - `MoniMS --diagnose`.
  - 빈 폴더에서도 붙여넣기·새 폴더·끌어 놓기가 된다 (0.5.3 버그 수정).
  - 달라진 점: 트레이 메뉴는 항상 밝은 모양, 1억 화소가 넘는 PNG·BMP는 열 수 없음.
  - 이미 `[Unreleased]`에 있는 "New MoniMS logo"는 그대로 둔다.
- `README.md`·`README.ko.md`: 런타임 문구, 언어 설정.
- `DEVELOPMENT.md`: 실행 명령, 공존 설명 삭제, 구조(새 앱이 `src/MoniMS.App`, WPF 줄 삭제, Diagnose 줄 삭제), 리눅스 명령, 릴리스 방법의 `--framework`, `--diagnose` 사용법.
- `THIRD-PARTY-NOTICES.md`: WPF 삭제, JetBrains Mono 경로, Avalonia 설명의 "for the new app (`MoniMS.Avalonia`)" 정리.
- `LINUX_PORT_PLAN.md`: Phase 3 체크박스, 세션 4b 결과·미검증·다음으로 넘길 것, Phase 2의 "진단 명령을 `MoniMS --diagnose`로" 완료 표시.
- `CLAUDE.md`는 사용자가 고치고 있는 중이라 건드리지 않는다. 명령(`dotnet run --project src/MoniMS.App`)은 그대로 맞다.

## 정해진 제약

- 커밋은 단계마다, 푸시·태그·릴리스·`main` 병합은 사람이 요청할 때만.
- 새 NuGet 패키지 없음.
- `Core`·`Platform.Windows`는 Avalonia를 참조하지 않는다 (그대로).
- 저장소 밖을 바꾸는 명령(설치, 레지스트리, 프로세스 종료, 파일 삭제)은 실행 직전에 한국어로 무엇·되돌리기·등급을 설명한다.
- 이미 사용자가 바꿔 둔 `.gitignore`, `CLAUDE.md`, `.claude/`는 커밋에 넣지 않는다.

## 빌더에게 맡기는 것

- 네임스페이스 바꾸기 도구(스크립트, IDE)와 커밋 나누는 정확한 경계.
- `.pdb`를 빼는 정확한 MSBuild 속성.
- `AttachConsole` 호출 위치와 P/Invoke 선언을 둘 곳 (새 앱의 Windows 전용 코드, `#if WINDOWS`).
- 업데이트 시험 스크립트(백업·되돌리기 포함)의 모양. ASCII만 쓰는 `.ps1`로 스크래치 폴더에 둔다.
- 기능 확인표의 항목.
