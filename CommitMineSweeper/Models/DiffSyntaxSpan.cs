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

        public int Offset { get; }
        public int Length { get; }
        public DiffSyntaxKindType Kind { get; }
    }
}
