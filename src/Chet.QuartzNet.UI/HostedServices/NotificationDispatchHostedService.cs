using Chet.QuartzNet.Core.Interfaces;
using Chet.QuartzNet.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chet.QuartzNet.UI.HostedServices;

/// <summary>
/// 通知后台发送服务：从有界队列读取作业执行通知并异步发送，
/// 避免在 Quartz 作业执行收尾阶段同步等待外部 HTTP 请求。
/// </summary>
public sealed class NotificationDispatchHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly INotificationQueue _queue;
    private readonly ILogger<NotificationDispatchHostedService> _logger;

    public NotificationDispatchHostedService(
        IServiceScopeFactory scopeFactory,
        INotificationQueue queue,
        ILogger<NotificationDispatchHostedService> logger
    )
    {
        _scopeFactory = scopeFactory;
        _queue = queue;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            JobExecutionNotificationMessage item;
            try
            {
                item = await _queue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var notificationService =
                    scope.ServiceProvider.GetService<INotificationService>();
                if (notificationService == null)
                {
                    continue;
                }

                await notificationService.SendJobExecutionNotificationAsync(
                    item.JobName,
                    item.JobGroup,
                    item.Success,
                    item.Message,
                    item.Duration,
                    item.ErrorMessage,
                    stoppingToken
                );
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "后台发送作业执行通知失败: {JobGroup}.{JobName}",
                    item.JobGroup,
                    item.JobName
                );
            }
        }
    }
}
