using System;
using System.Threading;
using CommitMineSweeper.Helpers;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public class AiSettingsViewModel : ViewModelBase
    {
        #region Constructors

        public AiSettingsViewModel()
        {
            try
            {
                if (Enum.TryParse(Properties.Settings.Default.AiProvider, out AiProviderType provider) && Enum.IsDefined(typeof(AiProviderType), provider))
                    _selectedAiProvider = provider;

                TestConnection();
            }
            catch (Exception ex)
            {
                ConnectionDetail = "저장된 설정을 읽지 못했습니다. " + ex.Message;
            }
        }

        #endregion

        #region Fields

        private readonly AiReviewService _codexReviewService = new CodexReviewService();
        private readonly AiReviewService _claudeReviewService = new ClaudeReviewService();
        private CancellationTokenSource _connectionTestCancellation;

        #endregion


        #region Bindable Properties

        internal AiReviewService ReviewService => SelectedAiProvider == AiProviderType.Claude ? _claudeReviewService : _codexReviewService;

        public AiProviderType[] AiProviders { get; } = new[] { AiProviderType.Codex, AiProviderType.Claude };

        private AiProviderType _selectedAiProvider;
        public AiProviderType SelectedAiProvider
        {
            get => _selectedAiProvider;
            set
            {
                if (_selectedAiProvider == value || !CanChangeSelection || !Enum.IsDefined(typeof(AiProviderType), value))
                    return;
                try
                {
                    Properties.Settings.Default.AiProvider = value.ToString();
                    Properties.Settings.Default.Save();
                }
                catch (Exception ex)
                {
                    Properties.Settings.Default.AiProvider = _selectedAiProvider.ToString();
                    this.ShowOk("AI 도구 선택을 저장하지 못했습니다." + Environment.NewLine + ex.Message);
                    OnPropertyChanged(nameof(SelectedAiProvider));
                    return;
                }
                SetProperty(ref _selectedAiProvider, value);
                OnPropertyChanged(nameof(AiConnectionStatus));
                ConnectionState = "미확인";
                ConnectionDetail = "연결 테스트를 실행하세요.";
                ConnectionStatus = AiConnectionStateType.Unchecked;
            }
        }

        private string _connectionState = "미확인";
        public string ConnectionState
        {
            get => _connectionState;
            private set
            {
                if (SetProperty(ref _connectionState, value))
                    OnPropertyChanged(nameof(AiConnectionStatus));
            }
        }

        private string _connectionDetail = "연결 테스트를 실행하세요.";
        public string ConnectionDetail
        {
            get => _connectionDetail;
            private set => SetProperty(ref _connectionDetail, value);
        }

        private AiConnectionStateType _connectionStatus;
        public AiConnectionStateType ConnectionStatus
        {
            get => _connectionStatus;
            private set => SetProperty(ref _connectionStatus, value);
        }

        public string AiConnectionStatus => SelectedAiProvider + " · " + ConnectionState;

        private bool _isBusy;
        internal bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (SetProperty(ref _isBusy, value))
                    NotifyAvailabilityChanged();
            }
        }

        private bool _isTestingConnection;
        public bool IsTestingConnection
        {
            get => _isTestingConnection;
            private set
            {
                if (SetProperty(ref _isTestingConnection, value))
                    NotifyAvailabilityChanged();
            }
        }

        public bool CanChangeSelection => !IsBusy && !IsTestingConnection;

        #endregion

        #region Commands

        private RelayCommand _testConnectionCommand;
        public RelayCommand TestConnectionCommand => _testConnectionCommand ??= new RelayCommand(TestConnection, () => CanChangeSelection);

        #endregion

        #region Helpers

        private void NotifyAvailabilityChanged()
        {
            OnPropertyChanged(nameof(CanChangeSelection));
            _testConnectionCommand?.NotifyCanExecuteChanged();
        }

        internal void MarkReviewSucceeded()
        {
            ConnectionState = "연결 확인됨";
            ConnectionDetail = "마지막 리뷰 응답 확인: " + DateTime.Now.ToString("HH:mm:ss");
            ConnectionStatus = AiConnectionStateType.Connected;
        }

        internal void MarkConnectionFailed(Exception exception)
        {
            if (exception is TimeoutException)
            {
                ConnectionState = "응답 시간 초과";
                ConnectionDetail = "2분 동안 응답을 받지 못했습니다. 네트워크와 서비스 상태를 확인한 뒤 다시 연결 테스트하세요.";
            }
            else if (exception is AiConnectionException failure)
            {
                switch (failure.FailureType)
                {
                    case AiConnectionFailureType.CliNotFound:
                        ConnectionState = "CLI 미설치";
                        ConnectionDetail = SelectedAiProvider + " CLI 설치 여부와 실행 파일 경로를 확인한 뒤 앱을 다시 실행하세요.";
                        break;
                    case AiConnectionFailureType.LoginRequired:
                        ConnectionState = "로그인 필요";
                        var loginCommand = SelectedAiProvider == AiProviderType.Claude ? "claude auth login" : "codex login";
                        ConnectionDetail = "터미널에서 " + loginCommand + "을 실행한 뒤 다시 연결 테스트하세요." +
                            " API 키를 사용하는 경우 키 설정과 유효성을 확인하세요.";
                        break;
                    default:
                        ConnectionState = "연결 실패";
                        ConnectionDetail = "네트워크와 서비스 이용 가능 상태를 확인한 뒤 다시 연결 테스트하세요.";
                        break;
                }
            }
            else
            {
                ConnectionState = "연결 실패";
                ConnectionDetail = "CLI 실행 환경을 확인한 뒤 다시 연결 테스트하세요.";
            }
            ConnectionDetail += Environment.NewLine + Environment.NewLine + "상세: " + exception.Message;
            ConnectionStatus = AiConnectionStateType.Failed;
        }

        private async void TestConnection()
        {
            if (!CanChangeSelection) return;
            using var cancellation = new CancellationTokenSource();
            _connectionTestCancellation = cancellation;
            IsTestingConnection = true;
            ConnectionState = "연결 확인 중...";
            ConnectionDetail = "짧은 요청을 보내 실제 응답을 확인하고 있습니다.";
            ConnectionStatus = AiConnectionStateType.Checking;
            try
            {
                await ReviewService.TestConnectionAsync(cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                ConnectionState = "연결 확인됨";
                ConnectionDetail = "마지막 응답 확인: " + DateTime.Now.ToString("HH:mm:ss");
                ConnectionStatus = AiConnectionStateType.Connected;
            }
            catch (OperationCanceledException)
            {
                ConnectionState = "미확인";
                ConnectionDetail = "연결 테스트를 취소했습니다.";
                ConnectionStatus = AiConnectionStateType.Unchecked;
            }
            catch (Exception ex)
            {
                MarkConnectionFailed(ex);
            }
            finally
            {
                _connectionTestCancellation = null;
                IsTestingConnection = false;
            }
        }

        public void CancelConnectionTest() => _connectionTestCancellation?.Cancel();

        #endregion
    }
}
