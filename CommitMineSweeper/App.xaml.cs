using System;
using System.Windows;
using CommitMineSweeper.Services;
using CommitMineSweeper.ViewModels;

namespace CommitMineSweeper
{
    /// <summary>
    /// App.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class App : Application
    {
        /// <summary>
        /// 사용자 설정을 불러오고 메인 화면을 시작합니다.
        /// </summary>
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // An old hook registration must never interpret this app as a successful hook.
            if (e.Args.Length != 0)
            {
                Shutdown(1);
                return;
            }

            UserSettingsStore.Load();
            // 지난 실행에서 강제 종료 등으로 지우지 못한 AI 세션을 백그라운드에서 정리합니다.
            _ = AiSessionStore.DeletePendingAsync();
            var viewModel = new MainViewModel();
            var window = new MainWindow();
            window.DataContext = viewModel;
            window.Show();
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
