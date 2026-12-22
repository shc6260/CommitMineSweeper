using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 작업 폴더가 Git인지 SVN인지 판별해 해당 구현에 맡깁니다.
    /// </summary>
    internal sealed class VersionControlService : IVersionControlService
    {
        private readonly IVersionControlService _svn = new SvnVersionControlService();
        private readonly IVersionControlService _git = new GitVersionControlService();

        /// <summary>
        /// 폴더에서 위로 올라가며 가장 가까운 저장소가 Git인지 확인합니다.
        /// 어느 쪽도 없으면 기존과 같이 SVN으로 처리합니다.
        /// </summary>
        internal static bool IsGit(string workingDirectory)
        {
            for (var directory = new DirectoryInfo(workingDirectory); directory != null; directory = directory.Parent)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, ".svn")))
                    return false;

                // worktree와 submodule의 .git은 폴더가 아니라 파일입니다.
                var git = Path.Combine(directory.FullName, ".git");
                if (Directory.Exists(git) || File.Exists(git))
                    return true;
            }

            return false;
        }

        public IReadOnlyList<string> GetChangedFilePaths(string workingDirectory) =>
            For(workingDirectory).GetChangedFilePaths(workingDirectory);

        public string CreateDiff(string path, string workingDirectory, CancellationToken cancellationToken = default) =>
            For(workingDirectory).CreateDiff(path, workingDirectory, cancellationToken);

        public string Commit(string workingDirectory, IEnumerable<string> paths, string message) =>
            For(workingDirectory).Commit(workingDirectory, paths, message);

        private IVersionControlService For(string workingDirectory) => IsGit(workingDirectory) ? _git : _svn;
    }
}
