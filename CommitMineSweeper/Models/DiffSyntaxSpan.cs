using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Models
{
    public readonly struct DiffSyntaxSpan
    {
        internal DiffSyntaxSpan(int offset, int length, DiffSyntaxKindType kind)
        {
            Offset = offset;
            Length = length;
            Kind = kind;
        }

        /// <summary>
        /// 코드 줄에서 강조가 시작하는 문자 위치입니다.
        /// </summary>
        public int Offset { get; }


        /// <summary>
        /// 강조할 문자 수입니다.
        /// </summary>
        public int Length { get; }


        /// <summary>
        /// 적용할 구문 강조 종류입니다.
        /// </summary>
        public DiffSyntaxKindType Kind { get; }
    }
}
