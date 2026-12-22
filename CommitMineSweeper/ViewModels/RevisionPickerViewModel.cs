using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommitMineSweeper.Helpers;
using CommitMineSweeper.Models;
using CommitMineSweeper.Services;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    /// <summary>
    /// 작업 복사본에 받은 커밋 중 리뷰할 연속 범위를 고르는 팝업입니다.
    /// </summary>
    public sealed class RevisionPickerViewModel : ViewModelBase
    {
        #region Constructors

        internal RevisionPickerViewModel(ViewModelBase parentViewModel, string workingCopyPath, IRevisionHistoryService historyService,
            (IReadOnlyList<Revision> Revisions, bool HasMore) firstPage)
            : base(parentViewModel)
        {
            WorkingCopyPath = workingCopyPath;
            _historyService = historyService ?? throw new ArgumentNullException(nameof(historyService));
            Revisions = new ReadOnlyObservableCollection<Revision>(_revisions);
            SetRevisions(firstPage);
        }

        #endregion


        #region Fields

        internal const int RevisionLimit = 100;

        private readonly IRevisionHistoryService _historyService;
        private readonly IVersionControlService _versionControl = new VersionControlService();

        #endregion


        #region Bindable Properties

        /// <summary>더 보기 한 번에 불러오는 커밋 수입니다.</summary>
        public int RevisionPageSize => RevisionLimit;


        /// <summary>커밋 목록을 조회하는 작업 복사본 경로입니다.</summary>
        public string WorkingCopyPath { get; }


        private readonly ObservableCollection<Revision> _revisions = new ObservableCollection<Revision>();

        /// <summary>작업 복사본에 받은 커밋 중 지금까지 불러온 목록입니다. 최신순이며, 더 보기로 뒤에 이어 붙입니다.</summary>
        public ReadOnlyObservableCollection<Revision> Revisions { get; }


        private bool _hasMore;

        /// <summary>아직 불러오지 않은 이전 커밋이 있는지 나타냅니다.</summary>
        public bool HasMore
        {
            get => _hasMore;

            private set
            {
                if (SetProperty(ref _hasMore, value))
                    _loadMoreCommand?.NotifyCanExecuteChanged();
            }
        }


        private IList _selectedRevisions;

        /// <summary>
        /// 목록에서 연속 범위로 선택된 커밋입니다. 목록 컨트롤과 양방향으로 바인딩되며, 값을 넣으면 화면 선택이 바뀝니다.
        /// </summary>
        public IList SelectedRevisions
        {
            get => _selectedRevisions;

            set
            {
                if (!SetProperty(ref _selectedRevisions, value))
                    return;

                // 범위의 처음과 끝은 목록 순서(최신순)로 정합니다.
                var revisions = value?.OfType<Revision>().OrderBy(_revisions.IndexOf).ToArray() ?? Array.Empty<Revision>();
                SelectedRange = revisions.Length == 0 ? null : new RevisionRange(revisions);
                OnPropertyChanged(nameof(SelectedRange));
                OnPropertyChanged(nameof(CanConfirm));
                OnPropertyChanged(nameof(SelectionText));
            }
        }


        /// <summary>리뷰할 연속 커밋 범위입니다. 선택이 없으면 null입니다.</summary>
        public RevisionRange SelectedRange { get; private set; }


        /// <summary>선택한 범위를 안내하는 문구입니다.</summary>
        public string SelectionText => SelectedRange == null
            ? "리뷰할 커밋을 선택하세요. Shift 또는 Ctrl로 여러 개를 고르면 사이의 커밋까지 연속 범위로 선택됩니다."
            : SelectedRange.IsSingle
                ? SelectedRange.Label + " 커밋을 리뷰합니다."
                : $"{SelectedRange.Label} 커밋 {SelectedRange.Revisions.Count}개의 누적 변경을 한 번에 리뷰합니다.";


        private bool _isBusy;

        /// <summary>목록 조회나 업데이트가 실행 중인지 나타냅니다.</summary>
        public bool IsBusy
        {
            get => _isBusy;

            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    OnPropertyChanged(nameof(CanConfirm));
                    OnPropertyChanged(nameof(IsIdle));
                    _updateCommand?.NotifyCanExecuteChanged();
                    _loadMoreCommand?.NotifyCanExecuteChanged();
                }
            }
        }


        /// <summary>목록 선택과 버튼을 사용할 수 있는지 나타냅니다.</summary>
        public bool IsIdle => !IsBusy;


        private string _statusText = string.Empty;

        /// <summary>목록 개수와 업데이트 결과를 표시합니다.</summary>
        public string StatusText
        {
            get => _statusText;

            private set => SetProperty(ref _statusText, value);
        }


        /// <summary>선택한 범위로 리뷰를 시작할 수 있는지 나타냅니다.</summary>
        public bool CanConfirm => !IsBusy && SelectedRange != null;


        /// <summary>사용자가 범위를 골라 팝업을 닫았는지 나타냅니다.</summary>
        internal bool IsConfirmed { get; set; }


        /// <summary>이 팝업에서 작업 복사본을 업데이트했는지 나타냅니다. 닫은 뒤 변경 목록을 다시 불러오는 데 씁니다.</summary>
        internal bool HasUpdated { get; private set; }


        #endregion


        #region Commands

        private AsyncRelayCommand _updateCommand;

        /// <summary>작업 복사본을 최신으로 업데이트하고 목록을 다시 불러옵니다.</summary>
        public AsyncRelayCommand UpdateCommand => _updateCommand ??= new AsyncRelayCommand(UpdateAsync, () => !IsBusy);


        private AsyncRelayCommand _loadMoreCommand;

        /// <summary>마지막으로 불러온 커밋보다 이전 커밋을 한 페이지 더 불러와 목록 뒤에 붙입니다.</summary>
        public AsyncRelayCommand LoadMoreCommand => _loadMoreCommand ??= new AsyncRelayCommand(LoadMoreAsync, () => !IsBusy && HasMore);

        #endregion


        #region Helpers

        /// <summary>
        /// 커밋하지 않은 수정사항이 있으면 충돌 가능성을 확인받은 뒤 업데이트하고 목록을 다시 불러옵니다.
        /// </summary>
        private async Task UpdateAsync()
        {
            IsBusy = true;
            try
            {
                var check = Task.Run(() => _versionControl.GetChangedFilePaths(WorkingCopyPath));
                await RunInProgressAsync("로컬 수정사항을 확인하는 중...", check);
                var changed = await check;
                // Git은 fast-forward만 받으므로 로컬 수정사항과 충돌이 생기지 않습니다.
                var isGit = VersionControlService.IsGit(WorkingCopyPath);
                if (!isGit && changed.Count > 0 && !this.ShowConfirm(
                        $"커밋하지 않은 수정사항 {changed.Count}개가 남아 있습니다." + Environment.NewLine +
                        "업데이트하면 충돌이 발생할 수 있습니다. 진행하시겠습니까?"))
                {
                    StatusText = "업데이트를 취소했습니다.";
                    return;
                }

                var update = Task.Run(() =>
                {
                    var output = _historyService.Update(WorkingCopyPath);
                    return (Output: output, Page: _historyService.GetRevisions(WorkingCopyPath, RevisionLimit));
                });
                await RunInProgressAsync("업데이트 중...", update);
                var result = await update;
                HasUpdated = true;

                var previous = SelectedRange?.Revisions.Select(revision => revision.Id).ToArray() ?? Array.Empty<string>();
                SetRevisions(result.Page);
                var restored = Revisions.Where(revision => previous.Contains(revision.Id)).ToList();
                if (restored.Count > 0)
                    SelectedRevisions = restored;
                StatusText = "업데이트 완료 · " + StatusText;
                if (!isGit && HasConflict(result.Output))
                    this.ShowOk("업데이트 중 충돌이 발생했습니다. TortoiseSVN에서 충돌을 해결하세요." + Environment.NewLine + result.Output.Trim());
            }
            catch (Exception ex)
            {
                StatusText = "업데이트하지 못했습니다.";
                this.ShowOk("업데이트에 실패했습니다." + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// 이전 커밋을 한 페이지 더 불러와 목록 뒤에 붙입니다. 화면의 선택은 그대로 유지됩니다.
        /// </summary>
        private async Task LoadMoreAsync()
        {
            if (_revisions.Count == 0)
                return;

            IsBusy = true;
            try
            {
                var oldest = _revisions[_revisions.Count - 1];
                var load = Task.Run(() => _historyService.GetRevisions(WorkingCopyPath, RevisionLimit, oldest));
                await RunInProgressAsync("이전 커밋을 불러오는 중...", load);
                var page = await load;
                foreach (var revision in page.Revisions)
                    _revisions.Add(revision);
                HasMore = page.HasMore;
                UpdateStatusText();
            }
            catch (Exception ex)
            {
                this.ShowOk("이전 커밋을 불러오지 못했습니다." + Environment.NewLine + ex.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>커밋 목록을 첫 페이지로 바꾸고 최신 커밋을 선택합니다.</summary>
        private void SetRevisions((IReadOnlyList<Revision> Revisions, bool HasMore) page)
        {
            SelectedRevisions = null;
            _revisions.Clear();
            foreach (var revision in page.Revisions ?? Array.Empty<Revision>())
                _revisions.Add(revision);
            HasMore = page.HasMore;
            UpdateStatusText();
            SelectedRevisions = _revisions.Take(1).ToList();
        }

        /// <summary>불러온 커밋 수와 이전 커밋이 더 있는지 표시합니다.</summary>
        private void UpdateStatusText()
        {
            StatusText = _revisions.Count == 0 ? "작업 복사본에 표시할 커밋이 없습니다." :
                $"커밋 {_revisions.Count}개 표시" + (HasMore ? " · 이전 커밋 더 있음" : " · 전체");
        }

        /// <summary>업데이트 출력에 충돌 표시가 있는지 확인합니다.</summary>
        private static bool HasConflict(string output)
        {
            if (string.IsNullOrEmpty(output))
                return false;

            return output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.StartsWith("C ", StringComparison.Ordinal) || line.StartsWith(" C ", StringComparison.Ordinal) ||
                             line.StartsWith("Summary of conflicts", StringComparison.OrdinalIgnoreCase) || line.Contains("충돌"));
        }

        #endregion
    }
}
