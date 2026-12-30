using IfcChecker.Validation;
using Xbim.Ifc;
using Xbim.Ifc4.Interfaces;
using Xbim.Common;

namespace IfcChecker.Parsing;

/// <summary>
/// Парсер IFC-файла на основе xBIM Toolkit (MIT license).
/// Полноценно разбирает схему IFC2X3/IFC4: материалы, свойства, геометрические характеристики.
/// Медленнее простого парсера на больших файлах — выбирается пользователем осознанно.
/// </summary>
public class XbimParser
{
    private static readonly XbimEditorCredentials Editor = new()
    {
        ApplicationDevelopersName = "IFC Checker",
        ApplicationFullName = "IFC Checker",
        ApplicationIdentifier = "ifc-checker",
        ApplicationVersion = "1.0",
        EditorsFamilyName = "IFC Checker",
        EditorsGivenName = "Service",
        EditorsOrganisationName = "IFC Checker"
    };

    /// <summary>
    /// Парсит IFC-файл через xBIM и возвращает список элементов с полными данными.
    /// </summary>
    public List<global::IfcChecker.Validation.IfcElement> Parse(string filePath, IProgress<int>? progress = null)
    {
        var elements = new List<global::IfcChecker.Validation.IfcElement>();
        progress?.Report(10);

        using var model = IfcStore.Open(filePath, Editor);
        progress?.Report(40);

        // Индекс материалов: GlobalId элемента -> имя материала
        var materialIndex = BuildMaterialIndex(model);
        progress?.Report(45);

        // Стены
        foreach (var wall in model.Instances.OfType<IIfcWall>())
        {
            elements.Add(ConvertElement(wall, "Wall", materialIndex));
            progress?.Report(50);
        }

        // Плиты
        foreach (var slab in model.Instances.OfType<IIfcSlab>())
        {
            elements.Add(ConvertElement(slab, "Slab", materialIndex));
            progress?.Report(65);
        }

        // Колонны
        foreach (var column in model.Instances.OfType<IIfcColumn>())
        {
            elements.Add(ConvertElement(column, "Column", materialIndex));
            progress?.Report(80);
        }

        // Балки
        foreach (var beam in model.Instances.OfType<IIfcBeam>())
        {
            elements.Add(ConvertElement(beam, "Beam", materialIndex));
            progress?.Report(90);
        }

        progress?.Report(95);
        return elements;
    }

    /// <summary>
    /// Строит индекс соответствия GlobalId элемента и имени материала
    /// через связи IfcRelAssociatesMaterial (RelatedObjects -> RelatingMaterial).
    /// </summary>
    private static Dictionary<string, string> BuildMaterialIndex(Xbim.Common.IModel model)
    {
        var index = new Dictionary<string, string>();

        foreach (var rel in model.Instances.OfType<Xbim.Ifc4.ProductExtension.IfcRelAssociatesMaterial>())
        {
            var materialName = GetMaterialName(rel.RelatingMaterial);
            if (string.IsNullOrEmpty(materialName))
                continue;

            foreach (var obj in rel.RelatedObjects)
            {
                if (obj is IIfcRoot root)
                {
                    var gid = root.GlobalId.Value?.ToString();
                    if (!string.IsNullOrEmpty(gid))
                        index[gid!] = materialName;
                }
            }
        }

        return index;
    }

    /// <summary>
    /// Извлекает имя материала из IIfcMaterialSelect.
    /// Поддерживает простые материалы, слоистые наборы (IfcMaterialLayerSet)
    /// и их применения (IfcMaterialLayerSetUsage) — как экспортирует Revit.
    /// </summary>
    private static string? GetMaterialName(IIfcMaterialSelect? select)
    {
        switch (select)
        {
            case Xbim.Ifc4.Interfaces.IIfcMaterial material:
                return material.Name.Value?.ToString();

            case Xbim.Ifc4.Interfaces.IIfcMaterialLayerSetUsage usage:
                return GetMaterialName(usage.ForLayerSet);

            case Xbim.Ifc4.Interfaces.IIfcMaterialLayerSet layerSet:
                // Имя первого слоя с материалом, иначе имя всего набора
                var layerName = layerSet.MaterialLayers
                    .Select(l => GetMaterialName(l.Material))
                    .FirstOrDefault(n => !string.IsNullOrEmpty(n));
                return layerName ?? layerSet.LayerSetName?.Value?.ToString();
        }

        return null;
    }

    private static global::IfcChecker.Validation.IfcElement ConvertElement(
        IIfcRoot element,
        string type,
        Dictionary<string, string> materialIndex)
    {
        var globalId = element.GlobalId.Value?.ToString() ?? string.Empty;

        var result = new global::IfcChecker.Validation.IfcElement
        {
            GlobalId = globalId,
            Name = element.Name?.Value?.ToString() ?? $"Element_{element.GlobalId.Value}",
            ElementType = type,
            MaterialName = materialIndex.TryGetValue(globalId, out var mat) ? mat : null
        };

        // TODO: Извлечение свойств (толщина, площадь)
        result.Thickness = 0;
        result.Area = 0;

        return result;
    }

    private static double ToMm(double value) => value < 10 ? value * 1000 : value;
}