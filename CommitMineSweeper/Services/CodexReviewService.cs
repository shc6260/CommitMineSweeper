using CommitMineSweeper.Models;
using CommitMineSweeper.Models.Dto;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CommitMineSweeper.Services
{
    public class CodexReviewService
    {
        private const int TimeoutMilliseconds = 120000;
        private const string CodexCliPathVariable = "CODEX_CLI_PATH";
        private const string CommandShell = "cmd.exe";
        private const string CommandShellOptions = "/d /c ";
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
        private const string CodexExecOptions = "exec --skip-git-repo-check --sandbox read-only --ephemeral";
        private const string WorkingDirectoryOption = " -C ";
        private const string LastMessageOption = " --output-last-message ";
        private const string StandardInputOption = " -";
        private const string DecisionAllowed = "Allowed";
        private const string DecisionBlocked = "Blocked";
        private const string DecisionNeedsConfirmation = "NeedsConfirmation";
        private const string RiskLow = "Low";
        private const string RiskNeedsReview = "NeedsReview";
        private const string MarkdownFence = "```";

        public async Task<ReviewResult> ReviewAsync(string diffText, string workingCopyPath)
        {
            if (string.IsNullOrWhiteSpace(diffText))
                return CreateEmptyDiffResult();

            var prompt = CodexReviewPrompt.Create(diffText);
            var promptPath = CreatePromptPath();
            var outputPath = CreateOutputPath();

            File.WriteAllText(promptPath, prompt, new UTF8Encoding(false));

            await RunCodexAsync(promptPath, outputPath, workingCopyPath);

            var reviewText = File.Exists(outputPath) ? File.ReadAllText(outputPath, Encoding.UTF8) : string.Empty;

            if (string.IsNullOrWhiteSpace(reviewText))
                throw new InvalidOperationException("Codex 리뷰 결과가 비어 있습니다.");

            return ParseReviewResult(reviewText);
        }

        private static ReviewResult CreateEmptyDiffResult()
        {
            var result = new ReviewResult
            {
                CommitDecision = DecisionAllowed,
                RiskLevel = RiskLow,
                Summary = "선택된 파일에 diff 내용이 없습니다.",
                RawText = string.Empty
            };

            result.Issues.Add("리뷰할 변경 내용이 없습니다.");
            result.Recommendations.Add("TortoiseSVN에서 선택된 파일과 변경 상태를 다시 확인하세요.");

            return result;
        }

        private static async Task RunCodexAsync(string promptPath, string outputPath, string workingCopyPath)
        {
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

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();

                var exited = await Task.Run(() => process.WaitForExit(TimeoutMilliseconds));
                if (!exited)
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                    }

                    throw new TimeoutException("Codex 리뷰 시간이 초과되었습니다.");
                }

                var output = await outputTask;
                var error = await errorTask;

                if (process.ExitCode != 0)
                {
                    var message = string.IsNullOrWhiteSpace(error) ? output : error;
                    throw new InvalidOperationException("Codex CLI 실행 실패: " + message);
                }
            }
        }

        private static ReviewResult ParseReviewResult(string reviewText)
        {
            var json = ExtractJson(reviewText);

            try
            {
                var dto = JsonConvert.DeserializeObject<ReviewResponseDto>(json);
                if (dto == null ||
                    string.IsNullOrWhiteSpace(dto.Summary) ||
                    (dto.CommitDecision != DecisionAllowed && dto.CommitDecision != DecisionBlocked && dto.CommitDecision != DecisionNeedsConfirmation))
                {
                    return CreateFallbackReviewResult(reviewText);
                }

                return new ReviewResult(dto.Findings.Select(ReviewFinding.From))
                {
                    CommitDecision = dto.CommitDecision,
                    RiskLevel = dto.RiskLevel,
                    Summary = dto.Summary
                };
            }
            catch
            {
                return CreateFallbackReviewResult(reviewText);
            }
        }

        private static ReviewResult CreateFallbackReviewResult(string rawText)
        {
            var result = new ReviewResult
            {
                CommitDecision = DecisionNeedsConfirmation,
                Failed = true,
                RiskLevel = RiskNeedsReview,
                Summary = "Codex 응답을 JSON으로 파싱하지 못했습니다. 원문을 확인하세요.",
                RawText = rawText
            };

            result.Issues.Add("JSON 파싱 실패");
            result.Recommendations.Add("Codex 리뷰 원문을 확인한 뒤 커밋 진행 여부를 판단하세요.");

            return result;
        }

        private static string ExtractJson(string text)
        {
            var trimmed = (text ?? string.Empty).Trim();

            if (trimmed.StartsWith(MarkdownFence, StringComparison.Ordinal))
            {
                var firstNewLine = trimmed.IndexOf('\n');
                var lastFence = trimmed.LastIndexOf(MarkdownFence, StringComparison.Ordinal);

                if (firstNewLine >= 0 && lastFence > firstNewLine)
                    trimmed = trimmed.Substring(firstNewLine + 1, lastFence - firstNewLine - 1).Trim();
            }

            var start = trimmed.IndexOf('{');
            var end = trimmed.LastIndexOf('}');

            if (start >= 0 && end > start)
                return trimmed.Substring(start, end - start + 1);

            return trimmed;
        }

        private static string FindCodexCommandPath()
        {
            var configured = Environment.GetEnvironmentVariable(CodexCliPathVariable);
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
                return configured;

            var desktopCodex = FindDesktopCodexExe();
            if (!string.IsNullOrWhiteSpace(desktopCodex))
                return desktopCodex;

            var npmCodex = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                NpmDirectoryName,
                CodexCommandName);

            if (File.Exists(npmCodex))
                return npmCodex;

            return CodexCommandName;
        }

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

        private static string CreateOutputPath()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDataDirectoryName,
                ReviewDataDirectoryName);

            Directory.CreateDirectory(dir);
            return Path.Combine(dir, ReviewFilePrefix + DateTime.Now.ToString(ReviewFileTimestampFormat) + ReviewFileExtension);
        }

        private static string CreatePromptPath()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDataDirectoryName,
                ReviewDataDirectoryName);

            Directory.CreateDirectory(dir);
            return Path.Combine(dir, PromptFilePrefix + DateTime.Now.ToString(ReviewFileTimestampFormat) + ReviewFileExtension);
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string QuoteForCmd(string value)
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
