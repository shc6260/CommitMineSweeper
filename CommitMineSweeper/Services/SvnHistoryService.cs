using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 작업 복사본에 이미 받은 커밋 목록과 커밋별 변경 파일, diff를 조회하고 작업 복사본을 업데이트합니다.
    /// </summary>
    internal sealed class SvnHistoryService : IRevisionHistoryService
    {
        // 작업 복사본 경로를 대상으로 하면 SVN은 BASE부터 과거 방향으로만 로그를 보여 줍니다.
        private const string LogCommand = "log --xml --limit {0} -- .";
        private const string OlderLogCommand = "log --xml --limit {0} -r {1}:1 -- .";
        private const string SummarizeCommand = "diff --summarize --xml -r {0}:{1} -- ";
        private const int SummarizeTimeoutMilliseconds = 120000;
        private const string InfoCommand = "info --xml -- .";
        private const string RevisionDiffCommand = "diff --internal-diff -r {0}:{1} -- ";
        private const string UpdateCommand = "update --non-interactive --accept postpone -- .";
        private const string RepositoryRootPrefix = "^";
        private const string PegSeparator = "@";
        private const string FileNodeKind = "file";

        private const int UpdateTimeoutMilliseconds = 600000;

        /// <summary>
        /// 작업 복사본에 받은 범위 안에서 커밋을 최신순으로 한 페이지 가져옵니다.
        /// olderThan을 주면 그 리비전보다 이전 커밋부터 가져옵니다. 한 개를 더 조회해 다음 페이지가 있는지 판단합니다.
        /// </summary>
        public (IReadOnlyList<Revision> Revisions, bool HasMore) GetRevisions(string workingDirectory, int limit, Revision olderThan = null)
        {
            var older = olderThan == null ? (long?)null : long.Parse(olderThan.Id, CultureInfo.InvariantCulture);
            if (older <= 1)
                return (Array.Empty<Revision>(), false);

            var arguments = older == null
                ? string.Format(CultureInfo.InvariantCulture, LogCommand, limit + 1)
                : string.Format(CultureInfo.InvariantCulture, OlderLogCommand, limit + 1, older.Value - 1);
            var log = SvnDiffService.RunSvn(arguments, workingDirectory, Encoding.UTF8);
            var revisions = XDocument.Parse(log).Descendants("logentry")
                .Select(entry => new Revision(
                    (string)entry.Attribute("revision"),
                    "r" + (string)entry.Attribute("revision"),
                    (string)entry.Element("author"),
                    ParseDate((string)entry.Element("date")),
                    (string)entry.Element("msg")))
                .ToArray();
            return (revisions.Take(limit).ToArray(), revisions.Length > limit);
        }

        /// <summary>
        /// 커밋 범위에서 내용이 바뀐 파일 중 선택한 작업 복사본 폴더 아래에 있는 파일을 가져옵니다.
        /// 범위 시작 직전과 끝을 저장소에서 비교하므로, 폴더째 복사해 추가한 파일도 포함되고
        /// 범위 안에서 추가됐다가 삭제된 파일은 빠집니다. 속성만 바뀐 파일과 폴더는 제외합니다.
        /// </summary>
        public IReadOnlyList<RevisionChange> GetChangedFiles(string workingDirectory, RevisionRange range)
        {
            var fromRevision = Number(range.From);
            var toRevision = Number(range.To);
            var directory = Path.GetFullPath(workingDirectory);
            var info = XDocument.Parse(SvnDiffService.RunSvn(InfoCommand, directory, Encoding.UTF8));
            var entry = info.Root?.Element("entry") ?? throw new InvalidOperationException("SVN 작업 복사본 정보를 읽지 못했습니다.");
            var directoryPath = GetRepositoryPath(entry);
            var rootUrl = ((string)entry.Element("repository")?.Element("root") ?? string.Empty).TrimEnd('/');

            var target = RepositoryRootPrefix + directoryPath + PegSeparator + toRevision.ToString(CultureInfo.InvariantCulture);
            var summary = SvnDiffService.RunSvn(
                string.Format(CultureInfo.InvariantCulture, SummarizeCommand, fromRevision - 1, toRevision) + SvnDiffService.Quote(target),
                directory, Encoding.UTF8, SummarizeTimeoutMilliseconds);

            var changes = new List<RevisionChange>();
            foreach (var path in XDocument.Parse(summary).Descendants("path"))
            {
                var item = (string)path.Attribute("item");
                if ((string)path.Attribute("kind") != FileNodeKind || item == "none")
                    continue;

                var url = path.Value;
                if (!url.StartsWith(rootUrl, StringComparison.OrdinalIgnoreCase))
                    continue;

                var repositoryPath = Uri.UnescapeDataString(url.Substring(rootUrl.Length));
                var relative = GetRelativePath(directoryPath, repositoryPath);
                if (relative == null)
                    continue;

                var isDeleted = item == "deleted";
                changes.Add(new RevisionChange(
                    Path.GetFullPath(Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar))),
                    repositoryPath,
                    item == "added" ? "A" : isDeleted ? "D" : "M",
                    isDeleted ? fromRevision - 1 : toRevision));
            }

            return changes
                .GroupBy(change => change.LocalPath, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(change => change.LocalPath, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        /// <summary>
        /// 커밋 범위에서 바뀐 파일 하나의 누적 diff를 저장소에서 가져옵니다. 범위 시작 직전과 끝을 비교합니다.
        /// </summary>
        public string CreateDiff(RevisionChange change, RevisionRange range, string workingDirectory,
            CancellationToken cancellationToken = default)
        {
            var target = RepositoryRootPrefix + change.RepositoryPath + PegSeparator + change.PegRevision.ToString(CultureInfo.InvariantCulture);
            var arguments = string.Format(CultureInfo.InvariantCulture, RevisionDiffCommand, Number(range.From) - 1, Number(range.To)) +
                SvnDiffService.Quote(target);
            return SvnDiffService.RunSvn(arguments, workingDirectory, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 작업 복사본을 최신으로 업데이트합니다. 충돌은 해결하지 않고 표시만 남깁니다.
        /// </summary>
        public string Update(string workingDirectory)
        {
            return SvnDiffService.RunSvn(UpdateCommand, workingDirectory, Encoding.Default, UpdateTimeoutMilliseconds);
        }

        /// <summary>
        /// 작업 복사본 폴더의 저장소 루트 기준 경로를 구합니다. 예: /trunk
        /// </summary>
        private static string GetRepositoryPath(XElement entry)
        {
            var relative = (string)entry.Element("relative-url");
            if (string.IsNullOrEmpty(relative))
            {
                var url = (string)entry.Element("url") ?? string.Empty;
                var root = (string)entry.Element("repository")?.Element("root") ?? string.Empty;
                if (!url.StartsWith(root, StringComparison.Ordinal))
                    throw new InvalidOperationException("SVN 저장소 경로를 확인하지 못했습니다.");
                relative = RepositoryRootPrefix + url.Substring(root.Length);
            }

            var path = Uri.UnescapeDataString(relative.Substring(RepositoryRootPrefix.Length)).TrimEnd('/');
            return path.StartsWith("/", StringComparison.Ordinal) ? path : "/" + path;
        }

        /// <summary>
        /// 저장소 경로가 작업 복사본 폴더 아래에 있으면 폴더 기준 상대 경로를, 아니면 null을 반환합니다.
        /// </summary>
        private static string GetRelativePath(string directoryPath, string repositoryPath)
        {
            if (directoryPath == "/")
                return repositoryPath.TrimStart('/');

            var prefix = directoryPath + "/";
            return repositoryPath.StartsWith(prefix, StringComparison.Ordinal) ? repositoryPath.Substring(prefix.Length) : null;
        }

        /// <summary>
        /// SVN 리비전 번호를 읽습니다.
        /// </summary>
        private static long Number(Revision revision) => long.Parse(revision.Id, CultureInfo.InvariantCulture);

        /// <summary>
        /// SVN 로그의 UTC 시각을 로컬 시각으로 바꿉니다.
        /// </summary>
        private static DateTime? ParseDate(string value)
        {
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
                ? date.ToLocalTime()
                : (DateTime?)null;
        }
    }
}
