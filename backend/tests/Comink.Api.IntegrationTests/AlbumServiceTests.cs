// Test tích hợp cho Album ảnh/video: CRUD, quyền xem theo bạn bè và chặn tệp tài liệu ([NC] mục 3.4).
using Comink.Application.Common;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class AlbumServiceTests : IntegrationTestBase
{
    public AlbumServiceTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private static ApplicationUser NewUser(string userName, string displayName) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = userName,
        NormalizedUserName = userName.ToUpperInvariant(),
        Email = $"{userName}@test.local",
        NormalizedEmail = $"{userName}@test.local".ToUpperInvariant(),
        EmailConfirmed = true,
        CreatedAt = DateTimeOffset.UtcNow,
        Profile = new UserProfile { DisplayName = displayName },
        Settings = new UserSettings()
    };

    [Fact]
    public async Task Album_RespectsVisibilityAndRejectsDocumentItems()
    {
        var db = await CreateDbContextAsync();
        var owner = NewUser("album.owner", "Chủ Album");
        var friend = NewUser("album.friend", "Bạn Bè");
        var stranger = NewUser("album.stranger", "Người Lạ");
        db.Users.AddRange(owner, friend, stranger);
        db.Friendships.Add(new Friendship
        {
            RequesterId = owner.Id,
            AddresseeId = friend.Id,
            Status = FriendshipStatus.Accepted,
            RespondedAt = DateTimeOffset.UtcNow
        });

        var photo = new MediaAsset
        {
            OwnerId = owner.Id,
            ProviderPublicId = "alb/img1",
            Url = "https://cdn.example/alb1.jpg",
            ThumbnailUrl = "https://cdn.example/alb1.jpg",
            ResourceType = MediaResourceType.Image,
            MimeType = "image/jpeg",
            SizeBytes = 1024,
            Context = MediaContext.Album
        };
        var doc = new MediaAsset
        {
            OwnerId = owner.Id,
            ProviderPublicId = "alb/doc1",
            Url = "https://cdn.example/doc1.pdf",
            ResourceType = MediaResourceType.File,
            MimeType = "application/pdf",
            SizeBytes = 2048,
            Context = MediaContext.Message
        };
        db.MediaAssets.AddRange(photo, doc);
        await db.SaveChangesAsync();

        var service = new AlbumService(db);

        var pubAlbum = await service.CreateAsync(owner.Id, new CreateAlbumRequest("Công khai", null, "Public"));
        var friendsAlbum = await service.CreateAsync(owner.Id, new CreateAlbumRequest("Bạn bè", null, "Friends"));
        var privateAlbum = await service.CreateAsync(owner.Id, new CreateAlbumRequest("Riêng tư", null, "OnlyMe"));
        Assert.True(pubAlbum.Succeeded);
        Assert.True(friendsAlbum.Succeeded);
        Assert.True(privateAlbum.Succeeded);

        // Chặn thêm tài liệu File vào album
        var docAttempt = await service.AddItemsAsync(owner.Id, friendsAlbum.Value!.Id, new AddAlbumItemsRequest([doc.Id]));
        Assert.False(docAttempt.Succeeded);
        Assert.Equal(ErrorCodes.AlbumItemInvalidType, docAttempt.ErrorCode);

        // Thêm ảnh thành công + tự gán cover
        var added = await service.AddItemsAsync(owner.Id, friendsAlbum.Value.Id, new AddAlbumItemsRequest([photo.Id]));
        Assert.True(added.Succeeded);
        Assert.Equal(photo.Id, added.Value!.CoverMediaId);
        Assert.Single(added.Value.Items);

        // Quyền xem theo từng đối tượng
        var ownerList = await service.GetUserAlbumsAsync(owner.Id, owner.Id);
        Assert.Equal(3, ownerList.Value!.Count);

        var friendList = await service.GetUserAlbumsAsync(friend.Id, owner.Id);
        Assert.Equal(2, friendList.Value!.Count);

        var strangerList = await service.GetUserAlbumsAsync(stranger.Id, owner.Id);
        Assert.Single(strangerList.Value!);

        var strangerPrivate = await service.GetByIdAsync(stranger.Id, privateAlbum.Value!.Id);
        Assert.False(strangerPrivate.Succeeded);
        Assert.Equal(ErrorCodes.AlbumNotFound, strangerPrivate.ErrorCode);
    }
}
