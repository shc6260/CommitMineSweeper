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
        private bool _isClosed;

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
