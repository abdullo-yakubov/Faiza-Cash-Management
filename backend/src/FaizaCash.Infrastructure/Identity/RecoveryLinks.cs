using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;

namespace FaizaCash.Infrastructure;

public sealed class RecoveryLinks(IDataProtectionProvider keys)
{
    private readonly ITimeLimitedDataProtector protector =
        keys.CreateProtector("FaizaCash.EmailPasswordRecovery.v1").ToTimeLimitedDataProtector();

    public string Issue(Guid id, string passwordHash) =>
        protector.Protect($"{id}|{Tokens.Hash(passwordHash)}", TimeSpan.FromMinutes(15));

    public (Guid UserId, string PasswordStamp)? Read(string? token)
    {
        if (token is not { Length: > 0 and <= 2048 }) return null;
        try
        {
            var fields = protector.Unprotect(token).Split('|');
            return fields.Length == 2 && Guid.TryParse(fields[0], out var id) ? (id, fields[1]) : null;
        }
        catch (CryptographicException) { return null; }
    }
}
