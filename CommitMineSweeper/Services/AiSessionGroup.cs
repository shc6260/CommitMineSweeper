using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 리뷰 한 번과 그 리뷰의 재질문이 만든 AI 세션을 묶습니다.
    /// 리뷰 결과가 사라질 때 이 묶음의 세션만 지웁니다. CLI 출력 스레드에서도 추가하므로 잠금을 씁니다.
    /// </summary>
    internal sealed class AiSessionGroup
    {
        private readonly object _gate = new object();
        private readonly HashSet<AiSessionRecord> _sessions = new HashSet<AiSessionRecord>();
        private readonly string _externalSessionId;
        private bool _isClosed;

        /// <param name="externalSessionId">앱 밖에서 만든 원본 세션 ID입니다. 지울 대상으로 기록하지 않습니다.</param>
        internal AiSessionGroup(string externalSessionId = null)
        {
            _externalSessionId = externalSessionId;
        }

        /// <summary>
        /// 앱 밖에서 만들어 지우면 안 되는 세션인지 확인합니다.
        /// </summary>
        internal bool IsExternal(string sessionId)
            => _externalSessionId != null && string.Equals(sessionId, _externalSessionId, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 이 묶음에 세션을 추가합니다. 이미 지운 묶음이면 늦게 알려진 세션도 바로 지웁니다.
        /// </summary>
        internal void Add(AiSessionRecord record)
        {
            lock (_gate)
            {
                if (!_isClosed)
                {
                    _sessions.Add(record);
                    return;
                }
            }

            _ = AiSessionStore.DeleteAsync(new[] { record });
        }

        /// <summary>
        /// 이 묶음의 세션을 모두 지우고, 이후에 추가되는 세션도 바로 지우도록 닫습니다.
        /// </summary>
        internal Task DeleteAllAsync()
        {
            AiSessionRecord[] sessions;
            lock (_gate)
            {
                _isClosed = true;
                sessions = new AiSessionRecord[_sessions.Count];
                _sessions.CopyTo(sessions);
                _sessions.Clear();
            }

            return AiSessionStore.DeleteAsync(sessions);
        }
    }
}
