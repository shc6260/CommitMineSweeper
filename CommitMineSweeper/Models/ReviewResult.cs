using System;
using System.Collections.Generic;
using CommitMineSweeper.Models.Dto;
using CommitMineSweeper.Models.Type;

namespace CommitMineSweeper.Models
{
    public class ReviewResult
    {
        #region Constructors

        public ReviewResult() : this(Array.Empty<ReviewFinding>())
        {
        }

        internal ReviewResult(IEnumerable<ReviewFinding> findings)
        {
            Issues = new List<string>();
            Recommendations = new List<string>();
            Findings = new List<ReviewFinding>(findings).AsReadOnly();
        }

        #endregion


        #region Properties

        // 화면에 표시할 리뷰 전체 위험도.
        public string RiskLevel { get; set; }

        // Codex가 반환한 커밋 진행 판단 문자열.
        public string CommitDecision { get; set; }

        // 화면 하단에 표시할 리뷰 요약 또는 오류 안내.
        public string Summary { get; set; }

        // 커밋 메시지 입력란에 제안할 초안. 없으면 null.
        public string SuggestedCommitMessage { get; set; }

        // 빈 diff와 응답 파싱 실패 때 채우는 안내 목록.
        public IList<string> Issues { get; private set; }

        // 빈 diff와 응답 파싱 실패 때 채우는 후속 안내 목록.
        public IList<string> Recommendations { get; private set; }

        // 파싱 실패 시 보관하는 Codex 응답 원문.
        public string RawText { get; set; }

        // DTO 검증을 통과한 줄별 지적과 질문의 읽기 전용 목록.
        public IReadOnlyList<ReviewFinding> Findings { get; }

        // 리뷰 응답을 처리하지 못했음을 나타내는 내부 상태.
        public bool Failed { get; set; }

        // 항목별 재질문 때 분기할 리뷰 세션 ID. CLI가 알려 주지 않으면 null.
        public string SessionId { get; set; }

        #endregion
    }

    public sealed class ReviewFinding
    {
        #region Constructors

        private ReviewFinding(string path, int line, DiffSideType side, ReviewFindingKindType kind, string message, string relatedLocation)
        {
            Path = path;
            Line = line;
            Side = side;
            Kind = kind;
            Message = message;
            RelatedLocation = relatedLocation;
        }

        #endregion


        #region Properties

        // 리뷰 항목을 붙일 변경 파일의 TARGET 경로.
        public string Path { get; }

        // Side로 지정한 버전의 파일에서 해당 변경 줄의 번호.
        public int Line { get; }

        // New는 추가 줄, Old는 삭제 줄을 가리킨다.
        public DiffSideType Side { get; }

        // Issue는 문제 지적, Question은 개발자 확인 질문.
        public ReviewFindingKindType Kind { get; }

        // 화면에 표시할 지적 또는 질문 본문.
        public string Message { get; }

        // 판단의 근거가 된 호출부나 사용처의 파일과 줄 번호.
        public string RelatedLocation { get; }

        // 항목 유형을 화면에 표시할 한글 이름.
        public string Label => Kind == ReviewFindingKindType.Issue ? "문제 지적" : "확인 질문";

        // diff 줄에 연결하지 못한 항목을 요약에 표시할 문구.
        public string DisplayText => $"{Label} · {Path}:{Line} · {Message} {RelatedLocation}";

        #endregion


        internal static ReviewFinding From(ReviewFindingDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Path) || dto.Line <= 0 || string.IsNullOrWhiteSpace(dto.Message))
                throw new FormatException("리뷰 항목에 파일 경로, 줄 번호 또는 메시지가 없습니다.");

            return new ReviewFinding
            (
                dto.Path,
                dto.Line,
                dto.Side.ToDiffSideType(),
                dto.Kind.ToReviewFindingKindType(),
                dto.Message,
                dto.RelatedLocation
            );
        }
    }

}
