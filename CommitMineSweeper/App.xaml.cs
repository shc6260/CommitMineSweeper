using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Dto;
using CommitMineSweeper.Services;
using CommitMineSweeper.ViewModels;
using CommitMineSweeper.Views;
using Newtonsoft.Json;

namespace CommitMineSweeper
{
    /// <summary>
    /// App.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class App : Application
    {
        private const string ReviewArgument = "--review";
        private SingleInstanceService _instance;

        /// <summary>
        /// 사용자 설정을 불러오고 메인 화면을 시작합니다.
        /// </summary>
        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 이전 SVN 훅 호출은 기존 창으로 전달하지 않습니다.
            if (e.Args.Length != 0 && (e.Args.Length != 2 || e.Args[0] != ReviewArgument))
            {
                Shutdown(1);
                return;
            }

            try
            {
                var json = e.Args.Length == 0 ? null : File.ReadAllText(e.Args[1], new UTF8Encoding(false, true));
                _instance = new SingleInstanceService();
                if (!_instance.IsPrimary)
                {
                    await _instance.SendAsync(json);
                    Shutdown();
                    return;
                }

                UserSettingsStore.Load();
                _ = AiSessionStore.DeletePendingAsync();
                OpenMainWindow(json);
                await _instance.ListenAsync(OpenMainWindow);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is ArgumentException || ex is NotSupportedException ||
                                       ex is JsonException || ex is FormatException || ex is TimeoutException ||
                                       ex is ObjectDisposedException)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var message = "창을 열 수 없습니다." + Environment.NewLine + ex.Message;
                new MessageWindow(message, MessageWindowButtonMode.Ok).ShowDialog();
                Shutdown(1);
            }
        }

        /// <summary>외부 리뷰는 같은 작업 폴더의 대기 중인 창을 우선 사용합니다.</summary>
        private void OpenMainWindow(string json)
        {
            var request = json == null ? null : ExternalReview.From(JsonConvert.DeserializeObject<ExternalReviewDto>(json));
            if (request != null)
            {
                var path = UserSettingsStore.ResolveWorkingCopyPath(request.WorkingCopyPath);
                foreach (var existing in Windows.OfType<MainWindow>())
                {
                    if (!existing.IsVisible || existing.OwnedWindows.Count != 0 ||
                        !(existing.DataContext is MainViewModel current) || !current.CanReplaceReview(path))
                        continue;

                    if (existing.WindowState == WindowState.Minimized)
                        existing.WindowState = WindowState.Normal;

                    existing.Activate();
                    _ = current.OpenWorkingCopyAsync(path, current.SelectedWorkingCopyPath, request);
                    return;
                }
            }

            var viewModel = new MainViewModel();
            var window = new MainWindow();
            window.DataContext = viewModel;
            window.Show();
            _ = viewModel.LoadInitialWorkingCopyAsync(request);
        }

        /// <summary>
        /// 앱이 종료되기 전에 앱이 만든 AI 세션을 지우고 사용자 설정을 저장합니다.
        /// 진행 중인 AI 요청은 창을 닫을 때 이미 중단했습니다. 시간 안에 못 지운 세션은 다음 실행에서 정리합니다.
        /// </summary>
        protected override void OnExit(ExitEventArgs e)
        {
            if (_instance?.IsPrimary == true)
            {
                AiSessionStore.DeletePending(TimeSpan.FromSeconds(10));
                UserSettingsStore.Save();
            }
            _instance?.Dispose();
            base.OnExit(e);
        }
    }
}
