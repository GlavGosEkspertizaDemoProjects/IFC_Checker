using IfcChecker.Parsing;
using Xunit;

namespace IfcChecker.Tests;

/// <summary>
/// Integration tests for XbimParser (xBIM Toolkit parser).
/// Uses real IFC files from test_data/.
/// </summary>
public class XbimParserTests
{
    private static string TestDataPath(string fileName)
    {
        // Tests run from bin/Debug/net8.0/, need to go up to repo root
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "test_data")))
            dir = dir.Parent;
        if (dir == null)
            throw new DirectoryNotFoundException("test_data directory not found");
        return Path.Combine(dir.FullName, "test_data", fileName);
    }

    [Fact]
    public void Parse_SampleHouse_ExtractsTwoWalls()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        Assert.Equal(2, elements.Count);
        Assert.All(elements, e => Assert.Equal("Wall", e.ElementType));
    }

    [Fact]
    public void Parse_SampleHouse_ExtractsWallNames()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        // xBIM correctly extracts names from Revit files
        Assert.Contains(elements, e => e.Name.Contains("Basic Wall"));
        Assert.All(elements, e => Assert.False(string.IsNullOrWhiteSpace(e.Name)));
    }

    [Fact]
    public void Parse_SampleHouse_ExtractsMaterials()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        // xBIM extracts materials from layered sets (Revit export)
        Assert.All(elements, e => Assert.False(string.IsNullOrWhiteSpace(e.MaterialName)));
    }

    [Fact]
    public void Parse_ThinWallsErrors_ExtractsWalls()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("thin_walls_errors.ifc");

        var elements = parser.Parse(filePath);

        // 2 стены + колонна "Column OK", добавленная для проверки успешных элементов
        Assert.Equal(3, elements.Count);
        Assert.Contains(elements, e => e.ElementType == "Wall");
        Assert.Contains(elements, e => e.ElementType == "Column");
    }

    [Fact]
    public void Parse_ThinWallsErrors_ExtractsMaterials()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("thin_walls_errors.ifc");

        var elements = parser.Parse(filePath);

        // This file has Reinforced Concrete and Clay Brick materials
        Assert.Contains(elements, e => e.MaterialName!.Contains("Concrete"));
        Assert.Contains(elements, e => e.MaterialName!.Contains("Brick"));
    }

    [Fact]
    public void Parse_MissingMaterialsWarnings_ExtractsMultipleElementTypes()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("missing_materials_warnings.ifc");

        var elements = parser.Parse(filePath);

        // This file has 2 walls, 1 slab, 1 column
        Assert.True(elements.Count >= 4);
        Assert.Contains(elements, e => e.ElementType == "Wall");
        Assert.Contains(elements, e => e.ElementType == "Slab");
        Assert.Contains(elements, e => e.ElementType == "Column");
    }

    [Fact]
    public void Parse_MissingMaterialsWarnings_ExtractsNamedElements()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("missing_materials_warnings.ifc");

        var elements = parser.Parse(filePath);

        Assert.Contains(elements, e => e.Name == "Tiny Slab");
        Assert.Contains(elements, e => e.Name == "Column No Material");
    }

    [Fact]
    public void Parse_MissingMaterialsWarnings_WallsHaveNoMaterial()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("missing_materials_warnings.ifc");

        var elements = parser.Parse(filePath);
        var walls = elements.Where(e => e.ElementType == "Wall").ToList();

        // All walls in this file have no material assigned
        Assert.All(walls, w => Assert.Null(w.MaterialName));
    }

    [Fact]
    public void Parse_NonExistentFile_ThrowsException()
    {
        var parser = new XbimParser();
        var filePath = "/does/not/exist.ifc";

        Assert.ThrowsAny<Exception>(() => parser.Parse(filePath));
    }

    [Fact]
    public void Parse_SampleHouse_ReportsProgress()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("sample.ifc");
        var progressReports = new List<int>();
        var progress = new Progress<int>(p => progressReports.Add(p));

        var elements = parser.Parse(filePath, progress);

        // Progress should be reported multiple times
        Assert.NotEmpty(progressReports);
        Assert.All(progressReports, p => Assert.InRange(p, 0, 100));
    }

    [Fact]
    public void Parse_SampleHouse_GlobalIdsAreUnique()
    {
        var parser = new XbimParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        var globalIds = elements.Select(e => e.GlobalId).ToList();
        Assert.Equal(globalIds.Count, globalIds.Distinct().Count());
        Assert.All(globalIds, gid => Assert.False(string.IsNullOrWhiteSpace(gid)));
    }
}