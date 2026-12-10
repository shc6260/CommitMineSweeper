using CommitMineSweeper.Models;

namespace CommitMineSweeper.ViewModels
{
    public sealed class ReviewResultItem : ViewModelBase
    {
        internal ReviewResultItem(ReviewFinding finding)
        {
            Finding = finding;
        }

        public ReviewFinding Finding { get; }
        public string Title => $"[{Finding.Label}] {Finding.Line}줄";

        private bool _isCurrent;
        public bool IsCurrent
        {
            get => _isCurrent;
            internal set => SetProperty(ref _isCurrent, value);
        }
    }
}
