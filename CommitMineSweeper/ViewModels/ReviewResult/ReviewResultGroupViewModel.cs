using System.Collections.Generic;

namespace CommitMineSweeper.ViewModels
{
    public sealed class ReviewResultGroupViewModel : ViewModelBase
    {
        internal ReviewResultGroupViewModel(string path, IReadOnlyList<ReviewFindingViewModel> items)
        {
            Path = path;
            Title = $"{System.IO.Path.GetFileName(path)} · {items.Count}건";
            Items = items;
        }

        /// <summary>
        /// 이 그룹에 해당하는 파일 경로입니다.
        /// </summary>
        public string Path { get; }


        /// <summary>
        /// 트리에 표시할 파일 이름입니다.
        /// </summary>
        public string Title { get; }


        /// <summary>
        /// 이 파일에 연결된 리뷰 항목입니다.
        /// </summary>
        public IReadOnlyList<ReviewFindingViewModel> Items { get; }


        private bool _isExpanded = true;

        /// <summary>
        /// 트리에서 파일 그룹이 펼쳐져 있는지 나타냅니다.
        /// </summary>
        public bool IsExpanded
        {
            get => _isExpanded;

            set => SetProperty(ref _isExpanded, value);
        }
    }
}
