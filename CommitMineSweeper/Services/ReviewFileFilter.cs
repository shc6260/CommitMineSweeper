using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CommitMineSweeper.Services
{
    /// <summary>
    /// 코드 리뷰 대상에서 뺄 문서 파일을 판별합니다.
    /// </summary>
    internal static class ReviewFileFilter
    {
        // 확장자만으로 문서로 보는 파일입니다.
        private static readonly HashSet<string> DocumentExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".md", ".markdown", ".txt", ".rtf", ".pdf",
            ".html", ".htm",
            ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".hwp", ".hwpx", ".csv"
        };

        // 이 이름이 들어간 폴더 아래의 파일은 확장자와 관계없이 문서로 봅니다. 예: phase2_document, docs
        private static readonly string[] DocumentFolderKeywords = { "document", "docs" };

        /// <summary>
        /// 문서 확장자이거나 문서 폴더 아래에 있는 파일인지 확인합니다.
        /// 폴더 이름은 작업 복사본 폴더 아래 부분만 봅니다. 작업 복사본이 Documents 같은 폴더 안에 있어도 영향을 받지 않습니다.
        /// </summary>
        internal static bool IsDocument(string path, string workingCopyPath)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            if (DocumentExtensions.Contains(Path.GetExtension(path)))
                return true;

            var relative = !string.IsNullOrEmpty(workingCopyPath) && path.StartsWith(workingCopyPath, StringComparison.OrdinalIgnoreCase)
                ? path.Substring(workingCopyPath.Length)
                : path;
            var folders = (Path.GetDirectoryName(relative) ?? string.Empty)
                .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            return folders.Any(folder => DocumentFolderKeywords.Any(keyword =>
                folder.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }
}
