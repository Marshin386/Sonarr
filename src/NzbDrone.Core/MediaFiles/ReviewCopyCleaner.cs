using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MediaFiles
{
    public static class ReviewCopyCleaner
    {
        public static void RecycleCopies(string reviewRoot, string canonicalPath, string preservePath, IDiskProvider diskProvider, IRecycleBinProvider recycleBinProvider, Logger logger)
        {
            if (!ReviewPathMatcher.IsUnderDirectory(reviewRoot, canonicalPath))
            {
                logger.Debug("Not replacing {0}; it is not inside the review location", canonicalPath);
                return;
            }

            var directory = Path.GetDirectoryName(canonicalPath);

            if (directory.IsNullOrWhiteSpace() || !diskProvider.FolderExists(directory))
            {
                return;
            }

            var root = new OsPath(reviewRoot).PathWithoutTrailingSlash;

            foreach (var file in diskProvider.GetFiles(directory, false) ?? Enumerable.Empty<string>())
            {
                if (preservePath.IsNotNullOrWhiteSpace() && file.PathEquals(preservePath))
                {
                    continue;
                }

                if (!ReviewPathMatcher.IsUnderDirectory(reviewRoot, file) || !ReviewPathMatcher.IsDuplicateOf(canonicalPath, file))
                {
                    continue;
                }

                if (!diskProvider.FileExists(file))
                {
                    continue;
                }

                var parent = new OsPath(file).Directory.PathWithoutTrailingSlash;
                var subfolder = parent.PathEquals(root) ? string.Empty : root.GetRelativePath(parent);

                logger.Debug("Replacing review file: {0}", file);
                recycleBinProvider.DeleteFile(file, subfolder);
            }
        }
    }
}
