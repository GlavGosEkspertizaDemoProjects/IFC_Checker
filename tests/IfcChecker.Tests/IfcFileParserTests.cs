using IfcChecker.Parsing;
using Xunit;

namespace IfcChecker.Tests;

/// <summary>
/// Integration tests for IfcFileParser (simple STEP parser).
/// Uses real IFC files from test_data/.
/// </summary>
public class IfcFileParserTests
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
        var parser = new IfcFileParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        Assert.Equal(2, elements.Count);
        Assert.All(elements, e => Assert.Equal("Wall", e.ElementType));
    }

    [Fact]
    public void Parse_SampleHouse_ExtractsWallNames()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        Assert.Contains(elements, e => e.Name.Contains("Basic Wall"));
        Assert.All(elements, e => Assert.False(string.IsNullOrWhiteSpace(e.Name)));
    }

    [Fact]
    public void Parse_SampleHouse_ExtractsMaterials()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("sample.ifc");

        var elements = parser.Parse(filePath);

        // Sample file has layered materials (Plaster, Metal Stud Layer)
        Assert.All(elements, e => Assert.False(string.IsNullOrWhiteSpace(e.MaterialName)));
    }

    [Fact]
    public void Parse_ThinWallsErrors_ExtractsWalls()
    {
        var parser = new IfcFileParser();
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
        var parser = new IfcFileParser();
        var filePath = TestDataPath("thin_walls_errors.ifc");

        var elements = parser.Parse(filePath);

        // This file has Reinforced Concrete and Clay Brick materials
        Assert.Contains(elements, e => e.MaterialName!.Contains("Concrete"));
        Assert.Contains(elements, e => e.MaterialName!.Contains("Brick"));
    }

    [Fact]
    public void Parse_ThinWallsErrors_ExtractsThickness()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("thin_walls_errors.ifc");

        var elements = parser.Parse(filePath);

        // This file has Thickness property set to 0.1 (100mm)
        Assert.Contains(elements, e => e.Thickness > 0);
    }

    [Fact]
    public void Parse_MissingMaterialsWarnings_ExtractsMultipleElementTypes()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("missing_materials_warnings.ifc");

        var elements = parser.Parse(filePath);

        // This file has 2 walls, 1 slab, 1 column
        Assert.True(elements.Count >= 4);
        Assert.Contains(elements, e => e.ElementType == "Wall");
        Assert.Contains(elements, e => e.ElementType == "Slab");
        Assert.Contains(elements, e => e.ElementType == "Column");
    }

    [Fact]
    public void Parse_MissingMaterialsWarnings_SlabHasSmallArea()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("missing_materials_warnings.ifc");

        var elements = parser.Parse(filePath);
        var slab = elements.First(e => e.ElementType == "Slab");

        // This file has a tiny slab with 0.3 m² area
        Assert.Equal(0.3, slab.Area, precision: 2);
    }

    [Fact]
    public void Parse_MissingMaterialsWarnings_ExtractsNamedElements()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("missing_materials_warnings.ifc");

        var elements = parser.Parse(filePath);

        Assert.Contains(elements, e => e.Name == "Tiny Slab");
        Assert.Contains(elements, e => e.Name == "Column No Material");
    }

    [Fact]
    public void Parse_NonExistentFile_ThrowsException()
    {
        var parser = new IfcFileParser();
        var filePath = "/does/not/exist.ifc";

        Assert.ThrowsAny<Exception>(() => parser.Parse(filePath));
    }

    [Fact]
    public void Parse_SampleHouse_ReportsProgress()
    {
        var parser = new IfcFileParser();
        var filePath = TestDataPath("sample.ifc");
        var progressReports = new List<int>();
        var progress = new Progress<int>(p => progressReports.Add(p));

        var elements = parser.Parse(filePath, progress);

        // Progress should be reported at least once
        Assert.NotEmpty(progressReports);
        Assert.All(progressReports, p => Assert.InRange(p, 0, 100));
    }
}