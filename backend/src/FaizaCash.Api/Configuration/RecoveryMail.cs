using System.Net;
using System.Net.Mail;
using System.Threading.Channels;
using FaizaCash.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FaizaCash.Api;

// Queue every valid address before looking it up so account status and SMTP latency stay private.
public sealed class RecoveryMail(IServiceScopeFactory scopes, IConfiguration settings,
    RecoveryLinks links, IHostEnvironment environment, ILogger<RecoveryMail> logger) : BackgroundService
{
    private readonly Channel<string> queue = Channel.CreateBounded<string>(128);
    private readonly Uri? origin = Uri.TryCreate(settings["Recovery:Origin"] ?? settings["Frontend:Origin"],
        UriKind.Absolute, out var uri) ? uri : null;
    private readonly string? host = settings["Recovery:SmtpHost"];
    private readonly string? sender = settings["Recovery:From"];
    public bool Configured => origin is not null && string.IsNullOrEmpty(origin.UserInfo)
        && (origin.Scheme == "https" || (environment.IsDevelopment() && origin.IsLoopback && origin.Scheme == "http"))
        && IsMailbox(sender) && !string.IsNullOrWhiteSpace(host);
    public bool Enqueue(string email) => queue.Writer.TryWrite(email);
    internal static bool IsMailbox(string? email) => email is { Length: > 0 and <= 254 }
        && !email.Any(char.IsControl) && MailAddress.TryCreate(email, out var address) && address.Address == email;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var recent = new MemoryCache(new MemoryCacheOptions { SizeLimit = 2048 });
        await foreach (var email in queue.Reader.ReadAllAsync(ct))
        {
            if (recent.TryGetValue(email, out _)) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CashDb>();
                var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Active && x.Login == email, ct);
                if (user is null) continue;
                var token = links.Issue(user.Id, user.PasswordHash);
                var link = new Uri(origin!, "/#/reset-password?token=" + Uri.EscapeDataString(token));
                using var message = new MailMessage(sender!, user.Login, "Восстановление доступа к Faiza Cash",
                    $"Для смены пароля откройте ссылку в течение 15 минут:\n\n{link}\n\nЕсли запрос отправили не вы, проигнорируйте письмо.");
                using var smtp = new SmtpClient(host!, settings.GetValue("Recovery:SmtpPort", 587)) { EnableSsl = true };
                if (!string.IsNullOrEmpty(settings["Recovery:SmtpUser"]))
                    smtp.Credentials = new NetworkCredential(settings["Recovery:SmtpUser"], settings["Recovery:SmtpPassword"]);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await smtp.SendMailAsync(message, timeout.Token);
                recent.Set(email, true, new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(2)));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Recovery email delivery failed ({ErrorType}).", ex.GetType().Name);
            }
        }
    }
}
