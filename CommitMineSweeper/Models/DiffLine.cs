using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace CommitMineSweeper.Models
{
    public class DiffLine
    {
        private static readonly Regex Hunk = new Regex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@");

        /// <summary>
        /// diff 줄의 본문 또는 헤더입니다.
        /// </summary>
        public string Text { get; private set; }


        /// <summary>
        /// 줄의 추가·삭제 여부를 나타내는 기호입니다.
        /// </summary>
        public string Sign { get; private set; }


        /// <summary>
        /// 변경 전 파일의 줄 번호입니다. 해당하지 않으면 비어 있습니다.
        /// </summary>
        public int? OldLine { get; private set; }


        /// <summary>
        /// 변경 후 파일의 줄 번호입니다. 해당하지 않으면 비어 있습니다.
        /// </summary>
        public int? NewLine { get; private set; }


        /// <summary>
        /// 변경 전 줄의 구문 강조 범위입니다.
        /// </summary>
        internal IReadOnlyList<DiffSyntaxSpan> OldHighlights { get; set; }


        /// <summary>
        /// 변경 후 줄의 구문 강조 범위입니다.
        /// </summary>
        internal IReadOnlyList<DiffSyntaxSpan> NewHighlights { get; set; }


        /// <summary>
        /// 한 줄 보기에서 표시할 구문 강조 범위입니다.
        /// </summary>
        public IReadOnlyList<DiffSyntaxSpan> Highlights => NewLine.HasValue ? NewHighlights : OldHighlights;


        /// <summary>
        /// 이 diff 줄에 연결된 리뷰 항목입니다.
        /// </summary>
        public IList<ReviewFinding> Findings { get; } = new List<ReviewFinding>();

        /// <summary>
        /// 리뷰 표시를 제외하고 기존 줄 정보를 복사합니다.
        /// </summary>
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

        /// <summary>
        /// SVN diff를 줄 번호와 변경 기호가 있는 목록으로 변환합니다.
        /// </summary>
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
