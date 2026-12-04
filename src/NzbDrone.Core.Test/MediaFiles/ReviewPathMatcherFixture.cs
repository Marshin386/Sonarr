using System.IO;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class ReviewPathMatcherFixture
    {
        private string _seriesPath;
        private string _reviewRoot;

        [SetUp]
        public void Setup()
        {
            _seriesPath = @"C:\tv\Show Name".AsOsAgnostic();
            _reviewRoot = @"C:\review\tv".AsOsAgnostic();
        }

        [Test]
        public void should_match_the_same_extension()
        {
            var library = Path.Combine(_seriesPath, "Season 01", "Show Name - S01E01.mkv").AsOsAgnostic();
            var review = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01.mkv").AsOsAgnostic();

            ReviewPathMatcher.IsAdoptionMatch(_seriesPath, library, review, _reviewRoot).Should().BeTrue();
        }

        [Test]
        public void should_match_when_the_extension_changed()
        {
            var library = Path.Combine(_seriesPath, "Season 01", "Show Name - S01E01.mp4").AsOsAgnostic();
            var review = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01.mkv").AsOsAgnostic();

            ReviewPathMatcher.IsAdoptionMatch(_seriesPath, library, review, _reviewRoot).Should().BeTrue();
        }

        [Test]
        public void should_not_match_a_different_name()
        {
            var library = Path.Combine(_seriesPath, "Season 01", "Show Name - S01E02.mp4").AsOsAgnostic();
            var review = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01.mkv").AsOsAgnostic();

            ReviewPathMatcher.IsAdoptionMatch(_seriesPath, library, review, _reviewRoot).Should().BeFalse();
        }

        [Test]
        public void should_treat_only_a_real_child_as_inside_the_review_location()
        {
            var root = @"C:\review".AsOsAgnostic();
            var inside = Path.Combine(root, "Show Name", "Show Name - S01E01.mkv");
            var lookalike = @"C:\review-extra\Show Name\Show Name - S01E01.mkv".AsOsAgnostic();

            ReviewPathMatcher.IsUnderDirectory(root, inside).Should().BeTrue();
            ReviewPathMatcher.IsUnderDirectory(root + Path.DirectorySeparatorChar, inside).Should().BeTrue();
            ReviewPathMatcher.IsUnderDirectory(root, lookalike).Should().BeFalse();
            ReviewPathMatcher.IsUnderDirectory(root, root).Should().BeFalse();
        }

        [Test]
        public void should_treat_a_numbered_suffix_as_the_same_review_copy()
        {
            var canonical = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01.mkv");
            var folder = Path.GetDirectoryName(canonical);

            ReviewPathMatcher.IsDuplicateOf(canonical, Path.ChangeExtension(canonical, ".mp4")).Should().BeTrue();
            ReviewPathMatcher.IsDuplicateOf(canonical, Path.Combine(folder, "Show Name - S01E01 (1).mkv")).Should().BeTrue();
            ReviewPathMatcher.IsDuplicateOf(canonical, Path.Combine(folder, "Show Name - S01E01 (1) (2).mp4")).Should().BeTrue();
            ReviewPathMatcher.IsDuplicateOf(canonical, Path.Combine(folder, "Show Name - S01E01 Extra.mkv")).Should().BeFalse();
            ReviewPathMatcher.IsDuplicateOf(canonical, Path.Combine(_seriesPath, "Season 01", "Show Name - S01E01.mkv")).Should().BeFalse();
        }

        [Test]
        public void should_match_a_multi_episode_file_by_stem()
        {
            var library = Path.Combine(_seriesPath, "Season 01", "Show Name - S01E01-E02.mp4").AsOsAgnostic();
            var review = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01-E02.mkv").AsOsAgnostic();

            ReviewPathMatcher.IsAdoptionMatch(_seriesPath, library, review, _reviewRoot).Should().BeTrue();
        }
    }
}
