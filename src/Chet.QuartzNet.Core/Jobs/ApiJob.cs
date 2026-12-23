using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Chet.QuartzNet.Core.Configuration;
using Chet.QuartzNet.Core.Consts;
using Chet.QuartzNet.Core.Helpers;
using Chet.QuartzNet.Core.Interfaces;
using Chet.QuartzNet.Models.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace Chet.QuartzNet.Core.Jobs;

/// <summary>
/// API作业执行逻辑
/// </summary>
public class ApiJob : IJob
{
    /// <summary>
    /// API 响应内容最大读取字节数（1 MB），避免大响应占用内存
    /// </summary>
    private const int MaxResponseContentBytes = 1024 * 1024;

    private readonly IJobStorage _jobStorage;
    private readonly ILogger<ApiJob> _logger;
    private readonly bool _allowPrivateNetwork;

    // 静态 HttpClient 按配置复用：默认仅公网，开启 AllowPrivateNetwork 后允许私有网段。
    // 通过 ConnectCallback 在建立连接前再次校验目标 IP，防止 DNS 重绑定绕过校验；
    // 禁用自动重定向，避免被重定向到禁止访问的地址。
    // 勾选跳过 SSL 验证时使用不校验证书的客户端（仅建议内网/测试环境使用）。
    private static readonly Lazy<HttpClient> _strictHttpClient = new(() =>
        CreateHttpClient(allowPrivateNetwork: false)
    );
    private static readonly Lazy<HttpClient> _privateHttpClient = new(() =>
        CreateHttpClient(allowPrivateNetwork: true)
    );
    private static readonly Lazy<HttpClient> _strictSslSkipHttpClient = new(() =>
        CreateHttpClient(allowPrivateNetwork: false, skipSslValidation: true)
    );
    private static readonly Lazy<HttpClient> _privateSslSkipHttpClient = new(() =>
        CreateHttpClient(allowPrivateNetwork: true, skipSslValidation: true)
    );

    private static HttpClient CreateHttpClient(
        bool allowPrivateNetwork,
        bool skipSslValidation = false
    )
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = (context, cancellationToken) =>
                ConnectSafeAsync(context, cancellationToken, allowPrivateNetwork),
        };

        if (skipSslValidation)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = (
                sender,
                cert,
                chain,
                sslPolicyErrors
            ) => true;
        }

        return new HttpClient(handler)
        {
            // 设置足够大的超时时间，由CancellationTokenSource控制实际超时
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    private static async ValueTask<Stream> ConnectSafeAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken,
        bool allowPrivateNetwork
    )
    {
        var host = context.DnsEndPoint.Host;
        var port = context.DnsEndPoint.Port;
        var addresses = await ApiUrlValidator.ResolveAsync(host, cancellationToken);
        if (addresses.Length == 0)
        {
            throw new HttpRequestException($"无法解析API目标主机: {host}");
        }

        if (addresses.Any(address => ApiUrlValidator.IsBlockedAddress(address, allowPrivateNetwork)))
        {
            throw new HttpRequestException(
                allowPrivateNetwork
                    ? "API目标地址不允许指向回环、链路本地或保留地址"
                    : "API目标地址不允许指向内网、回环或保留地址"
            );
        }

        Exception? lastException = null;
        foreach (var address in addresses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };
            try
            {
                await socket.ConnectAsync(address, port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex)
            {
                socket.Dispose();
                lastException = ex;
            }
        }

        throw new HttpRequestException(
            $"无法连接到API目标主机: {host}",
            lastException
        );
    }

    public ApiJob(
        IJobStorage jobStorage,
        ILogger<ApiJob> logger,
        IOptions<QuartzUIOptions> options
    )
    {
        _jobStorage = jobStorage;
        _logger = logger;
        _allowPrivateNetwork = options.Value.AllowPrivateNetwork;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        var jobName = context.JobDetail.Key.Name;
        var jobGroup = context.JobDetail.Key.Group;

        // 获取作业信息
        var jobInfo = await _jobStorage.GetJobAsync(jobName, jobGroup, context.CancellationToken);
        if (jobInfo == null)
        {
            _logger.LogFailure("执行API作业", $"作业信息不存在 - {jobGroup}.{jobName}");
            throw new JobExecutionException("作业信息不存在");
        }

        // 检查作业是否被暂停（手动触发时允许执行暂停中的作业）
        bool isManualTrigger =
            context.MergedJobDataMap.TryGetValue(
                QuartzJobConst.IsManualTrigger,
                out var manualTriggerValue
            )
            && manualTriggerValue is bool
            && (bool)manualTriggerValue;

        // 检查作业是否已启用（执行层兜底：手动触发允许执行未启用作业，定时/补偿触发不允许）
        if (!jobInfo.IsEnabled && !isManualTrigger)
        {
            _logger.LogWarn(
                "执行API作业",
                $"作业执行被跳过, 作业未启用 - {jobGroup}.{jobName}"
            );
            throw new JobExecutionException($"作业 {jobGroup}.{jobName} 未启用，本次执行被跳过");
        }

        if (jobInfo.Status == JobStatus.Paused && !isManualTrigger)
        {
            _logger.LogWarn("执行API作业", $"作业执行被跳过, 作业已被暂停 - {jobGroup}.{jobName}");
            // 不能静默返回：否则监听器会把本次执行记为「成功」，与 DLL 作业的行为也不一致
            throw new JobExecutionException($"作业 {jobGroup}.{jobName} 已被暂停，本次执行被跳过");
        }

        // 计算超时时间
        var timeoutSeconds = jobInfo.ApiTimeout > 0 ? jobInfo.ApiTimeout : 60;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        CancellationTokenSource? cts = null;

        try
        {
            _logger.LogInfo("执行API作业", $"开始执行API作业: {jobGroup}.{jobName}");

            // 验证作业类型
            if (jobInfo.JobType != JobTypeEnum.API)
            {
                throw new InvalidOperationException($"作业类型不是API: {jobInfo.JobType}");
            }

            // 验证必要的API信息
            if (string.IsNullOrEmpty(jobInfo.JobClassOrApi)) // JobClassOrApi存储API URL
            {
                throw new InvalidOperationException("API URL不能为空");
            }

            if (string.IsNullOrEmpty(jobInfo.ApiMethod))
            {
                throw new InvalidOperationException("API请求方法不能为空");
            }

            if (!ApiUrlValidator.IsAllowedMethod(jobInfo.ApiMethod))
            {
                throw new InvalidOperationException($"不支持的API请求方法: {jobInfo.ApiMethod}");
            }

            // 执行前再次校验目标地址，拒绝禁止访问的地址与非法 URL
            var urlValidation = await ApiUrlValidator.ValidateAsync(
                jobInfo.JobClassOrApi,
                context.CancellationToken,
                _allowPrivateNetwork
            );
            if (!urlValidation.Success)
            {
                throw new InvalidOperationException(urlValidation.Error);
            }

            var skipSslValidation =
                jobInfo.SkipSslValidation
                && jobInfo.JobClassOrApi.Trim()
                    .StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (skipSslValidation)
            {
                _logger.LogWarn(
                    "执行API作业",
                    $"作业配置了跳过SSL验证，本次请求不校验服务器证书: {jobGroup}.{jobName}"
                );
            }

            // 创建请求消息
            var request = new HttpRequestMessage(
                new HttpMethod(jobInfo.ApiMethod.Trim().ToUpperInvariant()),
                jobInfo.JobClassOrApi.Trim()
            );

            // 添加请求头
            if (!string.IsNullOrEmpty(jobInfo.ApiHeaders))
            {
                try
                {
                    var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(
                        jobInfo.ApiHeaders
                    );
                    if (headers != null)
                    {
                        foreach (var header in headers)
                        {
                            if (
                                header.Key.Equals(
                                    "Content-Type",
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                            {
                                if (request.Content != null)
                                {
                                    request.Content.Headers.ContentType = new MediaTypeHeaderValue(
                                        header.Value
                                    );
                                }
                            }
                            else if (
                                header.Key.Equals("Accept", StringComparison.OrdinalIgnoreCase)
                            )
                            {
                                request.Headers.Accept.Add(
                                    new MediaTypeWithQualityHeaderValue(header.Value)
                                );
                            }
                            else
                            {
                                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogFailure(
                        "执行API作业",
                        $"解析API请求头失败: {jobGroup}.{jobName}, 错误: {ex.Message}",
                        ex
                    );
                }
            }

            // 添加请求体
            if (!string.IsNullOrEmpty(jobInfo.ApiBody))
            {
                request.Content = new StringContent(
                    jobInfo.ApiBody,
                    Encoding.UTF8,
                    "application/json"
                );
            }

            // 使用CancellationTokenSource来设置请求超时, 而不是修改HttpClient的Timeout属性
            // 同时链接中断令牌：删除/禁用作业时可通过 Interrupt 立即终止请求
            cts = new CancellationTokenSource(timeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                context.CancellationToken,
                cts.Token
            );

            // 发送请求
            var httpClient = (_allowPrivateNetwork, skipSslValidation) switch
            {
                (true, true) => _privateSslSkipHttpClient.Value,
                (true, false) => _privateHttpClient.Value,
                (false, true) => _strictSslSkipHttpClient.Value,
                (false, false) => _strictHttpClient.Value,
            };
            using var response = await httpClient.SendAsync(request, linkedCts.Token);

            // 检查响应状态码
            response.EnsureSuccessStatusCode();

            // 限制响应体大小，避免大响应占用内存
            var responseContent = await ReadResponseContentAsync(
                response,
                linkedCts.Token
            );

            context.Result = responseContent;

            _logger.LogSuccess("执行API作业", $"{jobGroup}.{jobName}");
        }
        catch (OperationCanceledException ex)
        {
            // 区分超时、作业取消和人工中断（删除/禁用作业）
            if (cts?.IsCancellationRequested == true)
            {
                _logger.LogFailure("执行API作业", $"API请求超时: {jobGroup}.{jobName}", ex);
            }
            else if (context.CancellationToken.IsCancellationRequested)
            {
                // 调度器 Interrupt（删除/禁用作业）触发的取消，不算失败
                _logger.LogInfo("执行API作业", $"作业被中断: {jobGroup}.{jobName}");
            }
            else
            {
                _logger.LogFailure("执行API作业", $"请求被取消: {jobGroup}.{jobName}", ex);
            }
            throw new JobExecutionException(ex);
        }
        catch (Exception ex)
        {
            _logger.LogFailure("执行API作业", ex);
            throw new JobExecutionException(ex);
        }
        finally
        {
            // 释放CancellationTokenSource资源
            cts?.Dispose();
        }
    }

    private static async Task<string> ReadResponseContentAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        if (response.Content == null)
        {
            return string.Empty;
        }

        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength.HasValue && contentLength.Value > MaxResponseContentBytes)
        {
            throw new InvalidOperationException(
                $"API响应内容超过最大限制 {MaxResponseContentBytes} 字节"
            );
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var totalRead = 0;
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            totalRead += read;
            if (totalRead > MaxResponseContentBytes)
            {
                throw new InvalidOperationException(
                    $"API响应内容超过最大限制 {MaxResponseContentBytes} 字节"
                );
            }
            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
