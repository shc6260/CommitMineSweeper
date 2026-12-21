namespace CommitMineSweeper.Models
{
    /// <summary>
    /// 커밋 범위에서 바뀐 파일과 그 파일을 저장소에서 찾을 경로입니다.
    /// </summary>
    public sealed class SvnRevisionChange
    {
        internal SvnRevisionChange(string localPath, string repositoryPath, string action, long pegRevision)
        {
            LocalPath = localPath;
            RepositoryPath = repositoryPath;
            Action = action;
            PegRevision = pegRevision;
        }

        /// <summary>작업 복사본 기준의 파일 경로입니다. 화면 목록과 리뷰 항목의 키로 사용합니다.</summary>
        public string LocalPath { get; }

        /// <summary>저장소 루트 기준 경로입니다. 예: /trunk/src/a.cs</summary>
        public string RepositoryPath { get; }

        /// <summary>범위 전체로 본 변경 종류입니다. A(추가), M(수정), D(삭제) 중 하나입니다.</summary>
        public string Action { get; }

        /// <summary>저장소에서 이 파일을 찾을 때 기준으로 삼는 리비전입니다. 삭제된 파일은 삭제 직전 리비전입니다.</summary>
        public long PegRevision { get; }
    }
}
