using Calculator.Core.Layout;
using Xunit;

namespace Calculator.Tests;

/// <summary>How the page divides a low window between the display and the keypad.</summary>
public class KeypadSizingTests
{
    private const double Keys = 406, Spacing = 77;   // what MainPage.xaml adds up to

    [Fact]
    public void ATallWindowLeavesTheKeysAlone()
    {
        var (scale, height) = KeypadSizing.Fit(750, Keys, Spacing);
        Assert.Equal(1, scale);
        Assert.Equal(Keys + Spacing, height);
    }

    [Theory]
    [InlineData(612)]   // 653 dp usable: an unfolded phone in landscape
    [InlineData(580)]   // 621 dp usable: a 360×780 phone with a large display size
    [InlineData(527)]   // 568 dp usable: a 360×640 phone with three navigation buttons
    public void ALowWindowShrinksTheKeysAndKeepsTheDisplay(double available)
    {
        var (scale, height) = KeypadSizing.Fit(available, Keys, Spacing);
        Assert.InRange(scale, KeypadSizing.SmallestScale, 1);
        Assert.Equal(Spacing + scale * Keys, height, 9);                              // nothing has to scroll
        Assert.True(available - height >= KeypadSizing.ComfortableDisplay - 1e-9);    // it used to be 0 to 44
    }

    [Theory]
    [InlineData(400)]
    [InlineData(300)]
    [InlineData(150)]
    public void InSplitScreenTheKeypadScrollsBeforeTheDisplayDisappears(double available)
    {
        var (scale, height) = KeypadSizing.Fit(available, Keys, Spacing);
        Assert.Equal(KeypadSizing.SmallestScale, scale);
        Assert.True(height < Spacing + scale * Keys);
        Assert.Equal(KeypadSizing.SmallestDisplay, available - height, 9);
    }

    [Fact]
    public void NoWindowIsTooLow()
    {
        Assert.Equal(0, KeypadSizing.Fit(20, Keys, Spacing).KeypadHeight);
        Assert.Equal(0, KeypadSizing.ResultHeight(0));
        Assert.Equal(88, KeypadSizing.ResultHeight(200));
        Assert.InRange(KeypadSizing.ResultHeight(111), 50, 70);
    }
}
