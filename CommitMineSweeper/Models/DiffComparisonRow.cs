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

        public DiffComparisonCell Before { get; }
        public DiffComparisonCell After { get; }
        public string Metadata { get; }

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

        internal DiffLine SourceLine { get; }
        public int? LineNumber { get; }
        public string Sign { get; }
        public string Text { get; }
        public IReadOnlyList<DiffSyntaxSpan> Highlights { get; }
        public IEnumerable<ReviewFinding> Findings { get; }
    }
}
