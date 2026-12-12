using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace backend.Services.Notification;

// Defines the notification background worker behavior and data used by this feature.
public class NotificationBackgroundWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationBackgroundWorker> _logger;
    private readonly AutoResetEvent _trigger = new(false);

    public NotificationBackgroundWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<NotificationBackgroundWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Performs trigger immediate processing for this feature.
    public void TriggerImmediateProcessing()
    {
        _trigger.Set();
    }

    // Handles the required workflow.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("NotificationBackgroundWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using (var scope = _scopeFactory.CreateScope())
                {
                    var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();
                    int processed;
                    do
                    {
                        processed = await notificationService.ProcessOutboxBatchAsync(20, stoppingToken);
                    }
                    while (processed > 0 && !stoppingToken.IsCancellationRequested);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in NotificationBackgroundWorker execution cycle.");
            }

            try
            {
                // Wait for either trigger or 4 seconds interval
                await Task.Run(() => _trigger.WaitOne(4000), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("NotificationBackgroundWorker stopping gracefully.");
    }
}
