using System;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Services
{
    internal sealed class AiConnectionException : InvalidOperationException
    {
        internal AiConnectionException(AiConnectionFailureType failureType, string message) : base(message)
        {
            FailureType = failureType;
        }

        internal AiConnectionFailureType FailureType { get; }
    }
}
