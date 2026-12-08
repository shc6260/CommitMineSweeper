using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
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
            StatusMessage = "리뷰할 SVN 작업 복사본을 선택하세요.";
            RiskLevel = "-";
            ReviewSummary = "아직 AI 리뷰를 실행하지 않았습니다.";
            AiSettings.PropertyChanged += OnAiSettingsChanged;
        }

        #endregion

        #region Fields

        private readonly SvnDiffService _svnDiffService = new SvnDiffService();
        private readonly LocalLogService _localLogService = new LocalLogService();
        private readonly SvnCommitService _svnCommitService = new SvnCommitService();
        private int _previewVersion;
        private IDictionary<string, IList<DiffLine>> _reviewedDiffs;

        public ObservableCollection<CommitFileItem> Files { get; } = new ObservableCollection<CommitFileItem>();

        private bool _isLoadingWorkingCopy;
        private bool IsLoadingWorkingCopy
        {
            get => _isLoadingWorkingCopy;
            set
            {
                _isLoadingWorkingCopy = value;
                NotifyOperationChanged();
            }
        }

        #endregion

        #region BindablePropertis

        public AiSettingsViewModel AiSettings { get; } = new AiSettingsViewModel();

        private CommitFileItem _selectedFile;
        public CommitFileItem SelectedFile
        {
            get => _selectedFile;
            set
            {
                if (SetProperty(ref _selectedFile, value))
                    LoadSelectedDiff();
            }
        }

        private IList<DiffLine> _diffLines;
        public IList<DiffLine> DiffLines
        {
            get => _diffLines;
            private set => SetProperty(ref _diffLines, value);
        }

        private string _diffStatus = "커밋 대상 파일이 없습니다.";
        public string DiffStatus
        {
            get => _diffStatus;
            private set => SetProperty(ref _diffStatus, value);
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

        private string _workingCopyPath;

        public string WorkingCopyPath
        {
            get => _workingCopyPath;
            private set => SetProperty(ref _workingCopyPath, value);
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

        private string _commitMessageDraft;
        private string _suggestedCommitMessage;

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

        public bool CanChangeSelection => !IsCommitting && !IsReviewing && !IsLoadingWorkingCopy && !AiSettings.IsTestingConnection;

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

        private RelayCommand _commitCommand;

        public RelayCommand CommitCommand => _commitCommand ??= new RelayCommand(CommitAsync, CanCommit);

        #endregion

        #region Helpers

        private void OnAiSettingsChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AiSettingsViewModel.SelectedAiProvider))
                ResetReview();
            else if (e.PropertyName == nameof(AiSettingsViewModel.IsTestingConnection))
                NotifyOperationChanged();
        }

        private async void BrowseWorkingCopy()
        {
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = "리뷰할 SVN 작업 복사본을 선택하세요.";
                dialog.ShowNewFolderButton = false;
                if (Directory.Exists(WorkingCopyPath))
                    dialog.SelectedPath = WorkingCopyPath;

                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                    await LoadWorkingCopyAsync(dialog.SelectedPath);
            }
        }

        private async Task LoadWorkingCopyAsync(string path)
        {
            if (!CanChangeSelection)
                return;

            IsLoadingWorkingCopy = true;
            StatusMessage = "변경 파일을 불러오는 중...";
            try
            {
                var files = await Task.Run(() => _svnDiffService.GetChangedFiles(path));
                SelectedFile = null;
                ResetReview();
                foreach (var file in Files)
                    file.PropertyChanged -= OnReviewScopeChanged;
                Files.Clear();
                if (!string.Equals(WorkingCopyPath, path, StringComparison.OrdinalIgnoreCase))
                    _commitMessageDraft = null;
                WorkingCopyPath = path;
                foreach (var file in files)
                {
                    file.PropertyChanged += OnReviewScopeChanged;
                    Files.Add(file);
                }

                SelectedFile = Files.FirstOrDefault();
                StatusMessage = Files.Count == 0 ? "이 작업 복사본에 리뷰할 변경 파일이 없습니다." :
                    $"변경 파일 {Files.Count}개를 불러왔습니다.";
            }
            catch (Exception ex)
            {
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
            _reviewedDiffs = null;
            _suggestedCommitMessage = null;
            if (HasReviewResult)
            {
                HasReviewResult = false;
                ReviewSummary = "리뷰 범위가 바뀌었습니다.";
                RiskLevel = "-";
                StatusMessage = "리뷰 대기";
                LoadSelectedDiff();
            }
            _reviewCommand?.NotifyCanExecuteChanged();
        }

        private async void LoadSelectedDiff()
        {
            var version = ++_previewVersion;
            var path = SelectedFile?.Path;
            DiffLines = null;
            if (string.IsNullOrEmpty(path))
            {
                DiffStatus = "선택된 파일이 없습니다.";
                return;
            }

            DiffStatus = "변경사항을 불러오는 중...";
            try
            {
                IList<DiffLine> lines;
                if (_reviewedDiffs == null || !_reviewedDiffs.TryGetValue(path, out lines))
                    lines = await Task.Run(() => DiffLine.Parse(_svnDiffService.CreateDiff(path, WorkingCopyPath)));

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
                        path => _svnDiffService.CreateDiff(path, WorkingCopyPath, cancellationToken),
                        StringComparer.OrdinalIgnoreCase), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    var input = new StringBuilder();
                    foreach (var diff in diffs.Where(item => !string.IsNullOrWhiteSpace(item.Value)))
                        input.Append("TARGET: ").AppendLine(diff.Key).AppendLine(diff.Value);

                    progress.Report(new ReviewProgressUpdate("AI가 변경사항을 리뷰하는 중..."));

                    var result = await AiSettings.ReviewService.ReviewAsync(input.ToString(), WorkingCopyPath, progress, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    if (result.Failed)
                        throw new InvalidOperationException(result.Summary);

                    var linesByPath = diffs.ToDictionary(item => item.Key, item => DiffLine.Parse(item.Value), StringComparer.OrdinalIgnoreCase);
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

                _reviewedDiffs = completedDiffs;
                _suggestedCommitMessage = completedReview.SuggestedCommitMessage;
                RiskLevel = completedReview.RiskLevel;
                CommitDecision = completedReview.CommitDecision.ToCommitDecisionType();
                ReviewSummary = completedReview.Summary + (unmatched.Count == 0 ? string.Empty : Environment.NewLine + "변경 줄 연결 확인 필요" + Environment.NewLine + string.Join(Environment.NewLine, unmatched));
                HasReviewResult = true;
                LoadSelectedDiff();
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

        private static DiffLine FindChangedLine(IDictionary<string, IList<DiffLine>> diffs, ReviewFinding finding)
        {
            if (!diffs.TryGetValue(finding.Path, out var lines))
                return null;

            return lines.FirstOrDefault(line => finding.Side == DiffSideType.New
                ? line.Sign == "+" && line.NewLine == finding.Line
                : line.Sign == "-" && line.OldLine == finding.Line);
        }

        private void NotifyOperationChanged()
        {
            AiSettings.IsBusy = IsCommitting || IsReviewing || IsLoadingWorkingCopy;
            OnPropertyChanged(nameof(CanChangeSelection));
            _browseWorkingCopyCommand?.NotifyCanExecuteChanged();
            _reviewCommand?.NotifyCanExecuteChanged();
            _commitCommand?.NotifyCanExecuteChanged();
            _aiSettingsCommand?.NotifyCanExecuteChanged();
        }

        private bool CanCommit() =>
            CanChangeSelection &&
            Files.Any(file => file.IsSelectedForCommit) &&
            (!HasReviewResult || CommitDecision != CommitDecisionType.Blocked);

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

            var directory = WorkingCopyPath;
            // A suggestion accepted unchanged still belongs to the reviewed selection.
            if (_commitMessageDraft != null || !string.Equals(message, _suggestedCommitMessage, StringComparison.Ordinal))
                _commitMessageDraft = message;
            IsCommitting = true;
            StatusMessage = "SVN 커밋 중...";
            try
            {
                var paths = selected.Select(file => file.Path).ToArray();
                var output = await Task.Run(() => _svnCommitService.Commit(directory, paths, message));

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

        #endregion
    }
}
