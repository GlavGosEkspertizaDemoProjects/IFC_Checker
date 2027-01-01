namespace IfcChecker.Models;

/// <summary>
/// Статус задачи проверки.
/// </summary>
public enum ValidationStatus
{
    Queued,
    Processing,
    Completed,
    Failed
}

/// <summary>
/// Задача на проверку IFC-файла.
/// </summary>
public class ValidationJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public ValidationStatus Status { get; set; } = ValidationStatus.Queued;
    public int Progress { get; set; } = 0;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    /// <summary>Тип парсера: "simple" (по умолчанию) или "xbim".</summary>
    public string ParserType { get; set; } = "simple";
    public List<ValidationIssue> Issues { get; set; } = new();
    public List<ValidationElementResult> ElementResults { get; set; } = new();
}

/// <summary>
/// Найденное несоответствие.
/// </summary>
public class ValidationIssue
{
    public int Id { get; set; }
    public Guid ValidationJobId { get; set; } // Внешний ключ
    public string RuleName { get; set; } = string.Empty;
    public string Severity { get; set; } = "Warning"; // Error, Warning, Info
    public string ElementName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public double? ActualValue { get; set; }
    public double? RequiredValue { get; set; }
    public string Unit { get; set; } = string.Empty;
}

/// <summary>
/// Результат проверки одного элемента (сохраняется при валидации для отчёта).
/// </summary>
public class ValidationElementResult
{
    public int Id { get; set; }
    public Guid ValidationJobId { get; set; } // Внешний ключ
    public string ElementName { get; set; } = string.Empty;
    public string ElementType { get; set; } = string.Empty;
    public string? MaterialName { get; set; }
    public double? Thickness { get; set; } // мм
    public double? Area { get; set; } // м²
    public string Result { get; set; } = "Успешно"; // Успешно, Предупреждение, Ошибка
    public string Messages { get; set; } = string.Empty;
}

/// <summary>
/// DTO для отправки статуса через SignalR.
/// </summary>
public class JobStatusUpdate
{
    public Guid JobId { get; set; }
    public ValidationStatus Status { get; set; }
    public int Progress { get; set; }
    public string? Message { get; set; }
}