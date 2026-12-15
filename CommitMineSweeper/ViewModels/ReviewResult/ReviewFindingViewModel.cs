using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    /// <summary>
    /// 트리와 diff가 공유하는 리뷰 항목입니다. 리뷰를 초기화할 때까지 대화와 입력 상태를 유지합니다.
    /// </summary>
    public sealed class ReviewFindingViewModel : ViewModelBase
    {
        private readonly ReviewFollowUpService _followUps;

        private readonly ObservableCollection<ReviewFollowUpMessage> _messages = new ObservableCollection<ReviewFollowUpMessage>();
        private CancellationTokenSource _pendingQuestion;
        private string _sessionId;

        internal ReviewFindingViewModel(ReviewFinding finding, ReviewFollowUpService followUps)
        {
            Finding = finding ?? throw new ArgumentNullException(nameof(finding));
            _followUps = followUps ?? throw new ArgumentNullException(nameof(followUps));
            Messages = new ReadOnlyObservableCollection<ReviewFollowUpMessage>(_messages);
        }

        #region Properties

        /// <summary>
        /// AI가 반환한 리뷰 항목입니다.
        /// </summary>
        public ReviewFinding Finding { get; }


        /// <summary>트리에서 보여 줄 항목 종류와 줄 번호입니다.</summary>
        public string Title => $"[{Finding.Label}] {Finding.Line}줄";


        private bool _isCurrent;

        /// <summary>트리의 현재 선택 항목인지 나타냅니다.</summary>
        public bool IsCurrent
        {
            get => _isCurrent;

            internal set => SetProperty(ref _isCurrent, value);
        }


        /// <summary>
        /// 리뷰 항목이 추가 줄과 삭제 줄 중 어느 쪽인지 나타냅니다.
        /// </summary>
        public DiffSideType Side => Finding.Side;


        /// <summary>
        /// 문제 지적인지 확인 질문인지 나타냅니다.
        /// </summary>
        public ReviewFindingKindType Kind => Finding.Kind;


        /// <summary>
        /// 항목 유형의 한글 이름입니다.
        /// </summary>
        public string Label => Finding.Label;


        /// <summary>
        /// 지적 또는 질문 본문입니다.
        /// </summary>
        public string Message => Finding.Message;


        /// <summary>
        /// 판단 근거가 된 관련 코드 위치입니다.
        /// </summary>
        public string RelatedLocation => Finding.RelatedLocation;


        /// <summary>
        /// 이 항목에서 주고받은 질문과 답변입니다.
        /// </summary>
        public ReadOnlyObservableCollection<ReviewFollowUpMessage> Messages { get; }


        /// <summary>
        /// 카드 머리줄에 표시할 대화 상태입니다.
        /// </summary>
        public string ConversationStatus
        {
            get
            {
                var count = Messages.Count(message => message.IsUser);
                return count == 0 ? "질문하기" : $"질문 {count}";
            }
        }


        private bool _isExpanded;

        /// <summary>
        /// 대화와 질문 입력창을 펼쳤는지 나타냅니다.
        /// </summary>
        public bool IsExpanded
        {
            get => _isExpanded;

            set => SetProperty(ref _isExpanded, value);
        }


        private string _question = string.Empty;

        /// <summary>
        /// 입력 중인 질문입니다.
        /// </summary>
        public string Question
        {
            get => _question;

            set
            {
                if (SetProperty(ref _question, value ?? string.Empty))
                    _askCommand?.NotifyCanExecuteChanged();
            }
        }


        /// <summary>이 항목에서 답변을 기다리는 중인지 나타냅니다.</summary>
        public bool IsAsking => _pendingQuestion != null;


        private string _askingStatus;

        /// <summary>질문을 처리하는 동안 표시할 진행 문구입니다.</summary>
        public string AskingStatus
        {
            get => _askingStatus;

            private set => SetProperty(ref _askingStatus, value);
        }

        #endregion


        #region Commands

        private RelayCommand _toggleCommand;

        /// <summary>
        /// 대화와 질문 입력창을 펼치거나 접습니다.
        /// </summary>
        public RelayCommand ToggleCommand => _toggleCommand ??= new RelayCommand(() => IsExpanded = !IsExpanded);


        private RelayCommand _askCommand;

        /// <summary>
        /// 입력한 질문을 AI에 보냅니다.
        /// </summary>
        public RelayCommand AskCommand => _askCommand ??= new RelayCommand(Ask, CanAsk);


        private RelayCommand _cancelCommand;

        /// <summary>
        /// 답변을 기다리는 질문을 중단합니다.
        /// </summary>
        public RelayCommand CancelCommand => _cancelCommand ??= new RelayCommand(() => _pendingQuestion?.Cancel(), () => IsAsking);

        #endregion


        #region Helpers

        /// <summary>이 항목에서 한 번에 하나의 질문만 전송할 수 있습니다.</summary>
        private bool CanAsk() => !IsAsking && !string.IsNullOrWhiteSpace(Question);

        /// <summary>항목별 대화와 세션 ID를 유지하며 질문을 전송합니다.</summary>
        private async void Ask()
        {
            if (!CanAsk())
                return;

            var question = Question.Trim();
            var history = Messages.ToArray();
            using var pending = new CancellationTokenSource();
            _pendingQuestion = pending;
            Question = string.Empty;
            _messages.Add(new ReviewFollowUpMessage(true, question));
            OnPropertyChanged(nameof(ConversationStatus));
            AskingStatus = "답변을 기다리는 중...";
            NotifyAskingChanged();

            var progress = new Progress<ReviewProgressUpdate>(update =>
            {
                if (_pendingQuestion == pending && !string.IsNullOrWhiteSpace(update.Text))
                    AskingStatus = update.Text;
            });

            try
            {
                var reply = await _followUps.AskAsync(Finding, _sessionId, history, question, progress, pending.Token);
                _sessionId = reply.SessionId ?? _sessionId;
                _messages.Add(new ReviewFollowUpMessage(false, reply.Text.Trim()));
            }
            catch (OperationCanceledException)
            {
                _messages.Add(new ReviewFollowUpMessage(false, "질문을 중단했습니다.", true));
            }
            catch (Exception ex)
            {
                _messages.Add(new ReviewFollowUpMessage(false, "답변을 받지 못했습니다." + Environment.NewLine + ex.Message, true));
            }
            finally
            {
                _pendingQuestion = null;
                AskingStatus = null;
                NotifyAskingChanged();
            }
        }

        /// <summary>전송과 중단 버튼의 활성 상태를 갱신합니다.</summary>
        private void NotifyAskingChanged()
        {
            OnPropertyChanged(nameof(IsAsking));
            _askCommand?.NotifyCanExecuteChanged();
            _cancelCommand?.NotifyCanExecuteChanged();
        }

        #endregion
    }
}
