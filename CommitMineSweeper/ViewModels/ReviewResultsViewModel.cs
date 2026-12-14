using System;
using System.Collections.Generic;
using System.Linq;
using CommitMineSweeper.Event;
using CommitMineSweeper.Models;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public sealed class ReviewResultsViewModel : ViewModelBase
    {
        #region Fields

        private readonly List<ReviewResultItem> _items = new List<ReviewResultItem>();
        private int _selectedIndex = -1;

        #endregion

        #region Bindable Properties

        private IReadOnlyList<ReviewResultGroup> _groups = Array.Empty<ReviewResultGroup>();

        /// <summary>
        /// 리뷰 결과 트리에 표시할 파일별 그룹입니다.
        /// </summary>
        public IReadOnlyList<ReviewResultGroup> Groups
        {
            get => _groups;

            private set => SetProperty(ref _groups, value);
        }


        /// <summary>
        /// 이동할 수 있는 리뷰 항목이 있는지 나타냅니다.
        /// </summary>
        public bool HasItems => _items.Count > 0;


        /// <summary>
        /// 현재 리뷰 항목 번호와 전체 개수를 표시합니다.
        /// </summary>
        public string Position => $"{_selectedIndex + 1} / {_items.Count}";

        #endregion

        #region Commands

        private RelayCommand _previousCommand;

        /// <summary>
        /// 이전 리뷰 항목을 선택합니다.
        /// </summary>
        public RelayCommand PreviousCommand => _previousCommand ??= new RelayCommand(() => NavigateTo(_selectedIndex - 1), () => _selectedIndex > 0);


        private RelayCommand _nextCommand;

        /// <summary>
        /// 다음 리뷰 항목을 선택합니다.
        /// </summary>
        public RelayCommand NextCommand => _nextCommand ??= new RelayCommand(() => NavigateTo(_selectedIndex + 1), () => _selectedIndex + 1 < _items.Count);


        private RelayCommand<ReviewResultItem> _navigateToFindingCommand;

        /// <summary>
        /// 트리에서 선택한 리뷰 항목으로 이동합니다.
        /// </summary>
        public RelayCommand<ReviewResultItem> NavigateToFindingCommand => _navigateToFindingCommand ??= new RelayCommand<ReviewResultItem>(NavigateToFinding);

        #endregion


        #region Helpers

        /// <summary>
        /// diff에 연결된 리뷰 항목을 파일별로 묶어 트리를 구성합니다.
        /// </summary>
        internal void SetResults(IEnumerable<string> paths, IDictionary<string, IList<DiffLine>> diffs)
        {
            Clear();
            var groups = new List<ReviewResultGroup>();
            foreach (var path in paths)
            {
                if (!diffs.TryGetValue(path, out var lines))
                    continue;

                var items = lines.SelectMany(line => line.Findings).Select(finding => new ReviewResultItem(finding)).ToList();
                if (items.Count == 0)
                    continue;

                groups.Add(new ReviewResultGroup(path, items));
                _items.AddRange(items);
            }
            Groups = groups;
            OnPropertyChanged(nameof(HasItems));
            NotifyNavigationChanged();
        }

        /// <summary>
        /// 트리와 현재 리뷰 항목 선택을 초기화합니다.
        /// </summary>
        internal void Clear()
        {
            _items.Clear();
            _selectedIndex = -1;
            Groups = Array.Empty<ReviewResultGroup>();
            OnPropertyChanged(nameof(HasItems));
            NotifyNavigationChanged();
        }

        /// <summary>
        /// 트리 항목을 전체 항목 목록의 위치로 찾아 이동합니다.
        /// </summary>
        private void NavigateToFinding(ReviewResultItem item) => NavigateTo(_items.IndexOf(item));

        /// <summary>
        /// 지정한 항목을 선택하고 해당 줄로 이동을 요청합니다.
        /// </summary>
        private void NavigateTo(int index)
        {
            if (index < 0 || index >= _items.Count)
                return;

            if (_selectedIndex >= 0)
                _items[_selectedIndex].IsCurrent = false;

            _selectedIndex = index;
            var item = _items[index];
            item.IsCurrent = true;
            var group = Groups.First(groupItem => groupItem.Items.Contains(item));
            group.IsExpanded = true;
            NotifyNavigationChanged();
            OnFindingSelected(item.Finding);
        }

        /// <summary>
        /// 리뷰 항목 위치와 이동 버튼 상태를 갱신합니다.
        /// </summary>
        private void NotifyNavigationChanged()
        {
            OnPropertyChanged(nameof(Position));
            _previousCommand?.NotifyCanExecuteChanged();
            _nextCommand?.NotifyCanExecuteChanged();
        }

        #endregion

        #region Events

        internal event EventHandler<ReviewFindingEventArgs> FindingSelected;

        /// <summary>
        /// 리뷰 항목이 선택되었다는 이벤트를 발생시킵니다.
        /// </summary>
        private void OnFindingSelected(ReviewFinding finding)
        {
            FindingSelected?.Invoke(this, new ReviewFindingEventArgs(finding));
        }

        #endregion
    }

}
