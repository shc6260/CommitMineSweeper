using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.ViewModels
{
    public sealed class DiffViewModel : ViewModelBase
    {
        #region Bindable Properties

        private int _previewVersion;
        private IDictionary<string, IList<DiffLine>> _reviewedDiffs;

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
            }
        }

        private IReadOnlyList<DiffComparisonRow> _sideBySideDiffRows;
        public IReadOnlyList<DiffComparisonRow> SideBySideDiffRows => _sideBySideDiffRows ??= DiffComparisonRow.From(DiffLines);

        private bool _isSideBySideDiff;
        public bool IsSideBySideDiff
        {
            get => _isSideBySideDiff;
            set => SetProperty(ref _isSideBySideDiff, value);
        }

        private string _diffStatus = "커밋 대상 파일이 없습니다.";
        public string DiffStatus
        {
            get => _diffStatus;
            private set => SetProperty(ref _diffStatus, value);
        }

        #endregion

        #region Helpers

        internal void SetReviewedDiffs(IDictionary<string, IList<DiffLine>> reviewedDiffs)
        {
            _reviewedDiffs = reviewedDiffs;
        }

        internal async Task LoadAsync(string path, Func<string, Task<IList<DiffLine>>> loadLinesAsync)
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
                    lines = await loadLinesAsync(path);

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
