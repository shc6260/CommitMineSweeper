using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using CommitMineSweeper.Helpers;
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
        private UpdateManifestDto _availableUpdate;
        private bool _isUpdating;
        private int _windowRequestVersion;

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
                _ = CheckForUpdateAsync();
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

        /// <summary>최초 창을 연 뒤 한 번만 조회하고 모든 창에 결과를 공유합니다.</summary>
        private async Task CheckForUpdateAsync()
        {
            try
            {
                _availableUpdate = await UpdateService.CheckAsync();
                if (_availableUpdate == null || Dispatcher.HasShutdownStarted)
                    return;

                foreach (var window in Windows.OfType<MainWindow>())
                    if (window.DataContext is MainViewModel model)
                        model.HasUpdate = true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("업데이트 확인 실패: {0}", ex.Message);
            }
        }

        /// <summary>업데이트를 요청한 창에서 확인을 받고 모든 창의 작업을 보호합니다.</summary>
        private async void OnUpdateRequested(object sender, EventArgs e)
        {
            if (_isUpdating || _availableUpdate == null || !(sender is MainViewModel owner))
                return;

            if (HasUpdateBlocker())
            {
                owner.ShowOk("모든 창에서 진행 중인 작업과 작성 중인 내용을 마친 후 다시 시도하세요.");
                return;
            }

            _isUpdating = true;
            var version = _windowRequestVersion;
            try
            {
                var message = $"현재 {UpdateService.CurrentVersion} → 새 버전 {_availableUpdate.Version}" +
                              Environment.NewLine + "열려 있는 모든 창을 닫고 업데이트를 설치할까요?";
                if (!owner.ShowConfirm(message))
                    return;

                var download = UpdateService.DownloadAsync(_availableUpdate);
                await owner.ShowProgressAsync("업데이트 파일을 다운로드하고 확인하는 중...", download);
                var path = await download;

                // 확인 이후에 열린 창이나 같은 창으로 들어온 외부 리뷰를 닫지 않습니다.
                if (version != _windowRequestVersion || HasUpdateBlocker())
                {
                    File.Delete(path);
                    owner.ShowOk("새 요청이나 진행 중인 작업이 있어 설치를 보류했습니다.");
                    return;
                }

                UpdateService.StartInstaller(path);
                Shutdown();
            }
            catch (Exception ex)
            {
                owner.ShowOk("업데이트를 시작하지 못했습니다." + Environment.NewLine + ex.Message);
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private bool HasUpdateBlocker() => Windows.OfType<MainWindow>().Any(window =>
            window.OwnedWindows.Count != 0 || window.DataContext is MainViewModel model && model.HasPendingWork);

        /// <summary>외부 리뷰는 같은 작업 폴더에서 교체 가능한 창을 우선 사용합니다.</summary>
        private void OpenMainWindow(string json)
        {
            var request = json == null ? null : ExternalReview.From(JsonConvert.DeserializeObject<ExternalReviewDto>(json));
            _windowRequestVersion++;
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
                    current.ReplaceReview(request);
                    return;
                }
            }

            var viewModel = new MainViewModel { HasUpdate = _availableUpdate != null };
            viewModel.UpdateRequested += OnUpdateRequested;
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
