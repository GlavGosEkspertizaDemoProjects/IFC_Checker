using IfcChecker.Validation;
using IfcChecker.Models;
using Xunit;

namespace IfcChecker.Tests;

public class ValidationRulesTests
{
    [Fact]
    public void MinRcWallThicknessRule_ThinWall_ReturnsError()
    {
        // Arrange
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Wall_001",
            ElementType = "Wall",
            MaterialName = "Reinforced Concrete",
            Thickness = 100 // мм — меньше минимума 140
        };

        // Act
        var issues = rule.Validate(element).ToList();

        // Assert
        Assert.Single(issues);
        Assert.Equal("Error", issues[0].Severity);
        Assert.Equal(100, issues[0].ActualValue);
        Assert.Equal(140, issues[0].RequiredValue);
    }

    [Fact]
    public void MinRcWallThicknessRule_ThickWall_NoIssues()
    {
        // Arrange
        var rule = new MinRcWallThicknessRule();
        var element = new IfcElement
        {
            Name = "Wall_002",
            ElementType = "Wall",
            MaterialName = "Concrete",
            Thickness = 200 // мм — больше минимума
        };

        // Act
        var issues = rule.Validate(element).ToList();

        // Assert
        Assert.Empty(issues);
    }

    [Fact]
    public void MinBrickWallThicknessRule_ThinBrickWall_ReturnsError()
    {
        // Arrange
        var rule = new MinBrickWallThicknessRule();
        var element = new IfcElement
        {
            Name = "BrickWall_001",
            ElementType = "Wall",
            MaterialName = "Brick Masonry",
            Thickness = 80 // мм — меньше минимума 120
        };

        // Act
        var issues = rule.Validate(element).ToList();

        // Assert
        Assert.Single(issues);
        Assert.Equal("Error", issues[0].Severity);
    }

    [Fact]
    public void MaterialExistenceRule_NoMaterial_ReturnsWarning()
    {
        // Arrange
        var rule = new MaterialExistenceRule();
        var element = new IfcElement
        {
            Name = "Column_001",
            ElementType = "Column",
            MaterialName = null // материал не назначен
        };

        // Act
        var issues = rule.Validate(element).ToList();

        // Assert
        Assert.Single(issues);
        Assert.Equal("Warning", issues[0].Severity);
        Assert.Contains("не имеет назначенного материала", issues[0].Message);
    }

    [Fact]
    public void MinSlabAreaRule_SmallSlab_ReturnsWarning()
    {
        // Arrange
        var rule = new MinSlabAreaRule();
        var element = new IfcElement
        {
            Name = "Slab_001",
            ElementType = "Slab",
            Area = 0.3 // м² — меньше минимума 0.5
        };

        // Act
        var issues = rule.Validate(element).ToList();

        // Assert
        Assert.Single(issues);
        Assert.Equal("Warning", issues[0].Severity);
        Assert.Equal(0.3, issues[0].ActualValue);
        Assert.Equal(0.5, issues[0].RequiredValue);
    }

    [Fact]
    public void MinSlabAreaRule_LargeSlab_NoIssues()
    {
        // Arrange
        var rule = new MinSlabAreaRule();
        var element = new IfcElement
        {
            Name = "Slab_002",
            ElementType = "Slab",
            Area = 2.5 // м² — больше минимума
        };

        // Act
        var issues = rule.Validate(element).ToList();

        // Assert
        Assert.Empty(issues);
    }
}