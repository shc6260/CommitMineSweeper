using System;
using System.IO;
using System.Text;

namespace CommitMineSweeper.Services
{
    public class LocalLogService
    {
        /// <summary>
        /// 앱 오류 메시지를 로컬 로그에 남깁니다.
        /// </summary>
        public void WriteError(string message)
        {
            Write("error", message);
        }

        /// <summary>
        /// 구분자와 날짜에 해당하는 로그 파일에 내용을 추가합니다.
        /// </summary>
        private static void Write(string prefix, string message)
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CommitMineSweeper",
                "logs");

            Directory.CreateDirectory(dir);

            var filePath = Path.Combine(dir, prefix + "-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
            var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + (message ?? string.Empty) + Environment.NewLine;
            File.AppendAllText(filePath, line, Encoding.UTF8);
        }
    }
}
