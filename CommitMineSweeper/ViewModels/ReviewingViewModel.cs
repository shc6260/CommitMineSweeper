using System;
using System.Threading.Tasks;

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

        public async Task<ReviewingResult> RunAsync(Func<IProgress<string>, Task> asyncWork)
        {
            var result = new ReviewingResult();

            var progress = new Progress<string>(message =>
            {
                StatusMessage = message;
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