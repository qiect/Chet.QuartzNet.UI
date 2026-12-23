using Chet.QuartzNet.Core.Helpers;
using Chet.QuartzNet.Core.Interfaces;
using Chet.QuartzNet.EFCore.Data;
using Chet.QuartzNet.Models.DTOs;
using Chet.QuartzNet.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Chet.QuartzNet.EFCore.Services;

/// <summary>
/// EFCore数据库存储实现
/// </summary>
public class EFCoreJobStorage : IJobStorage
{
    private readonly QuartzDbContext _dbContext;
    private readonly ILogger<EFCoreJobStorage> _logger;

    /// <summary>
    /// 初始化 EFCoreJobStorage 实例
    /// </summary>
    /// <param name="dbContext">数据库上下文实例</param>
    /// <param name="logger">日志记录器实例</param>
    public EFCoreJobStorage(QuartzDbContext dbContext, ILogger<EFCoreJobStorage> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    #region 初始化数据库

    /// <summary>
    /// 初始化数据库存储，应用所有未应用的迁移
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>初始化成功返回 true，失败返回 false</returns>
    public async Task<bool> InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // 应用所有未应用的迁移
            await _dbContext.Database.MigrateAsync(cancellationToken);

            _logger.LogInfo("初始化数据库存储", "EFCore数据库存储初始化成功");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("初始化数据库存储", ex);
            return false;
        }
    }

    /// <summary>
    /// 检查数据库存储是否已初始化
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已初始化返回 true，未初始化返回 false</returns>
    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.Database.CanConnectAsync(cancellationToken);
        }
        catch
        {
            return false;
        }
    }

    #endregion

    #region 作业管理

    /// <summary>
    /// 添加作业
    /// </summary>
    /// <param name="jobInfo">作业信息对象</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>添加成功返回 true，失败返回 false</returns>
    public async Task<bool> AddJobAsync(
        QuartzJobInfo jobInfo,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            // 检查是否已存在
            var existingJob = await _dbContext.QuartzJobs.FirstOrDefaultAsync(
                j => j.JobName == jobInfo.JobName && j.JobGroup == jobInfo.JobGroup,
                cancellationToken
            );

            if (existingJob != null)
            {
                _logger.LogWarn("添加作业", "作业已存在: {JobKey}", jobInfo.GetJobKey());
                return false;
            }

            await _dbContext.QuartzJobs.AddAsync(jobInfo, cancellationToken);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInfo("添加作业", "作业添加成功: {JobKey}", jobInfo.GetJobKey());
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("添加作业", $"作业 {jobInfo.GetJobKey()}", ex);
            return false;
        }
    }

    /// <summary>
    /// 更新作业
    /// </summary>
    /// <param name="jobInfo">作业信息对象，包含更新后的作业数据</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新成功返回 true，失败返回 false</returns>
    public async Task<bool> UpdateJobAsync(
        QuartzJobInfo jobInfo,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var existingJob = await _dbContext.QuartzJobs.FirstOrDefaultAsync(
                j => j.JobName == jobInfo.JobName && j.JobGroup == jobInfo.JobGroup,
                cancellationToken
            );

            if (existingJob == null)
            {
                _logger.LogWarn("更新作业", "作业不存在: {JobKey}", jobInfo.GetJobKey());
                return false;
            }

            // 更新属性
            existingJob.TriggerName = jobInfo.TriggerName;
            existingJob.TriggerGroup = jobInfo.TriggerGroup;
            existingJob.CronExpression = jobInfo.CronExpression;
            existingJob.Description = jobInfo.Description;
            existingJob.JobType = jobInfo.JobType;
            existingJob.JobClassOrApi = jobInfo.JobClassOrApi;
            existingJob.JobData = jobInfo.JobData;
            existingJob.ApiMethod = jobInfo.ApiMethod;
            existingJob.ApiHeaders = jobInfo.ApiHeaders;
            existingJob.ApiBody = jobInfo.ApiBody;
            existingJob.ApiTimeout = jobInfo.ApiTimeout;
            existingJob.RetryCount = jobInfo.RetryCount;
            existingJob.RetryIntervalSeconds = jobInfo.RetryIntervalSeconds;
            existingJob.SkipSslValidation = jobInfo.SkipSslValidation;
            existingJob.DisallowConcurrentExecution = jobInfo.DisallowConcurrentExecution;
            existingJob.Dependencies = jobInfo.Dependencies;
            existingJob.StartTime = jobInfo.StartTime;
            existingJob.EndTime = jobInfo.EndTime;
            existingJob.NextRunTime = jobInfo.NextRunTime;
            existingJob.PreviousRunTime = jobInfo.PreviousRunTime;
            existingJob.IsEnabled = jobInfo.IsEnabled;
            existingJob.Status = jobInfo.Status;
            existingJob.UpdateTime = jobInfo.UpdateTime;
            existingJob.UpdateBy = jobInfo.UpdateBy;
            existingJob.Remark = jobInfo.Remark;

            var result = await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogSuccess("更新作业", "作业: {JobKey}", jobInfo.GetJobKey());
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("更新作业", ex);
            return false;
        }
    }

    /// <summary>
    /// 根据作业名称和分组删除定时作业
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回 true，失败返回 false</returns>
    public async Task<bool> DeleteJobAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var job = await _dbContext.QuartzJobs.FirstOrDefaultAsync(
                j => j.JobName == jobName && j.JobGroup == jobGroup,
                cancellationToken
            );

            if (job == null)
            {
                _logger.LogWarn("删除作业", "作业不存在: {JobKey}", $"{jobGroup}.{jobName}");
                return false;
            }

            _dbContext.QuartzJobs.Remove(job);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogSuccess("删除作业", "作业: {JobKey}", $"{jobGroup}.{jobName}");
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("删除作业", ex);
            return false;
        }
    }

    /// <summary>
    /// 仅更新作业的执行时间字段，避免并发执行时整实体覆盖导致其他字段丢失更新
    /// </summary>
    public async Task<bool> UpdateJobExecutionTimesAsync(
        string jobName,
        string jobGroup,
        DateTime? nextRunTime,
        DateTime? previousRunTime,
        DateTime? updateTime,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = _dbContext.QuartzJobs.Where(j =>
                j.JobName == jobName && j.JobGroup == jobGroup
            );
            var affected = 0;
            if (previousRunTime.HasValue)
            {
                var previous = previousRunTime.Value;
                var update = updateTime ?? DateTime.Now;
                affected = await query.ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(j => j.NextRunTime, nextRunTime)
                            .SetProperty(j => j.PreviousRunTime, previous)
                            .SetProperty(j => j.UpdateTime, update),
                    cancellationToken
                );
            }
            else
            {
                var update = updateTime ?? DateTime.Now;
                affected = await query.ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(j => j.NextRunTime, nextRunTime)
                            .SetProperty(j => j.UpdateTime, update),
                    cancellationToken
                );
            }

            return affected > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("更新作业执行时间", ex);
            return false;
        }
    }

    /// <summary>
    /// 根据作业名称和分组获取单个定时作业信息
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的作业信息对象，找不到则返回 null</returns>
    public async Task<QuartzJobInfo?> GetJobAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _dbContext.QuartzJobs.FirstOrDefaultAsync(
                j => j.JobName == jobName && j.JobGroup == jobGroup,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取作业", ex);
            return null;
        }
    }

    /// <summary>
    /// 根据查询条件获取定时作业列表，支持分页、过滤和排序
    /// </summary>
    /// <param name="queryDto">查询条件对象，包含分页参数、过滤条件和排序规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>包含分页信息和作业列表的响应对象</returns>
    public async Task<PagedResponseDto<QuartzJobInfo>> GetJobsAsync(
        QuartzJobQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            // 只读查询使用 AsNoTracking，避免请求作用域内跟踪大量实体
            var query = _dbContext.QuartzJobs.AsNoTracking().AsQueryable();

            // 应用过滤条件
            if (!string.IsNullOrEmpty(queryDto.JobName))
            {
                query = query.Where(j => EF.Functions.Like(j.JobName, $"%{queryDto.JobName}%"));
            }

            if (!string.IsNullOrEmpty(queryDto.JobGroup))
            {
                query = query.Where(j => EF.Functions.Like(j.JobGroup, $"%{queryDto.JobGroup}%"));
            }

            if (!string.IsNullOrEmpty(queryDto.JobClassOrApi))
            {
                query = query.Where(j => EF.Functions.Like(j.JobClassOrApi, $"%{queryDto.JobClassOrApi}%"));
            }

            if (queryDto.Status.HasValue)
            {
                query = query.Where(j => j.Status == queryDto.Status.Value);
            }

            if (queryDto.IsEnabled.HasValue)
            {
                query = query.Where(j => j.IsEnabled == queryDto.IsEnabled.Value);
            }

            // 应用排序
            if (!string.IsNullOrEmpty(queryDto.SortBy) && !string.IsNullOrEmpty(queryDto.SortOrder))
            {
                var isAscending = queryDto.SortOrder.ToLower().StartsWith("asc");

                switch (queryDto.SortBy.ToLower())
                {
                    case "jobname":
                        query = isAscending
                            ? query.OrderBy(j => j.JobName)
                            : query.OrderByDescending(j => j.JobName);
                        break;
                    case "jobgroup":
                        query = isAscending
                            ? query.OrderBy(j => j.JobGroup)
                            : query.OrderByDescending(j => j.JobGroup);
                        break;
                    case "status":
                        query = isAscending
                            ? query.OrderBy(j => j.Status)
                            : query.OrderByDescending(j => j.Status);
                        break;
                    case "isenabled":
                        query = isAscending
                            ? query.OrderBy(j => j.IsEnabled)
                            : query.OrderByDescending(j => j.IsEnabled);
                        break;
                    case "createtime":
                        query = isAscending
                            ? query.OrderBy(j => j.CreateTime)
                            : query.OrderByDescending(j => j.CreateTime);
                        break;
                    case "updatetime":
                        query = isAscending
                            ? query.OrderBy(j => j.UpdateTime)
                            : query.OrderByDescending(j => j.UpdateTime);
                        break;
                    case "previousruntime":
                        query = isAscending
                            ? query.OrderBy(j => j.PreviousRunTime)
                            : query.OrderByDescending(j => j.PreviousRunTime);
                        break;
                    case "nextruntime":
                        query = isAscending
                            ? query.OrderBy(j => j.NextRunTime)
                            : query.OrderByDescending(j => j.NextRunTime);
                        break;
                    default:
                        // 默认按创建时间降序排序
                        query = query.OrderByDescending(j => j.CreateTime);
                        break;
                }
            }
            else
            {
                // 默认按创建时间降序排序
                query = query.OrderByDescending(j => j.CreateTime);
            }

            // 分页
            var totalCount = await query.CountAsync(cancellationToken);
            var pagedJobs = await query
                .Skip((queryDto.PageIndex - 1) * queryDto.PageSize)
                .Take(queryDto.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResponseDto<QuartzJobInfo>
            {
                Items = pagedJobs,
                TotalCount = totalCount,
                PageIndex = queryDto.PageIndex,
                PageSize = queryDto.PageSize,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取作业列表", ex);
            return new PagedResponseDto<QuartzJobInfo>();
        }
    }

    /// <summary>
    /// 获取所有作业列表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业列表</returns>
    public async Task<List<QuartzJobInfo>> GetAllJobsAsync(
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _dbContext.QuartzJobs.AsNoTracking().ToListAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取所有作业", ex);
            return new List<QuartzJobInfo>();
        }
    }

    /// <summary>
    /// 更新定时作业的状态
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="status">新的作业状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新成功返回 true，失败返回 false</returns>
    public async Task<bool> UpdateJobStatusAsync(
        string jobName,
        string jobGroup,
        JobStatus status,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var job = await _dbContext.QuartzJobs.FirstOrDefaultAsync(
                j => j.JobName == jobName && j.JobGroup == jobGroup,
                cancellationToken
            );

            if (job == null)
            {
                _logger.LogWarn("更新作业", "作业不存在: {JobKey}", $"{jobGroup}.{jobName}");
                return false;
            }

            job.Status = status;
            job.UpdateTime = DateTime.Now;

            var result = await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogSuccess(
                "更新作业",
                "作业: {JobKey}, 状态: {Status}",
                $"{jobGroup}.{jobName}",
                status
            );
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("更新作业", ex);
            return false;
        }
    }

    #endregion

    #region 作业日志

    /// <summary>
    /// 添加作业执行日志
    /// </summary>
    /// <param name="jobLog">作业日志对象</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>添加成功返回 true，失败返回 false</returns>
    public async Task<bool> AddJobLogAsync(
        QuartzJobLog jobLog,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            await _dbContext.QuartzJobLogs.AddAsync(jobLog, cancellationToken);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogSuccess("添加作业日志", "作业日志: {LogId}", jobLog.LogId);
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("添加作业日志", ex);
            return false;
        }
    }

    /// <summary>
    /// 根据查询条件获取作业执行日志列表，支持分页、过滤和排序
    /// </summary>
    /// <param name="queryDto">查询条件对象，包含分页参数、过滤条件和排序规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>包含分页信息和日志列表的响应对象</returns>
    public async Task<PagedResponseDto<QuartzJobLog>> GetJobLogsAsync(
        QuartzJobLogQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = BuildJobLogQuery(queryDto);

            // 分页
            var totalCount = await query.CountAsync(cancellationToken);
            var pagedLogs = await query
                .Skip((queryDto.PageIndex - 1) * queryDto.PageSize)
                .Take(queryDto.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResponseDto<QuartzJobLog>
            {
                Items = pagedLogs,
                TotalCount = totalCount,
                PageIndex = queryDto.PageIndex,
                PageSize = queryDto.PageSize,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取作业日志", ex);
            return new PagedResponseDto<QuartzJobLog>();
        }
    }

    /// <summary>
    /// 获取作业日志列表（仅列表字段，数据库层投影，不读取消息/异常/结果等大字段）
    /// </summary>
    public async Task<PagedResponseDto<QuartzJobLogDto>> GetJobLogListAsync(
        QuartzJobLogQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = BuildJobLogQuery(queryDto);

            var totalCount = await query.CountAsync(cancellationToken);
            var pagedLogs = await query
                .Skip((queryDto.PageIndex - 1) * queryDto.PageSize)
                .Take(queryDto.PageSize)
                .Select(l => new QuartzJobLogDto
                {
                    LogId = l.LogId,
                    JobName = l.JobName,
                    JobGroup = l.JobGroup,
                    Status = l.Status,
                    TriggerType = l.TriggerType,
                    StartTime = l.StartTime,
                    EndTime = l.EndTime,
                    Duration = l.Duration,
                    CompensationStatus = l.CompensationStatus,
                    RecoveryAttempt = l.RecoveryAttempt,
                    RecoverySourceLogId = l.RecoverySourceLogId,
                    SkipReason = l.SkipReason,
                })
                .ToListAsync(cancellationToken);

            return new PagedResponseDto<QuartzJobLogDto>
            {
                Items = pagedLogs,
                TotalCount = totalCount,
                PageIndex = queryDto.PageIndex,
                PageSize = queryDto.PageSize,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取作业日志列表", ex);
            return new PagedResponseDto<QuartzJobLogDto>();
        }
    }

    /// <summary>
    /// 构建作业日志查询（过滤与排序）
    /// </summary>
    private IQueryable<QuartzJobLog> BuildJobLogQuery(QuartzJobLogQueryDto queryDto)
    {
        // 只读查询使用 AsNoTracking，避免请求作用域内跟踪大量日志实体
        var query = _dbContext.QuartzJobLogs.AsNoTracking().AsQueryable();

        // 应用过滤条件
        if (!string.IsNullOrEmpty(queryDto.JobName))
        {
            query = query.Where(l => EF.Functions.Like(l.JobName, $"%{queryDto.JobName}%"));
        }

        if (!string.IsNullOrEmpty(queryDto.JobGroup))
        {
            query = query.Where(l => EF.Functions.Like(l.JobGroup, $"%{queryDto.JobGroup}%"));
        }

        if (queryDto.Status.HasValue)
        {
            query = query.Where(l => l.Status == queryDto.Status.Value);
        }

        if (queryDto.Statuses != null && queryDto.Statuses.Count > 0)
        {
            query = query.Where(l => queryDto.Statuses.Contains(l.Status));
        }

        if (queryDto.StartTime.HasValue)
        {
            query = query.Where(l => l.StartTime >= queryDto.StartTime.Value);
        }

        if (queryDto.EndTime.HasValue)
        {
            query = query.Where(l => l.StartTime <= queryDto.EndTime.Value);
        }

        // 开始时间范围查询（针对 StartTime 字段）
        if (queryDto.StartStartTime.HasValue)
        {
            query = query.Where(l => l.StartTime >= queryDto.StartStartTime.Value);
        }

        if (queryDto.EndStartTime.HasValue)
        {
            query = query.Where(l => l.StartTime <= queryDto.EndStartTime.Value);
        }

        // 结束时间范围查询（针对 EndTime 字段）
        if (queryDto.StartEndTime.HasValue)
        {
            query = query.Where(l => l.EndTime.HasValue && l.EndTime.Value >= queryDto.StartEndTime.Value);
        }

        if (queryDto.EndEndTime.HasValue)
        {
            query = query.Where(l => l.EndTime.HasValue && l.EndTime.Value <= queryDto.EndEndTime.Value);
        }

        // 应用排序
        if (!string.IsNullOrEmpty(queryDto.SortBy) && !string.IsNullOrEmpty(queryDto.SortOrder))
        {
            var isAscending = queryDto.SortOrder.ToLower().StartsWith("asc");

            switch (queryDto.SortBy.ToLower())
            {
                case "jobname":
                    query = isAscending
                        ? query.OrderBy(l => l.JobName)
                        : query.OrderByDescending(l => l.JobName);
                    break;
                case "jobgroup":
                    query = isAscending
                        ? query.OrderBy(l => l.JobGroup)
                        : query.OrderByDescending(l => l.JobGroup);
                    break;
                case "status":
                    query = isAscending
                        ? query.OrderBy(l => l.Status)
                        : query.OrderByDescending(l => l.Status);
                    break;
                case "createtime":
                    query = isAscending
                        ? query.OrderBy(l => l.CreateTime)
                        : query.OrderByDescending(l => l.CreateTime);
                    break;
                case "starttime":
                    query = isAscending
                        ? query.OrderBy(l => l.StartTime)
                        : query.OrderByDescending(l => l.StartTime);
                    break;
                case "endtime":
                    query = isAscending
                        ? query.OrderBy(l => l.EndTime)
                        : query.OrderByDescending(l => l.EndTime);
                    break;
                case "duration":
                    query = isAscending
                        ? query.OrderBy(l => l.Duration)
                        : query.OrderByDescending(l => l.Duration);
                    break;
                default:
                    // 默认按创建时间降序排序
                    query = query.OrderByDescending(l => l.CreateTime);
                    break;
            }
        }
        else
        {
            // 默认按创建时间降序排序
            query = query.OrderByDescending(l => l.CreateTime);
        }

        return query;
    }

    /// <summary>
    /// 获取指定作业最近一次执行日志
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最近一次日志，不存在返回null</returns>
    public async Task<QuartzJobLog?> GetLatestJobLogAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _dbContext
                .QuartzJobLogs.Where(l => l.JobName == jobName && l.JobGroup == jobGroup)
                .OrderByDescending(l => l.CreateTime)
                .FirstOrDefaultAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取作业最近一次日志", ex);
            return null;
        }
    }

    /// <summary>
    /// 清除指定天数之前的过期作业日志
    /// </summary>
    /// <param name="daysToKeep">保留天数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清除的日志数量</returns>
    public async Task<int> ClearExpiredLogsAsync(
        int daysToKeep,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var cutoffDate = DateTime.Now.AddDays(-daysToKeep);

            // 数据库层直接删除，避免把过期日志全部加载到内存后逐条删除
            var expiredCount = await _dbContext
                .QuartzJobLogs.Where(l => l.CreateTime < cutoffDate)
                .ExecuteDeleteAsync(cancellationToken);

            if (expiredCount > 0)
            {
                _logger.LogInfo("清理过期日志", "共计: {Count} 条", expiredCount);
            }

            return expiredCount;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("清理过期日志", ex);
            return 0;
        }
    }

    /// <summary>
    /// 清除超出最大保留条数的日志（仅保留最新的 maxCount 条）
    /// </summary>
    /// <param name="maxCount">最大保留条数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清除的日志数量</returns>
    public async Task<int> ClearOverflowLogsAsync(
        int maxCount,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            if (maxCount <= 0)
            {
                return 0;
            }

            var deleted = await DeleteOverflowLogsCoreAsync(
                maxCount,
                keepRecoveryChain: false,
                cancellationToken
            );

            if (deleted > 0)
            {
                _logger.LogInfo("清理超出保留条数的日志", "共计: {Count} 条", deleted);
            }

            return deleted;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("清理超出保留条数的日志", ex);
            return 0;
        }
    }

    /// <summary>
    /// 根据查询条件清空作业执行日志
    /// </summary>
    /// <param name="queryDto">查询条件对象，包含过滤条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清空成功返回 true，失败返回 false</returns>
    public async Task<bool> ClearJobLogsAsync(
        QuartzJobLogQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = _dbContext.QuartzJobLogs.AsQueryable();

            // 应用过滤条件
            if (!string.IsNullOrEmpty(queryDto.JobName))
            {
                query = query.Where(l => EF.Functions.Like(l.JobName, $"%{queryDto.JobName}%"));
            }

            if (!string.IsNullOrEmpty(queryDto.JobGroup))
            {
                query = query.Where(l => EF.Functions.Like(l.JobGroup, $"%{queryDto.JobGroup}%"));
            }

            if (queryDto.Status.HasValue)
            {
                query = query.Where(l => l.Status == queryDto.Status.Value);
            }

            if (queryDto.StartTime.HasValue)
            {
                query = query.Where(l => l.StartTime >= queryDto.StartTime.Value);
            }

            if (queryDto.EndTime.HasValue)
            {
                query = query.Where(l => l.StartTime <= queryDto.EndTime.Value);
            }

            // 开始时间范围查询（针对 StartTime 字段）
            if (queryDto.StartStartTime.HasValue)
            {
                query = query.Where(l => l.StartTime >= queryDto.StartStartTime.Value);
            }

            if (queryDto.EndStartTime.HasValue)
            {
                query = query.Where(l => l.StartTime <= queryDto.EndStartTime.Value);
            }

            // 结束时间范围查询（针对 EndTime 字段）
            if (queryDto.StartEndTime.HasValue)
            {
                query = query.Where(l => l.EndTime.HasValue && l.EndTime.Value >= queryDto.StartEndTime.Value);
            }

            if (queryDto.EndEndTime.HasValue)
            {
                query = query.Where(l => l.EndTime.HasValue && l.EndTime.Value <= queryDto.EndEndTime.Value);
            }

            // 手动清空是用户明确操作，包含中断记录在内的全部匹配日志都删除。
            // 补偿链保护只用于后台自动清理，由 LogCleanupHostedService 传入保护开关。

            // 直接执行批量删除，避免把符合条件的全部日志加载到内存
            var deletedCount = await query.ExecuteDeleteAsync(cancellationToken);

            if (deletedCount > 0)
            {
                _logger.LogSuccess("清理作业日志", "共计: {Count} 条", deletedCount);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("清理作业日志", ex);
            return false;
        }
    }

    #endregion

    #region 中断恢复支撑

    /// <summary>
    /// 按 LogId 获取单条日志
    /// </summary>
    public async Task<QuartzJobLog?> GetJobLogAsync(
        Guid logId,
        CancellationToken cancellationToken = default
    )
    {
        return await _dbContext
            .QuartzJobLogs.AsNoTracking()
            .FirstOrDefaultAsync(l => l.LogId == logId, cancellationToken);
    }

    /// <summary>
    /// 更新日志（收尾/补偿状态回写）
    /// </summary>
    public async Task<bool> UpdateJobLogAsync(
        QuartzJobLog jobLog,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            _dbContext.QuartzJobLogs.Update(jobLog);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);
            if (result == 0)
            {
                _logger.LogWarn(
                    "更新作业日志",
                    $"未找到日志记录，收尾结果未写入: {jobLog.LogId}, 状态: {jobLog.Status}"
                );
            }

            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("更新作业日志", ex);
            return false;
        }
    }

    /// <summary>
    /// 批量更新运行中日志的心跳时间
    /// </summary>
    public async Task<int> UpdateJobLogHeartbeatsAsync(
        IReadOnlyCollection<Guid> logIds,
        DateTime heartbeatTime,
        CancellationToken cancellationToken = default
    )
    {
        if (logIds.Count == 0)
        {
            return 0;
        }

        try
        {
            return await _dbContext
                .QuartzJobLogs.Where(l =>
                    logIds.Contains(l.LogId) && l.Status == LogStatus.Running
                )
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(l => l.HeartbeatTime, heartbeatTime),
                    cancellationToken
                );
        }
        catch (Exception ex)
        {
            _logger.LogFailure("更新作业日志心跳", ex);
            return 0;
        }
    }

    /// <summary>
    /// 获取可恢复的日志：运行中且心跳过期，或已中断但补偿仍待处理
    /// </summary>
    public async Task<List<QuartzJobLog>> GetRecoverableLogsAsync(
        DateTime staleBefore,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        return await _dbContext
            .QuartzJobLogs.AsNoTracking()
            .Where(l =>
                (
                    l.Status == LogStatus.Running
                    && (l.HeartbeatTime ?? l.StartTime) < staleBefore
                )
                || (
                    l.Status == LogStatus.Interrupted
                    && l.CompensationStatus == CompensationStatus.Pending
                )
            )
            .OrderBy(l => l.StartTime)
            .Take(limit <= 0 ? 200 : limit)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// 原子认领并标记中断：仅当状态仍为 Running 时成功
    /// </summary>
    public async Task<bool> TryMarkInterruptedAsync(
        Guid logId,
        string instanceId,
        DateTime interruptedAt,
        string reason,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var snapshot = await _dbContext
                .QuartzJobLogs.AsNoTracking()
                .Where(l => l.LogId == logId)
                .Select(l => new
                {
                    l.Status,
                    l.StartTime,
                    l.HeartbeatTime,
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (snapshot == null || snapshot.Status != LogStatus.Running)
            {
                return false;
            }

            var lastSeen = snapshot.HeartbeatTime ?? snapshot.StartTime;
            var duration = Math.Max(
                0,
                (long)(lastSeen - snapshot.StartTime).TotalMilliseconds
            );

            var affected = await _dbContext
                .QuartzJobLogs.Where(l => l.LogId == logId && l.Status == LogStatus.Running)
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(l => l.Status, LogStatus.Interrupted)
                            .SetProperty(l => l.InterruptedAt, interruptedAt)
                            .SetProperty(l => l.EndTime, lastSeen)
                            .SetProperty(l => l.Duration, duration)
                            .SetProperty(l => l.CompensationStatus, CompensationStatus.Pending)
                            .SetProperty(l => l.Message, reason),
                    cancellationToken
                );

            return affected > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("标记作业中断", ex);
            return false;
        }
    }

    /// <summary>
    /// 原子抢占补偿权：仅当已被判定中断且尚未触发补偿时成功
    /// </summary>
    public async Task<bool> TryClaimCompensationAsync(
        Guid logId,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var affected = await _dbContext
                .QuartzJobLogs.Where(l =>
                    l.LogId == logId
                    && l.Status == LogStatus.Interrupted
                    && l.CompensationStatus != CompensationStatus.Triggered
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters.SetProperty(
                            l => l.CompensationStatus,
                            CompensationStatus.Triggered
                        ),
                    cancellationToken
                );

            return affected > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("抢占补偿权", ex);
            return false;
        }
    }

    /// <summary>
    /// 回写补偿结果
    /// </summary>
    public async Task<bool> MarkCompensationResultAsync(
        Guid logId,
        CompensationStatus status,
        Guid? compensationLogId,
        string? reason,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var affected = await _dbContext
                .QuartzJobLogs.Where(l => l.LogId == logId)
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(l => l.CompensationStatus, status)
                            .SetProperty(l => l.CompensationLogId, compensationLogId)
                            .SetProperty(l => l.SkipReason, reason),
                    cancellationToken
                );

            return affected > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("回写补偿结果", ex);
            return false;
        }
    }

    /// <summary>
    /// 清除过期日志（带中断日志独立保留天数，保护待补偿记录）
    /// </summary>
    public async Task<int> ClearExpiredLogsAsync(
        int daysToKeep,
        int interruptedDaysToKeep,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var now = DateTime.Now;
            var cutoff = now.AddDays(-Math.Max(0, daysToKeep));
            var interruptedCutoff = interruptedDaysToKeep > 0
                ? now.AddDays(-interruptedDaysToKeep)
                : cutoff;

            var query = _dbContext
                .QuartzJobLogs.Where(l =>
                    !(
                        l.Status == LogStatus.Interrupted
                        && (
                            l.CompensationStatus == CompensationStatus.None
                            || l.CompensationStatus == CompensationStatus.Pending
                        )
                    )
                )
                .Where(l =>
                    (
                        l.Status == LogStatus.Interrupted
                        || l.CompensationLogId.HasValue
                        || l.RecoverySourceLogId.HasValue
                    )
                        ? l.CreateTime < interruptedCutoff
                        : l.CreateTime < cutoff
                );

            var deleted = await query.ExecuteDeleteAsync(cancellationToken);
            if (deleted > 0)
            {
                _logger.LogInfo("清理过期日志", "共计: {Count} 条", deleted);
            }

            return deleted;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("清理过期日志", ex);
            return 0;
        }
    }

    /// <summary>
    /// 清除超出最大保留条数的日志（可选择保护待补偿记录）
    /// </summary>
    public async Task<int> ClearOverflowLogsAsync(
        int maxCount,
        bool keepRecoveryChain,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            if (maxCount <= 0)
            {
                return 0;
            }

            var deleted = await DeleteOverflowLogsCoreAsync(
                maxCount,
                keepRecoveryChain,
                cancellationToken
            );

            if (deleted > 0)
            {
                _logger.LogInfo("清理超出保留条数的日志", "共计: {Count} 条", deleted);
            }

            return deleted;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("清理超出保留条数的日志", ex);
            return 0;
        }
    }

    /// <summary>
    /// 删除超出保留条数的历史日志：以第 maxCount 新记录的创建时间为边界分批删除，
    /// 避免把大量保留 LogId 拼成 NOT IN 条件导致参数化 SQL 过长。
    /// </summary>
    private async Task<int> DeleteOverflowLogsCoreAsync(
        int maxCount,
        bool keepRecoveryChain,
        CancellationToken cancellationToken
    )
    {
        var total = await _dbContext.QuartzJobLogs.CountAsync(cancellationToken);
        if (total <= maxCount)
        {
            return 0;
        }

        // 按创建时间降序取第 maxCount 条记录的时间作为边界，仅删除早于该边界的历史日志
        var boundaryTime = await _dbContext
            .QuartzJobLogs.AsNoTracking()
            .OrderByDescending(l => l.CreateTime)
            .Skip(maxCount - 1)
            .Select(l => l.CreateTime)
            .FirstAsync(cancellationToken);

        const int batchSize = 1000;
        var deleted = 0;
        while (true)
        {
            var query = _dbContext.QuartzJobLogs.Where(l => l.CreateTime < boundaryTime);
            if (keepRecoveryChain)
            {
                // 保护待判定或待补偿的恢复链记录
                query = query.Where(l =>
                    !(
                        l.Status == LogStatus.Interrupted
                        && (
                            l.CompensationStatus == CompensationStatus.None
                            || l.CompensationStatus == CompensationStatus.Pending
                        )
                    )
                );
            }

            var batchIds = await query
                .OrderBy(l => l.CreateTime)
                .Take(batchSize)
                .Select(l => l.LogId)
                .ToListAsync(cancellationToken);

            if (batchIds.Count == 0)
            {
                break;
            }

            deleted += await _dbContext
                .QuartzJobLogs.Where(l => batchIds.Contains(l.LogId))
                .ExecuteDeleteAsync(cancellationToken);

            if (batchIds.Count < batchSize)
            {
                break;
            }
        }

        return deleted;
    }

    #endregion

    #region 统计分析

    /// <summary>
    /// 获取统计分析概览聚合数据（合并作业统计+状态分布+执行趋势+热力图）
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>统计分析概览聚合数据</returns>
    public async Task<AnalyticsOverviewDto> GetAnalyticsOverviewAsync(
        StatsQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var (startTime, endTime) = CalculateTimeRange(queryDto);

            // 一次查询QuartzJobs，同时生成Stats和StatusDistribution
            var jobs = await _dbContext.QuartzJobs.AsNoTracking().ToListAsync(cancellationToken);
            var totalJobs = jobs.Count;
            var enabledJobs = jobs.Count(j => j.IsEnabled);
            var disabledJobs = jobs.Count(j => !j.IsEnabled);

            // 按状态分组统计
            var statusGroups = jobs
                .GroupBy(j => j.Status)
                .Select(group => new JobStatusDistributionDto
                {
                    Status = group.Key.ToString(),
                    Count = group.Count(),
                    Percentage = totalJobs > 0 ? Math.Round((double)group.Count() / totalJobs * 100, 2) : 0,
                })
                .ToList();

            // 数据库侧按小时聚合（执行趋势），避免全量加载日志到内存
            var trendRaw = await _dbContext
                .QuartzJobLogs.AsNoTracking()
                .Where(l => l.StartTime >= startTime && l.StartTime <= endTime)
                .GroupBy(l => new
                {
                    l.StartTime.Year,
                    l.StartTime.Month,
                    l.StartTime.Day,
                    l.StartTime.Hour,
                })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    g.Key.Day,
                    g.Key.Hour,
                    SuccessCount = g.Count(l => l.Status == LogStatus.Success),
                    FailedCount = g.Count(l => l.Status == LogStatus.Failed),
                    InterruptedCount = g.Count(l => l.Status == LogStatus.Interrupted),
                    TotalCount = g.Count(),
                })
                .ToListAsync(cancellationToken);

            var trend = trendRaw
                .Select(t => new JobExecutionTrendDto
                {
                    Time = new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0).ToString("yyyy-MM-dd HH:00"),
                    SuccessCount = t.SuccessCount,
                    FailedCount = t.FailedCount,
                    InterruptedCount = t.InterruptedCount,
                    TotalCount = t.TotalCount,
                })
                .OrderBy(t => t.Time)
                .ToList();

            // 数据库侧按星期×小时聚合（热力图）
            var heatmapRaw = await _dbContext
                .QuartzJobLogs.AsNoTracking()
                .Where(l => l.StartTime >= startTime && l.StartTime <= endTime)
                .GroupBy(l => new { l.StartTime.DayOfWeek, l.StartTime.Hour })
                .Select(g => new
                {
                    g.Key.DayOfWeek,
                    g.Key.Hour,
                    Count = g.Count(),
                    SuccessCount = g.Count(l => l.Status == LogStatus.Success),
                    FailedCount = g.Count(l => l.Status == LogStatus.Failed),
                })
                .ToListAsync(cancellationToken);

            var heatmap = heatmapRaw
                .Select(g => new JobExecutionHeatmapDto
                {
                    DayOfWeek = ((int)g.DayOfWeek + 6) % 7 + 1,
                    Hour = g.Hour,
                    Count = g.Count,
                    SuccessCount = g.SuccessCount,
                    FailedCount = g.FailedCount,
                })
                .ToList();

            // 统计日志信息（复用聚合结果，避免再次查询）
            var successCount = trendRaw.Sum(t => t.SuccessCount);
            var failedCount = trendRaw.Sum(t => t.FailedCount);

            return new AnalyticsOverviewDto
            {
                Stats = new JobStatsDto
                {
                    TotalJobs = totalJobs,
                    EnabledJobs = enabledJobs,
                    DisabledJobs = disabledJobs,
                    TotalExecutions = successCount + failedCount,
                    SuccessCount = successCount,
                    FailedCount = failedCount,
                },
                StatusDistribution = statusGroups,
                ExecutionTrend = trend,
                ExecutionHeatmap = heatmap,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取统计分析概览聚合数据", ex);
            return new AnalyticsOverviewDto();
        }
    }

    /// <summary>
    /// 获取作业性能分析聚合数据（合并健康概览+耗时排行）
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="topCount">耗时排行取前N条，默认10</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业性能分析聚合数据</returns>
    public async Task<AnalyticsJobPerformanceDto> GetAnalyticsJobPerformanceAsync(
        StatsQueryDto queryDto,
        int topCount = 10,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var (startTime, endTime) = CalculateTimeRange(queryDto);

            var jobs = await _dbContext.QuartzJobs.AsNoTracking().ToListAsync(cancellationToken);

            // 一次查询日志，按作业分组聚合
            var logGroups = await _dbContext
                .QuartzJobLogs.AsNoTracking()
                .Where(l => l.StartTime >= startTime && l.StartTime <= endTime)
                .GroupBy(l => new { l.JobName, l.JobGroup })
                .Select(g => new
                {
                    g.Key.JobName,
                    g.Key.JobGroup,
                    ExecutionCount = g.Count(),
                    SuccessCount = g.Count(l => l.Status == LogStatus.Success),
                    FailedCount = g.Count(l => l.Status == LogStatus.Failed),
                    // 无符合条件的日志时 SQL 聚合返回 NULL，使用可空类型避免 EF 物化时抛异常
                    AvgDuration = g.Where(l =>
                            l.Duration.HasValue
                            && l.Status != LogStatus.Running
                            && l.Status != LogStatus.Interrupted
                        )
                        .Average(l => (double?)l.Duration!.Value),
                    MaxDuration = g.Where(l =>
                            l.Duration.HasValue
                            && l.Status != LogStatus.Running
                            && l.Status != LogStatus.Interrupted
                        )
                        .Max(l => (double?)l.Duration!.Value),
                    MinDuration = g.Where(l =>
                            l.Duration.HasValue
                            && l.Status != LogStatus.Running
                            && l.Status != LogStatus.Interrupted
                        )
                        .Min(l => (double?)l.Duration!.Value),
                    LastExecutionTime = g.Max(l => l.StartTime),
                })
                .ToListAsync(cancellationToken);

            // 生成健康概览数据
            var healthOverview = jobs.Select(job =>
            {
                var jobLog = logGroups.FirstOrDefault(l =>
                    l.JobName == job.JobName && l.JobGroup == job.JobGroup
                );
                var execCount = jobLog?.ExecutionCount ?? 0;
                var successCount = jobLog?.SuccessCount ?? 0;

                return new JobHealthDto
                {
                    JobName = job.JobName,
                    JobGroup = job.JobGroup,
                    Status = job.Status.ToString(),
                    IsEnabled = job.IsEnabled,
                    SuccessRate = execCount > 0 ? Math.Round((double)successCount / execCount * 100, 1) : 0,
                    FailedCount = jobLog?.FailedCount ?? 0,
                    AvgDuration = Math.Round(jobLog?.AvgDuration ?? 0, 0),
                    MaxDuration = Math.Round(jobLog?.MaxDuration ?? 0, 0),
                    ExecutionCount = execCount,
                    CreateTime = job.CreateTime,
                    LastExecutionTime = jobLog?.LastExecutionTime,
                    CronExpression = job.CronExpression,
                };
            }).ToList();

            // 生成耗时排行数据（复用同一批logGroups，按平均耗时降序取Top）
            var topSlowJobs = logGroups
                .Where(l => l.AvgDuration > 0)
                .OrderByDescending(l => l.AvgDuration)
                .Take(topCount)
                .Select(l => new TopSlowJobDto
                {
                    JobName = l.JobName,
                    JobGroup = l.JobGroup,
                    AvgDuration = Math.Round(l.AvgDuration ?? 0, 0),
                    MaxDuration = Math.Round(l.MaxDuration ?? 0, 0),
                    MinDuration = Math.Round(l.MinDuration ?? 0, 0),
                    ExecutionCount = l.ExecutionCount,
                    SuccessRate = l.ExecutionCount > 0 ? Math.Round((double)l.SuccessCount / l.ExecutionCount * 100, 1) : 0,
                    LastExecutionTime = l.LastExecutionTime,
                })
                .ToList();

            return new AnalyticsJobPerformanceDto
            {
                JobHealthOverview = healthOverview,
                TopSlowJobs = topSlowJobs,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取作业性能分析聚合数据", ex);
            return new AnalyticsJobPerformanceDto();
        }
    }

    /// <summary>
    /// 计算时间范围
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <returns>开始时间和结束时间</returns>
    private (DateTime StartTime, DateTime EndTime) CalculateTimeRange(StatsQueryDto queryDto)
    {
        DateTime startTime,
            endTime;

        // 如果指定了自定义时间范围，使用自定义时间
        if (
            queryDto.TimeRangeType == "custom"
            && queryDto.StartTime.HasValue
            && queryDto.EndTime.HasValue
        )
        {
            startTime = queryDto.StartTime.Value;
            endTime = queryDto.EndTime.Value;
        }
        else
        {
            // 否则根据时间范围类型计算
            endTime = DateTime.Now;

            switch (queryDto.TimeRangeType)
            {
                case "today":
                    startTime = new DateTime(endTime.Year, endTime.Month, endTime.Day, 0, 0, 0);
                    break;
                case "yesterday":
                    startTime = new DateTime(
                        endTime.Year,
                        endTime.Month,
                        endTime.Day,
                        0,
                        0,
                        0
                    ).AddDays(-1);
                    endTime = new DateTime(
                        endTime.Year,
                        endTime.Month,
                        endTime.Day,
                        0,
                        0,
                        0
                    ).AddMilliseconds(-1);
                    break;
                case "thisWeek":
                    startTime = endTime.AddDays(-(int)endTime.DayOfWeek).Date;
                    break;
                case "thisMonth":
                    startTime = new DateTime(endTime.Year, endTime.Month, 1, 0, 0, 0);
                    break;
                case "last30Days":
                    startTime = endTime.AddDays(-30);
                    break;
                default:
                    startTime = endTime.AddDays(-7); // 默认最近7天
                    break;
            }
        }

        return (startTime, endTime);
    }

    #endregion

    #region 通知管理

    /// <summary>
    /// 保存设置
    /// </summary>
    /// <param name="setting">设置信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>保存成功返回true，失败返回false</returns>
    public async Task<bool> SaveSettingAsync(
        QuartzSetting setting,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            // 检查是否已存在
            var existingSetting = await _dbContext.QuartzSettings.FirstOrDefaultAsync(
                s => s.Key == setting.Key,
                cancellationToken
            );

            if (existingSetting != null)
            {
                // 更新现有设置
                existingSetting.Value = setting.Value;
                existingSetting.Description = setting.Description;
                existingSetting.Enabled = setting.Enabled;
                existingSetting.UpdateTime = DateTime.Now;
                _dbContext.QuartzSettings.Update(existingSetting);
            }
            else
            {
                // 添加新设置
                setting.CreateTime = DateTime.Now;
                await _dbContext.QuartzSettings.AddAsync(setting, cancellationToken);
            }

            var result = await _dbContext.SaveChangesAsync(cancellationToken);
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("保存设置", ex);
            return false;
        }
    }

    /// <summary>
    /// 获取设置
    /// </summary>
    /// <param name="key">设置键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>设置信息，不存在返回null</returns>
    public async Task<QuartzSetting?> GetSettingAsync(
        string key,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _dbContext.QuartzSettings.FirstOrDefaultAsync(
                s => s.Key == key,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取设置", ex);
            return null;
        }
    }

    /// <summary>
    /// 获取所有设置
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>设置列表</returns>
    public async Task<List<QuartzSetting>> GetAllSettingsAsync(
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _dbContext.QuartzSettings.ToListAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取所有设置", ex);
            return new List<QuartzSetting>();
        }
    }

    /// <summary>
    /// 添加通知消息
    /// </summary>
    /// <param name="notification">通知消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>添加成功返回true，失败返回false</returns>
    public async Task<bool> AddNotificationAsync(
        QuartzNotification notification,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            await _dbContext.QuartzNotifications.AddAsync(notification, cancellationToken);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("添加通知消息", ex);
            return false;
        }
    }

    /// <summary>
    /// 更新通知消息
    /// </summary>
    /// <param name="notification">通知消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新成功返回true，失败返回false</returns>
    public async Task<bool> UpdateNotificationAsync(
        QuartzNotification notification,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var existingNotification = await _dbContext.QuartzNotifications.FirstOrDefaultAsync(
                n => n.NotificationId == notification.NotificationId,
                cancellationToken
            );

            if (existingNotification == null)
            {
                _logger.LogWarn(
                    "更新通知消息",
                    "通知不存在 {NotificationId}",
                    notification.NotificationId
                );
                return false;
            }

            _dbContext.QuartzNotifications.Update(notification);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("更新通知消息", ex);
            return false;
        }
    }

    /// <summary>
    /// 获取通知消息
    /// </summary>
    /// <param name="notificationId">通知ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>通知消息，不存在返回null</returns>
    public async Task<QuartzNotification?> GetNotificationAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _dbContext.QuartzNotifications.FirstOrDefaultAsync(
                n => n.NotificationId == notificationId,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取通知消息", ex);
            return null;
        }
    }

    /// <summary>
    /// 获取通知消息列表，支持分页、过滤和排序
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分页通知消息列表</returns>
    public async Task<PagedResponseDto<QuartzNotification>> GetNotificationsAsync(
        NotificationQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = BuildNotificationQuery(queryDto);

            // 分页
            var totalCount = await query.CountAsync(cancellationToken);
            var pagedNotifications = await query
                .Skip((queryDto.PageIndex - 1) * queryDto.PageSize)
                .Take(queryDto.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResponseDto<QuartzNotification>
            {
                Items = pagedNotifications,
                TotalCount = totalCount,
                PageIndex = queryDto.PageIndex,
                PageSize = queryDto.PageSize,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取通知消息列表", ex);
            return new PagedResponseDto<QuartzNotification>();
        }
    }

    /// <summary>
    /// 获取通知消息列表（仅列表字段，数据库层投影，不读取通知正文/错误信息等大字段）
    /// </summary>
    public async Task<PagedResponseDto<QuartzNotificationListItemDto>> GetNotificationListAsync(
        NotificationQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = BuildNotificationQuery(queryDto);

            var totalCount = await query.CountAsync(cancellationToken);
            var pagedNotifications = await query
                .Skip((queryDto.PageIndex - 1) * queryDto.PageSize)
                .Take(queryDto.PageSize)
                .Select(n => new QuartzNotificationListItemDto
                {
                    NotificationId = n.NotificationId,
                    Title = n.Title,
                    Status = n.Status,
                    TriggeredBy = n.TriggeredBy,
                    CreateTime = n.CreateTime,
                    SendTime = n.SendTime,
                    Duration = n.Duration,
                })
                .ToListAsync(cancellationToken);

            return new PagedResponseDto<QuartzNotificationListItemDto>
            {
                Items = pagedNotifications,
                TotalCount = totalCount,
                PageIndex = queryDto.PageIndex,
                PageSize = queryDto.PageSize,
            };
        }
        catch (Exception ex)
        {
            _logger.LogFailure("获取通知消息列表", ex);
            return new PagedResponseDto<QuartzNotificationListItemDto>();
        }
    }

    /// <summary>
    /// 构建通知消息查询（过滤与排序）
    /// </summary>
    private IQueryable<QuartzNotification> BuildNotificationQuery(NotificationQueryDto queryDto)
    {
        // 只读查询使用 AsNoTracking，避免请求作用域内跟踪大量通知实体
        var query = _dbContext.QuartzNotifications.AsNoTracking().AsQueryable();

        // 应用过滤条件
        if (queryDto.Status.HasValue)
        {
            query = query.Where(n => n.Status == queryDto.Status.Value);
        }

        if (!string.IsNullOrEmpty(queryDto.TriggeredBy))
        {
            query = query.Where(n =>
                EF.Functions.Like(n.TriggeredBy, $"%{queryDto.TriggeredBy}%")
            );
        }

        if (queryDto.StartTime.HasValue)
        {
            query = query.Where(n => n.CreateTime >= queryDto.StartTime.Value);
        }

        if (queryDto.EndTime.HasValue)
        {
            query = query.Where(n => n.CreateTime <= queryDto.EndTime.Value);
        }

        // 应用排序
        if (!string.IsNullOrEmpty(queryDto.SortBy) && !string.IsNullOrEmpty(queryDto.SortOrder))
        {
            var isAscending = queryDto.SortOrder.ToLower().StartsWith("asc");

            switch (queryDto.SortBy.ToLower())
            {
                case "title":
                    query = isAscending
                        ? query.OrderBy(n => n.Title)
                        : query.OrderByDescending(n => n.Title);
                    break;
                case "status":
                    query = isAscending
                        ? query.OrderBy(n => n.Status)
                        : query.OrderByDescending(n => n.Status);
                    break;
                case "createtime":
                    query = isAscending
                        ? query.OrderBy(n => n.CreateTime)
                        : query.OrderByDescending(n => n.CreateTime);
                    break;
                case "sendtime":
                    query = isAscending
                        ? query.OrderBy(n => n.SendTime)
                        : query.OrderByDescending(n => n.SendTime);
                    break;
                default:
                    // 默认按创建时间降序排序
                    query = query.OrderByDescending(n => n.CreateTime);
                    break;
            }
        }
        else
        {
            // 默认按创建时间降序排序
            query = query.OrderByDescending(n => n.CreateTime);
        }

        return query;
    }

    /// <summary>
    /// 删除通知消息
    /// </summary>
    /// <param name="notificationId">通知ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回true，失败返回false</returns>
    public async Task<bool> DeleteNotificationAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var notification = await _dbContext.QuartzNotifications.FirstOrDefaultAsync(
                n => n.NotificationId == notificationId,
                cancellationToken
            );

            if (notification == null)
            {
                _logger.LogWarn("删除通知消息", "通知不存在 {NotificationId}", notificationId);
                return false;
            }

            _dbContext.QuartzNotifications.Remove(notification);
            var result = await _dbContext.SaveChangesAsync(cancellationToken);
            return result > 0;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("删除通知消息失败", ex);
            return false;
        }
    }

    /// <summary>
    /// 根据查询条件清空通知消息
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清空成功返回true，失败返回false</returns>
    public async Task<bool> ClearNotificationsAsync(
        NotificationQueryDto queryDto,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var query = _dbContext.QuartzNotifications.AsQueryable();

            // 应用过滤条件
            if (queryDto.Status.HasValue)
            {
                query = query.Where(n => n.Status == queryDto.Status.Value);
            }

            if (!string.IsNullOrEmpty(queryDto.TriggeredBy))
            {
                query = query.Where(n =>
                    EF.Functions.Like(n.TriggeredBy, $"%{queryDto.TriggeredBy}%")
                );
            }

            if (queryDto.StartTime.HasValue)
            {
                query = query.Where(n => n.CreateTime >= queryDto.StartTime.Value);
            }

            if (queryDto.EndTime.HasValue)
            {
                query = query.Where(n => n.CreateTime <= queryDto.EndTime.Value);
            }

            // 直接执行批量删除，避免把符合条件的全部通知加载到内存
            var deletedCount = await query.ExecuteDeleteAsync(cancellationToken);
            if (deletedCount > 0)
            {
                _logger.LogSuccess("清空通知消息", "共计: {Count} 条", deletedCount);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("清空通知消息", ex);
            return false;
        }
    }

    #endregion

    #region 批量操作

    /// <summary>
    /// 批量添加作业（跳过已存在的作业）
    /// </summary>
    /// <param name="jobs">作业信息列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功插入的数量</returns>
    public async Task<int> AddJobsBatchAsync(
        List<QuartzJobInfo> jobs,
        CancellationToken cancellationToken = default
    )
    {
        if (jobs == null || jobs.Count == 0)
            return 0;

        try
        {
            // 查询数据库中已存在的作业键（按分组过滤后在内存中精确匹配名称，避免跨名称误判）
            var groups = jobs.Select(j => j.JobGroup).Distinct().ToList();
            var existingKeys = await _dbContext
                .QuartzJobs.Where(j => groups.Contains(j.JobGroup))
                .Select(j => new { j.JobName, j.JobGroup })
                .ToListAsync(cancellationToken);

            // 过滤掉已存在的作业
            var newJobs = jobs.Where(j =>
                    !existingKeys.Any(e => e.JobName == j.JobName && e.JobGroup == j.JobGroup)
                )
                .ToList();

            if (newJobs.Count == 0)
            {
                _logger.LogInfo("批量添加作业", "所有作业已存在，跳过插入");
                return 0;
            }

            const int batchSize = 200;
            var totalInserted = 0;

            for (int i = 0; i < newJobs.Count; i += batchSize)
            {
                var batch = newJobs.Skip(i).Take(batchSize).ToList();
                await _dbContext.QuartzJobs.AddRangeAsync(batch, cancellationToken);
                totalInserted += await _dbContext.SaveChangesAsync(cancellationToken);
            }

            _logger.LogSuccess(
                "批量添加作业",
                "成功插入 {Count} 条，跳过 {Skipped} 条",
                totalInserted,
                jobs.Count - newJobs.Count
            );
            return totalInserted;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("批量添加作业", ex);
            return 0;
        }
    }

    /// <summary>
    /// 批量添加作业日志（跳过已存在的日志）
    /// </summary>
    /// <param name="logs">作业日志列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功插入的数量</returns>
    public async Task<int> AddJobLogsBatchAsync(
        List<QuartzJobLog> logs,
        CancellationToken cancellationToken = default
    )
    {
        if (logs == null || logs.Count == 0)
            return 0;

        try
        {
            // 查询数据库中已存在的日志ID
            var logIds = logs.Select(l => l.LogId).ToList();
            var existingIds = await _dbContext
                .QuartzJobLogs.Where(l => logIds.Contains(l.LogId))
                .Select(l => l.LogId)
                .ToListAsync(cancellationToken);

            var existingIdSet = new HashSet<Guid>(existingIds);

            // 过滤掉已存在的日志
            var newLogs = logs.Where(l => !existingIdSet.Contains(l.LogId)).ToList();

            if (newLogs.Count == 0)
            {
                _logger.LogInfo("批量添加日志", "所有日志已存在，跳过插入");
                return 0;
            }

            const int batchSize = 500;
            var totalInserted = 0;

            for (int i = 0; i < newLogs.Count; i += batchSize)
            {
                var batch = newLogs.Skip(i).Take(batchSize).ToList();
                // 保留源端日志 ID，保证重复迁移幂等
                await _dbContext.QuartzJobLogs.AddRangeAsync(batch, cancellationToken);
                totalInserted += await _dbContext.SaveChangesAsync(cancellationToken);
            }

            _logger.LogSuccess(
                "批量添加日志",
                "成功插入 {Count} 条，跳过 {Skipped} 条",
                totalInserted,
                logs.Count - newLogs.Count
            );
            return totalInserted;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("批量添加日志", ex);
            return 0;
        }
    }

    /// <summary>
    /// 批量保存设置（存在则更新，不存在则添加）
    /// </summary>
    /// <param name="settings">设置列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功保存的数量</returns>
    public async Task<int> SaveSettingsBatchAsync(
        List<QuartzSetting> settings,
        CancellationToken cancellationToken = default
    )
    {
        if (settings == null || settings.Count == 0)
            return 0;

        try
        {
            var keys = settings.Select(s => s.Key).ToList();
            var existingSettings = await _dbContext
                .QuartzSettings.Where(s => keys.Contains(s.Key))
                .ToListAsync(cancellationToken);

            var existingDict = existingSettings.ToDictionary(s => s.Key);

            var savedCount = 0;

            foreach (var setting in settings)
            {
                if (existingDict.TryGetValue(setting.Key, out var existing))
                {
                    // 更新现有设置
                    existing.Value = setting.Value;
                    existing.Description = setting.Description;
                    existing.Enabled = setting.Enabled;
                    existing.UpdateTime = DateTime.Now;
                    _dbContext.QuartzSettings.Update(existing);
                }
                else
                {
                    // 保留源端设置 ID 与创建时间，保证重复迁移幂等
                    await _dbContext.QuartzSettings.AddAsync(setting, cancellationToken);
                }
                savedCount++;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogSuccess("批量保存设置", "成功保存 {Count} 条", savedCount);
            return savedCount;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("批量保存设置", ex);
            return 0;
        }
    }

    /// <summary>
    /// 批量添加通知消息（跳过已存在的通知）
    /// </summary>
    /// <param name="notifications">通知消息列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功插入的数量</returns>
    public async Task<int> AddNotificationsBatchAsync(
        List<QuartzNotification> notifications,
        CancellationToken cancellationToken = default
    )
    {
        if (notifications == null || notifications.Count == 0)
            return 0;

        try
        {
            // 查询数据库中已存在的通知ID
            var notificationIds = notifications.Select(n => n.NotificationId).ToList();
            var existingIds = await _dbContext
                .QuartzNotifications.Where(n => notificationIds.Contains(n.NotificationId))
                .Select(n => n.NotificationId)
                .ToListAsync(cancellationToken);

            var existingIdSet = new HashSet<Guid>(existingIds);

            // 过滤掉已存在的通知
            var newNotifications = notifications
                .Where(n => !existingIdSet.Contains(n.NotificationId))
                .ToList();

            if (newNotifications.Count == 0)
            {
                _logger.LogInfo("批量添加通知", "所有通知已存在，跳过插入");
                return 0;
            }

            const int batchSize = 200;
            var totalInserted = 0;

            for (int i = 0; i < newNotifications.Count; i += batchSize)
            {
                var batch = newNotifications.Skip(i).Take(batchSize).ToList();
                // 保留源端通知 ID，保证重复迁移幂等
                await _dbContext.QuartzNotifications.AddRangeAsync(batch, cancellationToken);
                totalInserted += await _dbContext.SaveChangesAsync(cancellationToken);
            }

            _logger.LogSuccess(
                "批量添加通知",
                "成功插入 {Count} 条，跳过 {Skipped} 条",
                totalInserted,
                notifications.Count - newNotifications.Count
            );
            return totalInserted;
        }
        catch (Exception ex)
        {
            _logger.LogFailure("批量添加通知", ex);
            return 0;
        }
    }

    #endregion
}