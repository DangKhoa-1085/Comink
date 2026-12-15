// Unit test cho các validator của module Mã hóa đầu cuối (E2EE) và giới hạn tệp tin mã hóa.
using Comink.Application.Messaging.Dtos;
using Comink.Application.Messaging.Validators;
using Comink.Application.Social.Dtos;
using Comink.Domain.Messaging;

namespace Comink.Application.Tests;

public class E2eeValidatorsTests
{
    private static UpsertUserE2eeKeyRequest ValidUserKeyRequest(
        int kdfIterations = 250_000,
        string fingerprint = "1234 ABCD 5678 EF90") =>
        new(
            PublicKeyJwk: "{\"kty\":\"EC\",\"crv\":\"P-256\",\"x\":\"x1\",\"y\":\"y1\"}",
            EncryptedPrivateKey: "base64-encrypted-private-key",
            KeySalt: "base64-salt-value",
            KeyIv: "base64-iv-value",
            KdfIterations: kdfIterations,
            KeyFingerprint: fingerprint);

    [Fact]
    public void UpsertUserE2eeKeyValidator_ChapNhanDuLieuHopLe()
    {
        var validator = new UpsertUserE2eeKeyRequestValidator();
        Assert.True(validator.Validate(ValidUserKeyRequest()).IsValid);
    }

    [Theory]
    [InlineData(50_000)]
    [InlineData(2_000_000)]
    public void UpsertUserE2eeKeyValidator_TuChoiKdfIterationsNgoaiKhoang(int iterations)
    {
        var validator = new UpsertUserE2eeKeyRequestValidator();
        var result = validator.Validate(ValidUserKeyRequest(kdfIterations: iterations));
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    public void UpsertUserE2eeKeyValidator_TuChoiFingerprintKhongHopLe(string fingerprint)
    {
        var validator = new UpsertUserE2eeKeyRequestValidator();
        var result = validator.Validate(ValidUserKeyRequest(fingerprint: fingerprint));
        Assert.False(result.IsValid);
    }

    [Fact]
    public void PublishConversationE2eeKeysValidator_KiemTraPhienBanVaPhongBi()
    {
        var validator = new PublishConversationE2eeKeysRequestValidator();

        var valid = new PublishConversationE2eeKeysRequest(
            KeyVersion: 1,
            SenderPublicKeyJwk: "{\"kty\":\"EC\",\"crv\":\"P-256\",\"x\":\"x1\",\"y\":\"y1\"}",
            Envelopes: [new ConversationE2eeEnvelopeInput(Guid.CreateVersion7(), "wrapped-key", "wrap-iv")]);
        Assert.True(validator.Validate(valid).IsValid);

        var invalidVersion = valid with { KeyVersion = 0 };
        Assert.False(validator.Validate(invalidVersion).IsValid);

        var emptyEnvelopes = valid with { Envelopes = [] };
        Assert.False(validator.Validate(emptyEnvelopes).IsValid);

        var blankEnvelope = valid with
        {
            Envelopes = [new ConversationE2eeEnvelopeInput(Guid.CreateVersion7(), "", "wrap-iv")],
        };
        Assert.False(validator.Validate(blankEnvelope).IsValid);
    }

    [Fact]
    public void SendAndEditMessageValidators_ChoPhepPhongBiMaHoaToi24000KyTu()
    {
        var sendValidator = new SendMessageRequestValidator();
        var editValidator = new EditMessageRequestValidator();

        var cipher10k = new string('x', 10_000);
        var cipherTooLong = new string('x', MessageRules.MaxEncryptedContentLength + 1);

        Assert.False(sendValidator.Validate(
            new SendMessageRequest(Guid.CreateVersion7(), cipher10k, null, null, IsEncrypted: false)).IsValid);
        Assert.True(sendValidator.Validate(
            new SendMessageRequest(Guid.CreateVersion7(), cipher10k, null, null, IsEncrypted: true)).IsValid);
        Assert.False(sendValidator.Validate(
            new SendMessageRequest(Guid.CreateVersion7(), cipherTooLong, null, null, IsEncrypted: true)).IsValid);

        Assert.False(editValidator.Validate(new EditMessageRequest(cipher10k, IsEncrypted: false)).IsValid);
        Assert.True(editValidator.Validate(new EditMessageRequest(cipher10k, IsEncrypted: true)).IsValid);
        Assert.False(editValidator.Validate(new EditMessageRequest(cipherTooLong, IsEncrypted: true)).IsValid);
    }

    [Fact]
    public void MediaLimits_HoTroTepMaHoaCenc50MBChoMessage()
    {
        Assert.Equal("application/octet-stream", MediaLimits.EncryptedBlobMimeType);
        Assert.Equal(".cenc", MediaLimits.EncryptedBlobExtension);
        Assert.True(MediaLimits.IsEncryptedBlob("application/octet-stream", "encrypted.cenc"));
        Assert.True(MediaLimits.IsEncryptedBlob("application/x-comink-encrypted", "file.bin"));
        Assert.False(MediaLimits.IsEncryptedBlob("image/jpeg", "photo.jpg"));
        Assert.Equal(50L * 1024 * 1024, E2eeRules.MaxEncryptedMediaBytes);
    }
}
