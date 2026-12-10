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
        public IReadOnlyList<ReviewResultGroup> Groups
        {
            get => _groups;
            private set => SetProperty(ref _groups, value);
        }

        public bool HasItems => _items.Count > 0;
        public string Position => $"{_selectedIndex + 1} / {_items.Count}";

        #endregion

        #region Commands

        private RelayCommand _previousCommand;

        public RelayCommand PreviousCommand => _previousCommand ??= new RelayCommand(() => NavigateTo(_selectedIndex - 1), () => _selectedIndex > 0);


        private RelayCommand _nextCommand;

        public RelayCommand NextCommand => _nextCommand ??= new RelayCommand(() => NavigateTo(_selectedIndex + 1), () => _selectedIndex + 1 < _items.Count);


        private RelayCommand<ReviewResultItem> _navigateToFindingCommand;

        public RelayCommand<ReviewResultItem> NavigateToFindingCommand => _navigateToFindingCommand ??= new RelayCommand<ReviewResultItem>(NavigateToFinding);

        #endregion


        #region Helpers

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

        internal void Clear()
        {
            _items.Clear();
            _selectedIndex = -1;
            Groups = Array.Empty<ReviewResultGroup>();
            OnPropertyChanged(nameof(HasItems));
            NotifyNavigationChanged();
        }

        private void NavigateToFinding(ReviewResultItem item) => NavigateTo(_items.IndexOf(item));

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

        private void NotifyNavigationChanged()
        {
            OnPropertyChanged(nameof(Position));
            _previousCommand?.NotifyCanExecuteChanged();
            _nextCommand?.NotifyCanExecuteChanged();
        }

        #endregion

        #region Events

        internal event EventHandler<ReviewFindingEventArgs> FindingSelected;

        private void OnFindingSelected(ReviewFinding finding)
        {
            FindingSelected?.Invoke(this, new ReviewFindingEventArgs(finding));
        }

        #endregion
    }

}
