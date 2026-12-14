using System;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Event
{
    internal sealed class ReviewFindingEventArgs : EventArgs
    {
        internal ReviewFindingEventArgs(ReviewFinding finding)
        {
            Finding = finding;
        }

        /// <summary>
        /// 선택 이벤트가 전달하는 리뷰 항목입니다.
        /// </summary>
        public ReviewFinding Finding { get; }
    }
}
