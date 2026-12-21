using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using CommitMineSweeper.Helpers;

namespace CommitMineSweeper.Services
{
    internal sealed class CodexReviewService : AiReviewService
    {
        internal override AiProviderType Provider => AiProviderType.Codex;

        private const int TimeoutMilliseconds = 120000;
        // 큰 diff를 파일로 넘기면 파일을 하나씩 읽느라 오래 걸리므로 리뷰와 재질문은 넉넉히 기다립니다.
        private const int ReviewTimeoutMilliseconds = 900000;
        private const int DeleteTimeoutMilliseconds = 15000;
        private const string CodexCliPathVariable = "CODEX_CLI_PATH";
        private const string CodexHomeVariable = "CODEX_HOME";
        private const string CommandShell = "cmd.exe";
        private const string CommandShellOptions = "/d /s /c ";
        private const string CodexExecutableName = "codex.exe";
        private const string CodexCommandName = "codex.cmd";
        private const string NpmDirectoryName = "npm";
        private const string OpenAiDirectoryName = "OpenAI";
        private const string DesktopCodexDirectoryName = "Codex";
        private const string BinaryDirectoryName = "bin";
        private const string AppDataDirectoryName = "CommitMineSweeper";
        private const string ReviewDataDirectoryName = "codex";
        private const string PromptFilePrefix = "prompt-";
        private const string ReviewFilePrefix = "review-";
        private const string ReviewFileExtension = ".txt";
        private const string ReviewFileTimestampFormat = "yyyyMMdd-HHmmss";
        private const string CodexExecOptions = "exec --skip-git-repo-check --sandbox read-only --json";
        private const string EphemeralOption = " --ephemeral";
        // fork와 resume은 --sandbox를 받지 않으므로 설정 덮어쓰기로 읽기 전용을 지정합니다.
        private const string CodexForkOptions = "exec fork --skip-git-repo-check -c sandbox_mode=read-only --json";
        private const string CodexResumeOptions = "exec resume --skip-git-repo-check -c sandbox_mode=read-only --json";
        private const string WorkingDirectoryOption = " -C ";
        private const string LastMessageOption = " --output-last-message ";
        private const string StandardInputOption = " -";

        private const string ThreadStartedEvent = "thread.started";
        private const string ItemStartedEvent = "item.started";
        private const string ItemCompletedEvent = "item.completed";
        private const string ErrorEvent = "error";
        private const string TurnFailedEvent = "turn.failed";
        private const string AgentMessageItem = "agent_message";
        private const string CommandExecutionItem = "command_execution";
        private const string FailedItemStatus = "failed";

        private const string TypeField = "type";
        private const string MessageField = "message";
        private const string ErrorField = "error";
        private const string ItemField = "item";
        private const string TextField = "text";
        private const string CommandField = "command";
        private const string StatusField = "status";
        private const string ExitCodeField = "exit_code";
        private const string IdField = "id";
        private const string ThreadIdField = "thread_id";

        /// <summary>
        /// Codex 리뷰에 사용할 임시 파일을 준비하고 최종 결과를 읽습니다.
        /// </summary>
        protected override async Task<AiCliReply> ExecuteAsync(string prompt, string workingCopyPath, AiSessionType sessionType, string sessionId,
            Action<string> sessionStarted, IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var connectionTest = sessionType == AiSessionType.None;
            var promptPath = connectionTest ? Path.Combine(workingCopyPath, "prompt.txt") : CreatePromptPath();
            var outputPath = connectionTest ? Path.Combine(workingCopyPath, "result.txt") : CreateOutputPath();
            File.WriteAllText(promptPath, prompt, new UTF8Encoding(false));
            var threadId = await RunCodexAsync(promptPath, outputPath, workingCopyPath, sessionType, sessionId,
                connectionTest ? null : sessionStarted, progress, cancellationToken);
            var text = File.Exists(outputPath) ? File.ReadAllText(outputPath, Encoding.UTF8) : string.Empty;
            return new AiCliReply(text, connectionTest ? null : threadId);
        }

        /// <summary>
        /// Codex 프로세스를 실행하고 출력, 취소, 종료 상태를 처리합니다. 실행한 세션 ID를 반환합니다.
        /// </summary>
        private static async Task<string> RunCodexAsync(string promptPath, string outputPath, string workingCopyPath,
            AiSessionType sessionType, string sessionId, Action<string> sessionStarted, IProgress<ReviewProgressUpdate> progress,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var codexCommandPath = FindCodexCommandPath();
            var codexArguments = BuildCodexArguments(outputPath, workingCopyPath, sessionType, sessionId);
            var commandLine = Quote(codexCommandPath) + " " + codexArguments + " < " + Quote(promptPath);
            var startInfo = new ProcessStartInfo
            {
                FileName = CommandShell,
                Arguments = CommandShellOptions + QuoteForCmd(commandLine),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            if (!string.IsNullOrWhiteSpace(workingCopyPath) && Directory.Exists(workingCopyPath))
                startInfo.WorkingDirectory = workingCopyPath;

            using (var process = Process.Start(startInfo))
            {
                if (process == null)
                    throw new InvalidOperationException("Codex CLI 실행에 실패했습니다.");

                using var job = new ReviewProcessJob(process, cancellationToken);
                var outputTask = ReadProgressAsync(process.StandardOutput, sessionStarted, progress);
                var errorTask = process.StandardError.ReadToEndAsync();

                var timeout = sessionType == AiSessionType.None ? TimeoutMilliseconds : ReviewTimeoutMilliseconds;
                var exited = await Task.Run(() => process.WaitForExit(timeout));
                if (!exited)
                {
                    job.Stop();
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new TimeoutException("Codex 리뷰 시간이 초과되었습니다.");
                }

                var (output, threadId) = await outputTask;
                var error = await errorTask;
                cancellationToken.ThrowIfCancellationRequested();

                if (process.ExitCode != 0 || !string.IsNullOrWhiteSpace(output))
                {
                    var message = (output + Environment.NewLine + error).Trim();
                    throw CreateCliFailure("Codex",
                        (string.IsNullOrWhiteSpace(message) ? "종료 코드 " + process.ExitCode : message));
                }

                return threadId;
            }
        }

        /// <summary>
        /// Codex JSON 이벤트에서 진행 상태를 보고하고 오류 내용과 세션 ID를 수집합니다.
        /// </summary>
        private static async Task<(string Error, string ThreadId)> ReadProgressAsync(TextReader output, Action<string> sessionStarted,
            IProgress<ReviewProgressUpdate> progress)
        {
            string line, error = null, pendingMessage = null, threadId = null;
            while ((line = await output.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                try
                {
                    var entry = JObject.Parse(line);
                    var eventType = (string)entry[TypeField];
                    if (eventType == ThreadStartedEvent)
                    {
                        var startedId = (string)entry[ThreadIdField];
                        if (!string.IsNullOrWhiteSpace(startedId))
                        {
                            threadId = startedId;
                            sessionStarted?.Invoke(startedId);
                        }
                        continue;
                    }

                    if (eventType == ErrorEvent || eventType == TurnFailedEvent)
                    {
                        error = (string)entry[MessageField] ?? (string)(entry[ErrorField] as JObject)?[MessageField] ?? error;
                        continue;
                    }

                    if (eventType != ItemStartedEvent && eventType != ItemCompletedEvent)
                        continue;
                    if (!(entry[ItemField] is JObject item))
                        continue;

                    var completed = eventType == ItemCompletedEvent;
                    var itemType = (string)item[TypeField];
                    if (itemType == AgentMessageItem && completed)
                    {
                        // Show commentary only when another operation follows it.
                        pendingMessage = (string)item[TextField];
                    }
                    else if (itemType == CommandExecutionItem)
                    {
                        if (!string.IsNullOrWhiteSpace(pendingMessage))
                        {
                            progress?.Report(new ReviewProgressUpdate(pendingMessage));
                            pendingMessage = null;
                        }

                        var command = (string)item[CommandField];
                        if (string.IsNullOrWhiteSpace(command))
                            continue;

                        var failed = (string)item[StatusField] == FailedItemStatus || (int.TryParse((string)item[ExitCodeField], out var code) && code != 0);
                        var status = !completed ? "실행 중" : failed ? "실패" : "완료";
                        progress?.Report(new ReviewProgressUpdate("> " + command + "  ·  " + status, (string)item[IdField]));
                    }
                }
                catch (JsonReaderException)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        error = line;
                }
                catch (InvalidCastException)
                {
                    // An unexpected event shape must not stop the stdout reader.
                }
                catch (ArgumentException)
                {
                    // Ignore fields whose JSON types do not match the event format.
                }
            }
            return (error, threadId);
        }

        /// <summary>
        /// 앱이 만든 Codex 세션을 공식 delete 명령으로 지웁니다.
        /// 명령이 실패해도 세션 파일이 남아 있지 않으면 지워진 것으로 봅니다.
        /// </summary>
        /// <returns>세션이 남아 있지 않으면 true, 다음에 다시 지워야 하면 false입니다.</returns>
        internal static bool DeleteSession(string sessionId)
        {
            if (!Guid.TryParse(sessionId, out var id))
                return true;

            var normalizedId = id.ToString("D");
            try
            {
                var commandLine = Quote(FindCodexCommandPath()) + " delete --force " + normalizedId;
                var startInfo = new ProcessStartInfo
                {
                    FileName = CommandShell,
                    Arguments = CommandShellOptions + QuoteForCmd(commandLine),
                    CreateNoWindow = true,
                    UseShellExecute = false
                };

                using var timeout = new CancellationTokenSource(DeleteTimeoutMilliseconds);
                using var process = Process.Start(startInfo);
                if (process != null)
                {
                    using var job = new ReviewProcessJob(process, timeout.Token);
                    if (process.WaitForExit(DeleteTimeoutMilliseconds) && process.ExitCode == 0)
                        return true;
                }
            }
            catch (Exception ex) when (ex is AiConnectionException || ex is System.ComponentModel.Win32Exception ||
                ex is InvalidOperationException || ex is IOException)
            {
                // 아래에서 세션 파일이 남았는지 확인해 다음 실행에 다시 지울지 정합니다.
            }

            return !SessionFileExists(normalizedId);
        }

        /// <summary>
        /// CODEX_HOME의 세션 폴더에 해당 ID로 끝나는 세션 파일이 있는지 확인합니다.
        /// </summary>
        private static bool SessionFileExists(string sessionId)
        {
            var home = Environment.GetEnvironmentVariable(CodexHomeVariable);
            if (string.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");

            try
            {
                return new[] { "sessions", "archived_sessions" }
                    .Select(folder => Path.Combine(home, folder))
                    .Where(Directory.Exists)
                    .Any(folder => Directory.EnumerateFiles(folder, "*-" + sessionId + ".jsonl", SearchOption.AllDirectories).Any());
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // 확인할 수 없으면 남아 있다고 보고 다음 실행에 다시 지웁니다.
                return true;
            }
        }

        /// <summary>
        /// 설정과 설치 위치를 확인해 실행할 Codex CLI를 찾습니다.
        /// </summary>
        private static string FindCodexCommandPath()
        {
            var configured = Environment.GetEnvironmentVariable(CodexCliPathVariable);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                if (!File.Exists(configured))
                    throw new AiConnectionException(AiConnectionFailureType.CliNotFound,
                        "CODEX_CLI_PATH에 지정된 실행 파일을 찾을 수 없습니다: " + configured);
                return configured;
            }

            var desktopCodex = FindDesktopCodexExe();
            if (!string.IsNullOrWhiteSpace(desktopCodex))
                return desktopCodex;

            var npmCodex = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                NpmDirectoryName,
                CodexCommandName);

            if (File.Exists(npmCodex))
                return npmCodex;

            var command = FindCommandOnPath(CodexExecutableName, CodexCommandName);
            if (command != null)
                return command;
            throw new AiConnectionException(AiConnectionFailureType.CliNotFound, "Codex CLI 실행 파일을 찾을 수 없습니다.");
        }

        /// <summary>
        /// Codex 데스크톱 앱 설치 폴더에서 CLI를 찾습니다.
        /// </summary>
        private static string FindDesktopCodexExe()
        {
            var binRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                OpenAiDirectoryName,
                DesktopCodexDirectoryName,
                BinaryDirectoryName);

            if (!Directory.Exists(binRoot))
                return null;

            string newest = null;
            DateTime newestWriteTime = DateTime.MinValue;

            foreach (var filePath in Directory.GetFiles(binRoot, CodexExecutableName, SearchOption.AllDirectories))
            {
                var writeTime = File.GetLastWriteTime(filePath);
                if (writeTime <= newestWriteTime)
                    continue;

                newest = filePath;
                newestWriteTime = writeTime;
            }

            return newest;
        }

        /// <summary>
        /// 작업 폴더, 결과 파일, 세션 방식을 반영해 Codex 실행 인자를 구성합니다.
        /// </summary>
        private static string BuildCodexArguments(string outputPath, string workingCopyPath, AiSessionType sessionType, string sessionId)
        {
            var builder = new StringBuilder();
            if (sessionType == AiSessionType.Fork || sessionType == AiSessionType.Resume)
            {
                if (!Guid.TryParse(sessionId, out _))
                    throw new ArgumentException("이어 갈 Codex 세션 ID가 올바르지 않습니다.", nameof(sessionId));

                // fork와 resume은 -C를 받지 않으므로 작업 폴더는 프로세스 작업 디렉터리로 지정합니다.
                builder.Append(sessionType == AiSessionType.Fork ? CodexForkOptions : CodexResumeOptions);
                builder.Append(LastMessageOption);
                builder.Append(Quote(outputPath));
                builder.Append(' ');
                builder.Append(sessionId);
                builder.Append(StandardInputOption);
                return builder.ToString();
            }

            builder.Append(CodexExecOptions);
            if (sessionType == AiSessionType.None)
                builder.Append(EphemeralOption);

            if (!string.IsNullOrWhiteSpace(workingCopyPath) && Directory.Exists(workingCopyPath))
            {
                builder.Append(WorkingDirectoryOption);
                builder.Append(Quote(workingCopyPath));
            }

            builder.Append(LastMessageOption);
            builder.Append(Quote(outputPath));
            builder.Append(StandardInputOption);

            return builder.ToString();
        }

        /// <summary>
        /// Codex 리뷰 결과를 받을 임시 파일 경로를 만듭니다.
        /// </summary>
        private static string CreateOutputPath()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDataDirectoryName,
                ReviewDataDirectoryName);

            Directory.CreateDirectory(dir);
            return Path.Combine(dir, ReviewFilePrefix + CreateFileStamp() + ReviewFileExtension);
        }

        /// <summary>
        /// Codex에 전달할 프롬프트의 임시 파일 경로를 만듭니다.
        /// </summary>
        private static string CreatePromptPath()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDataDirectoryName,
                ReviewDataDirectoryName);

            Directory.CreateDirectory(dir);
            return Path.Combine(dir, PromptFilePrefix + CreateFileStamp() + ReviewFileExtension);
        }

        /// <summary>
        /// 같은 초에 여러 재질문을 보내도 임시 파일이 겹치지 않도록 시각과 임의 값을 붙입니다.
        /// </summary>
        private static string CreateFileStamp()
            => DateTime.Now.ToString(ReviewFileTimestampFormat) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        /// <summary>
        /// 프로세스 인자에 넣을 값을 큰따옴표로 감쌉니다.
        /// </summary>
        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        /// <summary>
        /// cmd를 통해 전달할 값을 인자 형식에 맞게 감쌉니다.
        /// </summary>
        private static string QuoteForCmd(string value)
        {
            return "\"" + value + "\"";
        }
    }
}
