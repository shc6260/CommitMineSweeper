using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommitMineSweeper.Models;
using CommitMineSweeper.Services;

namespace CommitMineSweeper.ViewModels
{
    public sealed class DiffViewModel : ViewModelBase
    {
        #region Constructors

        public DiffViewModel(SvnDiffService svnDiffService)
        {
            _svnDiffService = svnDiffService ?? throw new ArgumentNullException(nameof(svnDiffService));
            _isSideBySideDiff = UserSettingsStore.IsSideBySideDiff;
        }

        #endregion


        #region Fields

        private readonly SvnDiffService _svnDiffService;
        private int _previewVersion;
        private IDictionary<string, IList<DiffLine>> _reviewedDiffs;

        #endregion


        #region Bindable Properties

        private DiffNavigationViewModel _navigation;
        public DiffNavigationViewModel Navigation => _navigation ??= new DiffNavigationViewModel();

        private string _filePath;
        public string FilePath
        {
            get => _filePath;
            private set => SetProperty(ref _filePath, value);
        }

        private IList<DiffLine> _diffLines;
        public IList<DiffLine> DiffLines
        {
            get => _diffLines;
            private set
            {
                if (ReferenceEquals(_diffLines, value))
                    return;

                _sideBySideDiffRows = null;
                SetProperty(ref _diffLines, value);
                OnPropertyChanged(nameof(SideBySideDiffRows));
                Navigation.SetLines(value);
            }
        }

        private IReadOnlyList<DiffComparisonRow> _sideBySideDiffRows;
        public IReadOnlyList<DiffComparisonRow> SideBySideDiffRows => _sideBySideDiffRows ??= DiffComparisonRow.From(DiffLines);

        private bool _isSideBySideDiff;
        public bool IsSideBySideDiff
        {
            get => _isSideBySideDiff;
            set
            {
                if (SetProperty(ref _isSideBySideDiff, value))
                    UserSettingsStore.IsSideBySideDiff = value;
            }
        }

        private string _diffStatus = "커밋 대상 파일이 없습니다.";
        public string DiffStatus
        {
            get => _diffStatus;
            private set => SetProperty(ref _diffStatus, value);
        }

        #endregion

        #region Helpers

        internal void NavigateToFinding(ReviewFinding finding) => Navigation.NavigateToFinding(finding);

        internal void SetReviewedDiffs(IDictionary<string, IList<DiffLine>> reviewedDiffs)
        {
            _reviewedDiffs = reviewedDiffs;
        }

        internal void ClearReview()
        {
            _reviewedDiffs = null;
            if (DiffLines != null && DiffLines.Any(line => line.Findings.Count != 0))
                DiffLines = DiffLines.Select(line => line.WithoutFindings()).ToList();
        }

        internal async Task LoadAsync(string path, string workingCopyPath)
        {
            var version = ++_previewVersion;
            FilePath = path;
            DiffLines = null;
            if (string.IsNullOrEmpty(path))
            {
                DiffStatus = "선택된 파일이 없습니다.";
                return;
            }

            DiffStatus = "변경사항을 불러오는 중...";
            try
            {
                if (_reviewedDiffs == null || !_reviewedDiffs.TryGetValue(path, out var lines))
                    lines = await Task.Run(() => DiffSyntaxHighlighter.Parse(path, _svnDiffService.CreateDiff(path, workingCopyPath)));

                if (version != _previewVersion)
                    return;

                DiffLines = lines;
                DiffStatus = lines.Count == 0 ? "표시할 변경사항이 없습니다." : string.Empty;
            }
            catch (Exception ex)
            {
                if (version == _previewVersion)
                    DiffStatus = "diff 조회 실패: " + ex.Message;
            }
        }

        #endregion
    }
}
