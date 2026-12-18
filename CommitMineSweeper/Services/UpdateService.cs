using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using CommitMineSweeper.Models.Dto;
using Newtonsoft.Json;

namespace CommitMineSweeper.Services
{
    internal static class UpdateService
    {
        private static readonly Uri ManifestUri = new Uri("https://apps.shinheechan.com/commitminesweeper/version.json");
        private const string InstallerName = "CommitMineSweeper-Setup.msi";
        private const string InstallerPath = "releases/" + InstallerName;
        private const int ManifestLimit = 64 * 1024;
        private const int InstallerLimit = 64 * 1024 * 1024;

        /// <summary>WiX에서 MSI 버전으로 사용하는 실행 파일 버전입니다.</summary>
        internal static Version CurrentVersion => new Version(
            typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>().Version);

        /// <summary>설치 가능한 새 버전이 있을 때만 배포 정보를 반환합니다.</summary>
        internal static async Task<UpdateManifestDto> CheckAsync()
        {
            using var client = CreateClient(ManifestLimit, 4);
            var json = await client.GetStringAsync(ManifestUri).ConfigureAwait(false);
            var manifest = JsonConvert.DeserializeObject<UpdateManifestDto>(json);
            if (!Version.TryParse(manifest?.Version, out var latest) || latest.Build < 0 ||
                manifest.DownloadUrl != InstallerPath || manifest.Sha256?.Length != 64 ||
                !Array.TrueForAll(manifest.Sha256.ToCharArray(), Uri.IsHexDigit))
                throw new InvalidDataException("업데이트 정보가 올바르지 않습니다.");

            // Windows Installer는 버전의 앞 세 자리만 비교합니다.
            var current = CurrentVersion;
            return new Version(latest.Major, latest.Minor, latest.Build) >
                   new Version(current.Major, current.Minor, current.Build) ? manifest : null;
        }

        /// <summary>지정된 배포 서버에서만 내려받고 해시가 일치한 파일을 임시 폴더에 저장합니다.</summary>
        internal static async Task<string> DownloadAsync(UpdateManifestDto manifest)
        {
            using var client = CreateClient(InstallerLimit, 60);
            var data = await client.GetByteArrayAsync(new Uri(ManifestUri, InstallerPath)).ConfigureAwait(false);
            using var sha256 = SHA256.Create();
            var hash = BitConverter.ToString(sha256.ComputeHash(data)).Replace("-", "");
            if (data.Length == 0 || !string.Equals(hash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("설치 파일의 SHA-256이 일치하지 않아 업데이트를 중단했습니다.");

            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CommitMineSweeper-" + Guid.NewGuid().ToString("N")));
            var path = Path.Combine(directory.FullName, InstallerName);
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await output.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            return path;
        }

        /// <summary>Windows Installer의 대화형 설치 화면을 실행합니다.</summary>
        internal static void StartInstaller(string path)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                Arguments = "/i \"" + path + "\"",
                UseShellExecute = false
            };
            using var installer = Process.Start(startInfo);
            if (installer == null)
                throw new InvalidOperationException("Windows Installer를 실행하지 못했습니다.");
        }

        private static HttpClient CreateClient(int sizeLimit, int timeoutSeconds)
        {
            return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                MaxResponseContentBufferSize = sizeLimit,
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };
        }
    }
}
