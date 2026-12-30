namespace IfcChecker.Validation;

using IfcChecker.Models;

/// <summary>
/// Базовый интерфейс правила валидации.
/// </summary>
public interface IValidationRule
{
    string Name { get; }
    IEnumerable<ValidationIssue> Validate(IfcElement element);
}

/// <summary>
/// Упрощённое представление IFC-элемента для валидации.
/// </summary>
public class IfcElement
{
    public string GlobalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ElementType { get; set; } = string.Empty; // Wall, Slab, Column, Beam
    public string? MaterialName { get; set; }
    public double Thickness { get; set; }       // мм
    public double Area { get; set; }            // м²
    public double Volume { get; set; }          // м³
}

/// <summary>
/// Правило: минимальная толщина железобетонных стен (СП 63.13330.2018 — не менее 140 мм для монолитных стен).
/// </summary>
public class MinRcWallThicknessRule : IValidationRule
{
    private const double MinThickness = 140.0; // мм

    public string Name => "Мин. толщина ж/б стены (СП 63.13330)";

    public IEnumerable<ValidationIssue> Validate(IfcElement element)
    {
        if (element.ElementType != "Wall") yield break;
        if (element.MaterialName == null) yield break;
        if (!IsReinforcedConcrete(element.MaterialName)) yield break;

        if (element.Thickness < MinThickness)
        {
            yield return new ValidationIssue
            {
                RuleName = Name,
                Severity = "Error",
                ElementName = element.Name,
                Message = $"Толщина ж/б стены {element.Thickness:F0} мм меньше минимальной {MinThickness} мм",
                ActualValue = element.Thickness,
                RequiredValue = MinThickness,
                Unit = "мм"
            };
        }
    }

    private static bool IsReinforcedConcrete(string material) =>
        material.Contains("concrete", StringComparison.OrdinalIgnoreCase) ||
        material.Contains("бетон", StringComparison.OrdinalIgnoreCase) ||
        material.Contains("RC", StringComparison.OrdinalIgnoreCase) ||
        material.Contains("железобетон", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Правило: минимальная толщина кирпичных стен (СП 15.13330.2020 — не менее 120 мм для кладочных стен).
/// </summary>
public class MinBrickWallThicknessRule : IValidationRule
{
    private const double MinThickness = 120.0; // мм

    public string Name => "Мин. толщина кирпичной стены (СП 15.13330)";

    public IEnumerable<ValidationIssue> Validate(IfcElement element)
    {
        if (element.ElementType != "Wall") yield break;
        if (element.MaterialName == null) yield break;
        if (!IsBrick(element.MaterialName)) yield break;

        if (element.Thickness < MinThickness)
        {
            yield return new ValidationIssue
            {
                RuleName = Name,
                Severity = "Error",
                ElementName = element.Name,
                Message = $"Толщина кирпичной стены {element.Thickness:F0} мм меньше минимальной {MinThickness} мм",
                ActualValue = element.Thickness,
                RequiredValue = MinThickness,
                Unit = "мм"
            };
        }
    }

    private static bool IsBrick(string material) =>
        material.Contains("brick", StringComparison.OrdinalIgnoreCase) ||
        material.Contains("кирпич", StringComparison.OrdinalIgnoreCase) ||
        material.Contains("masonry", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Правило: проверка наличия материала у элемента.
/// </summary>
public class MaterialExistenceRule : IValidationRule
{
    public string Name => "Наличие материала";

    public IEnumerable<ValidationIssue> Validate(IfcElement element)
    {
        if (string.IsNullOrWhiteSpace(element.MaterialName))
        {
            yield return new ValidationIssue
            {
                RuleName = Name,
                Severity = "Warning",
                ElementName = element.Name,
                Message = $"Элемент '{element.Name}' ({element.ElementType}) не имеет назначенного материала"
            };
        }
    }
}

/// <summary>
/// Правило: минимальная площадь плит (условное правило — плита не должна быть меньше 0.5 м²).
/// </summary>
public class MinSlabAreaRule : IValidationRule
{
    private const double MinArea = 0.5; // м²

    public string Name => "Мин. площадь плиты (условное правило)";

    public IEnumerable<ValidationIssue> Validate(IfcElement element)
    {
        if (element.ElementType != "Slab") yield break;

        if (element.Area > 0 && element.Area < MinArea)
        {
            yield return new ValidationIssue
            {
                RuleName = Name,
                Severity = "Warning",
                ElementName = element.Name,
                Message = $"Площадь плиты {element.Area:F2} м² меньше минимальной {MinArea} м²",
                ActualValue = element.Area,
                RequiredValue = MinArea,
                Unit = "м²"
            };
        }
    }
}