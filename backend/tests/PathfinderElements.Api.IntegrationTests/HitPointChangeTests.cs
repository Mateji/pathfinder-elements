using PathfinderElements.Api.Combats;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class HitPointChangeTests
{
    [Theory]
    [InlineData("damage", 2, 1, 4, 1, 2)]
    [InlineData("damage", 7, 1, 4, -2, 0)]
    [InlineData("heal", 3, -3, 5, 0, 5)]
    [InlineData("heal", int.MaxValue, 8, 1, 10, 1)]
    [InlineData("addTemporary", 6, 9, 3, 9, 9)]
    [InlineData("removeTemporary", 6, 9, 3, 9, 0)]
    [InlineData("setCurrent", -4, 9, 3, -4, 3)]
    public void CalculatesAndRecordsBothPools(string operation, int amount, int current, int temporary,
        int expectedCurrent, int expectedTemporary)
    {
        Assert.Equal(new HitPointChange(operation, amount, current, temporary, expectedCurrent, expectedTemporary),
            HitPointChange.Calculate(operation, amount, current, temporary, 10));
    }

    [Theory]
    [InlineData("damage", 1, int.MinValue, 0)]
    [InlineData("addTemporary", 1, 10, int.MaxValue)]
    [InlineData("setCurrent", 11, 10, 0)]
    [InlineData("heal", -1, 10, 0)]
    [InlineData("damage", 0, 10, 0)]
    public void RejectsInvalidAmounts(string operation, int amount, int current, int temporary)
    {
        Assert.Null(HitPointChange.Calculate(operation, amount, current, temporary, 10));
    }
}
