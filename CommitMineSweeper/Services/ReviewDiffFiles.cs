using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CommitMineSweeper.Models;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 파일로 저장한 한 번의 리뷰 diff 묶음입니다.
    /// </summary>
    internal sealed class ReviewDiffFileSet
    {
        internal ReviewDiffFileSet(string folder, string index, int fileCount, IReadOnlyDictionary<string, string> targetsByFileName)
        {
            Folder = folder;
            Index = index;
            FileCount = fileCount;
            TargetsByFileName = targetsByFileName;
        }

        /// <summary>diff 파일 이름(예: 0012.diff)별 대상 파일 경로입니다. 진행 표시에서 어떤 파일을 읽는지 보여 줄 때 씁니다.</summary>
        internal IReadOnlyDictionary<string, string> TargetsByFileName { get; }

        /// <summary>diff 파일이 저장된 폴더입니다. 리뷰 결과가 사라질 때 지웁니다.</summary>
        internal string Folder { get; }

        /// <summary>프롬프트에 넣는 TARGET과 diff 파일 경로 목록입니다.</summary>
        internal string Index { get; }

        /// <summary>저장한 diff 파일 수입니다.</summary>
        internal int FileCount { get; }
    }

    /// <summary>
    /// 파일로 넘긴 리뷰의 진행 문구에서 diff 파일 경로를 대상 파일 이름으로 바꾸고, 읽은 diff 파일 수를 붙입니다.
    /// 예: "> 읽는 중: ...\0012.diff" → "diff 읽는 중 (12/160개 확인) · C:\repo\src\a.cs"
    /// </summary>
    internal sealed class DiffFileProgress : IProgress<ReviewProgressUpdate>
    {
        private static readonly Regex DiffFileName = new Regex(@"(\d{4}\.diff)", RegexOptions.Compiled);
        private readonly IProgress<ReviewProgressUpdate> _inner;
        private readonly ReviewDiffFileSet _files;
        private readonly HashSet<string> _read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _gate = new object();

        internal DiffFileProgress(IProgress<ReviewProgressUpdate> inner, ReviewDiffFileSet files)
        {
            _inner = inner;
            _files = files;
        }

        public void Report(ReviewProgressUpdate value)
        {
            var text = value?.Text;
            if (text == null || text.IndexOf(_files.Folder, StringComparison.OrdinalIgnoreCase) < 0)
            {
                _inner?.Report(value);
                return;
            }

            var match = DiffFileName.Match(text);
            if (!match.Success || !_files.TargetsByFileName.TryGetValue(match.Value, out var target))
            {
                _inner?.Report(value);
                return;
            }

            int count;
            lock (_gate)
            {
                _read.Add(match.Value);
                count = _read.Count;
            }

            _inner?.Report(new ReviewProgressUpdate($"diff 읽는 중 ({count}/{_files.FileCount}개 확인) · {target}", value.ItemId));
        }
    }

    /// <summary>
    /// 프롬프트에 넣기에는 너무 큰 diff를 파일로 저장하고, AI가 읽을 목록을 만듭니다.
    /// </summary>
    internal static class ReviewDiffFiles
    {
        /// <summary>프롬프트에 diff를 직접 넣는 최대 글자 수입니다. 넘으면 파일로 전달합니다.</summary>
        internal const int InlineLimit = 600000;

        private const string FolderPrefix = "review-";
        private static readonly TimeSpan StaleAge = TimeSpan.FromDays(1);

        /// <summary>
        /// diff 파일을 저장하는 공용 폴더입니다. Claude CLI가 읽을 수 있도록 실행 시 허용 폴더로 지정합니다.
        /// </summary>
        internal static string RootDirectory => Path.Combine(Path.GetTempPath(), "CommitMineSweeper", "reviews");

        /// <summary>
        /// 파일별 diff를 새 폴더에 하나씩 저장하고, TARGET 경로와 diff 파일 경로를 짝지은 목록을 반환합니다.
        /// 저장 전에 오래된 리뷰 폴더를 정리합니다.
        /// </summary>
        internal static ReviewDiffFileSet Write(IReadOnlyList<KeyValuePair<string, string>> diffs)
        {
            DeleteStale();
            var folder = Path.Combine(RootDirectory, FolderPrefix + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);

            var builder = new StringBuilder();
            var encoding = new UTF8Encoding(false);
            var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < diffs.Count; i++)
            {
                var fileName = (i + 1).ToString("D4", CultureInfo.InvariantCulture) + ".diff";
                var diffPath = Path.Combine(folder, fileName);
                targets[fileName] = diffs[i].Key;
                var text = diffs[i].Value ?? string.Empty;
                File.WriteAllText(diffPath, text, encoding);
                var lineCount = text.Count(character => character == '\n') + 1;
                builder.Append("TARGET: ").AppendLine(diffs[i].Key);
                builder.Append("DIFF_FILE: ").Append(diffPath).Append(" (").Append(lineCount).AppendLine("줄)");
            }

            return new ReviewDiffFileSet(folder, builder.ToString(), diffs.Count, targets);
        }

        /// <summary>
        /// 리뷰가 끝나 더 이상 참조하지 않는 diff 폴더를 지웁니다. 실패해도 리뷰 흐름은 막지 않습니다.
        /// </summary>
        internal static void Delete(string folder)
        {
            if (string.IsNullOrEmpty(folder))
                return;

            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not delete review diff folder {0}: {1}", folder, ex.Message);
            }
        }

        /// <summary>
        /// 앱이 강제로 종료되어 남은 하루 지난 리뷰 폴더를 지웁니다.
        /// </summary>
        private static void DeleteStale()
        {
            if (!Directory.Exists(RootDirectory))
                return;

            foreach (var folder in Directory.GetDirectories(RootDirectory, FolderPrefix + "*"))
            {
                if (DateTime.Now - Directory.GetLastWriteTime(folder) > StaleAge)
                    Delete(folder);
            }
        }
    }
}
