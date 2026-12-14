using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Controls
{
    public sealed class DiffCodeText : TextBlock
    {
        public static readonly DependencyProperty CodeProperty =
            DependencyProperty.Register(nameof(Code), typeof(string), typeof(DiffCodeText),
                new PropertyMetadata(string.Empty, OnContentChanged));

        public static readonly DependencyProperty HighlightsProperty =
            DependencyProperty.Register(nameof(Highlights), typeof(IReadOnlyList<DiffSyntaxSpan>), typeof(DiffCodeText),
                new PropertyMetadata(null, OnContentChanged));

        /// <summary>
        /// 구문 강조와 함께 표시할 코드 원문입니다.
        /// </summary>
        public string Code
        {
            get => (string)GetValue(CodeProperty);

            set => SetValue(CodeProperty, value);
        }


        /// <summary>
        /// 코드에 적용할 구문 강조 위치와 종류입니다.
        /// </summary>
        public IReadOnlyList<DiffSyntaxSpan> Highlights
        {
            get => (IReadOnlyList<DiffSyntaxSpan>)GetValue(HighlightsProperty);

            set => SetValue(HighlightsProperty, value);
        }

        /// <summary>
        /// 코드나 강조 범위가 바뀌면 표시를 다시 만듭니다.
        /// </summary>
        private static void OnContentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
            => ((DiffCodeText)sender).UpdateInlines();

        /// <summary>
        /// 강조 범위별로 코드를 나눠 텍스트 요소를 구성합니다.
        /// </summary>
        private void UpdateInlines()
        {
            var code = Code ?? string.Empty;
            var highlights = Highlights;
            if (highlights == null || highlights.Count == 0)
            {
                Inlines.Clear();
                Text = code;
                return;
            }

            Inlines.Clear();
            var offset = 0;
            foreach (var span in highlights)
            {
                // Code and highlights may update separately when WPF reuses a row.
                if (span.Offset < offset || span.Offset + span.Length > code.Length)
                    continue;

                if (span.Offset > offset)
                    Inlines.Add(new Run(code.Substring(offset, span.Offset - offset)));

                var run = new Run(code.Substring(span.Offset, span.Length));
                run.SetResourceReference(TextElement.ForegroundProperty, "DiffSyntax" + span.Kind + "Brush");
                Inlines.Add(run);
                offset = span.Offset + span.Length;
            }
            if (offset < code.Length)
                Inlines.Add(new Run(code.Substring(offset)));
        }
    }
}
