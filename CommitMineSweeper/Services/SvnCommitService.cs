using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CommitMineSweeper.Services
{
    public class SvnCommitService
    {
        private const string InfoCommand = "info --xml -- ";
        private const string CommitCommand = "commit --non-interactive --depth empty --encoding UTF-8 --file ";
        private const string TargetSeparator = " -- ";
        private const string PegSeparator = "@";

        private const string InfoEntryElementName = "entry";
        private const string NodeKindAttributeName = "kind";
        private const string FileNodeKind = "file";

        private const int MaxCommandArgumentLength = 30000;
        private const int CommitTimeoutMilliseconds = 120000;

        /// <summary>
        /// 대상 경로를 검증하고 필요한 상위 추가 폴더를 포함해 SVN 커밋을 실행합니다.
        /// </summary>
        public string Commit(string workingDirectory, IEnumerable<string> paths, string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("커밋 메시지를 입력하세요.", nameof(message));

            var directory = Path.GetFullPath(workingDirectory);
            var targets = paths.Select(path => Path.GetFullPath(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (targets.Length == 0)
                throw new ArgumentException("커밋할 파일을 선택하세요.", nameof(paths));

            var changed = new HashSet<string>(new SvnDiffService().GetChangedFilePaths(directory), StringComparer.OrdinalIgnoreCase);
            foreach (var target in targets)
            {
                if (!changed.Contains(target))
                    throw new InvalidOperationException("변경 목록을 다시 불러오세요: " + target);

                var info = SvnDiffService.RunSvn(InfoCommand + QuoteTarget(target), directory, Encoding.UTF8);
                if ((string)XDocument.Parse(info).Root.Element(InfoEntryElementName)?.Attribute(NodeKindAttributeName) != FileNodeKind)
                    throw new InvalidOperationException("폴더 변경은 TortoiseSVN에서 커밋하세요: " + target);
            }

            var commitTargets = new HashSet<string>(targets, StringComparer.OrdinalIgnoreCase);
            var checkedParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var target in targets)
            {
                var parent = Path.GetDirectoryName(target);
                while (parent != null && checkedParents.Add(parent))
                {
                    var info = SvnDiffService.RunSvn(InfoCommand + QuoteTarget(parent), directory, Encoding.UTF8);
                    var workingCopyInfo = XDocument.Parse(info).Root.Element(InfoEntryElementName)?.Element("wc-info");
                    if ((string)workingCopyInfo?.Element("schedule") != "add")
                        break;

                    // A copied directory can implicitly commit unselected descendants even at depth empty.
                    if (workingCopyInfo.Element("copy-from-url") != null)
                        throw new InvalidOperationException("복사된 신규 부모 폴더는 TortoiseSVN에서 확인 후 커밋하세요: " + parent);

                    commitTargets.Add(parent);
                    parent = Path.GetDirectoryName(parent);
                }
            }

            var messagePath = Path.GetTempFileName();
            try
            {
                File.WriteAllText(messagePath, message, new UTF8Encoding(false));
                var arguments = CommitCommand + SvnDiffService.Quote(messagePath) +
                    TargetSeparator + string.Join(" ", commitTargets.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).Select(QuoteTarget));
                if (arguments.Length > MaxCommandArgumentLength)
                    throw new InvalidOperationException("선택한 파일 경로가 너무 깁니다. 커밋 대상을 줄여 주세요.");

                return SvnDiffService.RunSvn(arguments, directory, timeoutMilliseconds: CommitTimeoutMilliseconds);
            }
            catch (TimeoutException ex)
            {
                throw new TimeoutException("커밋 완료 여부를 확인할 수 없습니다. SVN 로그를 확인한 뒤 다시 시도하세요.", ex);
            }
            finally
            {
                try { File.Delete(messagePath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// SVN이 파일명 속 기호를 리비전 구분자로 처리하지 않도록 경로를 인용합니다.
        /// </summary>
        private static string QuoteTarget(string path) =>
            SvnDiffService.Quote(path.Contains(PegSeparator) ? path + PegSeparator : path);
    }
}
