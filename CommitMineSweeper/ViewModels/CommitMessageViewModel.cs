namespace CommitMineSweeper.ViewModels
{
    internal sealed class CommitMessageViewModel : ViewModelBase
    {
        private string _message;

        public CommitMessageViewModel(string prompt, string initialMessage)
        {
            Prompt = prompt;
            _message = initialMessage ?? string.Empty;
        }

        /// <summary>
        /// 커밋 메시지 입력 팝업의 안내 문구입니다.
        /// </summary>
        public string Prompt { get; }


        /// <summary>
        /// 사용자가 확인하거나 수정하는 커밋 메시지입니다.
        /// </summary>
        public string Message
        {
            get => _message;

            set
            {
                if (SetProperty(ref _message, value))
                    OnPropertyChanged(nameof(CanConfirm));
            }
        }


        /// <summary>
        /// 공백이 아닌 메시지를 입력했는지 확인합니다.
        /// </summary>
        public bool CanConfirm => !string.IsNullOrWhiteSpace(Message);
    }
}
