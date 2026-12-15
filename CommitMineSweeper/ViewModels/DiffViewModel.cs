using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;

namespace CommitMineSweeper.ViewModels
{
    public sealed class DiffViewModel : ViewModelBase
    {
        #region Constructors

        public DiffViewModel(ViewModelBase parentViewModel, SvnDiffService svnDiffService) : base(parentViewModel)
        {
            _svnDiffService = svnDiffService ?? throw new ArgumentNullException(nameof(svnDiffService));
            _isSideBySideDiff = UserSettingsStore.IsSideBySideDiff;
        }

        #endregion


        #region Fields

        private readonly SvnDiffService _svnDiffService;
        private int _previewVersion;
        private IDictionary<string, IList<DiffLine>> _reviewedDiffs;
        private IReadOnlyDictionary<ReviewFinding, ReviewFindingViewModel> _reviewItems;
        private IList<DiffLine> _lines;

        #endregion


        #region Bindable Properties

        private DiffNavigationViewModel _navigation;

        /// <summary>변경 구간과 리뷰 항목으로 이동하는 상태를 관리합니다.</summary>
        public DiffNavigationViewModel Navigation => _navigation ??= new DiffNavigationViewModel();


        private string _filePath;

        /// <summary>현재 미리보기에 선택된 파일 경로입니다.</summary>
        public string FilePath
        {
            get => _filePath;

            private set => SetProperty(ref _filePath, value);
        }


        private IReadOnlyList<DiffLineViewModel> _diffLines;

        /// <summary>선택 파일의 diff 줄 목록입니다. 리뷰 항목은 대화 상태가 있는 ViewModel로 연결됩니다.</summary>
        public IReadOnlyList<DiffLineViewModel> DiffLines
        {
            get => _diffLines;

            private set => SetProperty(ref _diffLines, value);
        }


        private IReadOnlyList<DiffComparisonRowViewModel> _sideBySideDiffRows;

        /// <summary>현재 diff 줄을 이전·현재 열로 나눈 좌우 비교 행입니다.</summary>
        public IReadOnlyList<DiffComparisonRowViewModel> SideBySideDiffRows =>
            _sideBySideDiffRows ??= DiffComparisonRow.From(_lines)
                .Select(row => new DiffComparisonRowViewModel(CreateCell(row.Before), CreateCell(row.After), row.Metadata))
                .ToList();


        private bool _isSideBySideDiff;

        /// <summary>좌우 비교 모드 사용 여부이며, 변경값은 사용자 설정에 반영합니다.</summary>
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

        /// <summary>선택 없음, 로딩, 조회 실패 등 미리보기 상태 문구입니다.</summary>
        public string DiffStatus
        {
            get => _diffStatus;

            private set => SetProperty(ref _diffStatus, value);
        }

        #endregion


        #region Helpers

        /// <summary>
        /// 현재 파일과 클릭한 diff 줄의 번호로 열기 메뉴의 명령을 구성합니다.
        /// </summary>
        internal FileOpenViewModel CreateFileOpen(DiffLine line)
        {
            var lineNumber = line?.NewLine ?? line?.OldLine;
            return !string.IsNullOrEmpty(FilePath) && lineNumber.GetValueOrDefault() > 0
                ? new FileOpenViewModel(this, FilePath, lineNumber)
                : null;
        }

        /// <summary>현재 diff에서 지정한 리뷰 항목의 줄로 이동을 요청합니다.</summary>
        internal void NavigateToFinding(ReviewFinding finding)
        {
            Navigation.NavigateToFinding(finding);
        }

        /// <summary>
        /// 리뷰가 끝난 파일별 diff와 트리와 공유하는 리뷰 항목를 이후 미리보기에서 재사용하도록 보관합니다.
        /// </summary>
        internal void SetReviewedDiffs(IDictionary<string, IList<DiffLine>> reviewedDiffs,
            IEnumerable<ReviewFindingViewModel> items)
        {
            _reviewedDiffs = reviewedDiffs;
            _reviewItems = items.ToDictionary(item => item.Finding);
        }

        /// <summary>리뷰 캐시와 화면의 리뷰 표시를 지우되 diff 자체는 유지합니다.</summary>
        internal void ClearReview()
        {
            _reviewedDiffs = null;
            _reviewItems = null;
            if (_lines != null && _lines.Any(line => line.Findings.Count != 0))
                SetLines(_lines.Select(line => line.WithoutFindings()).ToList());
        }

        /// <summary>선택 파일 한 개의 diff를 불러옵니다. 리뷰 캐시를 우선 사용하고, 이전 선택의 결과는 화면에 반영하지 않습니다.</summary>
        internal async Task LoadAsync(string path, string workingCopyPath)
        {
            var version = ++_previewVersion;
            FilePath = path;
            SetLines(null);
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

                SetLines(lines);
                DiffStatus = lines.Count == 0 ? "표시할 변경사항이 없습니다." : string.Empty;
            }
            catch (Exception ex)
            {
                if (version == _previewVersion)
                    DiffStatus = "diff 조회 실패: " + ex.Message;
            }
        }


        /// <summary>좌우 비교 셀에 해당 방향의 리뷰 항목만 연결합니다.</summary>
        private DiffLineViewModel CreateCell(DiffComparisonCell cell)
        {
            return cell == null ? null : new DiffLineViewModel(cell, GetFindings(cell.SourceLine, cell.Side));
        }

        /// <summary>트리와 동일한 리뷰 항목을 찾아 대화 상태를 공유합니다.</summary>
        private IReadOnlyList<ReviewFindingViewModel> GetFindings(DiffLine line, DiffSideType? side = null)
        {
            if (_reviewItems == null || line.Findings.Count == 0)
                return Array.Empty<ReviewFindingViewModel>();

            return line.Findings.Where(finding => side == null || finding.Side == side)
                .Select(finding => _reviewItems[finding]).ToArray();
        }

        /// <summary>
        /// diff 줄 모델을 바꾸고 화면 줄, 좌우 비교 행, 이동 상태를 함께 갱신합니다.
        /// </summary>
        private void SetLines(IList<DiffLine> lines)
        {
            if (ReferenceEquals(_lines, lines))
                return;

            _lines = lines;
            _sideBySideDiffRows = null;
            DiffLines = lines?.Select(line => new DiffLineViewModel(line, GetFindings(line))).ToList();
            OnPropertyChanged(nameof(SideBySideDiffRows));
            Navigation.SetLines(lines);
        }


        #endregion
    }
}
