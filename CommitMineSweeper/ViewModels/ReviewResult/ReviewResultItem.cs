using CommitMineSweeper.Models;

namespace CommitMineSweeper.ViewModels
{
    public sealed class ReviewResultItem : ViewModelBase
    {
        internal ReviewResultItem(ReviewFinding finding)
        {
            Finding = finding;
        }

        /// <summary>
        /// 이 트리 항목이 가리키는 리뷰 결과입니다.
        /// </summary>
        public ReviewFinding Finding { get; }


        /// <summary>
        /// 트리에 표시할 리뷰 종류와 줄 번호입니다.
        /// </summary>
        public string Title => $"[{Finding.Label}] {Finding.Line}줄";


        private bool _isCurrent;

        /// <summary>
        /// 이 항목이 현재 선택된 리뷰인지 나타냅니다.
        /// </summary>
        public bool IsCurrent
        {
            get => _isCurrent;

            internal set => SetProperty(ref _isCurrent, value);
        }
    }
}
