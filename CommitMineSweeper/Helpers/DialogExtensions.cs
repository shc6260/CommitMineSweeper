using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using CommitMineSweeper.Models;
using CommitMineSweeper.ViewModels;
using CommitMineSweeper.Views;

namespace CommitMineSweeper.Helpers
{
    public static class DialogExtensions
    {
        internal static void ShowAiSettings(this ViewModelBase ownerViewModel, AiSettingsViewModel viewModel)
        {
            var dialog = new AiSettingsWindow
            {
                DataContext = viewModel,
                Owner = ownerViewModel.FindOwner()
            };

            dialog.ShowDialog();
        }

        internal static string ShowCommitMessage(this ViewModelBase ownerViewModel, string prompt, string initialMessage)
        {
            var viewModel = new CommitMessageViewModel(prompt, initialMessage);
            var dialog = new CommitMessageWindow
            {
                DataContext = viewModel,
                Owner = ownerViewModel.FindOwner()
            };

            return dialog.ShowDialog() == true ? viewModel.Message : null;
        }

        internal static async Task<T> ShowProgressAsync<T>(this ViewModelBase ownerViewModel, string message, Func<T> work)
        {
            // Initial folder selection can occur before the main window has been shown.
            await Dispatcher.Yield(DispatcherPriority.Background);
            var owner = ownerViewModel.FindOwner();
            var dialog = new ProgressWindow
            {
                DataContext = message,
                Owner = owner?.IsVisible == true ? owner : null,
                WindowStartupLocation = owner?.IsVisible == true ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };

            Task<T> workTask = null;
            var canClose = false;
            dialog.Closing += (_, args) => args.Cancel = !canClose;
            dialog.ContentRendered += async (_, __) =>
            {
                if (workTask != null)
                    return;

                workTask = Task.Run(work);
                // Close before propagating any worker exception to the caller.
                await Task.WhenAny(workTask);
                canClose = true;
                dialog.Close();
            };

            dialog.ShowDialog();
            return await (workTask ?? throw new InvalidOperationException("The progress window closed before the operation started."));
        }

        internal static async Task<ReviewingResult> ShowReviewingAsync(this ViewModelBase viewModel, Func<IProgress<ReviewProgressUpdate>, CancellationToken, Task> asyncWork)
        {
            if (asyncWork == null)
                throw new ArgumentNullException(nameof(asyncWork));

            using var reviewingViewModel = new ReviewingViewModel();
            Task<ReviewingResult> reviewTask = null;
            viewModel.ShowWindow<ReviewingWindow, ReviewingViewModel>(
                () => reviewingViewModel,
                async model =>
                {
                    var dialog = model.FindOwner();
                    try
                    {
                        reviewTask = model.RunAsync(asyncWork);
                        await reviewTask;
                    }
                    finally
                    {
                        if (dialog.IsVisible)
                            dialog.Close();
                    }
                });

            if (reviewTask == null)
                throw new InvalidOperationException("The review window closed before the review started.");

            if (reviewTask.IsCompleted == false)
                reviewingViewModel.CancelReview();

            return await reviewTask;
        }

        public static TViewModel ShowWindow<TWindow, TViewModel>(this ViewModelBase ownerViewModel, Func<TViewModel> createViewModel, Func<TViewModel, Task> loadAsync = null)
            where TWindow : Window, new() where TViewModel : ViewModelBase
        {
            if (createViewModel == null)
                throw new ArgumentNullException(nameof(createViewModel));

            var viewModel = createViewModel();
            var dialog = new TWindow
            {
                DataContext = viewModel,
                Owner = ownerViewModel.FindOwner()
            };

            ExceptionDispatchInfo loadError = null;

            async void OnLoaded(object sender, RoutedEventArgs args)
            {
                dialog.Loaded -= OnLoaded;
                try
                {
                    await loadAsync(viewModel);
                }
                catch (Exception error)
                {
                    loadError = ExceptionDispatchInfo.Capture(error);
                    if (dialog.IsVisible)
                        dialog.Close();
                }
            }

            if (loadAsync != null)
                dialog.Loaded += OnLoaded;
            try
            {
                dialog.ShowDialog();
                loadError?.Throw();
                return viewModel;
            }
            finally
            {
                dialog.Loaded -= OnLoaded;
            }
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
