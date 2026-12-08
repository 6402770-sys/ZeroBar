using ZeroBar.Core.Layout;

namespace ZeroBar.Core.Tests;

public sealed class WidgetCatalogPanelTests
{
    [Theory]
    [InlineData(WidgetTypes.Clock, true)]
    [InlineData(WidgetTypes.Tray, true)]
    [InlineData(WidgetTypes.Tasks, true)]
    [InlineData(WidgetTypes.Volume, true)]
    [InlineData(WidgetTypes.Start, false)]
    [InlineData(WidgetTypes.Spacer, false)]
    [InlineData(WidgetTypes.Group, false)]
    [InlineData("nope", false)]
    public void HasPanel_marks_the_widgets_that_open_a_panel(string type, bool expected) =>
        Assert.Equal(expected, WidgetCatalog.HasPanel(type));
}
