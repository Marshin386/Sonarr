using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.History;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport
{
    [TestFixture]
    public class ReviewLocationReplaceFixture : CoreTest<ImportApprovedEpisodes>
    {
        private Series _series;
        private Episode _episode;
        private string _seriesPath;
        private string _reviewRoot;
        private string _libraryPath;
        private string _canonical;
        private string _duplicate;
        private string _secondDuplicate;
        private string _other;
        private string _seriesFile;
        private string _download;
        private List<string> _files;
        private List<string> _recycled;
        private List<ReviewItem> _items;
        private HashSet<string> _folders;

        [SetUp]
        public void Setup()
        {
            _seriesPath = @"C:\tv\Show Name".AsOsAgnostic();
            _reviewRoot = @"C:\review\tv".AsOsAgnostic();
            _libraryPath = Path.Combine(_seriesPath, "Season 01", "Show Name - S01E01.mkv");
            _canonical = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01.mkv");
            _duplicate = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01 (1).mkv");
            _secondDuplicate = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Show Name - S01E01 (2).mp4");
            _other = Path.Combine(_reviewRoot, "Show Name", "Season 01", "Other.mkv");
            _seriesFile = Path.Combine(_seriesPath, "Season 01", "old.mkv");
            _download = @"C:\downloads\Show.Name.S01E01.mkv".AsOsAgnostic();

            _files = new List<string>();
            _recycled = new List<string>();
            _items = new List<ReviewItem>();
            _folders = new HashSet<string> { _reviewRoot };

            _series = new Series
            {
                Id = 4,
                Path = _seriesPath,
                SeasonFolder = true,
                QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() }
            };

            _episode = new Episode
            {
                Id = 11,
                SeriesId = _series.Id,
                SeasonNumber = 1,
                EpisodeNumber = 1
            };

            Mocker.GetMock<IConfigService>().SetupGet(config => config.ReviewLocationEnabled).Returns(true);
            Mocker.GetMock<IConfigService>().SetupGet(config => config.ReviewLocation).Returns(_reviewRoot);
            Mocker.GetMock<IConfigService>().SetupGet(config => config.CopyUsingHardlinks).Returns(false);
            Mocker.GetMock<IConfigService>().SetupGet(config => config.KeepOriginalFile).Returns(false);

            Mocker.GetMock<IHistoryService>()
                  .Setup(service => service.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<EpisodeHistory>());

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.GetFileSize(It.IsAny<string>()))
                  .Returns(1000);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.FolderExists(It.IsAny<string>()))
                  .Returns<string>(path => _folders.Any(folder => folder.PathEquals(path)));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.FileExists(It.IsAny<string>()))
                  .Returns<string>(path => _files.Any(file => file.PathEquals(path)));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.GetFiles(It.IsAny<string>(), false))
                  .Returns<string, bool>((path, recursive) => _files.Where(file => Path.GetDirectoryName(file).PathEquals(path)).ToList());

            Mocker.GetMock<IDiskProvider>()
                  .Setup(disk => disk.CreateFolder(It.IsAny<string>()))
                  .Callback<string>(path => _folders.Add(path));

            Mocker.GetMock<IRecycleBinProvider>()
                  .Setup(bin => bin.DeleteFile(It.IsAny<string>(), It.IsAny<string>()))
                  .Returns<string, string>((path, subfolder) =>
                  {
                      _recycled.Add(path);
                      _files.RemoveAll(file => file.PathEquals(path));
                      return "recycled";
                  });

            Mocker.GetMock<IDiskTransferService>()
                  .Setup(transfer => transfer.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()))
                  .Callback<string, string, TransferMode, bool>((source, destination, mode, overwrite) =>
                  {
                      if (_files.Any(file => file.PathEquals(destination)))
                      {
                          throw new IOException("destination still present: " + destination);
                      }

                      if (!overwrite && Path.GetFileName(destination).Contains(" (1)"))
                      {
                          throw new IOException("refusing a duplicate suffix: " + destination);
                      }

                      if (mode.HasFlag(TransferMode.Move))
                      {
                          _files.RemoveAll(file => file.PathEquals(source));
                      }

                      _files.Add(destination);
                  });

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(builder => builder.BuildFilePath(It.IsAny<List<Episode>>(), It.IsAny<Series>(), It.IsAny<EpisodeFile>(), It.IsAny<string>(), null, It.IsAny<List<CustomFormat>>()))
                  .Returns(_libraryPath);

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.All())
                  .Returns(() => _items.ToList());

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.Delete(It.IsAny<int>()))
                  .Callback<int>(id => _items.RemoveAll(item => item.Id == id));

            Mocker.GetMock<IReviewItemRepository>()
                  .Setup(repository => repository.Insert(It.IsAny<ReviewItem>()))
                  .Returns<ReviewItem>(item =>
                  {
                      item.Id = _items.Select(existing => existing.Id).DefaultIfEmpty(0).Max() + 1;
                      _items.Add(item);
                      return item;
                  });

            Mocker.Resolve<IReviewItemService, ReviewItemService>();
            Mocker.Resolve<IMoveEpisodeFiles, EpisodeFileMovingService>();
        }

        [Test]
        public void should_replace_an_existing_review_copy_with_one_file_and_one_review_item()
        {
            GivenReviewCopy();
            _files.Add(_download);

            var result = Import(_download);

            result.Result.Should().Be(ImportResultType.Imported);
            result.StagedForReview.Should().BeTrue();
            result.ReviewPath.PathEquals(_canonical).Should().BeTrue();
            Path.GetFileName(result.ReviewPath).Should().NotContain(" (1)");

            var staged = _files.Where(file => ReviewPathMatcher.IsDuplicateOf(_canonical, file)).ToList();
            staged.Should().ContainSingle();
            staged.Single().PathEquals(_canonical).Should().BeTrue();
            _files.Should().Contain(file => file.PathEquals(_other));
            _files.Should().NotContain(file => file.PathEquals(_duplicate));
            _files.Should().NotContain(file => file.PathEquals(_secondDuplicate));
            _files.Should().NotContain(file => file.PathEquals(_download));

            _items.Should().ContainSingle();
            _items.Single().EpisodeIds.Should().Equal(11);
            _items.Single().ReviewPath.PathEquals(_canonical).Should().BeTrue();
            _items.Single().Id.Should().NotBe(5);
        }

        [Test]
        public void should_move_a_suffixed_download_already_in_the_review_folder_onto_the_normal_name()
        {
            GivenReviewCopy();

            var result = Import(_duplicate);

            result.Result.Should().Be(ImportResultType.Imported);
            result.ReviewPath.PathEquals(_canonical).Should().BeTrue();
            Path.GetFileName(result.ReviewPath).Should().NotContain(" (1)");

            _files.Where(file => ReviewPathMatcher.IsDuplicateOf(_canonical, file)).Should().ContainSingle()
                  .Which.PathEquals(_canonical).Should().BeTrue();
            _files.Should().NotContain(file => file.PathEquals(_duplicate));
            _items.Should().ContainSingle();
            _items.Single().ReviewPath.PathEquals(_canonical).Should().BeTrue();
        }

        [Test]
        public void should_keep_an_adopted_series_file_when_keep_original_is_on()
        {
            Mocker.GetMock<IConfigService>().SetupGet(config => config.KeepOriginalFile).Returns(true);
            GivenReviewCopy();
            _files.Add(_download);
            _files.Add(_seriesFile);
            _episode.EpisodeFileId = 9;
            _episode.EpisodeFile = new EpisodeFile
            {
                Id = 9,
                SeriesId = _series.Id,
                RelativePath = @"Season 01\old.mkv".AsOsAgnostic()
            };

            var result = Import(_download);

            result.Result.Should().Be(ImportResultType.Imported);
            result.EpisodeFile.Should().BeNull();
            _episode.EpisodeFileId.Should().Be(9);

            _files.Should().Contain(file => file.PathEquals(_seriesFile));
            _recycled.Should().NotContain(path => path.PathEquals(_seriesFile));
            _files.Where(file => ReviewPathMatcher.IsDuplicateOf(_canonical, file)).Should().ContainSingle()
                  .Which.PathEquals(_canonical).Should().BeTrue();
            _items.Should().ContainSingle();
        }

        private void GivenReviewCopy()
        {
            _files.Add(_canonical);
            _files.Add(_duplicate);
            _files.Add(_secondDuplicate);
            _files.Add(_other);
            _items.Add(new ReviewItem
            {
                Id = 5,
                SeriesId = _series.Id,
                EpisodeIds = new List<int> { _episode.Id },
                ReviewPath = _canonical
            });
        }

        private ImportResult Import(string source)
        {
            var localEpisode = new LocalEpisode
            {
                Series = _series,
                Episodes = new List<Episode> { _episode },
                Path = source,
                Quality = new QualityModel(Quality.Bluray1080p),
                Languages = new List<Language> { Language.English },
                FileEpisodeInfo = new ParsedEpisodeInfo()
            };

            var clientItem = new DownloadClientItem
            {
                DownloadId = "download-1",
                CanMoveFiles = true,
                OutputPath = new OsPath(@"C:\downloads".AsOsAgnostic())
            };

            return Subject.Import(new List<ImportDecision> { new ImportDecision(localEpisode) }, true, clientItem).Single();
        }
    }
}
