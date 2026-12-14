using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using CommitMineSweeper.Helpers;

namespace CommitMineSweeper.Services
{
    internal sealed class CodexReviewService : AiReviewService
    {
        private const int TimeoutMilliseconds = 120000;
        private const string CodexCliPathVariable = "CODEX_CLI_PATH";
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
        private const string CodexExecOptions = "exec --skip-git-repo-check --sandbox read-only --ephemeral --json";
        private const string WorkingDirectoryOption = " -C ";
        private const string LastMessageOption = " --output-last-message ";
        private const string StandardInputOption = " -";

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

        /// <summary>
        /// Codex 리뷰에 사용할 임시 파일을 준비하고 최종 결과를 읽습니다.
        /// </summary>
        protected override async Task<string> ExecuteAsync(string prompt, string workingCopyPath, bool connectionTest,
            IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var promptPath = connectionTest ? Path.Combine(workingCopyPath, "prompt.txt") : CreatePromptPath();
            var outputPath = connectionTest ? Path.Combine(workingCopyPath, "result.txt") : CreateOutputPath();
            File.WriteAllText(promptPath, prompt, new UTF8Encoding(false));
            await RunCodexAsync(promptPath, outputPath, workingCopyPath, progress, cancellationToken);
            return File.Exists(outputPath) ? File.ReadAllText(outputPath, Encoding.UTF8) : string.Empty;
        }

        /// <summary>
        /// Codex 프로세스를 실행하고 출력, 취소, 종료 상태를 처리합니다.
        /// </summary>
        private static async Task RunCodexAsync(string promptPath, string outputPath, string workingCopyPath,
            IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var codexCommandPath = FindCodexCommandPath();
            var codexArguments = BuildCodexArguments(outputPath, workingCopyPath);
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
                var outputTask = ReadProgressAsync(process.StandardOutput, progress);
                var errorTask = process.StandardError.ReadToEndAsync();

                var exited = await Task.Run(() => process.WaitForExit(TimeoutMilliseconds));
                if (!exited)
                {
                    job.Stop();
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new TimeoutException("Codex 리뷰 시간이 초과되었습니다.");
                }

                var output = await outputTask;
                var error = await errorTask;
                cancellationToken.ThrowIfCancellationRequested();

                if (process.ExitCode != 0 || !string.IsNullOrWhiteSpace(output))
                {
                    var message = (output + Environment.NewLine + error).Trim();
                    throw CreateCliFailure("Codex",
                        (string.IsNullOrWhiteSpace(message) ? "종료 코드 " + process.ExitCode : message));
                }
            }
        }

        /// <summary>
        /// Codex JSON 이벤트에서 진행 상태를 보고하고 출력 내용을 수집합니다.
        /// </summary>
        private static async Task<string> ReadProgressAsync(TextReader output, IProgress<ReviewProgressUpdate> progress)
        {
            string line, error = null, pendingMessage = null;
            while ((line = await output.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                try
                {
                    var entry = JObject.Parse(line);
                    var eventType = (string)entry[TypeField];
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
            return error;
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
        /// 작업 폴더와 결과 파일을 포함해 Codex 실행 인자를 구성합니다.
        /// </summary>
        private static string BuildCodexArguments(string outputPath, string workingCopyPath)
        {
            var builder = new StringBuilder();
            builder.Append(CodexExecOptions);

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
            return Path.Combine(dir, ReviewFilePrefix + DateTime.Now.ToString(ReviewFileTimestampFormat) + ReviewFileExtension);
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
            return Path.Combine(dir, PromptFilePrefix + DateTime.Now.ToString(ReviewFileTimestampFormat) + ReviewFileExtension);
        }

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
