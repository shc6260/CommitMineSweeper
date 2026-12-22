using System;
using System.Linq;
using System.Threading;
using CommitMineSweeper.Models.Type;
using CommitMineSweeper.Services;
using CommunityToolkit.Mvvm.Input;

namespace CommitMineSweeper.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        #region Constructors

        public SettingsViewModel(ViewModelBase parentViewModel = null) : base(parentViewModel)
        {
            if (UserSettingsStore.AiProviderLoadError == null)
                TestConnection();
            else
                ConnectionDetail = "저장된 설정을 읽지 못했습니다. " + UserSettingsStore.AiProviderLoadError;
        }

        #endregion

        #region Fields

        private readonly AiReviewService _codexReviewService = new CodexReviewService();
        private readonly AiReviewService _claudeReviewService = new ClaudeReviewService();
        private CancellationTokenSource _connectionTestCancellation;

        #endregion


        #region Bindable Properties

        /// <summary>
        /// 선택한 AI 제공자의 리뷰 서비스를 반환합니다.
        /// </summary>
        internal AiReviewService ReviewService => GetReviewService(SelectedAiProvider);


        /// <summary>
        /// 선택한 설정을 바꾸지 않고 지정한 AI 제공자의 리뷰 서비스를 반환합니다.
        /// </summary>
        internal AiReviewService GetReviewService(AiProviderType provider)
            => provider == AiProviderType.Claude ? _claudeReviewService : _codexReviewService;


        /// <summary>
        /// 설정 화면에서 선택할 수 있는 AI 제공자 목록입니다.
        /// </summary>
        public AiProviderType[] AiProviders { get; } = new[] { AiProviderType.Codex, AiProviderType.Claude };


        /// <summary>
        /// 현재 PC에서 설치가 확인된 파일 열기 앱 목록입니다.
        /// </summary>
        public FileEditorType[] FileEditors { get; } = Enum.GetValues(typeof(FileEditorType))
            .Cast<FileEditorType>()
            .Where(FileEditorService.IsAvailable)
            .ToArray();


        /// <summary>
        /// 변경 파일의 열기 메뉴에서 먼저 사용하는 앱입니다.
        /// </summary>
        public FileEditorType SelectedFileEditor
        {
            get => FileEditorService.PreferredEditor;

            set
            {
                if (value == UserSettingsStore.FileEditor || !FileEditorService.IsAvailable(value))
                    return;

                UserSettingsStore.FileEditor = value;
                OnPropertyChanged(nameof(SelectedFileEditor));
            }
        }


        /// <summary>
        /// 리뷰 요청의 기본 지침 뒤에 덧붙이는 사용자 지침입니다.
        /// </summary>
        public string ReviewAdditionalPrompt
        {
            get => UserSettingsStore.ReviewAdditionalPrompt;

            set
            {
                value ??= string.Empty;
                if (value == UserSettingsStore.ReviewAdditionalPrompt)
                    return;

                UserSettingsStore.ReviewAdditionalPrompt = value;
                OnPropertyChanged(nameof(ReviewAdditionalPrompt));
            }
        }


        /// <summary>
        /// 현재 선택한 AI 제공자입니다.
        /// </summary>
        public AiProviderType SelectedAiProvider
        {
            get => UserSettingsStore.AiProvider;

            set
            {
                if (SelectedAiProvider == value || !CanChangeSelection || !Enum.IsDefined(typeof(AiProviderType), value))
                    return;
                UserSettingsStore.AiProvider = value;
                OnPropertyChanged(nameof(SelectedAiProvider));
                OnPropertyChanged(nameof(AiConnectionStatus));
                ConnectionState = "미확인";
                ConnectionDetail = "연결 테스트를 실행하세요.";
                ConnectionStatus = AiConnectionStateType.Unchecked;
            }
        }


        private string _connectionState = "미확인";

        /// <summary>
        /// 연결 상태를 화면에 표시할 문구입니다.
        /// </summary>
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

        /// <summary>
        /// 연결 결과 또는 실패 사유를 표시할 상세 문구입니다.
        /// </summary>
        public string ConnectionDetail
        {
            get => _connectionDetail;

            private set => SetProperty(ref _connectionDetail, value);
        }


        private AiConnectionStateType _connectionStatus;

        /// <summary>
        /// 상태 표시등에 사용하는 AI 연결 상태입니다.
        /// </summary>
        public AiConnectionStateType ConnectionStatus
        {
            get => _connectionStatus;

            private set => SetProperty(ref _connectionStatus, value);
        }


        /// <summary>
        /// 제공자 이름과 연결 상태를 함께 표시합니다.
        /// </summary>
        public string AiConnectionStatus => SelectedAiProvider + " · " + ConnectionState;


        private bool _isBusy;

        /// <summary>
        /// 다른 작업 중이어서 AI 설정을 변경할 수 없는지 나타냅니다.
        /// </summary>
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

        /// <summary>
        /// 연결 테스트가 실행 중인지 나타냅니다.
        /// </summary>
        public bool IsTestingConnection
        {
            get => _isTestingConnection;

            private set
            {
                if (SetProperty(ref _isTestingConnection, value))
                    NotifyAvailabilityChanged();
            }
        }


        /// <summary>
        /// AI 제공자를 변경하거나 연결을 확인할 수 있는지 나타냅니다.
        /// </summary>
        public bool CanChangeSelection => !IsBusy && !IsTestingConnection;

        #endregion

        #region Commands

        private RelayCommand _testConnectionCommand;

        /// <summary>
        /// 선택한 AI 제공자의 CLI 연결을 확인합니다.
        /// </summary>
        public RelayCommand TestConnectionCommand => _testConnectionCommand ??= new RelayCommand(TestConnection, () => CanChangeSelection);

        #endregion

        #region Helpers

        /// <summary>
        /// 설정 화면의 선택 가능 여부와 연결 테스트 명령을 갱신합니다.
        /// </summary>
        private void NotifyAvailabilityChanged()
        {
            OnPropertyChanged(nameof(CanChangeSelection));
            _testConnectionCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 리뷰 성공을 연결 확인 결과에도 반영합니다.
        /// </summary>
        internal void MarkReviewSucceeded()
        {
            ConnectionState = "연결 확인됨";
            ConnectionDetail = "마지막 리뷰 응답 확인: " + DateTime.Now.ToString("HH:mm:ss");
            ConnectionStatus = AiConnectionStateType.Connected;
        }

        /// <summary>
        /// CLI 오류 종류에 맞게 연결 상태와 상세 메시지를 갱신합니다.
        /// </summary>
        internal void MarkConnectionFailed(Exception exception)
        {
            if (exception is TimeoutException)
            {
                ConnectionState = "응답 시간 초과";
                ConnectionDetail = "제한 시간 안에 응답을 받지 못했습니다. 네트워크와 서비스 상태를 확인한 뒤 다시 연결 테스트하세요. 리뷰 범위가 크면 파일 수를 줄여 보세요.";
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

        /// <summary>
        /// 선택한 AI 서비스에 연결 테스트를 요청하고 결과를 반영합니다.
        /// </summary>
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

        /// <summary>
        /// 실행 중인 연결 테스트에 취소를 요청합니다.
        /// </summary>
        public void CancelConnectionTest() => _connectionTestCancellation?.Cancel();

        #endregion
    }
}
