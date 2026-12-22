using System.Collections.Generic;
using System.Threading;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 형상관리 도구와 무관하게 작업 폴더의 커밋 전 변경을 조회하고 커밋합니다.
    /// 커밋 이력 조회는 아직 SVN 전용이라 포함하지 않습니다.
    /// </summary>
    internal interface IVersionControlService
    {
        /// <summary>
        /// 리뷰할 변경 파일의 전체 경로를 가져옵니다.
        /// </summary>
        IReadOnlyList<string> GetChangedFilePaths(string workingDirectory);

        /// <summary>
        /// 지정한 파일의 unified diff를 가져옵니다.
        /// </summary>
        string CreateDiff(string path, string workingDirectory, CancellationToken cancellationToken = default);

        /// <summary>
        /// 선택한 파일만 커밋하고 명령 출력을 반환합니다.
        /// </summary>
        string Commit(string workingDirectory, IEnumerable<string> paths, string message);
    }
}
