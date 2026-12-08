using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Diag.App.Resources;
using Diag.App.Shell;

namespace Diag.App.Tests.Shell;

public class ConfirmDialogTests
{
    private static Button ButtonWith(ConfirmDialog dialog, string key) =>
        dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == Text.Get(key));

    private static async Task<bool?> AnswerAsync(string buttonKey)
    {
        var owner = new Window();
        owner.Show();
        var dialog = new ConfirmDialog { Message = "Stop anyway?" };
        var answer = dialog.ShowDialog<bool?>(owner);

        ButtonWith(dialog, buttonKey).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return await answer;
    }

    [AvaloniaFact]
    public async Task Yes_ClosesWithTrue() => Assert.True(await AnswerAsync("Close.Yes"));

    [AvaloniaFact]
    public async Task No_ClosesWithFalse() => Assert.False(await AnswerAsync("Close.No"));

    [AvaloniaFact]
    public void ShowsTheMessage()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new ConfirmDialog { Message = "A clear is in progress." };
        _ = dialog.ShowDialog<bool?>(owner);

        var texts = dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

        Assert.Contains("A clear is in progress.", texts);
        dialog.Close(false);
    }

    [AvaloniaFact]
    public async Task ClosingTheWindowItself_CountsAsNo()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new ConfirmDialog { Message = "Stop anyway?" };
        var answer = dialog.ShowDialog<bool?>(owner);

        dialog.Close();

        Assert.NotEqual(true, await answer); // null (no answer) is "no": WindowDialogService only treats true as yes
    }

    [AvaloniaFact]
    public void Buttons_UseKitClassesAndTheSameHeight()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new ConfirmDialog { Message = "Stop anyway?" };
        _ = dialog.ShowDialog<bool?>(owner);
        dialog.UpdateLayout();

        var yes = ButtonWith(dialog, "Close.Yes");
        var no = ButtonWith(dialog, "Close.No");

        Assert.Contains("primary", yes.Classes);
        Assert.Contains("secondary", no.Classes);
        Assert.Equal(44, yes.Bounds.Height);
        Assert.Equal(44, no.Bounds.Height);
        dialog.Close(false);
    }
}
