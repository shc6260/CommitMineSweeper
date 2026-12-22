using System;

namespace CommitMineSweeper.Models
{
    /// <summary>
    /// 커밋 이력에서 읽은 커밋 한 건입니다.
    /// </summary>
    public sealed class Revision
    {
        internal Revision(string id, string label, string author, DateTime? date, string message, string parentId = null)
        {
            Id = id;
            Label = label;
            ParentId = parentId;
            Author = string.IsNullOrWhiteSpace(author) ? "(작성자 없음)" : author;
            Date = date;
            Message = message?.Trim() ?? string.Empty;
        }

        /// <summary>저장소에서 커밋을 가리키는 값입니다. SVN은 리비전 번호, Git은 전체 해시입니다.</summary>
        public string Id { get; }

        /// <summary>첫 번째 부모 커밋의 해시입니다. Git에서만 쓰며, 첫 커밋이면 null입니다.</summary>
        public string ParentId { get; }

        /// <summary>커밋 작성자입니다.</summary>
        public string Author { get; }

        /// <summary>커밋 시각(로컬 시간)입니다.</summary>
        public DateTime? Date { get; }

        /// <summary>커밋 메시지 전체입니다.</summary>
        public string Message { get; }

        /// <summary>화면에 표시할 커밋 이름입니다. 예: r10 또는 짧은 해시</summary>
        public string Label { get; }

        /// <summary>목록에 표시할 커밋 시각입니다.</summary>
        public string DateText => Date?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty;

        /// <summary>목록에 표시할 커밋 메시지 첫 줄입니다.</summary>
        public string MessageLine
        {
            get
            {
                var index = Message.IndexOfAny(new[] { '\r', '\n' });
                return index < 0 ? Message : Message.Substring(0, index);
            }
        }
    }
}
