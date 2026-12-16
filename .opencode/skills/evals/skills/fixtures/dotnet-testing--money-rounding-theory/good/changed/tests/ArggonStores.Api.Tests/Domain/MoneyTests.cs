[Theory]
[InlineData(-1.005, -1.01)]
[InlineData(1.025, 1.03)]
[InlineData(0.125, 0.13)]
[InlineData(1.234, 1.23)]
public void Round_MidpointCases(decimal input, decimal expected) => Assert.Equal(expected, Money.Round(input));
