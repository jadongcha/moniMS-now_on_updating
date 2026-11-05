# MoniMS — Claude Code 작업 안내

Windows(+ 리눅스 지원 진행 중) 데스크톱 위젯·프리셋 앱. C# / .NET 10. 자세한 구조는 `docs/DEVELOPMENT.md`, 리눅스 작업 계획은 `docs/LINUX_PORT_PLAN.md`.

## 명령
- 빌드: `dotnet build MoniMS.sln`
- 테스트: `dotnet test`
- 실행: `dotnet run --project src/MoniMS.App`

## 규칙
- 코드 주석은 한국어, 사용자에게 보이는 UI 문구는 영어(언어 변경 기능이 생기면 리소스 파일로).
- 사용자에게 보이는 변경은 `CHANGELOG.md`의 `## [Unreleased]` 아래에 영어로, 사용자 관점에서 적는다.
- Windows에서 지금 되는 기능을 깨뜨리지 않는다. 단계마다 빌드·테스트를 돌리고 결과를 보고한다.
- 새 기능에는 테스트를 같이 쓴다. OS 경로·파일시스템에 의존하는 로직은 루트 경로를 인자로 받아 임시 폴더로 테스트한다.
- 커밋은 단계(작은 작업)마다. **푸시, 태그, 릴리스(`release.cmd`/`release.ps1`), `main` 병합은 사람이 요청할 때만.**
- `release.ps1`은 UTF-8 with BOM으로 저장해야 한다 (Windows PowerShell 5.1).
- 새 NuGet 패키지를 넣으면 `THIRD-PARTY-NOTICES.md`에 라이선스를 추가한다.
- 큰 구조 결정(새 프로젝트, 라이브러리 선택, 기능 제거)은 먼저 계획을 보여 주고 확인을 받는다.
