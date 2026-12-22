using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// Git 커밋 이력 구현입니다. 연속 범위가 분명하도록 첫 번째 부모를 따라가며,
    /// 병합 커밋은 병합으로 들어온 변경 전체를 보여 줍니다.
    /// </summary>
    internal sealed class GitHistoryService : IRevisionHistoryService
    {
        // 해시, 부모, 작성자, 시각(유닉스 초), 메시지를 0x1f로 나눕니다.
        private const string LogCommand = "log --first-parent -z --format=%H%x1f%P%x1f%an%x1f%at%x1f%B -n {0} {1} -- .";
        private const string NameStatusCommand = "diff --name-status -z --no-renames --ignore-submodules=all --relative {0} {1}";
        // 병합이나 rebase 없이 앞으로 당길 수 있을 때만 받습니다.
        private const string PullCommand = "pull --ff-only --no-rebase --no-autostash";

        private const char FieldSeparator = '\x1f';
        private const int ShortHashLength = 8;
        private const int HistoryTimeoutMilliseconds = 120000;
        private const int UpdateTimeoutMilliseconds = 600000;

        public (IReadOnlyList<Revision> Revisions, bool HasMore) GetRevisions(string workingDirectory, int limit, Revision olderThan = null)
        {
            if (olderThan == null ? !GitVersionControlService.HasHead(workingDirectory) : olderThan.ParentId == null)
                return (Array.Empty<Revision>(), false);

            var log = GitVersionControlService.RunGit(
                string.Format(CultureInfo.InvariantCulture, LogCommand, limit + 1, olderThan?.ParentId ?? "HEAD"),
                workingDirectory, HistoryTimeoutMilliseconds);
            var revisions = log.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(ParseRevision)
                .ToArray();
            return (revisions.Take(limit).ToArray(), revisions.Length > limit);
        }

        public IReadOnlyList<RevisionChange> GetChangedFiles(string workingDirectory, RevisionRange range)
        {
            var directory = Path.GetFullPath(workingDirectory);
            var fields = GitVersionControlService.RunGit(
                    string.Format(CultureInfo.InvariantCulture, NameStatusCommand, BaseOf(range), range.To.Id),
                    directory, HistoryTimeoutMilliseconds)
                .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);

            // 출력은 "상태\0경로\0"의 반복입니다.
            var changes = new List<RevisionChange>();
            for (var index = 0; index + 1 < fields.Length; index += 2)
            {
                var action = fields[index] == "A" || fields[index] == "D" ? fields[index] : "M";
                var relative = fields[index + 1];
                changes.Add(new RevisionChange(Path.GetFullPath(Path.Combine(directory, relative)), relative, action, 0));
            }

            return changes.OrderBy(change => change.LocalPath, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public string CreateDiff(RevisionChange change, RevisionRange range, string workingDirectory,
            CancellationToken cancellationToken = default) =>
            GitVersionControlService.RunGit(
                GitVersionControlService.DiffOptions + BaseOf(range) + " " + range.To.Id + " -- " + SvnDiffService.Quote(change.RepositoryPath),
                workingDirectory, decodeDiff: true, cancellationToken: cancellationToken);

        public string Update(string workingDirectory) =>
            GitVersionControlService.RunGit(PullCommand, workingDirectory, UpdateTimeoutMilliseconds);

        /// <summary>범위 직전 상태입니다. 첫 커밋을 포함하면 빈 트리와 비교합니다.</summary>
        private static string BaseOf(RevisionRange range) => range.From.ParentId ?? GitVersionControlService.EmptyTree;

        private static Revision ParseRevision(string entry)
        {
            var fields = entry.Split(new[] { FieldSeparator }, 5);
            var parent = fields[1].Split(' ')[0];
            var date = long.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime
                : (DateTime?)null;
            return new Revision(fields[0], fields[0].Substring(0, ShortHashLength), fields[2], date, fields[4],
                parent.Length == 0 ? null : parent);
        }
    }
}
