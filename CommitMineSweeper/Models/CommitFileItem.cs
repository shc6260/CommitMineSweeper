namespace CommitMineSweeper.Models
{
    public class CommitFileItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        public string Path { get; set; }

        private bool _isSelectedForCommit;
        public bool IsSelectedForCommit
        {
            get => _isSelectedForCommit;
            set => SetProperty(ref _isSelectedForCommit, value);
        }
    }
}
