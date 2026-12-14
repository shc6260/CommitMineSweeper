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

        /// <summary>현재 변경 구간 번호와 전체 구간 수를 표시합니다.</summary>
        public string ChangePosition => $"{_changeIndex + 1} / {_changeStarts.Count}";


        private DiffScrollRequest _scrollRequest;

        /// <summary>뷰가 이동할 diff 줄과 비교 방향입니다.</summary>
        public DiffScrollRequest ScrollRequest
        {
            get => _scrollRequest;

            private set => SetProperty(ref _scrollRequest, value);
        }

        #endregion

        #region Commands

        private RelayCommand _previousChangeCommand;

        /// <summary>이전 변경 구간의 시작 줄로 이동합니다.</summary>
        public RelayCommand PreviousChangeCommand => _previousChangeCommand ??= new RelayCommand(() => NavigateToChange(_changeIndex - 1), () => _changeIndex > 0);


        private RelayCommand _nextChangeCommand;

        /// <summary>다음 변경 구간의 시작 줄로 이동합니다.</summary>
        public RelayCommand NextChangeCommand => _nextChangeCommand ??= new RelayCommand(() => NavigateToChange(_changeIndex + 1), () => _changeIndex + 1 < _changeStarts.Count);

        #endregion

        #region Helpers

        /// <summary>새 diff에서 연속된 추가·삭제 줄의 시작점을 찾고 이동 상태를 초기화합니다.</summary>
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

        /// <summary>리뷰 항목이 연결된 줄을 찾아 해당 비교 방향으로 스크롤을 요청합니다.</summary>
        internal void NavigateToFinding(ReviewFinding finding)
        {
            var line = _lines?.FirstOrDefault(item => item.Findings.Contains(finding));
            if (line != null)
                ScrollRequest = new DiffScrollRequest(line, finding.Side);
        }

        /// <summary>지정한 변경 구간의 시작 줄로 스크롤을 요청합니다.</summary>
        private void NavigateToChange(int index)
        {
            if (index < 0 || index >= _changeStarts.Count)
                return;

            _changeIndex = index;
            var line = _changeStarts[index];
            ScrollRequest = new DiffScrollRequest(line, line.Sign == "-" ? DiffSideType.Old : DiffSideType.New);
            NotifyChangeNavigation();
        }

        /// <summary>현재 구간 표시와 이전·다음 버튼의 활성 상태를 갱신합니다.</summary>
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

        /// <summary>스크롤할 대상 줄입니다.</summary>
        public DiffLine Line { get; }


        /// <summary>좌우 비교에서 이동할 쪽입니다.</summary>
        public DiffSideType Side { get; }
    }
}
