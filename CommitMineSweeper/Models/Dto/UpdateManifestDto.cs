namespace CommitMineSweeper.Models.Dto
{
    internal sealed class UpdateManifestDto
    {
        /// <summary>배포된 MSI의 제품 버전입니다.</summary>
        public string Version { get; set; }


        /// <summary>version.json 기준 설치 파일의 상대 경로입니다.</summary>
        public string DownloadUrl { get; set; }


        /// <summary>설치 파일의 SHA-256 해시입니다.</summary>
        public string Sha256 { get; set; }
    }
}
