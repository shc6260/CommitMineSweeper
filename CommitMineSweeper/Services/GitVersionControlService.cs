using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CommitMineSweeper.Helpers;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// Git 작업 트리용 구현입니다. 스테이징 여부와 무관하게 마지막 커밋(HEAD)과 작업 파일을 비교하고,
    /// 추적하지 않는 새 파일도 변경으로 봅니다. 커밋만 하고 push는 하지 않습니다.
    /// </summary>
    internal sealed class GitVersionControlService : IVersionControlService
    {
        private const string GitExecutablePathVariable = "GIT_EXE_PATH";
        private const string GitExecutableName = "git.exe";

        private const string PrefixCommand = "rev-parse --show-prefix";
        private const string VerifyHeadCommand = "rev-parse --verify -q HEAD";
        private const string StatusCommand = "status --porcelain=v1 -z --untracked-files=all --no-renames --ignore-submodules=all -- ";
        internal const string DiffOptions = "diff --no-color --no-ext-diff --no-textconv --no-renames ";
        private const string AddCommand = "add -- ";
        private const string ResetCommand = "reset -q -- ";
        private const string CommitCommand = "commit -F ";

        // 커밋이 하나도 없는 저장소에서 HEAD 대신 비교할 빈 트리입니다.
        internal const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";

        private const string UntrackedStatus = "??";
        private const string AddedThenDeletedStatus = "AD";

        private const int MaxCommandArgumentLength = 30000;
        private const int DefaultTimeoutMilliseconds = 30000;
        private const int CommitTimeoutMilliseconds = 120000;

        public IReadOnlyList<string> GetChangedFilePaths(string workingDirectory)
        {
            var directory = Path.GetFullPath(workingDirectory);
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException("선택한 폴더를 찾을 수 없습니다.");

            return GetStatus(directory).Select(entry => entry.Path).ToArray();
        }

        public string CreateDiff(string path, string workingDirectory, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("diff 대상이 없습니다.", nameof(path));

            path = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(workingDirectory, path));
            var target = SvnDiffService.Quote(path);
            var status = RunGit(StatusCommand + target, workingDirectory, cancellationToken: cancellationToken);
            // --no-index는 차이가 있으면 종료 코드 1을 반환합니다.
            if (status.StartsWith(UntrackedStatus, StringComparison.Ordinal))
            {
                // 전체 경로를 넘기면 diff 헤더에 그대로 이스케이프되어 나오므로 상대 경로를 씁니다.
                var root = Path.GetFullPath(workingDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var relative = path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length) : path;
                return RunGit(DiffOptions + "--no-index -- /dev/null " + SvnDiffService.Quote(relative.Replace('\\', '/')), workingDirectory,
                    decodeDiff: true, allowDifference: true, cancellationToken: cancellationToken);
            }

            var baseRevision = HasHead(workingDirectory) ? "HEAD" : EmptyTree;
            return RunGit(DiffOptions + baseRevision + " -- " + target, workingDirectory,
                decodeDiff: true, cancellationToken: cancellationToken);
        }

        public string Commit(string workingDirectory, IEnumerable<string> paths, string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("커밋 메시지를 입력하세요.", nameof(message));

            var directory = Path.GetFullPath(workingDirectory);
            var targets = paths.Select(path => Path.GetFullPath(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (targets.Length == 0)
                throw new ArgumentException("커밋할 파일을 선택하세요.", nameof(paths));

            var changed = GetStatus(directory).ToDictionary(entry => entry.Path, entry => entry.Status, StringComparer.OrdinalIgnoreCase);
            var missing = targets.FirstOrDefault(target => !changed.ContainsKey(target));
            if (missing != null)
                throw new InvalidOperationException("변경 목록을 다시 불러오세요: " + missing);

            var targetArguments = string.Join(" ", targets.Select(SvnDiffService.Quote));
            if (targetArguments.Length > MaxCommandArgumentLength)
                throw new InvalidOperationException("선택한 파일 경로가 너무 깁니다. 커밋 대상을 줄여 주세요.");

            // 경로를 지정한 커밋은 추적 중인 파일만 받으므로 새 파일은 먼저 추가합니다.
            var untracked = string.Join(" ", targets.Where(target => changed[target] == UntrackedStatus).Select(SvnDiffService.Quote));
            if (untracked.Length != 0)
                RunGit(AddCommand + untracked, directory);

            var messagePath = Path.GetTempFileName();
            var committed = false;
            try
            {
                File.WriteAllText(messagePath, message, new UTF8Encoding(false));
                var output = RunGit(CommitCommand + SvnDiffService.Quote(messagePath) + " -- " + targetArguments,
                    directory, CommitTimeoutMilliseconds);
                committed = true;
                return output;
            }
            catch (TimeoutException ex)
            {
                committed = true; // 결과를 알 수 없으므로 인덱스를 건드리지 않습니다.
                throw new TimeoutException("커밋 완료 여부를 확인할 수 없습니다. Git 로그를 확인한 뒤 다시 시도하세요.", ex);
            }
            finally
            {
                // 커밋이 실패하면 방금 추가한 새 파일을 다시 추적 해제합니다.
                if (!committed && untracked.Length != 0)
                {
                    try { RunGit(ResetCommand + untracked, directory); }
                    catch (InvalidOperationException) { }
                    catch (TimeoutException) { }
                }

                try { File.Delete(messagePath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// 선택한 폴더 아래의 변경 상태와 전체 경로를 가져옵니다.
        /// </summary>
        private static IEnumerable<(string Status, string Path)> GetStatus(string directory)
        {
            // status의 경로는 저장소 루트 기준이라 선택한 폴더까지의 접두사를 떼어 냅니다.
            var prefix = RunGit(PrefixCommand, directory).TrimEnd('\r', '\n');
            var output = RunGit(StatusCommand + ".", directory);
            return output.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(entry => (Status: entry.Substring(0, 2), Path: entry.Substring(3)))
                // 끝이 '/'인 항목은 중첩 저장소 폴더이고, AD는 추가했다가 지워 커밋할 내용이 없는 파일입니다.
                .Where(entry => entry.Status != AddedThenDeletedStatus && !entry.Path.EndsWith("/", StringComparison.Ordinal))
                .Select(entry => (entry.Status, Path.GetFullPath(Path.Combine(directory, entry.Path.Substring(prefix.Length)))))
                .ToArray();
        }

        internal static bool HasHead(string workingDirectory)
        {
            try
            {
                RunGit(VerifyHeadCommand, workingDirectory);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>
        /// Git CLI를 실행하고 출력과 종료 상태를 처리합니다.
        /// </summary>
        internal static string RunGit(string arguments, string workingDirectory, int timeoutMilliseconds = DefaultTimeoutMilliseconds,
            bool decodeDiff = false, bool allowDifference = false, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var startInfo = new ProcessStartInfo
            {
                FileName = FindGitPath(),
                // 한글 파일명이 \ooo 형태로 바뀌지 않게 합니다.
                Arguments = "-c core.quotepath=false " + arguments,
                WorkingDirectory = workingDirectory,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            // 파일명의 *, [ 같은 기호를 패턴으로 해석하지 않게 합니다.
            startInfo.EnvironmentVariables["GIT_LITERAL_PATHSPECS"] = "1";
            startInfo.EnvironmentVariables["GIT_OPTIONAL_LOCKS"] = "0";
            startInfo.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";

            try
            {
                using (var process = Process.Start(startInfo))
                {
                    if (process == null)
                        throw new InvalidOperationException("git.exe 실행에 실패했습니다.");

                    using var job = cancellationToken.CanBeCanceled ? new ReviewProcessJob(process, cancellationToken) : null;
                    var output = decodeDiff
                        ? SvnDiffService.ReadDiffOutputAsync(process.StandardOutput.BaseStream)
                        : process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(timeoutMilliseconds))
                    {
                        if (job != null)
                            job.Stop();
                        else
                            process.Kill();
                        cancellationToken.ThrowIfCancellationRequested();
                        throw new TimeoutException("Git 명령의 대기 시간이 초과되었습니다.");
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0 && !(allowDifference && process.ExitCode == 1))
                    {
                        var errorText = error.GetAwaiter().GetResult();
                        throw new InvalidOperationException(string.IsNullOrWhiteSpace(errorText) ? output.GetAwaiter().GetResult() : errorText);
                    }

                    return output.GetAwaiter().GetResult();
                }
            }
            catch (Win32Exception ex)
            {
                throw new InvalidOperationException(
                    "git.exe를 찾을 수 없습니다. Git for Windows를 설치하거나 GIT_EXE_PATH 환경변수에 git.exe 전체 경로를 지정하세요.",
                    ex);
            }
        }

        /// <summary>
        /// 설정값, PATH, 기본 설치 폴더에서 Git CLI를 검색합니다.
        /// </summary>
        private static string FindGitPath()
        {
            var configured = Environment.GetEnvironmentVariable(GitExecutablePathVariable);
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
                return configured;

            var fromPath = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries)
                .Select(directory => Path.Combine(directory.Trim().Trim('"'), GitExecutableName));
            var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", GitExecutableName);
            return fromPath.Concat(new[] { installed }).FirstOrDefault(File.Exists) ?? GitExecutableName;
        }
    }
}
