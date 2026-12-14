namespace CommitMineSweeper.Models
{
    internal sealed class ReviewProgressUpdate
    {
        public ReviewProgressUpdate(string text, string itemId = null)
        {
            Text = text;
            ItemId = itemId;
        }


        /// <summary>
        /// 팝업에 표시할 진행 메시지입니다.
        /// </summary>
        public string Text { get; }


        /// <summary>
        /// 기존 진행 메시지를 갱신할 때 사용하는 항목 ID입니다.
        /// </summary>
        public string ItemId { get; }
    }
}
