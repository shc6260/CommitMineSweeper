using System;
using System.Collections.Generic;
using System.Linq;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Models
{
    public sealed class DiffComparisonRow
    {
        private DiffComparisonRow(DiffLine before, DiffLine after, string metadata = null)
        {
            Before = before == null ? null : new DiffComparisonCell(before, DiffSideType.Old);
            After = after == null ? null : new DiffComparisonCell(after, DiffSideType.New);
            Metadata = metadata;
        }


        /// <summary>
        /// 좌우 비교에서 변경 전을 나타내는 셀입니다.
        /// </summary>
        public DiffComparisonCell Before { get; }


        /// <summary>
        /// 좌우 비교에서 변경 후를 나타내는 셀입니다.
        /// </summary>
        public DiffComparisonCell After { get; }


        /// <summary>
        /// 코드가 아닌 diff 헤더나 구간 정보입니다.
        /// </summary>
        public string Metadata { get; }

        /// <summary>
        /// 한 줄 diff 목록을 좌우 비교 행으로 변환합니다.
        /// </summary>
        internal static IReadOnlyList<DiffComparisonRow> From(IList<DiffLine> lines)
        {
            if (lines == null || lines.Count == 0)
                return Array.Empty<DiffComparisonRow>();

            var rows = new List<DiffComparisonRow>(lines.Count);
            var removed = new List<DiffLine>();
            var added = new List<DiffLine>();

            void FlushChanges()
            {
                for (var i = 0; i < Math.Max(removed.Count, added.Count); i++)
                    rows.Add(new DiffComparisonRow(i < removed.Count ? removed[i] : null,
                        i < added.Count ? added[i] : null));
                removed.Clear();
                added.Clear();
            }

            foreach (var line in lines)
            {
                if (line.Sign == "-")
                    removed.Add(line);
                else if (line.Sign == "+")
                    added.Add(line);
                else
                {
                    // Context and metadata keep changes from different hunks from being paired.
                    FlushChanges();
                    rows.Add(line.OldLine.HasValue && line.NewLine.HasValue
                        ? new DiffComparisonRow(line, line)
                        : new DiffComparisonRow(null, null, line.Text));
                }
            }

            FlushChanges();
            return rows;
        }
    }

    public sealed class DiffComparisonCell
    {
        internal DiffComparisonCell(DiffLine line, DiffSideType side)
        {
            SourceLine = line;
            LineNumber = side == DiffSideType.Old ? line.OldLine : line.NewLine;
            Sign = line.Sign;
            Text = line.Text;
            Highlights = side == DiffSideType.Old ? line.OldHighlights : line.NewHighlights;
            Findings = line.Findings.Where(finding => finding.Side == side);
        }

        /// <summary>
        /// 이 비교 셀을 만든 원본 diff 줄입니다.
        /// </summary>
        internal DiffLine SourceLine { get; }


        /// <summary>
        /// 이 비교 방향에서 표시할 파일 줄 번호입니다.
        /// </summary>
        public int? LineNumber { get; }


        /// <summary>
        /// 추가 또는 삭제를 나타내는 diff 기호입니다.
        /// </summary>
        public string Sign { get; }


        /// <summary>
        /// 이 비교 셀에서 표시할 코드입니다.
        /// </summary>
        public string Text { get; }


        /// <summary>
        /// 이 비교 방향에 적용할 구문 강조 범위입니다.
        /// </summary>
        public IReadOnlyList<DiffSyntaxSpan> Highlights { get; }


        /// <summary>
        /// 이 비교 셀에 해당하는 리뷰 항목입니다.
        /// </summary>
        public IEnumerable<ReviewFinding> Findings { get; }
    }
}
