using Microsoft.Extensions.Options;
using FaizaDistribution.Api.Settings;
using System.Net;
using System.Net.Mail;
using System.Threading.Channels;
using FaizaDistribution.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FaizaDistribution.Api;

/// <summary>Письмо в очереди: запрос ссылки по адресу, ссылка от администратора или уведомление о смене пароля.</summary>
public sealed record MailJob(string Kind, string? Email = null, Guid? UserId = null);

// Queue every valid address before looking it up so account status and SMTP latency stay private.
public sealed class RecoveryMail(IServiceScopeFactory scopes, IOptions<RecoverySettings> options, IOptions<FrontendSettings> frontend,
    RecoveryLinks links, IHostEnvironment environment, ILogger<RecoveryMail> logger) : BackgroundService
{
    private readonly RecoverySettings settings = options.Value;
    private readonly Channel<MailJob> queue = Channel.CreateBounded<MailJob>(128);
    private readonly Uri? origin = Uri.TryCreate(options.Value.Origin ?? frontend.Value.Origin,
        UriKind.Absolute, out var uri) ? uri : null;
    private readonly string? host = options.Value.SmtpHost;
    private readonly string? sender = options.Value.From;

    /// <summary>Время последней успешной отправки и последней ошибки — для страницы состояния системы.</summary>
    public DateTimeOffset? LastSentAt { get; private set; }
    public DateTimeOffset? LastFailureAt { get; private set; }

    public bool Configured => origin is not null && string.IsNullOrEmpty(origin.UserInfo)
        && (origin.Scheme == "https" || ((environment.IsDevelopment() || environment.IsEnvironment("Test")) && origin.IsLoopback && origin.Scheme == "http"))
        && IsMailbox(sender) && !string.IsNullOrWhiteSpace(host);
    public bool Enqueue(string email) => queue.Writer.TryWrite(new MailJob("recovery", email));
    public bool Enqueue(MailJob job) => Configured && queue.Writer.TryWrite(job);
    internal static bool IsMailbox(string? email) => email is { Length: > 0 and <= 254 }
        && !email.Any(char.IsControl) && MailAddress.TryCreate(email, out var address) && address.Address == email;

    public Uri ResetLink(string token) => new(origin!, "/#/reset-password?token=" + Uri.EscapeDataString(token));

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var recent = new MemoryCache(new MemoryCacheOptions { SizeLimit = 2048 });
        await foreach (var job in queue.Reader.ReadAllAsync(ct))
        {
            var key = job.Kind + ":" + (job.Email ?? job.UserId?.ToString());
            if (job.Kind == "recovery" && recent.TryGetValue(key, out _)) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CashDb>();
                var user = job.UserId is { } id
                    ? await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Active && x.Id == id, ct)
                    : await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Active && (x.Email == job.Email || x.Email == null && x.Login == job.Email), ct);
                var address = user?.Email ?? (IsMailbox(user?.Login) ? user!.Login : null);
                if (user is null || address is null) continue;
                var (subject, body) = job.Kind switch
                {
                    "recovery" => ("Восстановление доступа к FAIZA Distribution Company",
                        $"Для смены пароля откройте ссылку в течение 15 минут:\n\n{ResetLink(links.Issue(user.Id, user.PasswordHash))}\n\nЕсли запрос отправили не вы, проигнорируйте письмо."),
                    "admin_reset" => ("Сброс пароля FAIZA Distribution Company",
                        $"Администратор подготовил смену вашего пароля. Ссылка действует 24 часа и только один раз:\n\n{ResetLink(links.Issue(user.Id, user.PasswordHash, RecoveryLinks.AdminLifetime))}\n\nПосле смены пароля потребуется вход с двухфакторным кодом."),
                    "password_changed" => ("Пароль FAIZA Distribution Company изменён",
                        "Пароль вашей учётной записи изменён, все прежние сеансы завершены. Если это сделали не вы, немедленно обратитесь к администратору."),
                    _ => (null, null)
                };
                if (subject is null) continue;
                using var message = new MailMessage(sender!, address, subject, body);
                using var smtp = new SmtpClient(host!, settings.SmtpPort ?? RecoverySettings.DefaultSmtpPort) { EnableSsl = environment.IsProduction() || (settings.SmtpSsl ?? true) };
                if (!string.IsNullOrEmpty(settings.SmtpUser))
                    smtp.Credentials = new NetworkCredential(settings.SmtpUser, settings.SmtpPassword);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await smtp.SendMailAsync(message, timeout.Token);
                LastSentAt = DateTimeOffset.UtcNow;
                if (job.Kind == "recovery")
                    recent.Set(key, true, new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(2)));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                LastFailureAt = DateTimeOffset.UtcNow;
                logger.LogWarning("Mail delivery failed ({Kind}, {ErrorType}).", job.Kind, ex.GetType().Name);
            }
        }
    }
}
