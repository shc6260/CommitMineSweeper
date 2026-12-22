namespace CommitMineSweeper.Models
{
    /// <summary>
    /// 커밋 범위에서 바뀐 파일과 그 파일을 저장소에서 찾을 경로입니다.
    /// </summary>
    public sealed class RevisionChange
    {
        internal RevisionChange(string localPath, string repositoryPath, string action, long pegRevision)
        {
            LocalPath = localPath;
            RepositoryPath = repositoryPath;
            Action = action;
            PegRevision = pegRevision;
        }

        /// <summary>작업 복사본 기준의 파일 경로입니다. 화면 목록과 리뷰 항목의 키로 사용합니다.</summary>
        public string LocalPath { get; }

        /// <summary>저장소에서 찾는 경로입니다. SVN은 루트 기준(/trunk/src/a.cs), Git은 작업 폴더 기준입니다.</summary>
        public string RepositoryPath { get; }

        /// <summary>범위 전체로 본 변경 종류입니다. A(추가), M(수정), D(삭제) 중 하나입니다.</summary>
        public string Action { get; }

        /// <summary>SVN에서 이 파일을 찾을 때 기준으로 삼는 리비전입니다. Git은 0입니다. 삭제된 파일은 삭제 직전 리비전입니다.</summary>
        public long PegRevision { get; }
    }
}
