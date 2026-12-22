using System.Collections.Generic;

namespace CommitMineSweeper.Models.Dto
{
    internal sealed class ExternalReviewDto
    {
        /// <summary>외부 AI가 리뷰한 작업 폴더입니다.</summary>
        public string WorkingCopyPath { get; set; }


        /// <summary>지적 사항이 없는 파일도 포함한 전체 리뷰 대상입니다.</summary>
        public IList<string> Files { get; set; }


        /// <summary>줄별 리뷰 결과와 커밋 메시지 초안입니다.</summary>
        public ReviewResponseDto Review { get; set; }


        /// <summary>리뷰한 AI(Codex 또는 Claude)입니다. 선택 항목이며, 잘못된 형식은 무시할 수 있게 object로 받습니다.</summary>
        public object Provider { get; set; }


        /// <summary>리뷰한 AI 세션의 ID입니다. 선택 항목이며, 잘못된 형식은 무시할 수 있게 object로 받습니다.</summary>
        public object SessionId { get; set; }
    }
}
