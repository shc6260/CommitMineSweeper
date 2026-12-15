using System;
using System.Collections.Generic;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.ViewModels
{
    /// <summary>
    /// 한 줄 보기와 좌우 비교에서 표시하는 diff 줄입니다.
    /// 줄 정보는 DiffLine 모델에서 가져오고, 연결된 리뷰 항목은 대화 상태가 있는 ViewModel로 보여 줍니다.
    /// </summary>
    public sealed class DiffLineViewModel
    {
        internal DiffLineViewModel(DiffLine line, IReadOnlyList<ReviewFindingViewModel> findings)
        {
            Line = line ?? throw new ArgumentNullException(nameof(line));
            Highlights = line.Highlights;
            Findings = findings ?? Array.Empty<ReviewFindingViewModel>();
        }

        internal DiffLineViewModel(DiffComparisonCell cell, IReadOnlyList<ReviewFindingViewModel> findings)
            : this(cell.SourceLine, findings)
        {
            LineNumber = cell.LineNumber;
            Highlights = cell.Highlights;
        }

        /// <summary>
        /// 이 줄을 만든 diff 줄 모델입니다.
        /// </summary>
        internal DiffLine Line { get; }


        /// <summary>
        /// diff 줄의 본문 또는 헤더입니다.
        /// </summary>
        public string Text => Line.Text;


        /// <summary>
        /// 줄의 추가·삭제 여부를 나타내는 기호입니다.
        /// </summary>
        public string Sign => Line.Sign;


        /// <summary>
        /// 변경 전 파일의 줄 번호입니다.
        /// </summary>
        public int? OldLine => Line.OldLine;


        /// <summary>
        /// 변경 후 파일의 줄 번호입니다.
        /// </summary>
        public int? NewLine => Line.NewLine;


        /// <summary>좌우 비교에서 표시할 줄 번호입니다.</summary>
        public int? LineNumber { get; }


        /// <summary>
        /// 현재 보기에서 표시할 구문 강조 범위입니다.
        /// </summary>
        public IReadOnlyList<DiffSyntaxSpan> Highlights { get; }


        /// <summary>
        /// 이 줄에 연결된 리뷰 항목과 항목별 대화입니다.
        /// </summary>
        public IReadOnlyList<ReviewFindingViewModel> Findings { get; }
    }
}
