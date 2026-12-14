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
        /// <summary>
        /// Claude CLI를 실행해 진행 메시지와 최종 응답을 읽습니다.
        /// </summary>
        protected override async Task<string> ExecuteAsync(string prompt, string directory, bool connectionTest,
            IProgress<ReviewProgressUpdate> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = FindCommandPath();
            // Only read tools are exposed; unattended reviews cannot approve writes or shell commands.
            var tools = connectionTest ? "" : "Read,Grep,Glob";
            var arguments = "-p --output-format stream-json --verbose --no-session-persistence" +
                " --permission-mode dontAsk --strict-mcp-config --setting-sources \"\" --disable-slash-commands" +
                " --tools \"" + tools + "\"" + (connectionTest ? "" : " --allowedTools \"Read,Grep,Glob\"");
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
            var outputTask = ReadResponseAsync(process.StandardOutput, progress);
            var errorTask = process.StandardError.ReadToEndAsync();
            var inputTask = WritePromptAsync(new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)), prompt);
            var exited = await Task.Run(() => process.WaitForExit(120000));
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
            return response.Text;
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
        }

        /// <summary>
        /// Claude의 스트리밍 JSON에서 진행 정보와 최종 응답을 읽습니다.
        /// </summary>
        private static async Task<Response> ReadResponseAsync(TextReader reader, IProgress<ReviewProgressUpdate> progress)
        {
            var response = new Response();
            string line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                try
                {
                    var entry = JObject.Parse(line);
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
                            if ((string)block["type"] == "tool_use")
                                progress?.Report(new ReviewProgressUpdate("> " + (string)block["name"] + " · 소스 확인 중"));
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
