using System;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Models
{
    /// <summary>
    /// 앱이 만든 AI CLI 세션입니다. 나중에 지울 수 있도록 CLI 종류와 세션 ID만 기억합니다.
    /// </summary>
    internal sealed class AiSessionRecord : IEquatable<AiSessionRecord>
    {
        public AiSessionRecord(AiProviderType provider, string sessionId)
        {
            Provider = provider;
            SessionId = sessionId;
        }

        /// <summary>
        /// 세션을 만든 AI CLI입니다.
        /// </summary>
        public AiProviderType Provider { get; }


        /// <summary>
        /// CLI가 알려 준 세션 ID입니다.
        /// </summary>
        public string SessionId { get; }

        public bool Equals(AiSessionRecord other)
            => other != null && Provider == other.Provider && string.Equals(SessionId, other.SessionId, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object obj) => Equals(obj as AiSessionRecord);

        public override int GetHashCode()
            => ((int)Provider * 397) ^ StringComparer.OrdinalIgnoreCase.GetHashCode(SessionId ?? string.Empty);
    }
}
