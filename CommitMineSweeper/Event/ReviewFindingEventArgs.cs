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

        public ReviewFinding Finding { get; }
    }
}
