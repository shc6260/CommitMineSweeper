using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using CommitMineSweeper.Event;
using CommitMineSweeper.Helpers;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;
using CommunityToolkit.Mvvm.Input;
using Forms = System.Windows.Forms;

namespace CommitMineSweeper.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        #region Constructors

        public MainViewModel()
        {
            var aiSettings = AiSettings;
            StatusMessage = "리뷰할 SVN 작업 복사본을 선택하세요.";
            RiskLevel = "-";
            ReviewSummary = "아직 AI 리뷰를 실행하지 않았습니다.";
            aiSettings.PropertyChanged += OnAiSettingsChanged;
            if (UserSettingsStore.HasRecentWorkingCopyLoadError)
                StatusMessage = "저장된 최근 폴더 목록을 불러오지 못했습니다.";
        }

        #endregion

        #region Fields

        private const string ProjectFileExtension = ".csproj";

        private readonly SvnDiffService _svnDiffService = new SvnDiffService();
        private readonly LocalLogService _localLogService = new LocalLogService();
        private readonly SvnCommitService _svnCommitService = new SvnCommitService();
        private string _commitMessageDraft;
        private string _suggestedCommitMessage;

        #endregion

        #region Bindable Properties

        private AiSettingsViewModel _aiSettings;
        public AiSettingsViewModel AiSettings => _aiSettings ??= new AiSettingsViewModel();

        private DiffViewModel _diff;
        /// <summary>
        /// 변경사항 비교 화면의 ViewModel.
        /// </summary>
        public DiffViewModel Diff => _diff ??= new DiffViewModel(_svnDiffService);

        private ReviewResultsViewModel _reviewResults;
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

        public ObservableCollection<CommitFileItem> Files { get; } = new ObservableCollection<CommitFileItem>();

        private bool _isLoadingWorkingCopy;
        public bool IsLoadingWorkingCopy
        {
            get => _isLoadingWorkingCopy;
            private set
            {
                if (SetProperty(ref _isLoadingWorkingCopy, value))
                    NotifyOperationChanged();
            }
        }

        private CommitFileItem _selectedFile;
        public CommitFileItem SelectedFile
        {
            get => _selectedFile;
            set
            {
                if (SetProperty(ref _selectedFile, value))
                    _ = Diff.LoadAsync(value?.Path, SelectedWorkingCopyPath);
            }
        }

        private bool _hasReviewResult;
        public bool HasReviewResult
        {
            get => _hasReviewResult;
            private set
            {
                if (SetProperty(ref _hasReviewResult, value))
                    _commitCommand?.NotifyCanExecuteChanged();
            }
        }


        private ReadOnlyObservableCollection<string> _recentWorkingCopyPaths;

        public ReadOnlyObservableCollection<string> RecentWorkingCopyPaths
        {
            get
            {
                if (_recentWorkingCopyPaths == null)
                {
                    _recentWorkingCopyPaths = UserSettingsStore.RecentWorkingCopyPaths;
                    SelectedWorkingCopyPath = _recentWorkingCopyPaths.FirstOrDefault();
                }

                return _recentWorkingCopyPaths;
            }
        }

        private string _selectedWorkingCopyPath;
        public string SelectedWorkingCopyPath
        {
            get => _selectedWorkingCopyPath;
            set
            {
                var previousPath = _selectedWorkingCopyPath;
                if (SetProperty(ref _selectedWorkingCopyPath, value))
                    _ = LoadWorkingCopyAsync(value, previousPath);
            }
        }

        private string _statusMessage;
        public string StatusMessage
        {
            get => _statusMessage;
            private set => SetProperty(ref _statusMessage, value);
        }

        private string _reviewSummary;
        public string ReviewSummary
        {
            get => _reviewSummary;
            private set => SetProperty(ref _reviewSummary, value);
        }

        private string _riskLevel;
        public string RiskLevel
        {
            get => _riskLevel;
            private set => SetProperty(ref _riskLevel, value);
        }

        private bool _isReviewing;
        public bool IsReviewing
        {
            get => _isReviewing;
            private set
            {
                if (SetProperty(ref _isReviewing, value))
                    NotifyOperationChanged();
            }
        }

        private bool _isCommitting;
        public bool IsCommitting
        {
            get => _isCommitting;
            private set
            {
                if (SetProperty(ref _isCommitting, value))
                    NotifyOperationChanged();
            }
        }

        private bool IsWorkingCopyBusy => IsCommitting || IsReviewing || IsLoadingWorkingCopy;
        public bool CanChangeSelection => !IsWorkingCopyBusy && !AiSettings.IsTestingConnection;

        private CommitDecisionType _commitDecision = CommitDecisionType.Blocked;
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

        private RelayCommand _aiSettingsCommand;
        public RelayCommand AiSettingsCommand => _aiSettingsCommand ??= new RelayCommand(() => this.ShowAiSettings(AiSettings), () => CanChangeSelection);

        private RelayCommand _reviewCommand;
        public RelayCommand ReviewCommand => _reviewCommand ??= new RelayCommand(ReviewAsync, () => CanChangeSelection && Files.Any(file => file.IsSelectedForCommit));

        private RelayCommand _browseWorkingCopyCommand;
        public RelayCommand BrowseWorkingCopyCommand => _browseWorkingCopyCommand ??= new RelayCommand(BrowseWorkingCopy, () => CanChangeSelection);

        private RelayCommand<CommitFileItem> _openFileCommand;
        public RelayCommand<CommitFileItem> OpenFileCommand => _openFileCommand ??= new RelayCommand<CommitFileItem>(OpenFile, CanOpenFile);

        private RelayCommand _commitCommand;
        public RelayCommand CommitCommand => _commitCommand ??= new RelayCommand(CommitAsync, CanCommit);

        #endregion

        #region Helpers

        private static bool CanOpenFile(CommitFileItem file) => File.Exists(file?.Path) && !IsProjectFile(file.Path);

        private static bool IsProjectFile(string path) =>
            path?.EndsWith(ProjectFileExtension, StringComparison.OrdinalIgnoreCase) == true;

        private void OpenFile(CommitFileItem file)
        {
            if (file == null || IsProjectFile(file.Path))
                return;

            if (!CanOpenFile(file))
            {
                this.ShowOk("작업 복사본에서 파일을 찾을 수 없습니다." + Environment.NewLine + file.Path);
                return;
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = file.Path,
                    UseShellExecute = true,
                    Verb = "open"
                });
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                this.ShowOk("기본 앱으로 파일을 열 수 없습니다." + Environment.NewLine + ex.Message);
            }
        }

        private async void BrowseWorkingCopy()
        {
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = "리뷰할 SVN 작업 복사본을 선택하세요.";
                dialog.ShowNewFolderButton = false;
                if (Directory.Exists(SelectedWorkingCopyPath))
                    dialog.SelectedPath = SelectedWorkingCopyPath;

                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                    await LoadWorkingCopyAsync(dialog.SelectedPath);
            }
        }

        internal Task LoadWorkingCopyAsync(string path)
            => LoadWorkingCopyAsync(path, SelectedWorkingCopyPath);

        private async Task LoadWorkingCopyAsync(string path, string previousPath)
        {
            if (IsWorkingCopyBusy)
                return;

            IsLoadingWorkingCopy = true;
            StatusMessage = "변경 파일을 불러오는 중...";
            try
            {
                path = UserSettingsStore.ResolveWorkingCopyPath(path);
                var files = await RunInProgressAsync(StatusMessage, () => _svnDiffService.GetChangedFiles(path));
                SelectedFile = null;
                ResetReview();

                foreach (var file in Files)
                    file.PropertyChanged -= OnReviewScopeChanged;

                Files.Clear();

                if (!string.Equals(previousPath, path, StringComparison.OrdinalIgnoreCase))
                    _commitMessageDraft = null;

                SetProperty(ref _selectedWorkingCopyPath, path, nameof(SelectedWorkingCopyPath));

                foreach (var file in files)
                {
                    file.PropertyChanged += OnReviewScopeChanged;
                    Files.Add(file);
                }

                SelectedFile = Files.FirstOrDefault();
                StatusMessage = Files.Count == 0 ? "이 작업 복사본에 리뷰할 변경 파일이 없습니다." :
                    $"변경 파일 {Files.Count}개를 불러왔습니다.";

                UserSettingsStore.RememberWorkingCopy(path);
            }
            catch (Exception ex)
            {
                SelectedWorkingCopyPath = previousPath;

                StatusMessage = "SVN 작업 복사본을 불러오지 못했습니다.";
                this.ShowOk(StatusMessage + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsLoadingWorkingCopy = false;
            }
        }

        private void OnReviewScopeChanged(object sender, PropertyChangedEventArgs e)
        {
            ResetReview();
            _commitCommand?.NotifyCanExecuteChanged();
        }

        private void ResetReview()
        {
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

        private async void ReviewAsync()
        {
            var paths = Files.Where(file => file.IsSelectedForCommit).Select(file => file.Path).ToArray();
            if (paths.Length == 0)
                return;

            IsReviewing = true;
            try
            {
                StatusMessage = "리뷰 시작";
                ReviewResult completedReview = null;
                IDictionary<string, IList<DiffLine>> completedDiffs = null;
                List<string> unmatched = null;

                var reviewingResult = await this.ShowReviewingAsync(async (progress, cancellationToken) =>
                {
                    progress.Report(new ReviewProgressUpdate("변경 파일 diff 수집 중..."));
                    var diffs = await Task.Run(() => paths.ToDictionary(path => path,
                        path => _svnDiffService.CreateDiff(path, SelectedWorkingCopyPath, cancellationToken),
                        StringComparer.OrdinalIgnoreCase), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    var input = new StringBuilder();
                    foreach (var diff in diffs.Where(item => !string.IsNullOrWhiteSpace(item.Value)))
                        input.Append("TARGET: ").AppendLine(diff.Key).AppendLine(diff.Value);

                    progress.Report(new ReviewProgressUpdate("AI가 변경사항을 리뷰하는 중..."));

                    var result = await AiSettings.ReviewService.ReviewAsync(input.ToString(), SelectedWorkingCopyPath, progress, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    if (result.Failed)
                        throw new InvalidOperationException(result.Summary);

                    var linesByPath = await Task.Run(() => diffs.ToDictionary(item => item.Key,
                        item => DiffSyntaxHighlighter.Parse(item.Key, item.Value), StringComparer.OrdinalIgnoreCase), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    unmatched = new List<string>();

                    foreach (var finding in result.Findings)
                    {
                        var line = FindChangedLine(linesByPath, finding);
                        if (line != null)
                            line.Findings.Add(finding);
                        else
                            unmatched.Add(finding.DisplayText);
                    }

                    completedReview = result;
                    completedDiffs = linesByPath;
                });

                if (reviewingResult.IsCancelled)
                {
                    StatusMessage = "리뷰를 중단했습니다.";
                    return;
                }

                if (reviewingResult.Error != null)
                {
                    throw reviewingResult.Error;
                }

                Diff.SetReviewedDiffs(completedDiffs);
                ReviewResults.SetResults(paths, completedDiffs);
                _suggestedCommitMessage = completedReview.SuggestedCommitMessage;
                RiskLevel = completedReview.RiskLevel;
                CommitDecision = completedReview.CommitDecision.ToCommitDecisionType();
                ReviewSummary = completedReview.Summary + (unmatched.Count == 0 ? string.Empty : Environment.NewLine + "변경 줄 연결 확인 필요" + Environment.NewLine + string.Join(Environment.NewLine, unmatched));
                HasReviewResult = true;
                await Diff.LoadAsync(SelectedFile?.Path, SelectedWorkingCopyPath);

                StatusMessage = "리뷰가 완료되었습니다.";
                AiSettings.MarkReviewSucceeded();
            }
            catch (Exception ex)
            {
                ResetReview();
                StatusMessage = "리뷰 중 오류가 발생했습니다.";
                ReviewSummary = ex.Message;
                _localLogService.WriteError(ex.ToString());
                if (ex is AiConnectionException || ex is TimeoutException)
                    AiSettings.MarkConnectionFailed(ex);
                else
                    this.ShowOk("리뷰 중 오류가 발생했습니다." + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsReviewing = false;
            }
        }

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

        private static DiffLine FindChangedLine(IDictionary<string, IList<DiffLine>> diffs, ReviewFinding finding)
        {
            if (!diffs.TryGetValue(finding.Path, out var lines))
                return null;

            return lines.FirstOrDefault(line => finding.Side == DiffSideType.New
                ? line.Sign == "+" && line.NewLine == finding.Line
                : line.Sign == "-" && line.OldLine == finding.Line);
        }

        private bool CanCommit() => CanChangeSelection && Files.Any(file => file.IsSelectedForCommit) && (!HasReviewResult || CommitDecision != CommitDecisionType.Blocked);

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
            StatusMessage = "SVN 커밋 중...";
            try
            {
                var paths = selected.Select(file => file.Path).ToArray();
                var output = await RunInProgressAsync(StatusMessage, () => _svnCommitService.Commit(directory, paths, message));

                _commitMessageDraft = null;
                ResetReview();
                SelectedFile = null;
                foreach (var file in selected)
                {
                    file.PropertyChanged -= OnReviewScopeChanged;
                    Files.Remove(file);
                }

                SelectedFile = Files.FirstOrDefault();
                StatusMessage = string.IsNullOrWhiteSpace(output) ? "SVN 커밋 명령이 종료되었습니다." : output.Trim();
            }
            catch (Exception ex)
            {
                StatusMessage = "SVN 커밋 결과를 확인하지 못했습니다.";
                this.ShowOk(StatusMessage + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsCommitting = false;
            }
        }

        private void OnAiSettingsChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AiSettingsViewModel.SelectedAiProvider))
                ResetReview();
            else if (e.PropertyName == nameof(AiSettingsViewModel.IsTestingConnection))
                NotifyOperationChanged();
        }

        private void NotifyOperationChanged()
        {
            AiSettings.IsBusy = IsWorkingCopyBusy;
            OnPropertyChanged(nameof(CanChangeSelection));
            _browseWorkingCopyCommand?.NotifyCanExecuteChanged();
            _reviewCommand?.NotifyCanExecuteChanged();
            _commitCommand?.NotifyCanExecuteChanged();
            _aiSettingsCommand?.NotifyCanExecuteChanged();
        }

        #endregion
    }
}
