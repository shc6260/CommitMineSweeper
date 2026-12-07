using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.ViewModels
{
    public class ReviewingViewModel : ViewModelBase
    {
        private string _statusMessage;

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public event EventHandler RequestClose;

        private readonly Dictionary<string, int> _itemIndices = new Dictionary<string, int>();
        public ObservableCollection<string> ProgressLines { get; } = new ObservableCollection<string>();

        internal async Task<ReviewingResult> RunAsync(Func<IProgress<ReviewProgressUpdate>, Task> asyncWork)
        {
            var result = new ReviewingResult();

            var progress = new Progress<ReviewProgressUpdate>(update =>
            {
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
                await asyncWork(progress);
                result.IsSuccess = true;
            }
            catch (Exception ex)
            {
                result.Error = ex;
            }
            finally
            {
                RequestClose?.Invoke(this, EventArgs.Empty);
            }

            return result;
        }
    }

    public class ReviewingResult
    {
        public bool IsSuccess { get; set; }

        public Exception Error { get; set; }
    }
}
