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

        /// <summary>
        /// AI CLI 연결 실패를 화면에서 구분하기 위한 유형입니다.
        /// </summary>
        internal AiConnectionFailureType FailureType { get; }
    }
}
