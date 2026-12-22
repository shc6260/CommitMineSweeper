# CommitMineSweeper 플러그인

Codex와 Claude Code가 [같은 리뷰 스킬](skills/commit-review/SKILL.md)을 사용합니다.
현재 AI가 SVN 또는 Git 변경을 분석하고 Windows 앱에 결과와 커밋 메시지 초안을 전달합니다.
MCP 서버는 필요 없습니다. 플러그인은 커밋하지 않습니다.

플러그인 0.3.0부터는 리뷰한 AI와 세션 ID(`CODEX_THREAD_ID` 또는 `CLAUDE_CODE_SESSION_ID`)도 함께 전달합니다.
이를 지원하는 앱에서는 지적 항목의 첫 추가 질문이 원본 리뷰 대화를 분기해 이어 가며, 앱의 AI 설정과 무관하게
리뷰한 AI를 사용합니다. 원본 대화는 바꾸거나 지우지 않습니다. 세션 ID가 없거나 분기에 실패하면 diff와 지적 내용을 담아
새 세션으로 질문합니다. 분기는 원본 대화 전체를 이어받으므로 대화가 길면 토큰 사용량이 늘어납니다.

## 설치

Windows에 CommitMineSweeper 앱과 작업 폴더에 맞는 SVN 또는 Git CLI가 필요합니다. Git은 앱 1.0.9.0 이상과 플러그인 0.2.0 이상을 사용하세요.
앱은 [CommitMineSweeper-Setup.msi](https://apps.shinheechan.com/commitminesweeper/releases/CommitMineSweeper-Setup.msi)를
받아 설치합니다. 설치 후에는 앱이 새 버전을 확인해 알려줍니다.
설치 명령은 이 저장소를 내려받은 뒤 **저장소 루트**에서 사용할 도구에 맞춰 실행하세요.

### Codex

```powershell
codex plugin marketplace add "$PWD"
codex plugin add commitminesweeper@shc6260-tools
```

### Claude Code

```powershell
claude plugin marketplace add .
claude plugin install commitminesweeper@shc6260-tools
```

설치 후 새 세션을 시작합니다. 저장소에 플러그인이 게시된 뒤에는 첫 명령의 로컬 경로 대신
`shc6260/CommitMineSweeper`를 사용할 수 있습니다.

## 사용

Codex에서 CommitMineSweeper 플러그인을 선택하거나 Claude Code에서
`/commitminesweeper:commit-review`를 호출하고 대상을 지정하세요.

> 현재 폴더에서 Order.cs와 Timer.cs만 리뷰하고 CommitMineSweeper로 열어줘.

대상을 생략하면 현재 폴더 아래의 작업 변경을 검토합니다. 저장소 종류는 자동으로 판별합니다.
Git은 미추적 파일도 포함하며, 선택한 파일의 스테이징한 변경과 하지 않은 변경을 함께 비교합니다.
SVN은 미추적 파일을 제외합니다. 과거 커밋 리뷰는 앱에서 직접 시작하세요.

앱이 열리면 선택된 파일,
변경 줄에 연결된 문제와 질문, 커밋 메시지 초안을 직접 확인하세요.
같은 작업 폴더의 열린 리뷰가 새 결과로 교체될 수 있습니다.

앱이 열리지 않으면 작업 폴더에서 `svn info .` 또는 `git status`로 저장소 상태를 확인하고 다음 설치 경로를 확인하세요.
앱 수신 확인 전에는 리뷰가 들어 있는 임시 JSON이 남을 수 있습니다.

```powershell
Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\CommitMineSweeper' -Name ExecutablePath
```
