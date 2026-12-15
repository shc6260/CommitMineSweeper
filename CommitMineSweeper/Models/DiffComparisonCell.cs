using System.Collections.Generic;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Models
{
    public sealed class DiffComparisonCell
    {
        internal DiffComparisonCell(DiffLine line, DiffSideType side)
        {
            SourceLine = line;
            Side = side;
        }

        /// <summary>이 셀의 원본 diff 줄입니다.</summary>
        public DiffLine SourceLine { get; }


        /// <summary>변경 전 또는 변경 후 방향입니다.</summary>
        public DiffSideType Side { get; }


        /// <summary>해당 방향의 파일 줄 번호입니다.</summary>
        public int? LineNumber => Side == DiffSideType.Old ? SourceLine.OldLine : SourceLine.NewLine;


        /// <summary>해당 방향의 구문 강조 범위입니다.</summary>
        public IReadOnlyList<DiffSyntaxSpan> Highlights => Side == DiffSideType.Old ? SourceLine.OldHighlights : SourceLine.NewHighlights;
    }
}
