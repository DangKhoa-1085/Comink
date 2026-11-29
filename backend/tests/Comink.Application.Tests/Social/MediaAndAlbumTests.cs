// Test đơn vị cho MediaLimits ([NC] 3.4) và AlbumValidators.
using Comink.Application.Social.Dtos;
using Comink.Application.Social.Validators;
using Xunit;

namespace Comink.Application.Tests.Social;

public class MediaAndAlbumTests
{
    [Theory]
    [InlineData("image/jpeg", "Image")]
    [InlineData("image/png", "Image")]
    [InlineData("image/webp", "Image")]
    [InlineData("image/gif", "Image")]
    [InlineData("video/mp4", "Video")]
    [InlineData("video/webm", "Video")]
    [InlineData("video/quicktime", "Video")]
    [InlineData("application/pdf", "File")]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "File")]
    [InlineData("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "File")]
    [InlineData("application/zip", "File")]
    [InlineData("text/plain", "File")]
    [InlineData("application/x-msdownload", null)]
    [InlineData("", null)]
    public void ResolveResourceType_MapsMimeTypesAccurately(string mimeType, string? expected) =>
        Assert.Equal(expected, MediaLimits.ResolveResourceType(mimeType));

    [Theory]
    [InlineData("application/octet-stream", "BaoCao.docx", "File", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("application/octet-stream", "DeCuong.doc", "File", "application/msword")]
    [InlineData("application/octet-stream", "TaiLieu.pdf", "File", "application/pdf")]
    [InlineData("application/x-pdf", "HuongDan.pdf", "File", "application/pdf")]
    [InlineData("text/plain; charset=utf-8", "GhiChu.txt", "File", "text/plain")]
    [InlineData("application/wps-office.docx", "WPS.docx", "File", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("application/octet-stream", "malware.exe", null, "application/octet-stream")]
    public void NormalizeMimeType_HandlesWindowsOctetStreamAndParameters(
        string rawMime,
        string fileName,
        string? expectedType,
        string expectedMime)
    {
        Assert.Equal(expectedMime, MediaLimits.NormalizeMimeType(rawMime, fileName));
        Assert.Equal(expectedType, MediaLimits.ResolveResourceType(rawMime, fileName));
    }

    [Theory]
    [InlineData("Message", "Image", true)]
    [InlineData("Message", "Video", true)]
    [InlineData("Message", "File", true)]
    [InlineData("Post", "Image", true)]
    [InlineData("Post", "Video", true)]
    [InlineData("Post", "File", false)]
    [InlineData("Album", "Image", true)]
    [InlineData("Album", "Video", true)]
    [InlineData("Album", "File", false)]
    [InlineData("Avatar", "Image", true)]
    [InlineData("Avatar", "Video", false)]
    [InlineData("Cover", "File", false)]
    [InlineData("Locket", "Video", false)]
    public void IsAllowedForContext_EnforcesDocumentAndVideoRestrictions(
        string context,
        string resourceType,
        bool expected) =>
        Assert.Equal(expected, MediaLimits.IsAllowedForContext(context, resourceType));

    [Fact]
    public void MediaLimits_MatchAgreedThresholds()
    {
        Assert.Equal(5L * 1024 * 1024, MediaLimits.MaxBytesForResourceType("Image"));
        Assert.Equal(250L * 1024 * 1024, MediaLimits.MaxBytesForResourceType("Video"));
        Assert.Equal(100L * 1024 * 1024, MediaLimits.MaxBytesForResourceType("File"));
        Assert.Equal(2L * 1024 * 1024 * 1024, MediaLimits.MaxUserStorageBytes);
    }

    [Fact]
    public void CreateAlbumValidator_RejectsEmptyTitleOrInvalidVisibility()
    {
        var validator = new CreateAlbumRequestValidator();

        Assert.False(validator.Validate(new CreateAlbumRequest("", null, "Friends")).IsValid);
        Assert.False(validator.Validate(new CreateAlbumRequest("Kỷ niệm", null, "Invalid")).IsValid);
        Assert.False(validator.Validate(new CreateAlbumRequest(new string('a', AlbumLimits.MaxTitleLength + 1), null, "Public")).IsValid);
        Assert.True(validator.Validate(new CreateAlbumRequest("Kỷ niệm", "Chuyến đi Đà Lạt", "Friends")).IsValid);
    }

    [Fact]
    public void AddAlbumItemsValidator_RequiresNonEmptyBoundedIds()
    {
        var validator = new AddAlbumItemsRequestValidator();

        Assert.False(validator.Validate(new AddAlbumItemsRequest([])).IsValid);
        Assert.False(validator.Validate(new AddAlbumItemsRequest(
            Enumerable.Range(0, AlbumLimits.MaxItemsPerBatch + 1).Select(_ => Guid.NewGuid()).ToList())).IsValid);
        Assert.True(validator.Validate(new AddAlbumItemsRequest([Guid.NewGuid()])).IsValid);
    }
}
