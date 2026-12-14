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
        /// <summary>
        /// 리뷰 응답의 비교 방향 문자열을 내부 타입으로 변환합니다.
        /// </summary>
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
