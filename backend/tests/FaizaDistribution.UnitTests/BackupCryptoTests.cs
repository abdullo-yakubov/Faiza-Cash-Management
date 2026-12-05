using System.Security.Cryptography;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure.Services;
using Xunit;

namespace FaizaDistribution.UnitTests;

public sealed class BackupCryptoTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1048576)]
    [InlineData(2500000)]
    public void RoundTripsAndDetectsDamage(int size)
    {
        var directory = Directory.CreateTempSubdirectory("faiza-crypto").FullName;
        try
        {
            string plain = Path.Combine(directory, "a"), sealedFile = Path.Combine(directory, "b"), restored = Path.Combine(directory, "c");
            var data = RandomNumberGenerator.GetBytes(size);
            var key = RandomNumberGenerator.GetBytes(32);
            File.WriteAllBytes(plain, data);
            BackupCrypto.Encrypt(plain, sealedFile, key);
            Assert.True(BackupCrypto.IsEncrypted(sealedFile));
            BackupCrypto.Decrypt(sealedFile, restored, key);
            Assert.Equal(data, File.ReadAllBytes(restored));
            Assert.Throws<BusinessException>(() => BackupCrypto.Decrypt(sealedFile, restored, RandomNumberGenerator.GetBytes(32)));
            var bytes = File.ReadAllBytes(sealedFile);
            if (size > 1048576)
            {
                File.WriteAllBytes(sealedFile, bytes[..(12 + 1048576 + 16)]);
                Assert.Throws<BusinessException>(() => BackupCrypto.Decrypt(sealedFile, restored, key));
            }
            bytes[^1] ^= 1;
            File.WriteAllBytes(sealedFile, bytes);
            Assert.Throws<BusinessException>(() => BackupCrypto.Decrypt(sealedFile, restored, key));
        }
        finally { Directory.Delete(directory, true); }
    }
}
