using System.Collections.Generic;
using Newtonsoft.Json;

namespace CommitMineSweeper.Models.Dto
{
    internal sealed class ReviewResponseDto
    {
        // JSON의 커밋 진행 판단.
        public string CommitDecision { get; set; }


        // JSON의 리뷰 전체 위험도.
        public string RiskLevel { get; set; }


        // Codex가 작성한 리뷰 전체 요약.
        public string Summary { get; set; }


        // 선택된 변경 사항을 요약한 커밋 메시지 초안. 응답에 없어도 된다.
        public string SuggestedCommitMessage { get; set; }


        // 응답에 반드시 있어야 하는 줄별 항목. 결과가 없으면 빈 배열.
        [JsonProperty(Required = Required.Always)]
        public IList<ReviewFindingDto> Findings { get; set; }
    }

    internal sealed class ReviewFindingDto
    {
        // diff 앞에 넘긴 TARGET 경로.
        public string Path { get; set; }


        // Side가 지정하는 버전의 파일 줄 번호.
        public int Line { get; set; }


        // JSON 값 "old" 또는 "new". 모델을 만들 때 DiffSideType으로 변환한다.
        public string Side { get; set; }


        // JSON 값 "Issue" 또는 "Question". 모델을 만들 때 ReviewFindingKindType으로 변환한다.
        public string Kind { get; set; }


        // 문제 지적 또는 확인 질문 본문.
        public string Message { get; set; }


        // 근거가 된 관련 코드의 파일과 줄 번호. 없으면 비워둘 수 있다.
        public string RelatedLocation { get; set; }
    }
}
