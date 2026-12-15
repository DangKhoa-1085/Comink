// Test đơn vị cho quy tắc mã hóa đầu cuối (E2EE) và giới hạn độ dài tin nhắn mã hóa.
using Comink.Domain.Messaging;

namespace Comink.Domain.Tests;

public class E2eeRulesTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(99_999, false)]
    [InlineData(100_000, true)]
    [InlineData(250_000, true)]
    [InlineData(1_000_000, true)]
    [InlineData(1_000_001, false)]
    public void IsValidIterations_KiemTraKhoangChoPhep(int iterations, bool expected) =>
        Assert.Equal(expected, E2eeRules.IsValidIterations(iterations));

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("1234567", false)]
    [InlineData("ABCD1234-EFGH5678", true)]
    public void IsValidFingerprint_KiemTraDoDaiHopLe(string? fingerprint, bool expected) =>
        Assert.Equal(expected, E2eeRules.IsValidFingerprint(fingerprint));

    [Fact]
    public void IsValidFingerprint_TuChoiVuotQuaGioiHanToiDa()
    {
        var tooLong = new string('A', E2eeRules.MaxFingerprintLength + 1);
        Assert.False(E2eeRules.IsValidFingerprint(tooLong));
    }

    [Fact]
    public void IsContentLengthValid_PhanBietBanRoVaBanMaHoa()
    {
        var plainBoundary = new string('a', MessageRules.MaxContentLength);
        var plainTooLong = new string('a', MessageRules.MaxContentLength + 1);
        var cipherBoundary = new string('b', MessageRules.MaxEncryptedContentLength);
        var cipherTooLong = new string('b', MessageRules.MaxEncryptedContentLength + 1);

        Assert.True(MessageRules.IsContentLengthValid(plainBoundary, isEncrypted: false));
        Assert.False(MessageRules.IsContentLengthValid(plainTooLong, isEncrypted: false));

        Assert.True(MessageRules.IsContentLengthValid(plainTooLong, isEncrypted: true));
        Assert.True(MessageRules.IsContentLengthValid(cipherBoundary, isEncrypted: true));
        Assert.False(MessageRules.IsContentLengthValid(cipherTooLong, isEncrypted: true));
    }

    [Fact]
    public void MaxEncryptedMediaBytes_Bang50MB()
    {
        Assert.Equal(50L * 1024 * 1024, E2eeRules.MaxEncryptedMediaBytes);
    }
}
