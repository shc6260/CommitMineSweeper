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

        public string Prompt { get; }

        public string Message
        {
            get => _message;
            set
            {
                if (SetProperty(ref _message, value))
                    OnPropertyChanged(nameof(CanConfirm));
            }
        }

        public bool CanConfirm => !string.IsNullOrWhiteSpace(Message);
    }
}
