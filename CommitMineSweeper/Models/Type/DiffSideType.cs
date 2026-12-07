using System;

namespace CommitMineSweeper.Models.Type
{
    public enum DiffSideType
    {
        Old,
        New
    }

    internal static class DiffSideTypeExtensions
    {
        public static DiffSideType ToDiffSideType(this string value)
        {
            return value switch
            {
                "old" => DiffSideType.Old,
                "new" => DiffSideType.New,
                _ => throw new FormatException("리뷰 항목의 변경 줄 구분이 잘못되었습니다.")
            };
        }
    }
}
