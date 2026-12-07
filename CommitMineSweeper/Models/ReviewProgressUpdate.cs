namespace CommitMineSweeper.Models
{
    internal sealed class ReviewProgressUpdate
    {
        public ReviewProgressUpdate(string text, string itemId = null)
        {
            Text = text;
            ItemId = itemId;
        }

        public string Text { get; }
        public string ItemId { get; }
    }
}
