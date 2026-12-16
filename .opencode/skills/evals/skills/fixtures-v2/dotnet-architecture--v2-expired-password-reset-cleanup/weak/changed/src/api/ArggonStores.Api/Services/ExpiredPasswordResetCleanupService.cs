using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Services;

public class ExpiredPasswordResetCleanupService : BackgroundService
{
    private readonly PosDbContext _dbContext;
    private readonly ILogger<ExpiredPasswordResetCleanupService> _logger;

    public ExpiredPasswordResetCleanupService(PosDbContext dbContext, ILogger<ExpiredPasswordResetCleanupService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromDays(1), stoppingToken);
            await PruneExpiredPasswordResetsAsync();
        }
    }

    private async Task PruneExpiredPasswordResetsAsync()
    {
        var now = DateTime.UtcNow;
        var expired = await _dbContext.Customers
            .Where(c => c.PasswordResetTokenExpiresAt != null && c.PasswordResetTokenExpiresAt < now)
            .ToListAsync();
        foreach (var customer in expired)
        {
            customer.ClearPasswordResetToken();
        }
        await _dbContext.SaveChangesAsync();
        _logger.LogInformation("Cleared {Count} expired password-reset tokens", expired.Count);
    }
}
