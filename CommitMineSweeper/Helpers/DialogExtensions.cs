using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using CommitMineSweeper.Models;
using CommitMineSweeper.ViewModels;
using CommitMineSweeper.Views;

namespace CommitMineSweeper.Helpers
{
    public static class DialogExtensions
    {
        internal static async Task<ReviewingResult> ShowReviewingAsync(this ViewModelBase viewModel, Func<IProgress<ReviewProgressUpdate>, Task> asyncWork)
        {
            if (asyncWork == null)
                throw new ArgumentNullException(nameof(asyncWork));

            var owner = viewModel.FindOwner();

            var reviewingViewModel = new ReviewingViewModel();

            var dialog = new ReviewingWindow
            {
                DataContext = reviewingViewModel
            };

            if (owner != null)
                dialog.Owner = owner;

            reviewingViewModel.RequestClose += (_, __) =>
            {
                if (dialog.IsVisible)
                    dialog.Close();
            };

            var completion = new TaskCompletionSource<ReviewingResult>();

            dialog.Loaded += async (_, __) =>
            {
                try
                {
                    /*
                     * 창이 먼저 화면에 그려진 다음 작업이 시작되도록 한 번 양보.
                     * 이거 없으면 작업 시작이 빠를 때 팝업이 늦게 뜨는 느낌이 날 수 있음.
                     */
                    await Task.Yield();

                    var result = await reviewingViewModel.RunAsync(asyncWork);
                    completion.TrySetResult(result);
                }
                catch (Exception ex)
                {
                    completion.TrySetResult(new ReviewingResult
                    {
                        Error = ex
                    });

                    if (dialog.IsVisible)
                        dialog.Close();
                }
            };

            dialog.Closed += (_, __) =>
            {
                if (owner != null)
                    owner.IsEnabled = true;
            };

            if (owner != null)
                owner.IsEnabled = false;

            dialog.Show();

            return await completion.Task;
        }

        public static Window FindOwner(this ViewModelBase viewModel)
        {
            if (Application.Current == null || viewModel == null)
                return null;

            return Application.Current.Windows
                .OfType<Window>()
                .FirstOrDefault(window => ReferenceEquals(window.DataContext, viewModel));
        }
    }
}
