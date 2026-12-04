using System.Collections.Generic;
using System.IO;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class ReviewItemServiceFixture : CoreTest<ReviewItemService>
    {
        [Test]
        public void should_recycle_review_files_with_the_same_name_any_extension_and_a_duplicate_suffix()
        {
            var reviewRoot = @"C:\review\tv".AsOsAgnostic();
            var reviewPath = @"C:\review\tv\Show Name\Season 01\Show.mkv".AsOsAgnostic();
            var folder = Path.GetDirectoryName(reviewPath);
            var mp4 = Path.ChangeExtension(reviewPath, ".mp4");
            var duplicate = Path.Combine(folder, "Show (1).mkv");
            var stacked = Path.Combine(folder, "Show (1) (2).mp4");
            var other = Path.Combine(folder, "Other.mkv");
            var prefixed = Path.Combine(folder, "Showcase.mkv");
            var item = new ReviewItem
            {
                Id = 5,
                EpisodeIds = new List<int> { 11 },
                ReviewPath = reviewPath
            };

            Mocker.GetMock<IConfigService>()
                  .SetupGet(config => config.ReviewLocation)
                  .Returns(reviewRoot);

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.All())
                  .Returns(new List<ReviewItem> { item });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.FolderExists(folder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.FileExists(It.IsAny<string>()))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.GetFiles(folder, false))
                  .Returns(new List<string> { reviewPath, mp4, duplicate, stacked, other, prefixed });

            Subject.RemoveForEpisodes(new[] { 11 });

            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(reviewPath, It.IsAny<string>()), Times.Once());
            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(mp4, It.IsAny<string>()), Times.Once());
            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(duplicate, It.IsAny<string>()), Times.Once());
            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(stacked, It.IsAny<string>()), Times.Once());
            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(other, It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(prefixed, It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IDiskProvider>().Verify(disk => disk.DeleteFile(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IReviewItemRepository>().Verify(repository => repository.Delete(5), Times.Once());
        }

        [Test]
        public void should_not_recycle_a_file_outside_the_review_location_when_the_path_only_shares_a_prefix()
        {
            var reviewPath = @"C:\review-extra\Show Name\Show.mkv".AsOsAgnostic();
            var folder = Path.GetDirectoryName(reviewPath);
            var item = new ReviewItem
            {
                Id = 5,
                EpisodeIds = new List<int> { 11 },
                ReviewPath = reviewPath
            };

            Mocker.GetMock<IConfigService>()
                  .SetupGet(config => config.ReviewLocation)
                  .Returns(@"C:\review".AsOsAgnostic());

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.All())
                  .Returns(new List<ReviewItem> { item });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.FolderExists(folder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.GetFiles(folder, false))
                  .Returns(new List<string> { reviewPath });

            Subject.RemoveForEpisodes(new[] { 11 });

            Mocker.GetMock<IRecycleBinProvider>().Verify(bin => bin.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IDiskProvider>().Verify(disk => disk.DeleteFile(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IReviewItemRepository>().Verify(repository => repository.Delete(5), Times.Once());
        }

        [Test]
        public void delete_removes_the_tracking_row_and_leaves_the_file()
        {
            var item = new ReviewItem
            {
                Id = 5,
                EpisodeIds = new List<int> { 11 },
                ReviewPath = @"C:\review\tv\Show Name\Season 01\Show.mkv".AsOsAgnostic()
            };

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.Get(5))
                  .Returns(item);

            Subject.Delete(5);

            Mocker.GetMock<IDiskProvider>().Verify(disk => disk.DeleteFile(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IReviewItemRepository>().Verify(repository => repository.Delete(5), Times.Once());
            Mocker.GetMock<IEventAggregator>()
                  .Verify(events => events.PublishEvent(It.Is<ReviewItemsChangedEvent>(message => message.EpisodeIds.Contains(11))), Times.Once());
        }

        [Test]
        public void should_release_only_the_grabbed_episodes_of_a_multi_episode_file()
        {
            var item = new ReviewItem
            {
                Id = 5,
                EpisodeIds = new List<int> { 11, 12 },
                ReviewPath = @"C:\review\tv\Show Name\Season 01\Show.S01E01E02.mkv".AsOsAgnostic()
            };

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.All())
                  .Returns(new List<ReviewItem> { item });

            Subject.RemoveForEpisodes(new[] { 11 });

            Mocker.GetMock<IDiskProvider>().Verify(disk => disk.DeleteFile(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IReviewItemRepository>().Verify(repository => repository.Delete(It.IsAny<int>()), Times.Never());
            Mocker.GetMock<IReviewItemRepository>()
                  .Verify(repository => repository.Update(It.Is<ReviewItem>(updated => updated.Id == 5 && updated.EpisodeIds.Count == 1 && updated.EpisodeIds.Contains(12))), Times.Once());
            Mocker.GetMock<IEventAggregator>()
                  .Verify(events => events.PublishEvent(It.Is<ReviewItemsChangedEvent>(message => message.EpisodeIds.Contains(11) && message.EpisodeIds.Contains(12))), Times.Once());
        }
    }
}
