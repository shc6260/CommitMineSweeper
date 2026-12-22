using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 한 번의 리뷰 결과에 대한 항목별 재질문을 처리합니다.
    /// 항목의 첫 질문은 리뷰 세션을 분기하고, 이후 질문은 분기한 세션을 이어 갑니다.
    /// </summary>
    internal sealed class ReviewFollowUpService : IDisposable
    {
        private readonly AiReviewService _service;
        private readonly string _workingCopyPath;
        private readonly string _reviewSessionId;
        private readonly IReadOnlyDictionary<string, string> _diffs;
        private readonly AiSessionGroup _sessions;
        // 큰 diff를 파일로 넘긴 리뷰라면 그 폴더입니다. 분기한 세션이 다시 읽을 수 있어 리뷰 결과와 함께 지웁니다.
        private readonly string _diffFolder;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();

        internal ReviewFollowUpService(AiReviewService service, string workingCopyPath, string reviewSessionId,
            IReadOnlyDictionary<string, string> diffs, AiSessionGroup sessions, string diffFolder = null)
        {
            _diffFolder = diffFolder;
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _workingCopyPath = workingCopyPath;
            _reviewSessionId = reviewSessionId;
            _diffs = diffs ?? new Dictionary<string, string>();
            _sessions = sessions ?? new AiSessionGroup();
        }

        /// <summary>
        /// 리뷰 항목에 질문하고 답변과 다음 질문에 이어 쓸 세션 ID를 반환합니다.
        /// </summary>
        /// <param name="sessionId">이 항목에서 이전에 받은 세션 ID입니다. 첫 질문이면 null입니다.</param>
        /// <param name="history">이 항목에서 이미 주고받은 문답입니다. 새 질문은 포함하지 않습니다.</param>
        internal async Task<AiCliReply> AskAsync(ReviewFinding finding, string sessionId, IReadOnlyList<ReviewFollowUpMessage> history,
            string question, IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken);
            var token = linked.Token;

            if (sessionId != null)
            {
                var resumed = await TryAskAsync(AiReviewPrompt.CreateNextFollowUp(question), AiSessionType.Resume, sessionId, progress, token);
                if (resumed != null)
                    return new AiCliReply(resumed.Text, resumed.SessionId ?? sessionId);
            }
            else if (_reviewSessionId != null)
            {
                var forked = await TryAskAsync(AiReviewPrompt.CreateFollowUp(finding, history, question), AiSessionType.Fork, _reviewSessionId, progress, token);
                // CLI가 분기하지 않고 원본 ID를 돌려주면 다음 질문이 원본에 이어지지 않도록 ID를 버립니다.
                if (forked != null)
                    return _sessions.IsExternal(forked.SessionId) ? new AiCliReply(forked.Text, null) : forked;
            }

            // 세션을 이어 갈 수 없으면 항목, diff, 이전 문답을 직접 넣어 새 세션으로 묻습니다.
            progress?.Report(new ReviewProgressUpdate("이전 세션을 이어 갈 수 없어 새로 질문하는 중..."));
            _diffs.TryGetValue(finding.Path, out var diffText);
            return await _service.AskAsync(AiReviewPrompt.CreateStandaloneFollowUp(finding, diffText, history, question),
                _workingCopyPath, AiSessionType.New, null, _sessions, progress, token);
        }

        /// <summary>
        /// 진행 중인 모든 재질문을 중단합니다. 리뷰 범위가 바뀌거나 창을 닫을 때 호출합니다.
        /// </summary>
        internal void CancelAll()
        {
            if (!_lifetime.IsCancellationRequested)
                _lifetime.Cancel();
        }

        /// <summary>
        /// 진행 중인 재질문을 먼저 중단한 뒤, 이 리뷰와 재질문이 만든 AI 세션을 지웁니다.
        /// 취소하면 CLI 프로세스가 바로 종료되므로 세션 파일을 쓰는 도중에 지우지 않습니다.
        /// </summary>
        public void Dispose()
        {
            CancelAll();
            _lifetime.Dispose();
            _ = _sessions.DeleteAllAsync();
            ReviewDiffFiles.Delete(_diffFolder);
        }

        /// <summary>
        /// 세션을 이어 질문합니다. 세션이 없거나 CLI가 실패하면 null을 반환해 단독 요청으로 넘깁니다.
        /// 로그인 필요, CLI 없음, 시간 초과, 취소는 다시 시도해도 같으므로 그대로 던집니다.
        /// </summary>
        private async Task<AiCliReply> TryAskAsync(string prompt, AiSessionType sessionType, string sessionId,
            IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            try
            {
                return await _service.AskAsync(prompt, _workingCopyPath, sessionType, sessionId, _sessions, progress, cancellationToken);
            }
            catch (AiConnectionException ex) when (ex.FailureType == AiConnectionFailureType.Failed && !cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }
    }
}
