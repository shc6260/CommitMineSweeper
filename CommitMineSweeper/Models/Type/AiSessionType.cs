namespace CommitMineSweeper.Models.Type
{
    /// <summary>
    /// AI CLI를 실행할 때 세션을 저장하거나 이어 가는 방식입니다.
    /// </summary>
    internal enum AiSessionType
    {
        /// <summary>세션을 저장하지 않습니다. 연결 테스트에 사용합니다.</summary>
        None,

        /// <summary>새 세션을 만들고 이후 재질문할 수 있도록 저장합니다.</summary>
        New,

        /// <summary>기존 세션을 분기해 새 세션으로 이어 갑니다.</summary>
        Fork,

        /// <summary>기존 세션에 이어서 질문합니다.</summary>
        Resume
    }
}
