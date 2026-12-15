namespace CommitMineSweeper.ViewModels
{
    public sealed class DiffComparisonRowViewModel
    {
        internal DiffComparisonRowViewModel(DiffLineViewModel before, DiffLineViewModel after, string metadata)
        {
            Before = before;
            After = after;
            Metadata = metadata;
        }

        /// <summary>변경 전 줄과 해당 리뷰 항목입니다.</summary>
        public DiffLineViewModel Before { get; }


        /// <summary>변경 후 줄과 해당 리뷰 항목입니다.</summary>
        public DiffLineViewModel After { get; }


        /// <summary>코드가 아닌 diff 헤더나 구간 정보입니다.</summary>
        public string Metadata { get; }
    }
}
