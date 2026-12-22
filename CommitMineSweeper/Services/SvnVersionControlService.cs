using System.Collections.Generic;
using System.Threading;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// SVN 작업 복사본용 구현입니다. 조회와 커밋은 각 SVN 서비스에 맡깁니다.
    /// </summary>
    internal sealed class SvnVersionControlService : IVersionControlService
    {
        private readonly SvnDiffService _diffService = new SvnDiffService();
        private readonly SvnCommitService _commitService = new SvnCommitService();

        public IReadOnlyList<string> GetChangedFilePaths(string workingDirectory) =>
            _diffService.GetChangedFilePaths(workingDirectory);

        public string CreateDiff(string path, string workingDirectory, CancellationToken cancellationToken = default) =>
            _diffService.CreateDiff(path, workingDirectory, cancellationToken);

        public string Commit(string workingDirectory, IEnumerable<string> paths, string message) =>
            _commitService.Commit(workingDirectory, paths, message);
    }
}
