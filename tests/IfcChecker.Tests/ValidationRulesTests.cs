using IfcChecker.Validation;
using Xunit;

namespace IfcChecker.Tests;

/// <summary>
/// Unit tests for validation rules (ValidationRules.cs).
/// Rules are pure logic - no I/O or external dependencies.
/// </summary>
public class ValidationRulesTests
{
    // ===== MinRcWallThicknessRule =====

    [Fact]
    public void MinRcWallThickness_ThinReinforcedConcreteWall_ReturnsError()
    {
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Thin RC Wall",
            ElementType = "Wall",
            MaterialName = "Reinforced Concrete",
            Thickness = 100 // < 140mm
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
        Assert.Equal("Error", issues[0].Severity);
        Assert.Equal(100.0, issues[0].ActualValue);
        Assert.Equal(140.0, issues[0].RequiredValue);
    }

    [Fact]
    public void MinRcWallThickness_ThickReinforcedConcreteWall_ReturnsNoIssues()
    {
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Thick RC Wall",
            ElementType = "Wall",
            MaterialName = "Reinforced Concrete",
            Thickness = 200 // >= 140mm
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Fact]
    public void MinRcWallThickness_NonConcreteMaterial_Ignored()
    {
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Wood Wall",
            ElementType = "Wall",
            MaterialName = "Wood",
            Thickness = 50 // very thin, but not concrete
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Fact]
    public void MinRcWallThickness_NoMaterial_Ignored()
    {
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Wall",
            ElementType = "Wall",
            MaterialName = null,
            Thickness = 100
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Fact]
    public void MinRcWallThickness_SlabElement_Ignored()
    {
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Slab",
            ElementType = "Slab",
            MaterialName = "Reinforced Concrete",
            Thickness = 100
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Theory]
    [InlineData("Reinforced Concrete")]
    [InlineData("бетон")]
    [InlineData("RC Wall")]
    [InlineData("железобетон")]
    public void MinRcWallThickness_DetectsConcreteVariants(string material)
    {
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            ElementType = "Wall",
            MaterialName = material,
            Thickness = 100
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
    }

    // ===== MinBrickWallThicknessRule =====

    [Fact]
    public void MinBrickWallThickness_ThinBrickWall_ReturnsError()
    {
        var rule = new MinBrickWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Thin Brick Wall",
            ElementType = "Wall",
            MaterialName = "Clay Brick",
            Thickness = 80 // < 120mm
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
        Assert.Equal("Error", issues[0].Severity);
        Assert.Equal(80.0, issues[0].ActualValue);
        Assert.Equal(120.0, issues[0].RequiredValue);
    }

    [Fact]
    public void MinBrickWallThickness_ThickBrickWall_ReturnsNoIssues()
    {
        var rule = new MinBrickWallThicknessRule();
        var element = new IfcElement
        {
            ElementType = "Wall",
            MaterialName = "Brick",
            Thickness = 250 // >= 120mm
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Theory]
    [InlineData("Clay Brick")]
    [InlineData("кирпич")]
    [InlineData("masonry wall")]
    public void MinBrickWallThickness_DetectsBrickVariants(string material)
    {
        var rule = new MinBrickWallThicknessRule();
        var element = new IfcElement
        {
            ElementType = "Wall",
            MaterialName = material,
            Thickness = 50
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
    }

    // ===== MaterialExistenceRule =====

    [Fact]
    public void MaterialExistence_WallWithoutMaterial_ReturnsWarning()
    {
        var rule = new MaterialExistenceRule();
        var element = new IfcElement
        {
            Name = "Wall No Material",
            ElementType = "Wall",
            MaterialName = null
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
        Assert.Equal("Warning", issues[0].Severity);
        Assert.Contains("не имеет назначенного материала", issues[0].Message);
    }

    [Fact]
    public void MaterialExistence_WithMaterial_ReturnsNoIssues()
    {
        var rule = new MaterialExistenceRule();
        var element = new IfcElement
        {
            ElementType = "Wall",
            MaterialName = "Concrete"
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MaterialExistence_NullOrEmptyMaterial_ReturnsWarning(string? material)
    {
        var rule = new MaterialExistenceRule();
        var element = new IfcElement
        {
            ElementType = "Slab",
            MaterialName = material
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
        Assert.Equal("Warning", issues[0].Severity);
    }

    // ===== MinSlabAreaRule =====

    [Fact]
    public void MinSlabArea_TinySlab_ReturnsWarning()
    {
        var rule = new MinSlabAreaRule();
        var element = new IfcElement
        {
            Name = "Tiny Slab",
            ElementType = "Slab",
            Area = 0.3 // < 0.5 m²
        };

        var issues = rule.Validate(element).ToList();

        Assert.Single(issues);
        Assert.Equal("Warning", issues[0].Severity);
        Assert.Equal(0.3, issues[0].ActualValue);
        Assert.Equal(0.5, issues[0].RequiredValue);
    }

    [Fact]
    public void MinSlabArea_NormalSlab_ReturnsNoIssues()
    {
        var rule = new MinSlabAreaRule();
        var element = new IfcElement
        {
            ElementType = "Slab",
            Area = 2.5 // >= 0.5 m²
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Fact]
    public void MinSlabArea_ZeroArea_Ignored()
    {
        var rule = new MinSlabAreaRule();
        var element = new IfcElement
        {
            ElementType = "Slab",
            Area = 0 // unknown, rule skips
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }

    [Fact]
    public void MinSlabArea_WallElement_Ignored()
    {
        var rule = new MinSlabAreaRule();
        var element = new IfcElement
        {
            ElementType = "Wall",
            Area = 0.1
        };

        var issues = rule.Validate(element).ToList();

        Assert.Empty(issues);
    }
}