using System.Collections.Generic;
using System.Linq;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public sealed class DiffNavigationViewModel : ViewModelBase
    {
        #region Fields

        private readonly List<DiffLine> _changeStarts = new List<DiffLine>();
        private IList<DiffLine> _lines;
        private int _changeIndex = -1;

        #endregion

        #region Bindable Properties

        public string ChangePosition => $"{_changeIndex + 1} / {_changeStarts.Count}";

        private DiffScrollRequest _scrollRequest;

        public DiffScrollRequest ScrollRequest
        {
            get => _scrollRequest;
            private set => SetProperty(ref _scrollRequest, value);
        }

        #endregion

        #region Commands

        private RelayCommand _previousChangeCommand;
        public RelayCommand PreviousChangeCommand => _previousChangeCommand ??= new RelayCommand(() => NavigateToChange(_changeIndex - 1), () => _changeIndex > 0);

        private RelayCommand _nextChangeCommand;
        public RelayCommand NextChangeCommand => _nextChangeCommand ??= new RelayCommand(() => NavigateToChange(_changeIndex + 1), () => _changeIndex + 1 < _changeStarts.Count);

        #endregion

        #region Helpers

        internal void SetLines(IList<DiffLine> lines)
        {
            _lines = lines;
            _changeStarts.Clear();
            _changeIndex = -1;
            ScrollRequest = null;
            if (lines != null)
            {
                var inChange = false;
                foreach (var line in lines)
                {
                    var isChange = line.Sign == "+" || line.Sign == "-";
                    if (isChange && !inChange)
                        _changeStarts.Add(line);
                    inChange = isChange;
                }
            }

            NotifyChangeNavigation();
        }

        internal void NavigateToFinding(ReviewFinding finding)
        {
            var line = _lines?.FirstOrDefault(item => item.Findings.Contains(finding));
            if (line != null)
                ScrollRequest = new DiffScrollRequest(line, finding.Side);
        }

        private void NavigateToChange(int index)
        {
            if (index < 0 || index >= _changeStarts.Count)
                return;

            _changeIndex = index;
            var line = _changeStarts[index];
            ScrollRequest = new DiffScrollRequest(line, line.Sign == "-" ? DiffSideType.Old : DiffSideType.New);
            NotifyChangeNavigation();
        }

        private void NotifyChangeNavigation()
        {
            OnPropertyChanged(nameof(ChangePosition));
            _previousChangeCommand?.NotifyCanExecuteChanged();
            _nextChangeCommand?.NotifyCanExecuteChanged();
        }

        #endregion
    }

    public sealed class DiffScrollRequest
    {
        internal DiffScrollRequest(DiffLine line, DiffSideType side)
        {
            Line = line;
            Side = side;
        }

        public DiffLine Line { get; }
        public DiffSideType Side { get; }
    }
}
