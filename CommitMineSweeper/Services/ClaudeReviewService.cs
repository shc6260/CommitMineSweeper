using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CommitMineSweeper.Helpers;
using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Type;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CommitMineSweeper.Services
{
    internal sealed class ClaudeReviewService : AiReviewService
    {
        internal override AiProviderType Provider => AiProviderType.Claude;

        private const int ConnectionTestTimeoutMilliseconds = 120000;
        // 큰 diff를 파일로 넘기면 파일을 하나씩 읽느라 오래 걸리므로 리뷰와 재질문은 넉넉히 기다립니다.
        private const int ReviewTimeoutMilliseconds = 900000;

        /// <summary>
        /// 작업 복사본 밖에 저장한 diff 파일을 읽을 수 있도록 diff 폴더를 읽기 허용 폴더로 추가합니다.
        /// </summary>
        private static string CreateDiffFolderArgument()
        {
            var folder = ReviewDiffFiles.RootDirectory;
            Directory.CreateDirectory(folder);
            return " --add-dir \"" + folder + "\"";
        }

        /// <summary>
        /// Claude CLI를 실행해 진행 메시지와 최종 응답을 읽습니다.
        /// </summary>
        protected override async Task<AiCliReply> ExecuteAsync(string prompt, string directory, AiSessionType sessionType, string sessionId,
            Action<string> sessionStarted, IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = FindCommandPath();
            var connectionTest = sessionType == AiSessionType.None;
            // Only read tools are exposed; unattended reviews cannot approve writes or shell commands.
            var tools = connectionTest ? "" : "Read,Grep,Glob";
            var arguments = "-p --output-format stream-json --verbose" + CreateSessionArguments(sessionType, sessionId) +
                " --permission-mode dontAsk --strict-mcp-config --setting-sources \"\" --disable-slash-commands" +
                " --tools \"" + tools + "\"" + (connectionTest ? "" : " --allowedTools \"Read,Grep,Glob\"" + CreateDiffFolderArgument());
            var isBatch = command.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                command.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
            var startInfo = new ProcessStartInfo
            {
                FileName = isBatch ? "cmd.exe" : command,
                Arguments = isBatch ? "/d /s /c \"\"" + command + "\" " + arguments + "\"" : arguments,
                WorkingDirectory = Directory.Exists(directory) ? directory : Path.GetTempPath(),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var process = Process.Start(startInfo);
            if (process == null)
                throw new InvalidOperationException("Claude CLI 실행에 실패했습니다.");
            using var job = new ReviewProcessJob(process, cancellationToken);
            var outputTask = ReadResponseAsync(process.StandardOutput, connectionTest ? null : sessionStarted, progress);
            var errorTask = process.StandardError.ReadToEndAsync();
            var inputTask = WritePromptAsync(new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)), prompt);
            var exited = await Task.Run(() => process.WaitForExit(connectionTest ? ConnectionTestTimeoutMilliseconds : ReviewTimeoutMilliseconds));
            if (!exited)
            {
                job.Stop();
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException("Claude 응답 시간이 초과되었습니다.");
            }

            var response = await outputTask;
            var error = await errorTask;
            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                var detail = (response.Error + Environment.NewLine + error).Trim();
                throw CreateCliFailure("Claude", string.IsNullOrWhiteSpace(detail) ? "종료 코드 " + process.ExitCode : detail);
            }
            await inputTask;
            if (!string.IsNullOrWhiteSpace(response.Error))
                throw CreateCliFailure("Claude", response.Error);
            return new AiCliReply(response.Text, connectionTest ? null : response.SessionId);
        }

        /// <summary>
        /// 세션 저장, 분기, 이어 가기에 맞는 Claude CLI 인자를 만듭니다.
        /// </summary>
        private static string CreateSessionArguments(AiSessionType sessionType, string sessionId)
        {
            if ((sessionType == AiSessionType.Fork || sessionType == AiSessionType.Resume) && !Guid.TryParse(sessionId, out _))
                throw new ArgumentException("이어 갈 Claude 세션 ID가 올바르지 않습니다.", nameof(sessionId));

            switch (sessionType)
            {
                case AiSessionType.None:
                    return " --no-session-persistence";
                case AiSessionType.Fork:
                    return " --resume " + sessionId + " --fork-session";
                case AiSessionType.Resume:
                    return " --resume " + sessionId;
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// UTF-8로 Claude CLI 표준 입력에 프롬프트를 전달합니다.
        /// </summary>
        private static async Task WritePromptAsync(StreamWriter input, string prompt)
        {
            using (input)
                await input.WriteAsync(prompt);
        }

        private sealed class Response
        {
            /// <summary>
            /// Claude가 반환한 최종 응답입니다.
            /// </summary>
            internal string Text;
            /// <summary>
            /// Claude 응답에서 확인한 오류 상세입니다.
            /// </summary>
            internal string Error;
            /// <summary>
            /// 응답을 만든 Claude 세션 ID입니다.
            /// </summary>
            internal string SessionId;
        }

        /// <summary>
        /// Claude의 스트리밍 JSON에서 진행 정보와 최종 응답을 읽습니다.
        /// </summary>
        private static async Task<Response> ReadResponseAsync(TextReader reader, Action<string> sessionStarted,
            IProgress<ReviewProgressUpdate> progress)
        {
            var response = new Response();
            string line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                try
                {
                    var entry = JObject.Parse(line);
                    // init과 result 이벤트에 세션 ID가 있습니다. 분기하면 새 ID가 옵니다.
                    if (entry["session_id"]?.Type == JTokenType.String)
                    {
                        var id = (string)entry["session_id"];
                        if (!string.Equals(id, response.SessionId, StringComparison.OrdinalIgnoreCase))
                            sessionStarted?.Invoke(id);
                        response.SessionId = id;
                    }

                    if ((string)entry["type"] == "result")
                    {
                        response.Text = (string)entry["result"];
                        if ((bool?)entry["is_error"] == true || (string)entry["subtype"] != "success")
                            response.Error = !string.IsNullOrWhiteSpace(response.Text) ? response.Text
                                : entry["errors"]?.ToString() ?? "리뷰를 완료하지 못했습니다.";
                    }
                    else if ((string)entry["type"] == "assistant" && entry["message"]?["content"] is JArray content)
                    {
                        foreach (var block in content)
                        {
                            var blockType = (string)block["type"];
                            if (blockType == "tool_use")
                                progress?.Report(new ReviewProgressUpdate(DescribeToolUse((string)block["name"], block["input"] as JObject)));
                            else if (blockType == "text" && IsCommentary((string)block["text"]))
                                progress?.Report(new ReviewProgressUpdate(Shorten((string)block["text"])));
                        }
                    }
                }
                catch (JsonException) { /* Non-JSON diagnostics must not stop draining stdout. */ }
                catch (InvalidCastException) { }
                catch (ArgumentException) { }
            }
            return response;
        }

        /// <summary>
        /// 도구 호출을 사람이 읽을 수 있는 진행 문구로 바꿉니다. 예: "> 읽는 중: C:\repo\a.cs"
        /// </summary>
        private static string DescribeToolUse(string name, JObject input)
        {
            switch (name)
            {
                case "Read":
                    return "> 읽는 중: " + (string)input?["file_path"];
                case "Grep":
                    return "> 검색 중: " + (string)input?["pattern"] +
                        (input?["path"] != null ? "  (" + (string)input["path"] + ")" : string.Empty);
                case "Glob":
                    return "> 파일 찾는 중: " + (string)input?["pattern"];
                default:
                    return "> " + name;
            }
        }

        /// <summary>
        /// 중간 설명인지 확인합니다. 최종 응답인 JSON은 진행 문구로 보여 주지 않습니다.
        /// </summary>
        private static bool IsCommentary(string text)
        {
            var trimmed = text?.TrimStart();
            return !string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("{", StringComparison.Ordinal) &&
                   !trimmed.StartsWith("```", StringComparison.Ordinal);
        }

        /// <summary>
        /// AI가 중간에 남긴 설명을 진행 문구로 쓰도록 첫 줄만 짧게 자릅니다.
        /// </summary>
        private static string Shorten(string text)
        {
            var line = text.Trim().Split('\n')[0].Trim();
            return line.Length <= 120 ? line : line.Substring(0, 120) + "…";
        }

        /// <summary>
        /// 앱이 만든 Claude 세션 파일을 지웁니다.
        /// Claude CLI에는 세션 단위 삭제 명령이 없으므로 설정 폴더의 projects 아래에서
        /// 파일명이 정확히 "세션ID.jsonl"인 파일만 찾아 지웁니다. 폴더 이름 규칙에는 의존하지 않습니다.
        /// "claude purge"는 폴더의 Claude 데이터를 통째로 지우므로 쓰지 않습니다.
        /// </summary>
        /// <returns>세션 파일이 남아 있지 않으면 true, 다음에 다시 지워야 하면 false입니다.</returns>
        internal static bool DeleteSession(string sessionId)
        {
            if (!Guid.TryParse(sessionId, out var id))
                return true;

            var configDirectory = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (string.IsNullOrWhiteSpace(configDirectory))
                configDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

            var projects = Path.Combine(configDirectory, "projects");
            if (!Directory.Exists(projects))
                return true;

            var fileName = id.ToString("D") + ".jsonl";
            var deleted = true;
            try
            {
                foreach (var file in Directory.EnumerateFiles(projects, fileName, SearchOption.AllDirectories))
                {
                    if (!string.Equals(Path.GetFileName(file), fileName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        deleted = false;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }

            return deleted;
        }

        /// <summary>
        /// 실행할 Claude CLI 경로를 찾습니다.
        /// </summary>
        private static string FindCommandPath()
        {
            var configured = Environment.GetEnvironmentVariable("CLAUDE_CLI_PATH");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                if (!File.Exists(configured))
                    throw new AiConnectionException(AiConnectionFailureType.CliNotFound,
                        "CLAUDE_CLI_PATH에 지정된 실행 파일을 찾을 수 없습니다: " + configured);
                return configured;
            }
            var native = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
            if (File.Exists(native))
                return native;
            var npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd");
            if (File.Exists(npm))
                return npm;
            var command = FindCommandOnPath("claude.exe", "claude.cmd");
            if (command != null)
                return command;
            throw new AiConnectionException(AiConnectionFailureType.CliNotFound, "Claude CLI 실행 파일을 찾을 수 없습니다.");
        }
    }
}
