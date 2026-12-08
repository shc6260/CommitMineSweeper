using System;
using System.Threading.Tasks;
using System.Threading;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.ViewModels
{
    public class ReviewingViewModel : ViewModelBase, IDisposable
    {
        private string _statusMessage;

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        #region Helpers

        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();

        private bool _isFinished;

        private readonly Dictionary<string, int> _itemIndices = new Dictionary<string, int>();

        public ObservableCollection<string> ProgressLines { get; } = new ObservableCollection<string>();

        internal async Task<ReviewingResult> RunAsync(Func<IProgress<ReviewProgressUpdate>, CancellationToken, Task> asyncWork)
        {
            var result = new ReviewingResult();

            var progress = new Progress<ReviewProgressUpdate>(update =>
            {
                if (!CanCancel())
                    return;

                if (update.ItemId == null)
                {
                    StatusMessage = update.Text;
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
                _isFinished = true;
            }
            return result;
        }

        private bool CanCancel() => !_isFinished && !_cancellation.IsCancellationRequested;

        internal void CancelReview()
        {
            if (!CanCancel())
                return;

            _cancellation.Cancel();
        }

        public void Dispose() => _cancellation.Dispose(); 

        #endregion
    }

    public class ReviewingResult
    {
        public bool IsSuccess { get; set; }

        public bool IsCancelled { get; set; }

        public Exception Error { get; set; }
    }
}
