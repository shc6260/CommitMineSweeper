using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommitMineSweeper.Event;
using CommitMineSweeper.Helpers;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;
using CommitMineSweeper.Views;
using CommunityToolkit.Mvvm.Input;
using Forms = System.Windows.Forms;

namespace CommitMineSweeper.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        #region Constructors

        public MainViewModel()
        {
            var settings = Settings;
            StatusMessage = "리뷰할 SVN 작업 복사본 또는 Git 폴더를 선택하세요.";
            RiskLevel = "-";
            ReviewSummary = "아직 AI 리뷰를 실행하지 않았습니다.";
            settings.PropertyChanged += OnSettingsChanged;
            if (UserSettingsStore.HasRecentWorkingCopyLoadError)
                StatusMessage = "저장된 최근 폴더 목록을 불러오지 못했습니다.";
        }

        #endregion


        #region Fields

        private readonly IVersionControlService _versionControl = new VersionControlService();
        private readonly LocalLogService _localLogService = new LocalLogService();
        private readonly IRevisionHistoryService _history = new RevisionHistoryService();
        // 커밋 리뷰 중일 때 화면 파일 경로별 저장소 변경 정보입니다. 작업 변경 리뷰 중이면 null입니다.
        private IReadOnlyDictionary<string, RevisionChange> _revisionChanges;
        private string _commitMessageDraft;
        private string _suggestedCommitMessage;
        private ReviewFollowUpService _followUps;
        private ExternalReview _pendingExternalReview;

        #endregion


        #region Bindable Properties

        private SettingsViewModel _settings;

        /// <summary>
        /// AI 제공자 선택과 연결 상태를 관리합니다.
        /// </summary>
        public SettingsViewModel Settings => _settings ??= new SettingsViewModel(this);


        private DiffViewModel _diff;

        /// <summary>
        /// 변경사항 비교 화면의 ViewModel.
        /// </summary>
        public DiffViewModel Diff => _diff ??= new DiffViewModel(this);


        private RevisionRange _reviewRange;

        /// <summary>
        /// 리뷰 중인 연속 커밋 범위입니다. 작업 복사본의 커밋 전 변경을 리뷰 중이면 null입니다.
        /// </summary>
        public RevisionRange ReviewRange
        {
            get => _reviewRange;

            private set
            {
                if (!SetProperty(ref _reviewRange, value))
                    return;

                OnPropertyChanged(nameof(IsRevisionReview));
                OnPropertyChanged(nameof(PageTitle));
                OnPropertyChanged(nameof(FileListTitle));
                OnPropertyChanged(nameof(RevisionSummary));
                _commitCommand?.NotifyCanExecuteChanged();
                _returnToWorkingCopyCommand?.NotifyCanExecuteChanged();
            }
        }


        /// <summary>이미 커밋된 리비전을 리뷰 중인지 나타냅니다.</summary>
        public bool IsRevisionReview => ReviewRange != null;


        /// <summary>화면 제목입니다.</summary>
        public string PageTitle => ReviewRange == null ? "커밋 전 리뷰" : ReviewRange.Label + " 커밋 리뷰";


        /// <summary>변경 파일 목록의 제목입니다.</summary>
        public string FileListTitle => ReviewRange == null ? "변경 파일 · 체크한 항목을 리뷰 및 커밋" : ReviewRange.Label + " 변경 파일 · 체크한 항목을 리뷰";


        /// <summary>리뷰 중인 커밋의 작성자, 날짜, 메시지 요약입니다.</summary>
        public string RevisionSummary => ReviewRange?.Summary ?? string.Empty;


        private ReviewResultsViewModel _reviewResults;

        /// <summary>
        /// 파일별 리뷰 항목과 항목 이동을 관리합니다.
        /// </summary>
        public ReviewResultsViewModel ReviewResults
        {
            get
            {
                if (_reviewResults == null)
                {
                    _reviewResults = new ReviewResultsViewModel();
                    _reviewResults.FindingSelected += OnReviewFindingSelected;
                }

                return _reviewResults;
            }
        }


        /// <summary>
        /// 이 ViewModel이 추가하거나 제거하는 변경 파일 목록입니다.
        /// </summary>
        private ObservableCollection<CommitFileItemViewModel> InnerFiles { get; } = new ObservableCollection<CommitFileItemViewModel>();


        private ReadOnlyObservableCollection<CommitFileItemViewModel> _files;

        /// <summary>
        /// 모든 파일이 체크되었으면 true, 하나도 없으면 false, 일부면 null입니다.
        /// </summary>
        public bool? AreAllFilesSelected
        {
            get
            {
                var selected = Files.Count(file => file.IsSelectedForCommit);
                return selected == 0 ? false : selected == Files.Count ? true : (bool?)null;
            }
        }


        private RelayCommand _toggleAllFilesCommand;

        /// <summary>
        /// 모두 체크되어 있으면 전부 해제하고, 그렇지 않으면 전부 체크합니다.
        /// </summary>
        public RelayCommand ToggleAllFilesCommand => _toggleAllFilesCommand ??= new RelayCommand(
            () =>
            {
                var select = AreAllFilesSelected != true;
                foreach (var file in Files)
                    file.IsSelectedForCommit = select;
            },
            () => CanChangeSelection && Files.Count > 0);


        /// <summary>
        /// 화면에 바인딩하는 읽기 전용 변경 파일 목록입니다.
        /// </summary>
        public ReadOnlyObservableCollection<CommitFileItemViewModel> Files => _files ??= new ReadOnlyObservableCollection<CommitFileItemViewModel>(InnerFiles);


        private CommitFileItemViewModel _selectedFile;

        /// <summary>
        /// 선택하면 오른쪽 비교 화면에 표시할 파일입니다.
        /// </summary>
        public CommitFileItemViewModel SelectedFile
        {
            get => _selectedFile;

            set
            {
                if (SetProperty(ref _selectedFile, value))
                {
                    var createDiff = CreateDiffSource();
                    _ = Diff.LoadAsync(value?.Path, path => createDiff(path, CancellationToken.None));
                }
            }
        }


        private bool _isLoadingWorkingCopy;

        /// <summary>
        /// 변경 파일 목록을 조회 중인지 나타냅니다.
        /// </summary>
        public bool IsLoadingWorkingCopy
        {
            get => _isLoadingWorkingCopy;

            private set
            {
                if (SetProperty(ref _isLoadingWorkingCopy, value))
                    NotifyOperationChanged();
            }
        }


        private bool _hasReviewResult;

        /// <summary>
        /// 현재 선택 범위에 대한 리뷰 결과가 있는지 나타냅니다.
        /// </summary>
        public bool HasReviewResult
        {
            get => _hasReviewResult;

            private set
            {
                if (SetProperty(ref _hasReviewResult, value))
                    _commitCommand?.NotifyCanExecuteChanged();
            }
        }


        /// <summary>최근 작업 복사본 목록입니다.</summary>
        public ReadOnlyObservableCollection<string> RecentWorkingCopyPaths => UserSettingsStore.RecentWorkingCopyPaths;


        private string _selectedWorkingCopyPath;

        /// <summary>
        /// 현재 선택한 작업 폴더 경로입니다.
        /// </summary>
        public string SelectedWorkingCopyPath
        {
            get => _selectedWorkingCopyPath;

            set
            {
                var previousPath = _selectedWorkingCopyPath;
                if (SetProperty(ref _selectedWorkingCopyPath, value))
                    _ = OpenWorkingCopyAsync(value, previousPath);
            }
        }


        private string _statusMessage;

        /// <summary>
        /// 목록 조회, 리뷰, 커밋의 진행 또는 결과를 표시합니다.
        /// </summary>
        public string StatusMessage
        {
            get => _statusMessage;

            private set => SetProperty(ref _statusMessage, value);
        }


        private string _reviewSummary;

        /// <summary>
        /// 현재 AI 리뷰 결과의 요약입니다.
        /// </summary>
        public string ReviewSummary
        {
            get => _reviewSummary;

            private set => SetProperty(ref _reviewSummary, value);
        }


        private string _riskLevel;

        /// <summary>
        /// 현재 리뷰의 위험도입니다.
        /// </summary>
        public string RiskLevel
        {
            get => _riskLevel;

            private set => SetProperty(ref _riskLevel, value);
        }


        private bool _isReviewing;

        /// <summary>
        /// AI 리뷰가 실행 중인지 나타냅니다.
        /// </summary>
        public bool IsReviewing
        {
            get => _isReviewing;

            private set
            {
                if (SetProperty(ref _isReviewing, value))
                    NotifyOperationChanged();
            }
        }


        private ReviewingViewModel _reviewing;

        /// <summary>
        /// 실행 중인 AI 리뷰의 진행 상황입니다. 리뷰 중이 아니면 null입니다.
        /// </summary>
        public ReviewingViewModel Reviewing
        {
            get => _reviewing;

            private set => SetProperty(ref _reviewing, value);
        }


        private bool _isCommitting;

        /// <summary>
        /// 커밋이 실행 중인지 나타냅니다.
        /// </summary>
        public bool IsCommitting
        {
            get => _isCommitting;

            private set
            {
                if (SetProperty(ref _isCommitting, value))
                    NotifyOperationChanged();
            }
        }


        /// <summary>
        /// 변경 목록 조회, 리뷰, 커밋 중 하나가 실행 중인지 확인합니다.
        /// </summary>
        private bool IsWorkingCopyBusy => IsCommitting || IsReviewing || IsLoadingWorkingCopy;


        /// <summary>
        /// 작업 복사본과 커밋 대상을 변경할 수 있는지 나타냅니다.
        /// </summary>
        public bool CanChangeSelection => !IsWorkingCopyBusy && !Settings.IsTestingConnection;


        private bool _hasUpdate;

        /// <summary>설치 가능한 새 버전이 있을 때 업데이트 버튼을 표시합니다.</summary>
        public bool HasUpdate
        {
            get => _hasUpdate;

            internal set => SetProperty(ref _hasUpdate, value);
        }


        /// <summary>업데이트로 창을 닫으면 중단되거나 사라질 작업이 있는지 확인합니다.</summary>
        internal bool HasPendingWork => IsWorkingCopyBusy || _commitMessageDraft != null ||
            ReviewResults.Groups.SelectMany(group => group.Items)
                .Any(item => item.IsAsking || !string.IsNullOrWhiteSpace(item.Question));


        private CommitDecisionType _commitDecision = CommitDecisionType.Blocked;

        /// <summary>
        /// AI 리뷰가 제안한 커밋 판단입니다.
        /// </summary>
        public CommitDecisionType CommitDecision
        {
            get => _commitDecision;

            private set
            {
                if (SetProperty(ref _commitDecision, value))
                    _commitCommand?.NotifyCanExecuteChanged();
            }
        }

        #endregion


        #region Commands

        internal event EventHandler UpdateRequested;

        private RelayCommand _updateCommand;

        /// <summary>앱에 업데이트 설치를 요청합니다.</summary>
        public RelayCommand UpdateCommand => _updateCommand ??= new RelayCommand(
            () => UpdateRequested?.Invoke(this, EventArgs.Empty), () => !IsWorkingCopyBusy);


        private RelayCommand _settingsCommand;

        /// <summary>
        /// AI 설정 창을 엽니다.
        /// </summary>
        public RelayCommand SettingsCommand => _settingsCommand ??= new RelayCommand(() => this.ShowSettings(Settings), () => CanChangeSelection);


        private RelayCommand _reviewCommand;

        /// <summary>
        /// 체크한 파일을 대상으로 AI 리뷰를 실행합니다.
        /// </summary>
        public RelayCommand ReviewCommand => _reviewCommand ??= new RelayCommand(ReviewAsync, () => CanChangeSelection && Files.Any(file => file.IsSelectedForCommit));


        private RelayCommand _browseWorkingCopyCommand;

        /// <summary>
        /// 작업 복사본을 선택하는 폴더 창을 엽니다.
        /// </summary>
        public RelayCommand BrowseWorkingCopyCommand => _browseWorkingCopyCommand ??= new RelayCommand(BrowseWorkingCopy, () => CanChangeSelection);


        private RelayCommand _commitCommand;

        /// <summary>
        /// 메시지를 확인한 뒤 체크한 파일을 커밋합니다.
        /// </summary>
        public RelayCommand CommitCommand => _commitCommand ??= new RelayCommand(CommitAsync, CanCommit);


        private RelayCommand _selectRevisionCommand;

        /// <summary>
        /// 작업 복사본에 받은 커밋 중 하나를 골라 리뷰 대상으로 엽니다.
        /// </summary>
        public RelayCommand SelectRevisionCommand => _selectRevisionCommand ??= new RelayCommand(SelectRevision,
            () => CanChangeSelection && !string.IsNullOrEmpty(SelectedWorkingCopyPath));


        private RelayCommand _returnToWorkingCopyCommand;

        /// <summary>
        /// 커밋 리뷰를 닫고 작업 복사본의 커밋 전 변경 목록으로 돌아갑니다.
        /// </summary>
        public RelayCommand ReturnToWorkingCopyCommand => _returnToWorkingCopyCommand ??= new RelayCommand(
            () => _ = OpenWorkingCopyAsync(SelectedWorkingCopyPath, SelectedWorkingCopyPath),
            () => CanChangeSelection && IsRevisionReview);

        #endregion


        #region Working Copy

        /// <summary>
        /// 폴더 선택 결과를 작업 복사본 선택에 반영합니다.
        /// </summary>
        private async void BrowseWorkingCopy()
        {
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = "리뷰할 SVN 작업 복사본 또는 Git 폴더를 선택하세요.";
                dialog.ShowNewFolderButton = false;
                if (Directory.Exists(SelectedWorkingCopyPath))
                    dialog.SelectedPath = SelectedWorkingCopyPath;

                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                    await OpenWorkingCopyAsync(dialog.SelectedPath, SelectedWorkingCopyPath);
            }
        }

        /// <summary>전송한 질문은 리뷰 교체 시 중단하고, 작성 중인 질문은 보호합니다.</summary>
        internal bool CanReplaceReview(string path)
        {
            return string.Equals(SelectedWorkingCopyPath, path, StringComparison.OrdinalIgnoreCase)
                && !IsCommitting && !IsLoadingWorkingCopy && _commitMessageDraft == null
                && !ReviewResults.Groups.SelectMany(group => group.Items)
                    .Any(item => !string.IsNullOrWhiteSpace(item.Question));
        }

        /// <summary>전체 리뷰를 중단하는 동안에는 마지막 외부 요청만 남깁니다.</summary>
        internal void ReplaceReview(ExternalReview request)
        {
            if (IsReviewing)
            {
                _pendingExternalReview = request;
                Reviewing?.CancelReview();
                return;
            }

            _ = OpenWorkingCopyAsync(request.WorkingCopyPath, SelectedWorkingCopyPath, request);
        }

        /// <summary>외부 리뷰가 있으면 최근 폴더 대신 전달받은 작업 폴더를 엽니다.</summary>
        internal Task LoadInitialWorkingCopyAsync(ExternalReview request)
        {
            var path = request?.WorkingCopyPath ?? RecentWorkingCopyPaths.FirstOrDefault();
            return path == null ? Task.CompletedTask : OpenWorkingCopyAsync(path, null, request);
        }

        /// <summary>
        /// 진행 팝업으로 작업 복사본을 열고, 실패하면 이전 경로를 복구합니다.
        /// </summary>
        internal async Task OpenWorkingCopyAsync(string path, string previousPath, ExternalReview request = null)
        {
            if (IsWorkingCopyBusy)
                return;

            IsLoadingWorkingCopy = true;
            StatusMessage = "변경 파일을 불러오는 중...";
            try
            {
                await RunInProgressAsync(StatusMessage, LoadWorkingCopyAsync(path, previousPath, request));
            }
            catch (Exception ex)
            {
                if (request == null)
                    SelectedWorkingCopyPath = previousPath;

                StatusMessage = request == null ? "작업 폴더를 불러오지 못했습니다." : "외부 리뷰를 불러오지 못했습니다.";
                this.ShowOk(StatusMessage + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsLoadingWorkingCopy = false;
            }
        }

        /// <summary>
        /// 변경 목록을 조회하고 UI 스레드에서 파일 행을 다시 구성합니다.
        /// </summary>
        private async Task LoadWorkingCopyAsync(string path, string previousPath, ExternalReview request)
        {
            path = UserSettingsStore.ResolveWorkingCopyPath(path);
            var paths = await Task.Run(() => _versionControl.GetChangedFilePaths(path));
            if (request != null && previousPath != null)
            {
                // 기존 창은 새 리뷰의 파일과 diff가 모두 준비된 뒤에만 교체합니다.
                await ApplyExternalReviewAsync(request, paths);
                return;
            }

            SetWorkingCopy(path, previousPath, paths);
            if (request != null)
            {
                await ApplyExternalReviewAsync(request);
                return;
            }

            SelectedFile = Files.FirstOrDefault();
            StatusMessage = Files.Count == 0 ? "이 작업 복사본에 리뷰할 변경 파일이 없습니다." :
                $"변경 파일 {Files.Count}개를 불러왔습니다.";
        }

        /// <summary>기존 리뷰와 파일 선택을 초기화하고 최신 변경 목록으로 바꿉니다.</summary>
        private void SetWorkingCopy(string path, string previousPath, IReadOnlyList<string> paths)
        {
            SelectedFile = null;
            ResetReview();
            _revisionChanges = null;
            ReviewRange = null;

            if (!string.Equals(previousPath, path, StringComparison.OrdinalIgnoreCase))
                _commitMessageDraft = null;

            UserSettingsStore.RememberWorkingCopy(path);
            SetProperty(ref _selectedWorkingCopyPath, path, nameof(SelectedWorkingCopyPath));
            ReplaceFiles(paths, false);
        }

        /// <summary>파일 목록을 새 경로로 바꿉니다. 체크 상태가 바뀌면 리뷰를 초기화하도록 연결합니다.</summary>
        private void ReplaceFiles(IEnumerable<string> paths, bool isSelected)
        {
            foreach (var file in Files)
                file.PropertyChanged -= OnReviewScopeChanged;

            InnerFiles.Clear();
            foreach (var filePath in paths)
            {
                var file = new CommitFileItemViewModel(this, filePath) { IsSelectedForCommit = isSelected };
                file.PropertyChanged += OnReviewScopeChanged;
                InnerFiles.Add(file);
            }

            NotifyFileSelectionChanged();
        }

        /// <summary>전체 선택 표시와 버튼 활성 상태를 갱신합니다.</summary>
        private void NotifyFileSelectionChanged()
        {
            OnPropertyChanged(nameof(AreAllFilesSelected));
            _toggleAllFilesCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 커밋 목록을 불러와 선택 팝업을 열고, 고른 연속 범위를 리뷰 대상으로 엽니다. 팝업에서 업데이트했으면 변경 목록도 다시 불러옵니다.
        /// </summary>
        private async void SelectRevision()
        {
            var path = SelectedWorkingCopyPath;
            if (string.IsNullOrEmpty(path) || !CanChangeSelection)
                return;

            (IReadOnlyList<Revision> Revisions, bool HasMore) firstPage;
            IsLoadingWorkingCopy = true;
            try
            {
                var load = Task.Run(() => _history.GetRevisions(path, RevisionPickerViewModel.RevisionLimit));
                await RunInProgressAsync("커밋 목록을 불러오는 중...", load);
                firstPage = await load;
            }
            catch (Exception ex)
            {
                this.ShowOk("커밋 목록을 불러오지 못했습니다." + Environment.NewLine + ex.Message);
                return;
            }
            finally
            {
                IsLoadingWorkingCopy = false;
            }

            var picker = this.ShowWindow<RevisionPickerWindow, RevisionPickerViewModel>(
                () => new RevisionPickerViewModel(this, path, _history, firstPage));

            if (picker.IsConfirmed && picker.SelectedRange != null)
                await OpenRevisionAsync(path, picker.SelectedRange);
            else if (picker.HasUpdated)
                await (IsRevisionReview ? Task.CompletedTask : OpenWorkingCopyAsync(path, path));
        }

        /// <summary>
        /// 커밋 범위에서 바뀐 파일 중 작업 복사본 폴더 아래의 파일을 목록에 올리고 모두 리뷰 대상으로 체크합니다.
        /// </summary>
        private async Task OpenRevisionAsync(string path, RevisionRange range)
        {
            if (IsWorkingCopyBusy)
                return;

            IsLoadingWorkingCopy = true;
            StatusMessage = range.Label + " 커밋의 변경 파일을 불러오는 중...";
            try
            {
                var load = Task.Run(() => _history.GetChangedFiles(path, range));
                await RunInProgressAsync(StatusMessage, load);
                var allChanges = await load;
                // 문서 파일은 코드 리뷰에 도움이 되지 않고 diff만 크게 만들어 목록에서 뺍니다.
                var changes = allChanges.Where(change => !ReviewFileFilter.IsDocument(change.LocalPath, path)).ToList();
                var documentCount = allChanges.Count - changes.Count;
                if (changes.Count == 0)
                {
                    StatusMessage = range.Label + " 커밋에는 이 폴더 아래의 리뷰할 코드 파일이 없습니다." +
                        (documentCount > 0 ? $" (문서 파일 {documentCount}개 제외)" : string.Empty);
                    this.ShowOk(StatusMessage);
                    return;
                }

                SelectedFile = null;
                ResetReview();
                _revisionChanges = changes.ToDictionary(change => change.LocalPath, StringComparer.OrdinalIgnoreCase);
                ReviewRange = range;
                ReplaceFiles(changes.Select(change => change.LocalPath), true);
                _reviewCommand?.NotifyCanExecuteChanged();
                SelectedFile = Files.FirstOrDefault();
                StatusMessage = $"{range.Label} 커밋의 변경 파일 {Files.Count}개를 불러왔습니다." +
                    (documentCount > 0 ? $" 문서 파일 {documentCount}개는 리뷰에서 제외했습니다." : string.Empty);
            }
            catch (Exception ex)
            {
                StatusMessage = range.Label + " 커밋을 불러오지 못했습니다.";
                this.ShowOk(StatusMessage + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsLoadingWorkingCopy = false;
            }
        }

        /// <summary>
        /// 지금 화면이 보여 주는 대상(작업 변경 또는 커밋)에 맞는 diff 조회 함수를 만듭니다.
        /// 조회 도중 대상이 바뀌어도 시작할 때의 대상을 기준으로 조회합니다.
        /// </summary>
        private Func<string, CancellationToken, string> CreateDiffSource()
        {
            var directory = SelectedWorkingCopyPath;
            var range = ReviewRange;
            var changes = _revisionChanges;
            if (range == null || changes == null)
                return (path, token) => _versionControl.CreateDiff(path, directory, token);

            return (path, token) => changes.TryGetValue(path, out var change)
                ? _history.CreateDiff(change, range, directory, token)
                : string.Empty;
        }

        #endregion


        #region AI Review

        /// <summary>
        /// 파일의 커밋 체크 상태가 바뀌면 기존 리뷰를 초기화합니다.
        /// </summary>
        private void OnReviewScopeChanged(object sender, PropertyChangedEventArgs e)
        {
            ResetReview();
            NotifyFileSelectionChanged();
            _commitCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 기존 리뷰 결과와 diff에 표시한 리뷰 항목을 지웁니다.
        /// </summary>
        private void ResetReview()
        {
            ReplaceFollowUps(null);
            CommitDecision = CommitDecisionType.Blocked;
            Diff.ClearReview();
            ReviewResults.Clear();
            _suggestedCommitMessage = null;
            if (HasReviewResult)
            {
                HasReviewResult = false;
                ReviewSummary = "리뷰 범위가 바뀌었습니다.";
                RiskLevel = "-";
                StatusMessage = "리뷰 대기";
            }
            _reviewCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 체크한 파일의 diff를 수집해 AI 리뷰를 실행하고 결과를 화면에 반영합니다.
        /// </summary>
        private async void ReviewAsync()
        {
            var paths = Files.Where(file => file.IsSelectedForCommit).Select(file => file.Path).ToArray();
            if (paths.Length == 0)
                return;

            var diffSource = CreateDiffSource();
            var scopeNote = ReviewRange == null ? null : AiReviewPrompt.CreateRevisionScopeNote(ReviewRange);
            IsReviewing = true;
            using var reviewing = new ReviewingViewModel(this);
            Reviewing = reviewing;
            try
            {
                StatusMessage = "AI 리뷰 중... 진행 중에도 파일과 diff를 확인할 수 있습니다.";
                ReviewResult completedReview = null;
                IDictionary<string, IList<DiffLine>> completedDiffs = null;
                ReviewFollowUpService completedFollowUps = null;
                // 이 리뷰와 재질문이 만든 AI 세션입니다. 리뷰 결과가 사라질 때 함께 지웁니다.
                var sessions = new AiSessionGroup();
                // diff가 커서 파일로 넘긴 경우의 폴더입니다. 재질문 서비스가 만들어지면 그쪽에서 지웁니다.
                ReviewDiffFileSet diffFiles = null;

                var reviewingResult = await reviewing.RunAsync(async (progress, cancellationToken) =>
                {
                    progress.Report(new ReviewProgressUpdate("변경 파일 diff 수집 중..."));
                    var diffs = await LoadDiffsAsync(paths, diffSource, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    var targets = diffs.Where(item => !string.IsNullOrWhiteSpace(item.Value)).ToList();
                    var input = new StringBuilder();
                    foreach (var diff in targets)
                        input.Append("TARGET: ").AppendLine(diff.Key).AppendLine(diff.Value);

                    if (input.Length > ReviewDiffFiles.InlineLimit)
                    {
                        progress.Report(new ReviewProgressUpdate($"diff가 커서({input.Length:N0}자) 파일 {targets.Count}개로 나눠 전달하는 중..."));
                        diffFiles = await Task.Run(() => ReviewDiffFiles.Write(targets), cancellationToken);
                    }

                    progress.Report(new ReviewProgressUpdate(diffFiles == null
                        ? "AI가 변경사항을 리뷰하는 중..."
                        : "AI가 diff 파일을 읽으며 리뷰하는 중... 파일이 많으면 오래 걸릴 수 있습니다."));

                    var reviewProgress = diffFiles == null ? progress : new DiffFileProgress(progress, diffFiles);
                    var result = await Settings.ReviewService.ReviewAsync(input.ToString(), SelectedWorkingCopyPath, sessions, reviewProgress, cancellationToken, scopeNote, diffFiles);
                    cancellationToken.ThrowIfCancellationRequested();

                    if (result.Failed)
                        throw new InvalidOperationException(result.Summary);

                    var linesByPath = await ParseDiffsAsync(diffs, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    completedFollowUps = new ReviewFollowUpService(Settings.ReviewService, SelectedWorkingCopyPath, result.SessionId, diffs, sessions, diffFiles?.Folder);
                    completedReview = result;
                    completedDiffs = linesByPath;
                });

                if (completedFollowUps == null)
                    ReviewDiffFiles.Delete(diffFiles?.Folder);

                if (reviewingResult.IsCancelled || _pendingExternalReview != null)
                {
                    var cleanup = sessions.DeleteAllAsync();
                    completedFollowUps?.Dispose();
                    StatusMessage = "리뷰를 중단했습니다.";
                    if (_pendingExternalReview != null)
                        await cleanup;
                    return;
                }

                if (reviewingResult.Error != null)
                {
                    completedFollowUps?.Dispose();
                    _ = sessions.DeleteAllAsync();
                    throw reviewingResult.Error;
                }

                await ApplyReviewResultAsync(paths, completedReview, completedDiffs, completedFollowUps);
                StatusMessage = "리뷰가 완료되었습니다.";
                Settings.MarkReviewSucceeded();
            }
            catch (Exception ex)
            {
                ResetReview();
                StatusMessage = "리뷰 중 오류가 발생했습니다.";
                ReviewSummary = ex.Message;
                _localLogService.WriteError(ex.ToString());
                if (ex is AiConnectionException || ex is TimeoutException)
                    Settings.MarkConnectionFailed(ex);
                else
                    this.ShowOk("리뷰 중 오류가 발생했습니다." + Environment.NewLine + ex.Message);
            }
            finally
            {
                Reviewing = null;
                IsReviewing = false;

                var pending = _pendingExternalReview;
                _pendingExternalReview = null;
                if (pending != null)
                    ReplaceReview(pending);
            }
        }

        /// <summary>변경 목록에 실제로 있는 파일만 선택하고 전달받은 결과를 연결합니다.</summary>
        private async Task ApplyExternalReviewAsync(ExternalReview request, IReadOnlyList<string> refreshedPaths = null)
        {
            var targets = new HashSet<string>(request.Files, StringComparer.OrdinalIgnoreCase);
            var paths = (refreshedPaths ?? Files.Select(file => file.Path)).Where(targets.Contains).ToArray();
            if (paths.Length != targets.Count)
            {
                var missing = targets.Except(paths, StringComparer.OrdinalIgnoreCase);
                throw new InvalidDataException("변경 목록에 없는 파일:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
            }

            // 외부 리뷰는 항상 작업 복사본의 커밋 전 변경을 대상으로 합니다.
            var directory = SelectedWorkingCopyPath;
            var diffs = await LoadDiffsAsync(paths, (path, token) => _versionControl.CreateDiff(path, directory, token), CancellationToken.None);
            var lines = await ParseDiffsAsync(diffs, CancellationToken.None);

            if (refreshedPaths != null)
                SetWorkingCopy(SelectedWorkingCopyPath, SelectedWorkingCopyPath, refreshedPaths);

            foreach (var file in Files.Where(file => targets.Contains(file.Path)))
                file.IsSelectedForCommit = true;

            // 추가 질문은 설정과 무관하게 리뷰한 AI로 원본 세션을 분기합니다. 원본 세션은 앱이 소유하지 않아 지우지 않습니다.
            var service = request.Provider.HasValue ? Settings.GetReviewService(request.Provider.Value) : Settings.ReviewService;
            var followUps = new ReviewFollowUpService(service, SelectedWorkingCopyPath, request.SessionId, diffs,
                new AiSessionGroup(request.SessionId));
            await ApplyReviewResultAsync(paths, request.Result, lines, followUps);
            StatusMessage = "외부 리뷰를 불러왔습니다.";
        }

        /// <summary>선택한 파일의 diff를 지정한 조회 함수로 수집합니다.</summary>
        private static Task<Dictionary<string, string>> LoadDiffsAsync(string[] paths,
            Func<string, CancellationToken, string> createDiff, CancellationToken cancellationToken)
        {
            return Task.Run(() => paths.ToDictionary(path => path,
                path => createDiff(path, cancellationToken),
                StringComparer.OrdinalIgnoreCase), cancellationToken);
        }

        /// <summary>파일별 diff를 구문 강조가 적용된 줄 목록으로 변환합니다.</summary>
        private static Task<Dictionary<string, IList<DiffLine>>> ParseDiffsAsync(
            IReadOnlyDictionary<string, string> diffs, CancellationToken cancellationToken)
        {
            return Task.Run(() => diffs.ToDictionary(item => item.Key,
                item => DiffSyntaxHighlighter.Parse(item.Key, item.Value), StringComparer.OrdinalIgnoreCase), cancellationToken);
        }

        /// <summary>내부 및 외부 리뷰 결과를 변경 줄, 트리, 커밋 메시지 초안에 반영합니다.</summary>
        private async Task ApplyReviewResultAsync(string[] paths, ReviewResult result,
            IDictionary<string, IList<DiffLine>> linesByPath, ReviewFollowUpService followUps)
        {
            var unmatched = new List<string>();
            foreach (var finding in result.Findings)
            {
                var line = FindChangedLine(linesByPath, finding);
                if (line != null)
                    line.Findings.Add(finding);
                else
                    unmatched.Add(finding.DisplayText);
            }

            ReplaceFollowUps(followUps);
            var items = paths.SelectMany(path => linesByPath[path])
                .SelectMany(line => line.Findings)
                .Select(finding => new ReviewFindingViewModel(finding, followUps))
                .ToList();
            Diff.SetReviewedDiffs(linesByPath, items);
            ReviewResults.SetResults(items);
            _suggestedCommitMessage = result.SuggestedCommitMessage;
            RiskLevel = result.RiskLevel;
            CommitDecision = result.CommitDecision.ToCommitDecisionType();
            ReviewSummary = result.Summary + (unmatched.Count == 0 ? string.Empty : Environment.NewLine + "변경 줄 연결 확인 필요" + Environment.NewLine + string.Join(Environment.NewLine, unmatched));
            HasReviewResult = true;
            if (SelectedFile == null)
                SelectedFile = Files.FirstOrDefault(file => file.IsSelectedForCommit);
            else
            {
                var createDiff = CreateDiffSource();
                await Diff.LoadAsync(SelectedFile.Path, path => createDiff(path, CancellationToken.None));
            }
        }

        /// <summary>
        /// 실행 중인 AI 리뷰와 항목별 재질문이 있으면 모두 중단합니다.
        /// </summary>
        internal void CancelAiRequests()
        {
            _pendingExternalReview = null;
            Reviewing?.CancelReview();
            _followUps?.CancelAll();
        }

        /// <summary>
        /// 현재 리뷰의 재질문 서비스를 바꾸고, 이전 리뷰에서 진행 중인 재질문은 중단합니다.
        /// </summary>
        private void ReplaceFollowUps(ReviewFollowUpService followUps)
        {
            if (ReferenceEquals(_followUps, followUps))
                return;

            _followUps?.Dispose();
            _followUps = followUps;
        }

        /// <summary>
        /// 리뷰 항목이 있는 파일을 선택하고 해당 diff 줄로 이동한 뒤 대화를 펼칩니다.
        /// </summary>
        private void OnReviewFindingSelected(object sender, ReviewFindingEventArgs args)
        {
            var finding = args.Finding;
            var file = Files.FirstOrDefault(item => string.Equals(item.Path, finding.Path, StringComparison.OrdinalIgnoreCase));
            if (file == null)
                return;

            // Tree findings come from reviewed diff lines, so selecting their file uses the cache.
            SelectedFile = file;
            Diff.NavigateToFinding(finding);
        }

        /// <summary>
        /// 리뷰 항목의 파일, 줄 번호, 비교 방향에 맞는 diff 줄을 찾습니다.
        /// </summary>
        private static DiffLine FindChangedLine(IDictionary<string, IList<DiffLine>> diffs, ReviewFinding finding)
        {
            if (!diffs.TryGetValue(finding.Path, out var lines))
                return null;

            return lines.FirstOrDefault(line => finding.Side == DiffSideType.New
                ? line.Sign == "+" && line.NewLine == finding.Line
                : line.Sign == "-" && line.OldLine == finding.Line);
        }

        #endregion


        #region Commit

        /// <summary>
        /// 커밋할 파일이 체크되어 있고 현재 작업 상태와 리뷰 판단이 커밋을 허용하는지 확인합니다.
        /// </summary>
        private bool CanCommit() => CanChangeSelection && !IsRevisionReview &&Files.Any(file => file.IsSelectedForCommit) && (!HasReviewResult || CommitDecision != CommitDecisionType.Blocked);

        /// <summary>
        /// 메시지를 입력받아 선택 파일을 커밋하고 목록을 갱신합니다.
        /// </summary>
        private async void CommitAsync()
        {
            if (!CanCommit())
                return;

            var selected = Files.Where(file => file.IsSelectedForCommit).ToArray();
            var prompt = $"선택한 항목 {selected.Length}개를 커밋하시겠습니까?";
            if (!HasReviewResult)
                prompt += Environment.NewLine + "아직 이 선택 범위의 AI 리뷰 결과가 없습니다.";
            else if (CommitDecision == CommitDecisionType.NeedsConfirmation)
                prompt += Environment.NewLine + "AI 리뷰에서 확인이 필요한 항목이 있습니다.";

            var message = this.ShowCommitMessage(prompt, _commitMessageDraft ?? _suggestedCommitMessage);
            if (message == null)
                return;

            var directory = SelectedWorkingCopyPath;
            // A suggestion accepted unchanged still belongs to the reviewed selection.
            if (_commitMessageDraft != null || !string.Equals(message, _suggestedCommitMessage, StringComparison.Ordinal))
                _commitMessageDraft = message;
            IsCommitting = true;
            StatusMessage = "커밋 중...";
            try
            {
                var paths = selected.Select(file => file.Path).ToArray();
                var commitTask = Task.Run(() => _versionControl.Commit(directory, paths, message));
                await RunInProgressAsync(StatusMessage, commitTask);
                var output = await commitTask;

                _commitMessageDraft = null;
                ResetReview();
                SelectedFile = null;
                foreach (var file in selected)
                {
                    file.PropertyChanged -= OnReviewScopeChanged;
                    InnerFiles.Remove(file);
                }

                NotifyFileSelectionChanged();

                SelectedFile = Files.FirstOrDefault();
                StatusMessage = string.IsNullOrWhiteSpace(output) ? "커밋 명령이 종료되었습니다." : output.Trim();
            }
            catch (Exception ex)
            {
                StatusMessage = "커밋 결과를 확인하지 못했습니다.";
                this.ShowOk(StatusMessage + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsCommitting = false;
            }
        }

        #endregion


        #region State Notifications

        /// <summary>
        /// AI 설정 변경에 맞춰 기존 리뷰나 명령 상태를 갱신합니다.
        /// </summary>
        private void OnSettingsChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SettingsViewModel.SelectedAiProvider))
                ResetReview();
            else if (e.PropertyName == nameof(SettingsViewModel.IsTestingConnection))
                NotifyOperationChanged();
        }

        /// <summary>
        /// 작업 상태에 따라 선택 가능 여부와 명령 활성 상태를 갱신합니다.
        /// </summary>
        private void NotifyOperationChanged()
        {
            Settings.IsBusy = IsWorkingCopyBusy;
            OnPropertyChanged(nameof(CanChangeSelection));
            _toggleAllFilesCommand?.NotifyCanExecuteChanged();
            _updateCommand?.NotifyCanExecuteChanged();
            _browseWorkingCopyCommand?.NotifyCanExecuteChanged();
            _reviewCommand?.NotifyCanExecuteChanged();
            _commitCommand?.NotifyCanExecuteChanged();
            _settingsCommand?.NotifyCanExecuteChanged();
            _selectRevisionCommand?.NotifyCanExecuteChanged();
            _returnToWorkingCopyCommand?.NotifyCanExecuteChanged();
        }

        #endregion
    }
}
