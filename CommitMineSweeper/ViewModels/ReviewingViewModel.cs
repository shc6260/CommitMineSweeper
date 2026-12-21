using System;
using System.Threading.Tasks;
using System.Threading;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommitMineSweeper.Models;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public class ReviewingViewModel : ViewModelBase, IDisposable
    {
        internal ReviewingViewModel(ViewModelBase parentViewModel) : base(parentViewModel)
        {
        }

        private string _statusMessage;

        /// <summary>
        /// 하단 진행 표시에 보여줄 현재 진행 문구입니다.
        /// </summary>
        public string StatusMessage
        {
            get => _statusMessage;

            set => SetProperty(ref _statusMessage, value);
        }


        private string _elapsedText;

        /// <summary>
        /// 리뷰를 시작한 뒤 지난 시간입니다. 예: 경과 2:05
        /// </summary>
        public string ElapsedText
        {
            get => _elapsedText;

            private set => SetProperty(ref _elapsedText, value);
        }

        /// <summary>경과 시간을 "경과 분:초" 형식으로 바꿉니다.</summary>
        private static string FormatElapsed(TimeSpan elapsed) =>
            $"경과 {(int)elapsed.TotalMinutes}:{elapsed.Seconds:D2}";


        private RelayCommand _cancelCommand;

        /// <summary>
        /// 실행 중인 리뷰를 중단합니다.
        /// </summary>
        public RelayCommand CancelCommand => _cancelCommand ??= new RelayCommand(CancelReview, CanCancel);

        #region Helpers

        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();

        private bool _isFinished;

        private readonly Dictionary<string, int> _itemIndices = new Dictionary<string, int>();

        /// <summary>
        /// CLI에서 받은 진행 내역입니다.
        /// </summary>
        public ObservableCollection<string> ProgressLines { get; } = new ObservableCollection<string>();

        /// <summary>
        /// 취소 토큰과 진행 콜백을 넘겨 리뷰를 실행하고 결과를 반환합니다.
        /// </summary>
        internal async Task<ReviewingResult> RunAsync(Func<IProgress<ReviewProgressUpdate>, CancellationToken, Task> asyncWork)
        {
            var result = new ReviewingResult();

            var progress = new Progress<ReviewProgressUpdate>(update =>
            {
                if (!CanCancel())
                    return;

                // 하단 문구는 항상 가장 최근 동작을 보여 줍니다. 전체 내역은 문구에 마우스를 올리면 보입니다.
                StatusMessage = update.Text;
                if (update.ItemId == null)
                {
                    ProgressLines.Add(update.Text);
                }
                else if (_itemIndices.TryGetValue(update.ItemId, out var index))
                {
                    ProgressLines[index] = update.Text;
                }
                else
                {
                    _itemIndices.Add(update.ItemId, ProgressLines.Count);
                    ProgressLines.Add(update.Text);
                }
            });

            var startedAt = DateTime.Now;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, __) => ElapsedText = FormatElapsed(DateTime.Now - startedAt);
            ElapsedText = FormatElapsed(TimeSpan.Zero);
            timer.Start();

            try
            {
                _cancellation.Token.ThrowIfCancellationRequested();
                await asyncWork(progress, _cancellation.Token);
                _cancellation.Token.ThrowIfCancellationRequested();
                result.IsSuccess = true;
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
            {
                result.IsCancelled = true;
            }
            catch (Exception ex)
            {
                result.Error = ex;
            }
            finally
            {
                timer.Stop();
                _isFinished = true;
                _cancelCommand?.NotifyCanExecuteChanged();
            }
            return result;
        }

        /// <summary>
        /// 리뷰가 종료되지 않았고 취소 요청이 없는지 확인합니다.
        /// </summary>
        private bool CanCancel() => !_isFinished && !_cancellation.IsCancellationRequested;

        /// <summary>
        /// 실행 중인 리뷰에 취소를 요청합니다.
        /// </summary>
        internal void CancelReview()
        {
            if (!CanCancel())
                return;

            _cancellation.Cancel();
            StatusMessage = "리뷰를 중단하는 중...";
            _cancelCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 리뷰 취소 토큰 소스를 정리합니다.
        /// </summary>
        public void Dispose() => _cancellation.Dispose();

        #endregion
    }

    public class ReviewingResult
    {
        /// <summary>
        /// 리뷰가 정상적으로 끝났는지 나타냅니다.
        /// </summary>
        public bool IsSuccess { get; set; }


        /// <summary>
        /// 리뷰가 사용자 요청으로 중단되었는지 나타냅니다.
        /// </summary>
        public bool IsCancelled { get; set; }


        /// <summary>
        /// 리뷰 중 발생한 오류입니다.
        /// </summary>
        public Exception Error { get; set; }
    }
}
