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
        /// <summary>
        /// 메인 ViewModel의 소유 창을 기준으로 AI 설정을 엽니다.
        /// </summary>
        internal static void ShowAiSettings(this ViewModelBase ownerViewModel, AiSettingsViewModel viewModel)
        {
            var dialog = new AiSettingsWindow
            {
                DataContext = viewModel,
                Owner = ownerViewModel.FindOwner()
            };

            dialog.ShowDialog();
        }

        /// <summary>
        /// 메시지 팝업을 열고 확인한 커밋 메시지를 반환합니다.
        /// </summary>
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

        /// <summary>
        /// 작업이 이미 끝났으면 팝업을 생략하고, 실행 중이면 완료까지 표시합니다.
        /// </summary>
        internal static async Task ShowProgressAsync(this ViewModelBase ownerViewModel, string message, Task work)
        {
            if (work == null)
                throw new ArgumentNullException(nameof(work));

            // Initial folder selection can occur before the main window has been shown.
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (work.IsCompleted)
            {
                await work;
                return;
            }

            var owner = ownerViewModel.FindOwner();
            var dialog = new ProgressWindow
            {
                DataContext = message,
                Owner = owner?.IsVisible == true ? owner : null,
                WindowStartupLocation = owner?.IsVisible == true ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };

            var canClose = false;
            dialog.Closing += (_, args) => args.Cancel = !canClose;
            dialog.ContentRendered += OnContentRendered;
            dialog.ShowDialog();
            await work;

            async void OnContentRendered(object sender, EventArgs args)
            {
                dialog.ContentRendered -= OnContentRendered;
                // Close before propagating any worker exception to the caller.
                await Task.WhenAny(work);
                canClose = true;
                dialog.Close();
            }
        }

        /// <summary>
        /// 리뷰 진행 창에서 작업을 실행하고 성공, 취소 또는 오류 결과를 반환합니다.
        /// </summary>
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

        /// <summary>
        /// 소유 창과 ViewModel을 연결해 모달 창을 열고 ViewModel을 반환합니다.
        /// </summary>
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

        /// <summary>
        /// 지정한 ViewModel이 연결된 WPF 창을 찾습니다.
        /// </summary>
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
