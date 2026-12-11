using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace CommitMineSweeper.Models
{
    public class DiffLine
    {
        private static readonly Regex Hunk = new Regex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@");

        public string Text { get; private set; }

        public string Sign { get; private set; }

        public int? OldLine { get; private set; }

        public int? NewLine { get; private set; }
        internal IReadOnlyList<DiffSyntaxSpan> OldHighlights { get; set; }
        internal IReadOnlyList<DiffSyntaxSpan> NewHighlights { get; set; }
        public IReadOnlyList<DiffSyntaxSpan> Highlights => NewLine.HasValue ? NewHighlights : OldHighlights;

        public IList<ReviewFinding> Findings { get; } = new List<ReviewFinding>();

        internal DiffLine WithoutFindings()
        {
            if (Findings.Count == 0)
                return this;

            return new DiffLine
            {
                Text = Text,
                Sign = Sign,
                OldLine = OldLine,
                NewLine = NewLine,
                OldHighlights = OldHighlights,
                NewHighlights = NewHighlights
            };
        }

        public static IList<DiffLine> Parse(string diff)
        {
            var lines = new List<DiffLine>();
            int old = 0, current = 0, oldRemaining = 0, newRemaining = 0;
            using (var reader = new StringReader(diff ?? string.Empty))
            {
                string text;
                while ((text = reader.ReadLine()) != null)
                {
                    var row = new DiffLine { Text = text };
                    var match = Hunk.Match(text);
                    if (match.Success)
                    {
                        old = int.Parse(match.Groups[1].Value);
                        current = int.Parse(match.Groups[3].Value);
                        oldRemaining = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 1;
                        newRemaining = match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : 1;
                    }
                    else if (text.Length != 0)
                    {
                        switch (text[0])
                        {
                            case '+' when newRemaining > 0:
                                row.NewLine = current++;
                                newRemaining--;
                                break;
                            case '-' when oldRemaining > 0:
                                row.OldLine = old++;
                                oldRemaining--;
                                break;
                            case ' ' when oldRemaining > 0 && newRemaining > 0:
                                row.OldLine = old++;
                                row.NewLine = current++;
                                oldRemaining--;
                                newRemaining--;
                                break;
                        }
                        if (row.OldLine.HasValue || row.NewLine.HasValue)
                        {
                            row.Sign = text.Substring(0, 1);
                            row.Text = text.Substring(1);
                        }
                    }
                    lines.Add(row);
                }
            }
            return lines;
        }
    }
}
