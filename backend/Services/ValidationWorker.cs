using System.Threading.Channels;
using IfcChecker.Models;
using IfcChecker.Parsing;
using IfcChecker.Validation;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace IfcChecker.Services;

/// <summary>
/// Сервис очереди задач на основе Channel&lt;T&gt;.
/// </summary>
public interface IValidationQueue
{
    ValueTask EnqueueAsync(ValidationJob job, CancellationToken ct = default);
    IAsyncEnumerable<ValidationJob> DequeueAllAsync(CancellationToken ct = default);
}

public class ChannelValidationQueue : IValidationQueue
{
    private readonly Channel<ValidationJob> _channel = Channel.CreateUnbounded<ValidationJob>(
        new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(ValidationJob job, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(job, ct);

    public async IAsyncEnumerable<ValidationJob> DequeueAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var job in _channel.Reader.ReadAllAsync(ct))
        {
            yield return job;
        }
    }
}

/// <summary>
/// Фоновый воркер, обрабатывающий очередь задач.
/// </summary>
public class ValidationWorker : BackgroundService
{
    private readonly IValidationQueue _queue;
    private readonly IHubContext<ValidationHub> _hub;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ValidationWorker> _logger;

    private static readonly IValidationRule[] Rules = new IValidationRule[]
    {
        new MinRcWallThicknessRule(),
        new MinBrickWallThicknessRule(),
        new MaterialExistenceRule(),
        new MinSlabAreaRule()
    };

    public ValidationWorker(
        IValidationQueue queue,
        IHubContext<ValidationHub> hub,
        IServiceScopeFactory scopeFactory,
        ILogger<ValidationWorker> logger)
    {
        _queue = queue;
        _hub = hub;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ValidationWorker started");

        await foreach (var job in _queue.DequeueAllAsync(stoppingToken))
        {
            try
            {
                await ProcessJobAsync(job, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing job {JobId}", job.Id);
                
                // Пытаемся сохранить статус ошибки, но не падаем если не получилось
                try
                {
                    job.Status = ValidationStatus.Failed;
                    job.ErrorMessage = ex.Message;
                    job.CompletedAt = DateTime.UtcNow;
                    await SaveJobStatusAsync(job);
                }
                catch (Exception saveEx)
                {
                    _logger.LogError(saveEx, "Failed to save error status for job {JobId}", job.Id);
                }

                // Отправляем уведомление через SignalR
                try
                {
                    await _hub.Clients.All.SendAsync("JobUpdated", new JobStatusUpdate
                    {
                        JobId = job.Id,
                        Status = ValidationStatus.Failed,
                        Progress = 100,
                        Message = $"Ошибка: {ex.Message}"
                    }, stoppingToken);
                }
                catch (Exception hubEx)
                {
                    _logger.LogError(hubEx, "Failed to send SignalR notification for job {JobId}", job.Id);
                }
            }
        }
    }

    private async Task ProcessJobAsync(ValidationJob job, CancellationToken ct)
    {
        _logger.LogInformation("Processing job {JobId}: {FileName} (parser: {Parser})", job.Id, job.FileName, job.ParserType);

        job.Status = ValidationStatus.Processing;
        job.Progress = 5;
        await NotifyProgressAsync(job, "Начало обработки...", ct);

        // Выбор парсера: xbim (полный, медленнее) или simple (быстрый, упрощённый)
        List<IfcElement> elements;
        var progress = new Progress<int>(p =>
        {
            job.Progress = p;
            // Отправка по WebSocket — это fire-and-forget, БД не трогаем
            _ = _hub.Clients.All.SendAsync("JobUpdated", new JobStatusUpdate
            {
                JobId = job.Id,
                Status = job.Status,
                Progress = p,
                Message = $"Обработка: {p}%"
            });
        });

        if (job.ParserType == "xbim")
        {
            var xbimParser = new XbimParser();
            elements = xbimParser.Parse(job.FilePath, progress);
        }
        else
        {
            var parser = new IfcFileParser();
            elements = parser.Parse(job.FilePath, progress);
        }

        _logger.LogInformation("Parsed {Count} elements from {FileName}", elements.Count, job.FileName);

        // Логирование деталей каждого элемента для отладки
        foreach (var elem in elements)
        {
            _logger.LogInformation("Element: {Type} '{Name}' | Material: {Material} | Thickness: {Thickness}mm | Area: {Area}m2",
                elem.ElementType, elem.Name, elem.MaterialName ?? "null", elem.Thickness, elem.Area);
        }

        job.Progress = 90;
        await NotifyProgressAsync(job, "Валидация элементов...", ct);

        // Прогоняем через все правила и сразу фиксируем результат по каждому элементу
        foreach (var element in elements)
        {
            var elementIssues = new List<ValidationIssue>();
            foreach (var rule in Rules)
            {
                var issues = rule.Validate(element);
                elementIssues.AddRange(issues);
            }

            foreach (var issue in elementIssues)
            {
                issue.Id = job.Issues.Count + 1;
                job.Issues.Add(issue);
            }

            job.ElementResults.Add(new ValidationElementResult
            {
                ElementName = element.Name,
                ElementType = element.ElementType,
                MaterialName = element.MaterialName,
                Thickness = element.Thickness,
                Area = element.Area,
                Result = elementIssues.Any(i => i.Severity == "Error") ? "Ошибка"
                    : elementIssues.Any(i => i.Severity == "Warning") ? "Предупреждение"
                    : "Успешно",
                Messages = string.Join("; ", elementIssues.Select(i => i.Message))
            });
        }

        job.Status = ValidationStatus.Completed;
        job.Progress = 100;
        job.CompletedAt = DateTime.UtcNow;
        await SaveJobAsync(job);

        _logger.LogInformation("Job {JobId} completed. Found {Count} issues", job.Id, job.Issues.Count);

        await _hub.Clients.All.SendAsync("JobCompleted", new
        {
            job.Id,
            job.Status,
            job.Progress,
            Issues = job.Issues,
            job.CompletedAt
        }, ct);
    }

    private async Task NotifyProgressAsync(ValidationJob job, string message, CancellationToken ct)
    {
        await _hub.Clients.All.SendAsync("JobUpdated", new JobStatusUpdate
        {
            JobId = job.Id,
            Status = job.Status,
            Progress = job.Progress,
            Message = message
        }, ct);
    }

    /// <summary>
    /// Сохраняет только статус задачи (без issues). Используется для обновления прогресса.
    /// </summary>
    private async Task SaveJobStatusAsync(ValidationJob job)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Data.AppDbContext>();

        // Обновляем только скалярные свойства, не трогая owned collection
        await db.ValidationJobs
            .Where(j => j.Id == job.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, job.Status)
                .SetProperty(j => j.Progress, job.Progress)
                .SetProperty(j => j.CompletedAt, job.CompletedAt)
                .SetProperty(j => j.ErrorMessage, job.ErrorMessage));
    }

    /// <summary>
    /// Полное сохранение задачи вместе с issues. Используется при завершении работы.
    /// </summary>
    private async Task SaveJobAsync(ValidationJob job)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Data.AppDbContext>();

        // Обновляем статус задачи
        await db.ValidationJobs
            .Where(j => j.Id == job.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, job.Status)
                .SetProperty(j => j.Progress, job.Progress)
                .SetProperty(j => j.CompletedAt, job.CompletedAt)
                .SetProperty(j => j.ErrorMessage, job.ErrorMessage));

        // Удаляем старые issues и результаты по элементам
        await db.ValidationIssues
            .Where(i => i.ValidationJobId == job.Id)
            .ExecuteDeleteAsync();

        await db.ValidationElementResults
            .Where(r => r.ValidationJobId == job.Id)
            .ExecuteDeleteAsync();

        // Вставляем новые issues
        if (job.Issues.Any())
        {
            foreach (var issue in job.Issues)
            {
                issue.Id = 0; // Сбрасываем ID для автосгенерации
                issue.ValidationJobId = job.Id;
                db.ValidationIssues.Add(issue);
            }
        }

        // Вставляем результаты по элементам
        if (job.ElementResults.Any())
        {
            foreach (var result in job.ElementResults)
            {
                result.Id = 0;
                result.ValidationJobId = job.Id;
                db.ValidationElementResults.Add(result);
            }
        }

        await db.SaveChangesAsync();
    }
}