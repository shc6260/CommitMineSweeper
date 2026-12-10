using System.Collections.Generic;

namespace CommitMineSweeper.ViewModels
{
    public sealed class ReviewResultGroup : ViewModelBase
    {
        internal ReviewResultGroup(string path, IReadOnlyList<ReviewResultItem> items)
        {
            Path = path;
            Title = $"{System.IO.Path.GetFileName(path)} · {items.Count}건";
            Items = items;
        }

        public string Path { get; }
        public string Title { get; }
        public IReadOnlyList<ReviewResultItem> Items { get; }

        private bool _isExpanded = true;
        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }
    }
}
