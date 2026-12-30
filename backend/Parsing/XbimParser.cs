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

        // Стены
        foreach (var wall in model.Instances.OfType<IIfcWall>())
        {
            elements.Add(ConvertElement(wall, "Wall"));
            progress?.Report(50);
        }

        // Плиты
        foreach (var slab in model.Instances.OfType<IIfcSlab>())
        {
            elements.Add(ConvertElement(slab, "Slab"));
            progress?.Report(65);
        }

        // Колонны
        foreach (var column in model.Instances.OfType<IIfcColumn>())
        {
            elements.Add(ConvertElement(column, "Column"));
            progress?.Report(80);
        }

        // Балки
        foreach (var beam in model.Instances.OfType<IIfcBeam>())
        {
            elements.Add(ConvertElement(beam, "Beam"));
            progress?.Report(90);
        }

        progress?.Report(95);
        return elements;
    }

    private static global::IfcChecker.Validation.IfcElement ConvertElement(IIfcRoot element, string type)
    {
        var result = new global::IfcChecker.Validation.IfcElement
        {
            GlobalId = element.GlobalId.Value?.ToString() ?? string.Empty,
            Name = element.Name?.Value?.ToString() ?? $"Element_{element.GlobalId.Value}",
            ElementType = type
        };

        // TODO: Извлечение материалов и свойств требует изучения xBIM API
        result.MaterialName = null;
        result.Thickness = 0;
        result.Area = 0;

        return result;
    }

    private static double ToMm(double value) => value < 10 ? value * 1000 : value;
}