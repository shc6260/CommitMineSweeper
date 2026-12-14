using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using CommitMineSweeper.Helpers;
using System.Xml.Linq;

namespace CommitMineSweeper.Services
{
    public class SvnDiffService
    {
        private const string SvnExecutablePathVariable = "SVN_EXE_PATH";
        private const string SystemPathVariable = "PATH";
        private const string SvnExecutableName = "svn.exe";
        private const string TortoiseSvnDirectoryName = "TortoiseSVN";
        private const string BinaryDirectoryName = "bin";

        private const string InfoCommand = "info -- .";
        private const string StatusCommand = "status --xml --ignore-externals -- .";
        private const string DiffCommand = "diff --internal-diff --depth empty";
        private const string OldTargetOption = " --old ";
        private const string NewTargetOption = " --new ";
        private const string ArgumentSeparator = " -- ";
        private const string PegSeparator = "@";
        private const string BasePegRevision = "@BASE";

        private const string StatusEntryElementName = "entry";
        private const string StatusPathAttributeName = "path";
        private const string WorkingCopyStatusElementName = "wc-status";
        private const string ItemStatusAttributeName = "item";
        private const string PropertyStatusAttributeName = "props";
        private const string ModifiedStatus = "modified";
        private const string AddedStatus = "added";
        private const string DeletedStatus = "deleted";
        private const string ReplacedStatus = "replaced";
        private const string ConflictedStatus = "conflicted";
        private const string NormalStatus = "normal";

        private const int DefaultTimeoutMilliseconds = 30000;
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>
        /// SVN 상태에서 리뷰할 변경 파일의 경로를 추출합니다.
        /// </summary>
        public IReadOnlyList<string> GetChangedFilePaths(string workingDirectory)
        {
            var directory = Path.GetFullPath(workingDirectory);
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException("선택한 폴더를 찾을 수 없습니다.");

            RunSvn(InfoCommand, directory, Encoding.Default);
            var status = RunSvn(StatusCommand, directory, Encoding.UTF8);
            return XDocument.Parse(status).Descendants(StatusEntryElementName)
                .Where(IsChanged)
                .Select(entry => (string)entry.Attribute(StatusPathAttributeName))
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => Path.GetFullPath(Path.Combine(directory, path)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        /// <summary>
        /// SVN 상태 항목이 리뷰할 변경에 해당하는지 확인합니다.
        /// </summary>
        private static bool IsChanged(XElement entry)
        {
            var status = entry.Element(WorkingCopyStatusElementName);
            var item = (string)status?.Attribute(ItemStatusAttributeName);
            var properties = (string)status?.Attribute(PropertyStatusAttributeName);
            return item == ModifiedStatus || item == AddedStatus || item == DeletedStatus ||
                   item == ReplacedStatus || item == ConflictedStatus ||
                   (item == NormalStatus && (properties == ModifiedStatus || properties == ConflictedStatus));
        }

        /// <summary>
        /// 지정한 파일의 SVN diff를 가져옵니다.
        /// </summary>
        public string CreateDiff(string path, string workingDirectory, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("SVN diff 대상이 없습니다.", nameof(path));

            path = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(workingDirectory, path));
            var arguments = path.Contains(PegSeparator)
                ? DiffCommand + OldTargetOption + Quote(path + BasePegRevision) + NewTargetOption + Quote(path + PegSeparator)
                : DiffCommand + ArgumentSeparator + Quote(path);
            return RunSvn(arguments, workingDirectory, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// SVN CLI를 실행하고 출력과 종료 상태를 처리합니다.
        /// </summary>
        internal static string RunSvn(string arguments, string workingDirectory, Encoding outputEncoding = null,
            int timeoutMilliseconds = DefaultTimeoutMilliseconds, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var svnPath = FindSvnPath();
            var startInfo = new ProcessStartInfo
            {
                FileName = svnPath,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = outputEncoding ?? Encoding.Default,
                StandardErrorEncoding = Encoding.Default
            };

            if (!string.IsNullOrWhiteSpace(workingDirectory))
                startInfo.WorkingDirectory = workingDirectory;

            try
            {
                using (var process = Process.Start(startInfo))
                {
                    if (process == null)
                        throw new InvalidOperationException("svn.exe 실행에 실패했습니다.");

                    using var job = cancellationToken.CanBeCanceled ? new ReviewProcessJob(process, cancellationToken) : null;
                    var output = outputEncoding == null
                        ? ReadDiffOutputAsync(process.StandardOutput.BaseStream)
                        : process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(timeoutMilliseconds))
                    {
                        if (job != null)
                            job.Stop();
                        else
                            process.Kill();
                        cancellationToken.ThrowIfCancellationRequested();
                        throw new TimeoutException("SVN 명령의 대기 시간이 초과되었습니다.");
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException(error.GetAwaiter().GetResult());

                    return output.GetAwaiter().GetResult();
                }
            }
            catch (Win32Exception ex)
            {
                throw new InvalidOperationException(
                    "svn.exe를 찾을 수 없습니다. TortoiseSVN 설치 시 'command line client tools'를 추가하거나 SVN_EXE_PATH 환경변수에 svn.exe 전체 경로를 지정하세요.",
                    ex);
            }
        }

        /// <summary>
        /// SVN diff의 표준 출력 바이트를 읽고 문자열로 변환합니다.
        /// </summary>
        private static async Task<string> ReadDiffOutputAsync(Stream stream)
        {
            using (var buffer = new MemoryStream())
            {
                await stream.CopyToAsync(buffer).ConfigureAwait(false);
                return DecodeDiff(buffer.ToArray());
            }
        }

        /// <summary>
        /// 표준 출력 바이트에 맞는 인코딩으로 SVN diff를 해석합니다.
        /// </summary>
        private static string DecodeDiff(byte[] bytes)
        {
            var offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            try
            {
                return StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes, offset, bytes.Length - offset);
            }
        }

        /// <summary>
        /// 설정값, PATH, 설치 폴더에서 SVN CLI를 검색합니다.
        /// </summary>
        private static string FindSvnPath()
        {
            var configured = Environment.GetEnvironmentVariable(SvnExecutablePathVariable);
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
                return configured;

            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), TortoiseSvnDirectoryName, BinaryDirectoryName, SvnExecutableName),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), TortoiseSvnDirectoryName, BinaryDirectoryName, SvnExecutableName)
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            var pathValue = Environment.GetEnvironmentVariable(SystemPathVariable) ?? string.Empty;
            foreach (var path in pathValue.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;

                var candidate = Path.Combine(path.Trim(), SvnExecutableName);
                if (File.Exists(candidate))
                    return candidate;
            }

            return SvnExecutableName;
        }

        /// <summary>
        /// SVN CLI에 넘길 값에 큰따옴표를 붙입니다.
        /// </summary>
        internal static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
