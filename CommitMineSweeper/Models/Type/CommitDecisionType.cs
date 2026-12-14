namespace CommitMineSweeper.Models.Type
{
    public enum CommitDecisionType
    {
        Allowed,
        Blocked,
        NeedsConfirmation
    }

    public static class CommitDecisionTypeExtensions
    {
        /// <summary>
        /// AI 응답의 커밋 판단 문자열을 내부 타입으로 변환합니다.
        /// </summary>
        public static CommitDecisionType ToCommitDecisionType(this string self)
        {
            switch (self)
            {
                case nameof(CommitDecisionType.Allowed):
                    return CommitDecisionType.Allowed;
                case nameof(CommitDecisionType.Blocked):
                    return CommitDecisionType.Blocked;
                default:
                    return CommitDecisionType.NeedsConfirmation;
            }
        }
    }
}
