# CommitMineSweeper

CommitMineSweeper는 **SVN 커밋 전에 변경 내용을 확인하고, AI 리뷰를 참고해 최종 커밋을 결정하는 Windows 앱**입니다.

AI는 확률적으로 응답하기 때문에 그럴듯한 답변도 실제 코드와 맞지 않을 수 있습니다. 잘못된 변경이 저장소에 반영되는 일을 줄이기 위해, 개발자가 커밋 직전에 변경사항을 한 번 더 명시적으로 확인하도록 만들었습니다. AI는 문제와 확인 질문, 커밋 메시지 초안을 제안하고, 최종 판단은 개발자가 합니다.

## 사용 흐름

Codex 또는 Claude Code에서 리뷰를 시작하려면 [CommitMineSweeper 플러그인 설치 및 사용법](plugins/commitminesweeper/README.md)을 참고하세요.

1. 앱을 직접 실행한 뒤 **폴더 선택**에서 SVN 작업 복사본을 선택합니다. TortoiseSVN 훅을 등록할 필요는 없습니다.
2. 파일별 SVN diff를 살펴보고, 리뷰·커밋할 파일을 체크합니다.
3. 필요하면 **AI 리뷰 실행**을 눌러 변경 줄에 연결된 문제와 질문을 확인합니다. 진행 내역을 볼 수 있고, 중단할 수 있습니다.
4. **선택 파일 커밋**에서 커밋 메시지를 확인하거나 수정합니다. 리뷰가 메시지를 추천했다면 입력란에 미리 채워집니다. 사용자가 팝업에서 확인해야 SVN 커밋을 실행합니다.

리뷰는 diff를 출발점으로 삼습니다. 판단에 필요한 경우 변경 코드 블록과 관련 호출부·사용처를 확인하고, 확인한 위치를 근거로 제시하도록 AI에 요청합니다.

## 실행 환경

- Windows, WPF/MVVM, .NET Framework 4.8.1
- 설치: [CommitMineSweeper-Setup.msi](https://apps.shinheechan.com/commitminesweeper/releases/CommitMineSweeper-Setup.msi)를 받아 설치합니다. 새 버전이 나오면 앱 우측 상단에 업데이트 버튼이 표시됩니다.
- SVN CLI: `svn --version --quiet`로 실행 여부를 확인합니다. TortoiseSVN을 사용한다면 CLI 구성 요소가 설치돼 있어야 합니다. 앱이 자동으로 찾지 못하는 경우 `SVN_EXE_PATH`에 `svn.exe`의 전체 경로를 지정할 수 있습니다.
- AI 리뷰: Codex CLI 또는 Claude CLI를 설치하고 로그인한 뒤, 앱의 **AI 설정 → 연결 테스트**를 실행합니다. 경로를 직접 지정해야 하는 경우에만 `CODEX_CLI_PATH` 또는 `CLAUDE_CLI_PATH`를 설정합니다.
- 소스에서 실행할 때는 Visual Studio에서 `CommitMineSweeper.sln`을 열고, .NET Framework 4.8.1 대상 지정 팩을 설치한 환경에서 NuGet 패키지를 복원한 뒤 빌드합니다.

## 1차 구현 상태

SVN 파일 선택·diff 보기, AI 도구 선택·연결 확인, 리뷰 진행·중단, 커밋 메시지 입력·추천, SVN 커밋을 구현했습니다. Debug 빌드와 신규 부모 폴더를 포함하는 실제 SVN 커밋을 확인했습니다. 실제 AI 프로세스 중단과 변경 유형별 diff·리뷰 품질은 추가 검증이 필요합니다.

Git 작업 복사본은 아직 지원하지 않습니다. Git 모드는 후속 범위입니다.
