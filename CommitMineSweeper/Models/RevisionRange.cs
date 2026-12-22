using System;
using System.Collections.Generic;
using System.Linq;

namespace CommitMineSweeper.Models
{
    /// <summary>
    /// 함께 리뷰할 연속된 커밋 묶음입니다.
    /// </summary>
    public sealed class RevisionRange
    {
        internal RevisionRange(IEnumerable<Revision> revisions)
        {
            Revisions = revisions?.ToArray() ?? Array.Empty<Revision>();
            if (Revisions.Count == 0)
                throw new ArgumentException("커밋을 하나 이상 선택하세요.", nameof(revisions));
        }

        /// <summary>범위에 포함된 커밋입니다. 최신순으로 전달받습니다.</summary>
        public IReadOnlyList<Revision> Revisions { get; }

        /// <summary>범위의 가장 오래된 커밋입니다.</summary>
        public Revision From => Revisions[Revisions.Count - 1];

        /// <summary>범위의 가장 최신 커밋입니다.</summary>
        public Revision To => Revisions[0];

        /// <summary>커밋 하나만 선택했는지 나타냅니다.</summary>
        public bool IsSingle => Revisions.Count == 1;

        /// <summary>화면에 표시할 범위입니다. 예: r10 또는 r10~r13</summary>
        public string Label => IsSingle ? To.Label : From.Label + "~" + To.Label;

        /// <summary>화면에 표시할 작성자, 날짜, 메시지 요약입니다.</summary>
        public string Summary
        {
            get
            {
                if (IsSingle)
                    return Revisions[0].Author + " · " + Revisions[0].DateText + " · " + Revisions[0].MessageLine;

                var authors = string.Join(", ", Revisions.Select(revision => revision.Author).Distinct());
                return $"커밋 {Revisions.Count}개 · {authors}";
            }
        }

        /// <summary>범위에 포함된 커밋 메시지를 한 줄씩 모은 설명입니다.</summary>
        public string Details => string.Join(Environment.NewLine,
            Revisions.Select(revision => revision.Label + " " + revision.Author + " · " + revision.MessageLine));
    }
}
