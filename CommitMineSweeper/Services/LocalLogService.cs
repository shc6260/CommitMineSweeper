using System;
using System.IO;
using System.Text;

namespace CommitMineSweeper.Services
{
    public class LocalLogService
    {
        public void WriteError(string message)
        {
            Write("error", message);
        }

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
