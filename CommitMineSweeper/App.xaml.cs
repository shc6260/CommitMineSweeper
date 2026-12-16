using System;
using System.IO;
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

        /// <summary>
        /// 사용자 설정을 불러오고 메인 화면을 시작합니다.
        /// </summary>
        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            ExternalReview request = null;
            if (e.Args.Length != 0)
            {
                request = ReceiveExternalReview(e.Args);
                if (request == null)
                {
                    Shutdown(1);
                    return;
                }
            }

            UserSettingsStore.Load();
            // 지난 실행에서 강제 종료 등으로 지우지 못한 AI 세션을 백그라운드에서 정리합니다.
            _ = AiSessionStore.DeletePendingAsync();
            var viewModel = new MainViewModel();
            var window = new MainWindow();
            window.DataContext = viewModel;
            window.Show();
            await viewModel.LoadInitialWorkingCopyAsync(request);
        }

        /// <summary>기존 SVN 훅 인자는 거부하고 외부 리뷰 수신 결과만 반환합니다.</summary>
        private ExternalReview ReceiveExternalReview(string[] args)
        {
            if (args.Length != 2 || args[0] != ReviewArgument)
                return null;

            try
            {
                var json = File.ReadAllText(args[1], new UTF8Encoding(false, true));
                var dto = JsonConvert.DeserializeObject<ExternalReviewDto>(json);
                return ExternalReview.From(dto);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is ArgumentException || ex is NotSupportedException ||
                                       ex is JsonException || ex is FormatException)
            {
                var message = "외부 리뷰 파일을 읽을 수 없습니다." + Environment.NewLine + ex.Message;
                // 메인 창을 열기 전 오류 팝업이 닫혀도 실패 코드를 반환합니다.
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                new MessageWindow(message, MessageWindowButtonMode.Ok).ShowDialog();
                return null;
            }
        }

        /// <summary>
        /// 앱이 종료되기 전에 앱이 만든 AI 세션을 지우고 사용자 설정을 저장합니다.
        /// 진행 중인 AI 요청은 창을 닫을 때 이미 중단했습니다. 시간 안에 못 지운 세션은 다음 실행에서 정리합니다.
        /// </summary>
        protected override void OnExit(ExitEventArgs e)
        {
            AiSessionStore.DeletePending(TimeSpan.FromSeconds(10));
            UserSettingsStore.Save();
            base.OnExit(e);
        }
    }
}
