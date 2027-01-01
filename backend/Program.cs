using IfcChecker.Data;
using IfcChecker.Models;
using IfcChecker.Services;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateLogger();

builder.Host.UseSerilog();

// Database
// Neon provides postgresql:// URIs; Npgsql prefers key=value format.
// Normalize so both formats work (also strips channel_binding, which Npgsql 8 doesn't know).
var rawConnectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Host=localhost;Database=ifcchecker;Username=postgres;Password=postgres";
var connectionString = NormalizeConnectionString(rawConnectionString);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

static string NormalizeConnectionString(string cs)
{
    if (!cs.StartsWith("postgres", StringComparison.OrdinalIgnoreCase))
        return cs; // already key=value format

    var uri = new Uri(cs);
    var parts = new List<string>
    {
        $"Host={uri.Host}",
        // uri.Port returns -1 when no explicit port in the URI; Postgres default is 5432
        $"Port={(uri.Port > 0 ? uri.Port : 5432)}",
        $"Database={uri.AbsolutePath.TrimStart('/')}",
        $"Username={Uri.UnescapeDataString(uri.UserInfo.Split(':')[0])}",
        $"Password={Uri.UnescapeDataString(uri.UserInfo.Contains(':') ? uri.UserInfo.Split(':')[1] : "")}"
    };

    // sslmode=require is mandatory for Neon
    parts.Add("SSL Mode=Require");

    return string.Join(";", parts);
}

// SignalR
builder.Services.AddSignalR();

// Queue
builder.Services.AddSingleton<IValidationQueue, ChannelValidationQueue>();
builder.Services.AddHostedService<ValidationWorker>();

// CORS for frontend and SignalR
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.SetIsOriginAllowed(_ => true) // Разрешаем любой origin
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials(); // Важно для SignalR с credentials
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Auto-migrate database
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    try
    {
        // Apply migrations (creates DB if it doesn't exist, or updates schema)
        db.Database.Migrate();
    }
    catch
    {
        // Fallback: if migrations fail (e.g., no migration history), create DB directly
        db.Database.EnsureCreated();
    }
}

app.UseCors();
app.UseWebSockets();
app.UseSwagger();
app.UseSwaggerUI();

// === REST API Endpoints ===

// Загрузка IFC-файла и постановка задачи в очередь
app.MapPost("/api/upload", async (HttpRequest request, IValidationQueue queue, AppDbContext db) =>
{
    var file = request.Form.Files.FirstOrDefault();
    if (file == null || !file.FileName.EndsWith(".ifc", StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "Загрузите .ifc файл" });
    }

    // Ограничение 50 МБ
    if (file.Length > 50 * 1024 * 1024)
    {
        return Results.BadRequest(new { error = "Файл слишком большой (макс. 50 МБ)" });
    }

    // Выбор парсера: simple (по умолчанию) или xbim
    var parserType = request.Form["parserType"].FirstOrDefault() ?? "simple";
    if (parserType != "simple" && parserType != "xbim")
    {
        return Results.BadRequest(new { error = "Неизвестный тип парсера" });
    }

    var uploadsDir = Path.Combine(app.Environment.ContentRootPath, "Uploads");
    Directory.CreateDirectory(uploadsDir);

    var fileName = $"{Guid.NewGuid()}_{file.FileName}";
    var filePath = Path.Combine(uploadsDir, fileName);

    using (var stream = new FileStream(filePath, FileMode.Create))
    {
        await file.CopyToAsync(stream);
    }

    var job = new ValidationJob
    {
        FileName = file.FileName,
        FilePath = filePath,
        Status = ValidationStatus.Queued,
        ParserType = parserType
    };

    db.ValidationJobs.Add(job);
    await db.SaveChangesAsync();

    await queue.EnqueueAsync(job);

    Log.Information("Job {JobId} queued: {FileName} (parser: {Parser})", job.Id, job.FileName, parserType);

    return Results.Ok(new { jobId = job.Id, message = "Задача поставлена в очередь" });
});

// Получить статус задачи (включая issues)
app.MapGet("/api/jobs/{id:guid}", async (Guid id, AppDbContext db) =>
{
    var job = await db.ValidationJobs
        .FirstOrDefaultAsync(j => j.Id == id);

    if (job == null) return Results.NotFound(new { error = "Задача не найдена" });

    var issues = await db.ValidationIssues
        .Where(i => i.ValidationJobId == id)
        .OrderBy(i => i.Id)
        .ToListAsync();

    return Results.Ok(new
    {
        job.Id,
        job.FileName,
        Status = job.Status.ToString(),
        job.Progress,
        job.CreatedAt,
        job.CompletedAt,
        job.ErrorMessage,
        Issues = issues
    });
});

// Список всех задач (включая issues, чтобы поллинг не затирал результаты)
app.MapGet("/api/jobs", async (AppDbContext db) =>
{
    var jobs = await db.ValidationJobs
        .OrderByDescending(j => j.CreatedAt)
        .Select(j => new
        {
            j.Id,
            j.FileName,
            Status = j.Status.ToString(),
            j.Progress,
            j.CreatedAt,
            j.CompletedAt,
            j.ErrorMessage,
            Issues = j.Issues.Select(i => new
            {
                i.Id,
                i.RuleName,
                i.Severity,
                i.ElementName,
                i.Message,
                i.ActualValue,
                i.RequiredValue,
                i.Unit
            }).ToList()
        })
        .ToListAsync();

    return Results.Ok(jobs);
});

// Отчёт по задаче: результаты по каждому проверенному элементу + суммарная информация.
// Данные сохраняются в БД один раз при проверке (ValidationWorker), здесь только выборка.
app.MapGet("/api/jobs/{id:guid}/report", async (Guid id, AppDbContext db) =>
{
    var job = await db.ValidationJobs.FirstOrDefaultAsync(j => j.Id == id);
    if (job == null) return Results.NotFound(new { error = "Задача не найдена" });

    var results = await db.ValidationElementResults
        .Where(r => r.ValidationJobId == id)
        .OrderBy(r => r.Id)
        .ToListAsync();

    if (results.Count == 0)
        return Results.BadRequest(new { error = "Результаты по элементам отсутствуют (задача не завершена или проверена до добавления отчётов)" });

    return Results.Ok(new
    {
        job.FileName,
        job.CompletedAt,
        Elements = results.Select(r => new
        {
            r.ElementName,
            Type = r.ElementType,
            Material = r.MaterialName,
            r.Thickness,
            r.Area,
            Result = r.Result,
            r.Messages
        }),
        Summary = new
        {
            Total = results.Count,
            Passed = results.Count(r => r.Result == "Успешно"),
            Warnings = results.Count(r => r.Result == "Предупреждение"),
            Errors = results.Count(r => r.Result == "Ошибка")
        }
    });
});

// SignalR Hub
app.MapHub<ValidationHub>("/ws/validation");

app.Run();