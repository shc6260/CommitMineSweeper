using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommitMineSweeper.Models.Dto;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Models
{
    internal sealed class ExternalReview
    {
        private ExternalReview(string workingCopyPath, IReadOnlyList<string> files, ReviewResult result,
            AiProviderType? provider, string sessionId)
        {
            Provider = provider;
            SessionId = sessionId;
            WorkingCopyPath = workingCopyPath;
            Files = files;
            Result = result;
        }

        /// <summary>외부 AI가 리뷰한 작업 폴더의 절대 경로입니다.</summary>
        internal string WorkingCopyPath { get; }


        /// <summary>지적이 없는 파일을 포함한 전체 리뷰 대상의 절대 경로입니다.</summary>
        internal IReadOnlyList<string> Files { get; }


        /// <summary>내부 AI 리뷰와 같은 형식으로 변환한 결과입니다.</summary>
        internal ReviewResult Result { get; }


        /// <summary>리뷰한 AI입니다. 전달받지 못했거나 알 수 없는 값이면 null입니다.</summary>
        internal AiProviderType? Provider { get; }


        /// <summary>추가 질문에서 분기할 원본 리뷰 세션 ID입니다. 앱이 만든 세션이 아니므로 지우지 않습니다.</summary>
        internal string SessionId { get; }


        /// <summary>외부 리뷰 데이터를 검증하고 파일 경로와 리뷰 결과를 앱 내부 형식으로 변환합니다.</summary>
        internal static ExternalReview From(ExternalReviewDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto?.WorkingCopyPath))
                throw new FormatException("작업 폴더(workingCopyPath)가 필요합니다.");

            if (dto.Files == null || dto.Files.Count == 0 || dto.Files.Any(string.IsNullOrWhiteSpace))
                throw new FormatException("리뷰 대상 파일 목록(files)을 확인하세요.");

            var review = dto.Review;
            if (review == null || string.IsNullOrWhiteSpace(review.Summary))
                throw new FormatException("리뷰 요약(review.summary)이 필요합니다.");

            if (review.CommitDecision == null || !Enum.IsDefined(typeof(CommitDecisionType), review.CommitDecision))
                throw new FormatException("commitDecision은 Allowed, Blocked, NeedsConfirmation 중 하나여야 합니다.");

            if (review.RiskLevel != "Low" && review.RiskLevel != "Medium" &&
                review.RiskLevel != "High" && review.RiskLevel != "NeedsReview")
                throw new FormatException("riskLevel은 Low, Medium, High, NeedsReview 중 하나여야 합니다.");

            var directory = Path.GetFullPath(dto.WorkingCopyPath);
            string FullPath(string file) => Path.GetFullPath(Path.Combine(directory, file));

            var files = dto.Files.Select(FullPath).ToList().AsReadOnly();
            var result = new ReviewResult(review.Findings.Select(item =>
            {
                if (!string.IsNullOrWhiteSpace(item?.Path))
                    item.Path = FullPath(item.Path);

                return ReviewFinding.From(item);
            }))
            {
                Summary = review.Summary,
                RiskLevel = review.RiskLevel,
                CommitDecision = review.CommitDecision,
                SuggestedCommitMessage = review.SuggestedCommitMessage?.Trim()
            };

            // 세션 정보는 선택 항목이므로 잘못된 값은 리뷰를 거부하지 않고 무시합니다.
            var provider = ParseProvider(dto.Provider as string);
            // 어느 CLI의 세션인지 모르면 분기할 수 없습니다. ID는 CLI 인자가 되므로 GUID 형식만 받습니다.
            var sessionId = provider != null && Guid.TryParseExact(dto.SessionId as string, "D", out var id)
                ? id.ToString("D")
                : null;

            return new ExternalReview(directory, files, result, provider, sessionId);
        }

        /// <summary>지원하는 AI 이름만 변환합니다. 숫자 등 다른 값은 null입니다.</summary>
        private static AiProviderType? ParseProvider(string value)
        {
            if (string.Equals(value, nameof(AiProviderType.Codex), StringComparison.OrdinalIgnoreCase))
                return AiProviderType.Codex;

            if (string.Equals(value, nameof(AiProviderType.Claude), StringComparison.OrdinalIgnoreCase))
                return AiProviderType.Claude;

            return null;
        }
    }
}
