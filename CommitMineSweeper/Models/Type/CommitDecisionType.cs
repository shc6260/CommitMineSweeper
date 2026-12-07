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
