namespace CommitMineSweeper.Models
{
    /// <summary>
    /// AI CLI의 최종 응답과 응답을 만든 세션입니다.
    /// </summary>
    internal sealed class AiCliReply
    {
        internal AiCliReply(string text, string sessionId)
        {
            Text = text;
            SessionId = sessionId;
        }

        /// <summary>
        /// AI가 마지막으로 보낸 응답 본문입니다.
        /// </summary>
        internal string Text { get; }


        /// <summary>
        /// 이어서 질문할 때 사용할 세션 ID입니다. CLI가 알려 주지 않으면 null입니다.
        /// </summary>
        internal string SessionId { get; }
    }
}
