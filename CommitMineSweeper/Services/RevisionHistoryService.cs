using System.Collections.Generic;
using System.Threading;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 작업 폴더가 Git인지 SVN인지 판별해 해당 이력 구현에 맡깁니다.
    /// </summary>
    internal sealed class RevisionHistoryService : IRevisionHistoryService
    {
        private readonly IRevisionHistoryService _svn = new SvnHistoryService();
        private readonly IRevisionHistoryService _git = new GitHistoryService();

        public (IReadOnlyList<Revision> Revisions, bool HasMore) GetRevisions(string workingDirectory, int limit, Revision olderThan = null) =>
            For(workingDirectory).GetRevisions(workingDirectory, limit, olderThan);

        public IReadOnlyList<RevisionChange> GetChangedFiles(string workingDirectory, RevisionRange range) =>
            For(workingDirectory).GetChangedFiles(workingDirectory, range);

        public string CreateDiff(RevisionChange change, RevisionRange range, string workingDirectory,
            CancellationToken cancellationToken = default) =>
            For(workingDirectory).CreateDiff(change, range, workingDirectory, cancellationToken);

        public string Update(string workingDirectory) => For(workingDirectory).Update(workingDirectory);

        private IRevisionHistoryService For(string workingDirectory) =>
            VersionControlService.IsGit(workingDirectory) ? _git : _svn;
    }
}
