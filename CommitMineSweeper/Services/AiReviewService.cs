using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Dto;
using CommitMineSweeper.Models.Type;
using Newtonsoft.Json;

namespace CommitMineSweeper.Services
{
    internal abstract class AiReviewService
    {
        private const string ConnectionTestPrompt = "Do not use tools or read files. Reply with exactly CONNECTION_OK and nothing else.";
        private const string DecisionAllowed = "Allowed";
        private const string DecisionBlocked = "Blocked";
        private const string DecisionNeedsConfirmation = "NeedsConfirmation";
        private const string RiskLow = "Low";
        private const string RiskNeedsReview = "NeedsReview";
        private const string MarkdownFence = "```";

        /// <summary>
        /// 이 서비스가 실행하는 AI CLI 종류입니다.
        /// </summary>
        internal abstract AiProviderType Provider { get; }

        /// <summary>
        /// diff를 AI CLI에 전달하고 정해진 형식의 리뷰 결과로 변환합니다.
        /// 리뷰 세션은 sessions 묶음에 기록해 리뷰 결과가 사라질 때 지웁니다.
        /// </summary>
        internal async Task<ReviewResult> ReviewAsync(string diffText, string workingCopyPath, AiSessionGroup sessions,
            IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken, string scopeNote = null,
            ReviewDiffFileSet diffFiles = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(diffText))
                return CreateEmptyDiffResult();

            var additionalPrompt = UserSettingsStore.ReviewAdditionalPrompt;
            var prompt = diffFiles == null
                ? AiReviewPrompt.Create(diffText, additionalPrompt, scopeNote)
                : AiReviewPrompt.CreateFromFiles(diffFiles.Index, diffFiles.FileCount, additionalPrompt, scopeNote);
            var reply = await ExecuteAsync(prompt, workingCopyPath, AiSessionType.New, null,
                CreateSessionRecorder(sessions), progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(reply.Text))
                throw new InvalidOperationException("AI 리뷰 결과가 비어 있습니다.");

            var result = ParseReviewResult(reply.Text);
            result.SessionId = reply.SessionId;
            return result;
        }

        /// <summary>
        /// 리뷰 항목에 대한 질문을 보내고 일반 텍스트 답변을 받습니다.
        /// sessionType이 Fork나 Resume이면 sessionId 세션을 이어 갑니다.
        /// </summary>
        internal async Task<AiCliReply> AskAsync(string prompt, string workingCopyPath, AiSessionType sessionType, string sessionId,
            AiSessionGroup sessions, IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reply = await ExecuteAsync(prompt, workingCopyPath, sessionType, sessionId,
                CreateSessionRecorder(sessions), progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(reply.Text))
                throw new InvalidOperationException("AI 답변이 비어 있습니다.");

            return reply;
        }

        /// <summary>
        /// 짧은 요청에 대한 응답으로 AI CLI 연결을 확인합니다.
        /// </summary>
        internal async Task TestConnectionAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = Path.Combine(Path.GetTempPath(), "CommitMineSweeper-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var reply = await ExecuteAsync(ConnectionTestPrompt, directory, AiSessionType.None, null, null, null, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.Equals(reply.Text?.Trim(), "CONNECTION_OK", StringComparison.Ordinal))
                    throw new InvalidOperationException("연결 테스트에서 예상한 응답을 받지 못했습니다. CLI 로그인과 이용 가능 상태를 확인하세요.");
            }
            finally
            {
                try { Directory.Delete(directory, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// AI 제공자별 CLI 실행과 응답 처리를 구현합니다.
        /// sessionType이 None이면 연결 테스트로 보고 세션을 저장하지 않습니다.
        /// 세션 ID를 알게 되면 응답을 기다리지 않고 바로 sessionStarted로 알립니다.
        /// 중간에 취소돼도 만들어진 세션을 지울 수 있게 하기 위해서입니다.
        /// </summary>
        protected abstract Task<AiCliReply> ExecuteAsync(string prompt, string workingCopyPath, AiSessionType sessionType, string sessionId,
            Action<string> sessionStarted, IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken);

        /// <summary>
        /// CLI가 알려 준 세션을 지울 목록과 리뷰별 묶음에 기록하는 콜백을 만듭니다.
        /// </summary>
        private Action<string> CreateSessionRecorder(AiSessionGroup sessions) => sessionId =>
        {
            if (!Guid.TryParse(sessionId, out _) || sessions?.IsExternal(sessionId) == true)
                return;

            var record = new AiSessionRecord(Provider, sessionId);
            AiSessionStore.Remember(record);
            sessions?.Add(record);
        };

        /// <summary>
        /// CLI의 오류 메시지를 연결 실패 유형으로 분류합니다.
        /// </summary>
        protected static AiConnectionException CreateCliFailure(string provider, string detail)
        {
            // Only explicit authentication errors qualify; quota, network and permission errors remain general failures.
            var authenticationErrors = new[]
            {
                "not logged in", "not authenticated", "authentication required", "authentication failed",
                "authentication_error", "invalid_api_key", "invalid api key", "incorrect api key", "invalid x-api-key",
                "missing api key", "no api key", "please log in", "please login", "please run /login",
                "run codex login", "run claude auth login", "401 unauthorized", "http 401",
                "status 401", "status: 401", "status code 401", "status code: 401",
                "refresh_token_reused", "refresh_token_expired", "access token has expired",
                "refresh token has expired", "please log out and sign in again"
            };
            var loginRequired = authenticationErrors.Any(error =>
                (detail ?? string.Empty).IndexOf(error, StringComparison.OrdinalIgnoreCase) >= 0);
            return new AiConnectionException(loginRequired ? AiConnectionFailureType.LoginRequired : AiConnectionFailureType.Failed,
                provider + " CLI 실행 실패: " + detail);
        }

        /// <summary>
        /// PATH에서 지정한 후보 실행 파일을 검색합니다.
        /// </summary>
        protected static string FindCommandOnPath(params string[] names)
        {
            foreach (var path in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                foreach (var name in names)
                {
                    var candidate = Path.Combine(path.Trim().Trim('"'), name);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return null;
        }

        /// <summary>
        /// 리뷰할 변경사항이 없을 때 반환할 결과를 구성합니다.
        /// </summary>
        private static ReviewResult CreateEmptyDiffResult()
        {
            var result = new ReviewResult
            {
                CommitDecision = DecisionAllowed,
                RiskLevel = RiskLow,
                Summary = "선택된 파일에 diff 내용이 없습니다.",
                RawText = string.Empty
            };

            result.Issues.Add("리뷰할 변경 내용이 없습니다.");
            result.Recommendations.Add("형상관리 도구에서 선택된 파일과 변경 상태를 다시 확인하세요.");

            return result;
        }

        /// <summary>
        /// CLI 결과의 JSON을 읽어 리뷰 결과로 변환합니다.
        /// </summary>
        private static ReviewResult ParseReviewResult(string reviewText)
        {
            var json = ExtractJson(reviewText);

            try
            {
                var dto = JsonConvert.DeserializeObject<ReviewResponseDto>(json);
                if (dto == null ||
                    string.IsNullOrWhiteSpace(dto.Summary) ||
                    (dto.CommitDecision != DecisionAllowed && dto.CommitDecision != DecisionBlocked && dto.CommitDecision != DecisionNeedsConfirmation))
                {
                    return CreateFallbackReviewResult(reviewText);
                }

                return new ReviewResult(dto.Findings.Select(ReviewFinding.From))
                {
                    CommitDecision = dto.CommitDecision,
                    RiskLevel = dto.RiskLevel,
                    Summary = dto.Summary,
                    SuggestedCommitMessage = string.IsNullOrWhiteSpace(dto.SuggestedCommitMessage)
                        ? null
                        : dto.SuggestedCommitMessage.Trim()
                };
            }
            catch
            {
                return CreateFallbackReviewResult(reviewText);
            }
        }

        /// <summary>
        /// 리뷰 JSON을 읽지 못한 경우 원문을 보존한 결과를 만듭니다.
        /// </summary>
        private static ReviewResult CreateFallbackReviewResult(string rawText)
        {
            var result = new ReviewResult
            {
                CommitDecision = DecisionNeedsConfirmation,
                Failed = true,
                RiskLevel = RiskNeedsReview,
                Summary = "AI 응답을 JSON으로 파싱하지 못했습니다. 원문을 확인하세요.",
                RawText = rawText
            };

            result.Issues.Add("JSON 파싱 실패");
            result.Recommendations.Add("AI 리뷰 원문을 확인한 뒤 커밋 진행 여부를 판단하세요.");

            return result;
        }

        /// <summary>
        /// CLI 응답에서 리뷰 JSON으로 파싱할 부분을 추출합니다.
        /// </summary>
        private static string ExtractJson(string text)
        {
            var trimmed = (text ?? string.Empty).Trim();

            if (trimmed.StartsWith(MarkdownFence, StringComparison.Ordinal))
            {
                var firstNewLine = trimmed.IndexOf('\n');
                var lastFence = trimmed.LastIndexOf(MarkdownFence, StringComparison.Ordinal);

                if (firstNewLine >= 0 && lastFence > firstNewLine)
                    trimmed = trimmed.Substring(firstNewLine + 1, lastFence - firstNewLine - 1).Trim();
            }

            var start = trimmed.IndexOf('{');
            var end = trimmed.LastIndexOf('}');

            if (start >= 0 && end > start)
                return trimmed.Substring(start, end - start + 1);

            return trimmed;
        }

    }
}
