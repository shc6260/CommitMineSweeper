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
            var viewModel = new MainViewModel();
            var window = new MainWindow();
            window.DataContext = viewModel;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            UserSettingsStore.Save();
            base.OnExit(e);
        }
    }
}
