using IfcChecker.Validation;

namespace IfcChecker.Parsing;

/// <summary>
/// Упрощённый парсер IFC-файла.
/// Извлекает элементы из STEP-формата IFC (IFC2X3 / IFC4).
/// Для портфолио: демонстрация подхода к парсингу без тяжёлых зависимостей.
/// </summary>
public class IfcFileParser
{
    /// <summary>
    /// Парсит IFC-файл и возвращает список элементов.
    /// </summary>
    public List<IfcElement> Parse(string filePath, IProgress<int>? progress = null)
    {
        var elements = new List<IfcElement>();
        var lines = File.ReadAllLines(filePath);
        progress?.Report(10);

        // Парсим STEP-строки: #ID=ENTITY_TYPE(params);
        var entityMap = new Dictionary<int, string>();
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith('#')) continue;

            var eqIndex = trimmed.IndexOf('=');
            if (eqIndex < 0) continue;

            var idPart = trimmed.Substring(1, eqIndex - 1).Trim();
            if (int.TryParse(idPart, out int id))
            {
                entityMap[id] = trimmed.Substring(eqIndex + 1).Trim();
            }
        }

        progress?.Report(30);

        // Извлекаем IfcBuildingElementProxy, IfcWall, IfcSlab, IfcColumn, IfcBeam
        int total = entityMap.Count;
        int processed = 0;

        foreach (var (id, entity) in entityMap)
        {
            processed++;
            if (processed % 100 == 0)
                progress?.Report(30 + (int)(60.0 * processed / total));

            var elementType = GetElementType(entity);
            if (elementType == null) continue;

            var element = new IfcElement
            {
                GlobalId = $"#{id}",
                Name = ExtractString(entity, "NAME") ?? $"Element_{id}",
                ElementType = elementType,
                MaterialName = ExtractMaterial(entityMap, entity),
                Thickness = ExtractThickness(entityMap, entity),
                Area = ExtractArea(entityMap, entity),
                Volume = ExtractVolume(entityMap, entity)
            };

            elements.Add(element);
        }

        progress?.Report(90);
        return elements;
    }

    private string? GetElementType(string entity)
    {
        if (entity.StartsWith("IFCWALL", StringComparison.OrdinalIgnoreCase) ||
            entity.StartsWith("IFCWALLSTANDARDCASE", StringComparison.OrdinalIgnoreCase))
            return "Wall";
        if (entity.StartsWith("IFCSLAB", StringComparison.OrdinalIgnoreCase))
            return "Slab";
        if (entity.StartsWith("IFCCOLUMN", StringComparison.OrdinalIgnoreCase))
            return "Column";
        if (entity.StartsWith("IFCBEAM", StringComparison.OrdinalIgnoreCase))
            return "Beam";
        if (entity.StartsWith("IFCBUILDINGELEMENTPROXY", StringComparison.OrdinalIgnoreCase))
            return "Proxy";
        return null;
    }

    private string? ExtractString(string entity, string paramName)
    {
        // Ищем строковый параметр в теле сущности
        var match = System.Text.RegularExpressions.Regex.Match(
            entity, $@"{paramName}\s*=\s*'([^']*)'");
        return match.Success ? match.Groups[1].Value : null;
    }

    private string? ExtractMaterial(Dictionary<int, string> entityMap, string entity)
    {
        // Ищем ссылку на IfcMaterial или IfcMaterialDefinition
        var refMatch = System.Text.RegularExpressions.Regex.Match(entity, @"\#(\d+)");
        if (!refMatch.Success) return null;

        // Простой поиск: ищем строку с материалом среди связанных сущностей
        foreach (var (id, ent) in entityMap)
        {
            if (ent.StartsWith("IFCMATERIAL", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractString(ent, "NAME");
                if (name != null) return name;
            }
            if (ent.StartsWith("IFCMATERIALDEFINITION", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractString(ent, "NAME");
                if (name != null) return name;
            }
        }
        return null;
    }

    private double ExtractThickness(Dictionary<int, string> entityMap, string entity)
    {
        // Ищем IfcProperty с толщиной или dimensions
        foreach (var (id, ent) in entityMap)
        {
            if (ent.Contains("THICKNESS", StringComparison.OrdinalIgnoreCase) ||
                ent.Contains("Thickness", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(ent, @"([\d.]+)\s*(?:\)|,|$)");
                if (match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out double val))
                {
                    // Конвертируем метры в мм если значение меньше 10
                    return val < 10 ? val * 1000 : val;
                }
            }
        }
        return 0;
    }

    private double ExtractArea(Dictionary<int, string> entityMap, string entity)
    {
        // Ищем площадь через IfcProperty or geometric representation
        foreach (var (id, ent) in entityMap)
        {
            if (ent.Contains("AREA", StringComparison.OrdinalIgnoreCase) ||
                ent.Contains("Area", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(ent, @"([\d.]+)\s*(?:\)|,|$)");
                if (match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out double val))
                {
                    return val;
                }
            }
        }
        return 0;
    }

    private double ExtractVolume(Dictionary<int, string> entityMap, string entity)
    {
        foreach (var (id, ent) in entityMap)
        {
            if (ent.Contains("VOLUME", StringComparison.OrdinalIgnoreCase) ||
                ent.Contains("Volume", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(ent, @"([\d.]+)\s*(?:\)|,|$)");
                if (match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out double val))
                {
                    return val;
                }
            }
        }
        return 0;
    }
}