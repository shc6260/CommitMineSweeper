using System;

namespace CommitMineSweeper.Models.Type
{
    public enum ReviewFindingKindType
    {
        Issue,
        Question
    }

    internal static class ReviewFindingKindTypeExtensions
    {
        public static ReviewFindingKindType ToReviewFindingKindType(this string value)
        {
            return value switch
            {
                nameof(ReviewFindingKindType.Issue) => ReviewFindingKindType.Issue,
                nameof(ReviewFindingKindType.Question) => ReviewFindingKindType.Question,
                _ => throw new FormatException("리뷰 항목의 유형이 잘못되었습니다.")
            };
        }
    }
}
