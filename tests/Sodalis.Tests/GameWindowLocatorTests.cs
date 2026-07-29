using Sodalis.Capture;
using Sodalis.Configuration;

namespace Sodalis.Tests;

public sealed class GameWindowLocatorTests
{
    private static readonly AppSettings Settings = new()
    {
        GameProcessNames = ["OuterWilds"],
        GameWindowTitleContains = "Outer Wilds",
    };

    [Fact]
    public void BrowserTitleCannotOutrankConfiguredGameProcess()
    {
        var browser = new GameWindow(
            1,
            10,
            "brave",
            "Outer Wilds full playthrough with a very long browser title",
            false,
            true);
        var game = new GameWindow(
            2,
            20,
            "OuterWilds",
            "Outer Wilds",
            false,
            true);

        var selected = GameWindowLocator.SelectBestCandidate(
            [browser, game],
            Settings);

        Assert.Equal(game, selected);
    }

    [Fact]
    public void TitleOnlyMatchIsRejectedWhenGameProcessIsAbsent()
    {
        var browser = new GameWindow(
            1,
            10,
            "brave",
            "Outer Wilds video - Brave",
            false,
            true);

        var selected = GameWindowLocator.SelectBestCandidate(
            [browser],
            Settings);

        Assert.Null(selected);
    }

    [Fact]
    public void VisibleGameWindowWinsAmongConfiguredProcessWindows()
    {
        var minimized = new GameWindow(
            1,
            20,
            "OuterWilds",
            "Outer Wilds",
            true,
            true);
        var visible = new GameWindow(
            2,
            20,
            "OuterWilds",
            "",
            false,
            true);

        var selected = GameWindowLocator.SelectBestCandidate(
            [minimized, visible],
            Settings);

        Assert.Equal(visible, selected);
    }
}
