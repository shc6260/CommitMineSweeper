namespace CommitMineSweeper.Models
{
    /// <summary>
    /// 리뷰 항목에 대한 재질문 대화의 한 메시지입니다.
    /// </summary>
    public sealed class ReviewFollowUpMessage
    {
        internal ReviewFollowUpMessage(bool isUser, string text, bool isError = false)
        {
            IsUser = isUser;
            Text = text;
            IsError = isError;
        }

        /// <summary>
        /// 사용자가 보낸 메시지인지 나타냅니다. false면 AI 응답입니다.
        /// </summary>
        public bool IsUser { get; }


        /// <summary>
        /// 메시지 본문입니다.
        /// </summary>
        public string Text { get; }


        /// <summary>
        /// 질문을 처리하지 못해 표시하는 오류 안내인지 나타냅니다.
        /// </summary>
        public bool IsError { get; }
    }
}
