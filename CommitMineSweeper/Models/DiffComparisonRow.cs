using System;
using System.Collections.Generic;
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
                    // 문맥 줄이나 헤더를 사이에 둔 변경은 서로 짝짓지 않습니다.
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
}
