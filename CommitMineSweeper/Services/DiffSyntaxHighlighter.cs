using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;

namespace CommitMineSweeper.Services
{
    internal static class DiffSyntaxHighlighter
    {
        private const string Identifier = @"@?[_\p{L}][\p{L}\p{Nd}_]*";
        private static readonly Lazy<HighlightingRuleSet> CSharpRules = new Lazy<HighlightingRuleSet>(CreateCSharpRules);

        /// <summary>
        /// diff를 파싱하고 C# 파일에만 구문 강조 범위를 추가합니다.
        /// </summary>
        internal static IList<DiffLine> Parse(string path, string diff)
        {
            var lines = DiffLine.Parse(diff);
            if (path?.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) == true)
            {
                HighlightSide(lines, oldSide: true);
                HighlightSide(lines, oldSide: false);
            }
            return lines;
        }

        /// <summary>
        /// 변경 전이나 변경 후 한쪽에 대해 연속된 줄씩 구문 강조를 처리합니다.
        /// </summary>
        private static void HighlightSide(IEnumerable<DiffLine> lines, bool oldSide)
        {
            var group = new List<DiffLine>();
            int? previous = null;
            foreach (var line in lines)
            {
                var number = oldSide ? line.OldLine : line.NewLine;
                if (!number.HasValue)
                    continue;

                // A diff does not include the intervening text between unrelated hunks.
                if (previous.HasValue && number.Value != previous.Value + 1)
                {
                    HighlightGroup(group, oldSide);
                    group.Clear();
                }
                group.Add(line);
                previous = number;
            }
            HighlightGroup(group, oldSide);
        }

        /// <summary>
        /// 연속된 코드 줄의 강조 위치와 길이를 각 diff 줄에 저장합니다.
        /// </summary>
        private static void HighlightGroup(IList<DiffLine> lines, bool oldSide)
        {
            if (lines.Count == 0)
                return;

            var document = new TextDocument(string.Join("\n", lines.Select(line => line.Text)));
            var engine = new HighlightingEngine(CSharpRules.Value);
            for (var index = 0; index < lines.Count; index++)
            {
                var documentLine = document.GetLineByNumber(index + 1);
                var highlighting = engine.HighlightLine(document, documentLine);
                List<DiffSyntaxSpan> spans = null;
                var end = documentLine.Offset;
                foreach (var section in highlighting.Sections)
                {
                    // Keep the outer color for nested XML doc comments and interpolated strings.
                    if (section.Offset < end || section.Length == 0 || !(GetKind(section.Color.Name) is DiffSyntaxKindType kind))
                        continue;

                    (spans ??= new List<DiffSyntaxSpan>()).Add(new DiffSyntaxSpan(section.Offset - documentLine.Offset, section.Length, kind));
                    end = section.Offset + section.Length;
                }
                if (oldSide)
                    lines[index].OldHighlights = spans;
                else
                    lines[index].NewHighlights = spans;
            }
        }

        /// <summary>
        /// AvalonEdit에서 사용할 C# 구문 강조 규칙을 구성합니다.
        /// </summary>
        private static HighlightingRuleSet CreateCSharpRules()
        {
            var builtIn = HighlightingManager.Instance.GetDefinitionByExtension(".cs").MainRuleSet;
            var rules = new HighlightingRuleSet();
            foreach (var span in builtIn.Spans)
                rules.Spans.Add(span);

            // Only color identifiers that match straightforward declaration or construction patterns.
            AddRule(rules, DiffSyntaxKindType.Type,
                @"(?<=\b(?:class|struct|interface|enum|record|new)\s+)" + Identifier);
            AddRule(rules, DiffSyntaxKindType.Variable,
                @"(?<=\b(?:var|bool|byte|char|decimal|double|float|int|long|object|short|string|uint|ulong|ushort)\s+)" +
                Identifier + @"(?=\s*(?:[=;,)]|$))");
            foreach (var rule in builtIn.Rules)
                rules.Rules.Add(rule);
            return rules;
        }

        /// <summary>
        /// 정규식과 강조 종류를 연결해 규칙에 추가합니다.
        /// </summary>
        private static void AddRule(HighlightingRuleSet rules, DiffSyntaxKindType kind, string pattern)
        {
            rules.Rules.Add(new HighlightingRule
            {
                Regex = new Regex(pattern, RegexOptions.CultureInvariant),
                Color = new HighlightingColor { Name = kind.ToString() }
            });
        }

        /// <summary>
        /// 강조 규칙 이름을 내부 강조 타입으로 변환합니다.
        /// </summary>
        private static DiffSyntaxKindType? GetKind(string name)
        {
            return name switch
            {
                "Type" => DiffSyntaxKindType.Type,
                "ValueTypeKeywords" => DiffSyntaxKindType.Type,
                "ReferenceTypeKeywords" => DiffSyntaxKindType.Type,
                "MethodCall" => DiffSyntaxKindType.Method,
                "Variable" => DiffSyntaxKindType.Variable,
                "String" => DiffSyntaxKindType.String,
                "Char" => DiffSyntaxKindType.String,
                "Comment" => DiffSyntaxKindType.Comment,
                "NumberLiteral" => DiffSyntaxKindType.Literal,
                "TrueFalse" => DiffSyntaxKindType.Literal,
                "Punctuation" => DiffSyntaxKindType.Punctuation,
                null => null,
                _ => DiffSyntaxKindType.Keyword
            };
        }
    }
}
