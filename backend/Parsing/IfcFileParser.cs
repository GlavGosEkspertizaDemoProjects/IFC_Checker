using System.Text.RegularExpressions;
using IfcChecker.Validation;

namespace IfcChecker.Parsing;

/// <summary>
/// Улучшенный парсер IFC-файла (STEP-формат, IFC2X3 / IFC4).
/// Разбирает граф связей:
///   - материалы через IfcRelAssociatesMaterial -> IfcMaterial / IfcMaterialDefinition
///   - свойства (толщина, площадь) через IfcRelDefinesByProperties -> IfcPropertySet -> IfcPropertySingleValue
///   - типы элементов: IfcWall, IfcSlab, IfcColumn, IfcBeam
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

        // 1. Собираем все сущности: #ID = TYPE(...)
        var entityMap = new Dictionary<int, string>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (!line.StartsWith('#')) continue;

            var eqIndex = line.IndexOf('=');
            if (eqIndex < 0) continue;

            var idPart = line.Substring(1, eqIndex - 1).Trim();
            if (int.TryParse(idPart, out int id))
            {
                entityMap[id] = line.Substring(eqIndex + 1).Trim();
            }
        }

        progress?.Report(25);

        // 2. Индекс материалов: IfcMaterial / IfcMaterialDefinition -> имя
        var materials = new Dictionary<int, string>();
        foreach (var (id, ent) in entityMap)
        {
            if (ent.StartsWith("IFCMATERIAL(", StringComparison.OrdinalIgnoreCase) ||
                ent.StartsWith("IFCMATERIALDEFINITION", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractStringArg(ent, 0);
                if (!string.IsNullOrEmpty(name)) materials[id] = name;
            }
        }

        // 2a. Индекс слоистых материалов (Revit): IfcMaterialLayer -> имя материала,
        //     IfcMaterialLayerSet -> имя набора/первого слоя, IfcMaterialLayerSetUsage -> имя набора
        var layerMaterialNames = new Dictionary<int, string>();
        foreach (var (id, ent) in entityMap)
        {
            if (!ent.StartsWith("IFCMATERIALLAYER(", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var refId in ExtractRefs(ent))
            {
                if (materials.TryGetValue(refId, out var matName))
                {
                    layerMaterialNames[id] = matName;
                    break;
                }
            }
        }

        var layerSetNames = new Dictionary<int, string>();
        foreach (var (id, ent) in entityMap)
        {
            if (!ent.StartsWith("IFCMATERIALLAYERSET(", StringComparison.OrdinalIgnoreCase)) continue;
            var setName = ExtractStringArg(ent, 1);
            var firstLayerName = ExtractRefs(ent, 0)
                .Select(r => layerMaterialNames.GetValueOrDefault(r))
                .FirstOrDefault(n => !string.IsNullOrEmpty(n));
            var resolved = firstLayerName ?? (string.IsNullOrEmpty(setName) ? null : setName);
            if (resolved != null) layerSetNames[id] = resolved;
        }

        var layerSetUsageNames = new Dictionary<int, string>();
        foreach (var (id, ent) in entityMap)
        {
            if (!ent.StartsWith("IFCMATERIALLAYERSETUSAGE(", StringComparison.OrdinalIgnoreCase)) continue;
            var setRef = ExtractRefs(ent, 0).FirstOrDefault();
            if (setRef != 0 && layerSetNames.TryGetValue(setRef, out var setName))
                layerSetUsageNames[id] = setName;
        }

        // 3. Связи "элемент -> материал": IfcRelAssociatesMaterial
        var elementMaterials = new Dictionary<int, string>();
        foreach (var (id, ent) in entityMap)
        {
            if (!ent.StartsWith("IFCRELASSOCIATESMATERIAL", StringComparison.OrdinalIgnoreCase)) continue;

            var matRef = FindMaterialRef(ent, materials, layerSetUsageNames, layerSetNames, layerMaterialNames);
            if (matRef == null) continue;

            // Аргументы IfcRelAssociatesMaterial: 0=GlobalId, 1=OwnerHistory, 2=Name,
            // 3=Description, 4=RelatedObjects, 5=RelatingMaterial
            foreach (var objRef in ExtractRefs(ent, 4))
            {
                elementMaterials[objRef] = matRef;
            }
        }

        progress?.Report(40);

        // 4. Индекс свойств: IfcPropertySet -> {имя: значение}
        var properties = new Dictionary<int, Dictionary<string, double>>();
        foreach (var (id, ent) in entityMap)
        {
            if (!ent.StartsWith("IFCPROPERTYSET", StringComparison.OrdinalIgnoreCase)) continue;

            var props = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            
            // Извлекаем ссылки на IfcPropertySingleValue из аргументов IfcPropertySet
            var propRefs = ExtractRefs(ent);
            foreach (var propRef in propRefs)
            {
                if (!entityMap.TryGetValue(propRef, out var pent)) continue;
                if (!pent.StartsWith("IFCPROPERTYSINGLEVALUE", StringComparison.OrdinalIgnoreCase)) continue;

                var propName = ExtractStringArg(pent, 0);
                // IFCPropertySingleValue: 0=Name, 1=Description, 2=NominalValue, 3=Unit
                var value = ExtractNumericArg(pent, 2);
                if (propName != null && value.HasValue)
                {
                    props[propName] = value.Value;
                }
            }

            if (props.Count > 0)
            {
                properties[id] = props;
            }
        }

        // 5. Связи "элемент -> набор свойств": IfcRelDefinesByProperties
        var elementProperties = new Dictionary<int, Dictionary<string, double>>();
        foreach (var (id, ent) in entityMap)
        {
            if (!ent.StartsWith("IFCRELDEFINESBYPROPERTIES", StringComparison.OrdinalIgnoreCase)) continue;

            // Аргументы IfcRelDefinesByProperties: 0=GlobalId, 1=OwnerHistory, 2=Name,
            // 3=Description, 4=RelatedObjects, 5=RelatingGroup
            var relatedRefs = ExtractRefs(ent, 4);
            var allRefs = ExtractRefs(ent);
            var propSetRef = allRefs.LastOrDefault();
            if (propSetRef == 0 || !properties.TryGetValue(propSetRef, out var props)) continue;

            foreach (var objRef in relatedRefs)
            {
                elementProperties[objRef] = props;
            }
        }

        progress?.Report(55);

        // 6. Извлекаем строительные элементы
        var buildingElements = entityMap
            .Where(kv => IsBuildingElement(kv.Value))
            .ToList();

        int total = buildingElements.Count;
        int processed = 0;

        foreach (var (id, ent) in buildingElements)
        {
            processed++;
            if (processed % 50 == 0)
                progress?.Report(55 + (int)(40.0 * processed / total));

            var elementType = GetElementType(ent)!;
            // В IFC2X3/IFC4 у IfcRoot: GlobalId (0), OwnerHistory (1), Name (2), Description (3)
            // Но в некоторых файлах Name может быть на позиции 3 — пробуем оба
            var name = ExtractStringArg(ent, 2) ?? ExtractStringArg(ent, 3) ?? $"Element_{id}";

            string? material = elementMaterials.GetValueOrDefault(id);

            double thickness = 0, area = 0;
            if (elementProperties.TryGetValue(id, out var elementProps))
            {
                if (elementProps.TryGetValue("Thickness", out var t)) thickness = NormalizeToMm(t);
                if (elementProps.TryGetValue("Area", out var a)) area = a;
            }

            elements.Add(new IfcElement
            {
                GlobalId = $"#{id}",
                Name = name,
                ElementType = elementType,
                MaterialName = material,
                Thickness = thickness,
                Area = area
            });
        }

        progress?.Report(95);
        return elements;
    }

    private static bool IsBuildingElement(string entity) =>
        // IFCWALLTYPE / IFCWALLSTYLE — это определения типов, а не элементы
        (entity.StartsWith("IFCWALL", StringComparison.OrdinalIgnoreCase) &&
         !entity.StartsWith("IFCWALLTYPE", StringComparison.OrdinalIgnoreCase) &&
         !entity.StartsWith("IFCWALLSTYLE", StringComparison.OrdinalIgnoreCase)) ||
        entity.StartsWith("IFCSLAB", StringComparison.OrdinalIgnoreCase) ||
        entity.StartsWith("IFCCOLUMN", StringComparison.OrdinalIgnoreCase) ||
        entity.StartsWith("IFCBEAM", StringComparison.OrdinalIgnoreCase);

    private static string? GetElementType(string entity)
    {
        if (entity.StartsWith("IFCWALL", StringComparison.OrdinalIgnoreCase)) return "Wall";
        if (entity.StartsWith("IFCSLAB", StringComparison.OrdinalIgnoreCase)) return "Slab";
        if (entity.StartsWith("IFCCOLUMN", StringComparison.OrdinalIgnoreCase)) return "Column";
        if (entity.StartsWith("IFCBEAM", StringComparison.OrdinalIgnoreCase)) return "Beam";
        return null;
    }

    /// <summary>
    /// Извлекает строковый аргумент с индексом (0-based) из тела сущности.
    /// </summary>
    private static string? ExtractStringArg(string entity, int index)
    {
        var args = SplitArgs(entity);
        return index < args.Length ? args[index].Trim().Trim('\'') : null;
    }

    /// <summary>
    /// Извлекает числовое значение аргумента (учитывает вложенные типы: IFCLENGTHMEASURE(0.1)).
    /// </summary>
    private static double? ExtractNumericArg(string entity, int index)
    {
        var args = SplitArgs(entity);
        if (index >= args.Length) return null;

        var arg = args[index].Trim();
        if (double.TryParse(arg, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out double direct))
            return direct;

        var inner = Regex.Match(arg, @"\(([\d.eE+-]+)\)");
        if (inner.Success && double.TryParse(inner.Groups[1].Value, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out double val))
            return val;

        return null;
    }

    /// <summary>
    /// Разбивает аргументы сущности на части с учётом вложенных скобок.
    /// </summary>
    private static string[] SplitArgs(string entity)
    {
        var open = entity.IndexOf('(');
        if (open < 0) return Array.Empty<string>();

        var args = new List<string>();
        int depth = 0;
        var current = new System.Text.StringBuilder();

        for (int i = open; i < entity.Length; i++)
        {
            char c = entity[i];
            if (c == '(') { depth++; if (depth > 1) current.Append(c); }
            else if (c == ')') { depth--; if (depth == 0) { args.Add(current.ToString()); break; } current.Append(c); }
            else if (c == ',' && depth == 1) { args.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }

        return args.ToArray();
    }

    /// <summary>
    /// Извлекает все ссылки #ID из аргумента с индексом.
    /// </summary>
    private static List<int> ExtractRefs(string entity, int? argIndex = null)
    {
        var refs = new List<int>();
        string source = entity;

        if (argIndex.HasValue)
        {
            var args = SplitArgs(entity);
            if (argIndex.Value >= args.Length) return refs;
            source = args[argIndex.Value];
        }

        foreach (Match m in Regex.Matches(source, @"#(\d+)"))
        {
            if (int.TryParse(m.Groups[1].Value, out int id)) refs.Add(id);
        }
        return refs;
    }

    /// <summary>
    /// Находит в строке IfcRelAssociatesMaterial ссылку на материал (известный по индексам materials).
    /// Поддерживает прямые ссылки на IfcMaterial и слоистые цепочки
    /// IfcMaterialLayerSetUsage -> IfcMaterialLayerSet -> IfcMaterialLayer -> IfcMaterial.
    /// </summary>
    private static string? FindMaterialRef(
        string entity,
        Dictionary<int, string> materials,
        Dictionary<int, string> layerSetUsageNames,
        Dictionary<int, string> layerSetNames,
        Dictionary<int, string> layerMaterialNames)
    {
        foreach (Match m in Regex.Matches(entity, @"#(\d+)"))
        {
            if (!int.TryParse(m.Groups[1].Value, out int id)) continue;
            if (materials.TryGetValue(id, out var name))
                return name;
            if (layerSetUsageNames.TryGetValue(id, out name))
                return name;
            if (layerSetNames.TryGetValue(id, out name))
                return name;
            if (layerMaterialNames.TryGetValue(id, out name))
                return name;
        }
        return null;
    }

    /// <summary>
    /// Приводит значение к мм: если меньше 10 — считаем, что метры.
    /// </summary>
    private static double NormalizeToMm(double value) => value < 10 ? value * 1000 : value;
}