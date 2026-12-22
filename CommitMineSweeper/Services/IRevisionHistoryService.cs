using System.Collections.Generic;
using System.Threading;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 작업 폴더에 받은 커밋 이력을 조회하고, 커밋 범위의 변경을 가져옵니다.
    /// </summary>
    internal interface IRevisionHistoryService
    {
        /// <summary>
        /// 받은 커밋을 최신순으로 한 페이지 가져옵니다. olderThan을 주면 그 커밋보다 이전 것부터 가져옵니다.
        /// </summary>
        (IReadOnlyList<Revision> Revisions, bool HasMore) GetRevisions(string workingDirectory, int limit, Revision olderThan = null);

        /// <summary>
        /// 커밋 범위에서 내용이 바뀐 파일 중 작업 폴더 아래에 있는 파일을 가져옵니다.
        /// </summary>
        IReadOnlyList<RevisionChange> GetChangedFiles(string workingDirectory, RevisionRange range);

        /// <summary>
        /// 커밋 범위에서 바뀐 파일 하나의 누적 diff를 가져옵니다.
        /// </summary>
        string CreateDiff(RevisionChange change, RevisionRange range, string workingDirectory, CancellationToken cancellationToken = default);

        /// <summary>
        /// 원격 저장소의 최신 커밋을 받고 명령 출력을 반환합니다.
        /// </summary>
        string Update(string workingDirectory);
    }
}
