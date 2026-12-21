using System;

namespace CommitMineSweeper.Models
{
    /// <summary>
    /// SVN 로그에서 읽은 커밋 한 건입니다.
    /// </summary>
    public sealed class SvnRevision
    {
        internal SvnRevision(long number, string author, DateTime? date, string message)
        {
            Number = number;
            Author = string.IsNullOrWhiteSpace(author) ? "(작성자 없음)" : author;
            Date = date;
            Message = message?.Trim() ?? string.Empty;
        }

        /// <summary>리비전 번호입니다.</summary>
        public long Number { get; }

        /// <summary>커밋 작성자입니다.</summary>
        public string Author { get; }

        /// <summary>커밋 시각(로컬 시간)입니다.</summary>
        public DateTime? Date { get; }

        /// <summary>커밋 메시지 전체입니다.</summary>
        public string Message { get; }

        /// <summary>목록에 표시할 리비전 번호입니다.</summary>
        public string NumberText => "r" + Number;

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
