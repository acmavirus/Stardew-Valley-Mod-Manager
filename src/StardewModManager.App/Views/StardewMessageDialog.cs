using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace StardewModManager.App.Views;

public sealed class StardewMessageDialog : Window
{
    private bool _confirmed;

    private StardewMessageDialog(string title, string message, bool isConfirm, string primaryText, string? secondaryText)
    {
        Title = title;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        MinHeight = 190;
        MaxHeight = 520;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = SolidColorBrush.Parse("#4A2812");

        var titleText = new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = SolidColorBrush.Parse("#341808"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };

        var bodyText = new TextBlock
        {
            Text = message,
            FontSize = 13.5,
            Foreground = SolidColorBrush.Parse("#603818"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20
        };

        var scroll = new ScrollViewer
        {
            MaxHeight = 320,
            Content = bodyText,
            Margin = new Thickness(0, 0, 0, 16)
        };

        var buttonsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };

        if (isConfirm && !string.IsNullOrWhiteSpace(secondaryText))
        {
            var cancelBtn = new Button
            {
                Content = secondaryText,
                MinWidth = 90
            };
            cancelBtn.Classes.Add("stardew");
            cancelBtn.Classes.Add("parchment");
            cancelBtn.Click += (_, _) =>
            {
                _confirmed = false;
                Close();
            };
            buttonsPanel.Children.Add(cancelBtn);
        }

        var okBtn = new Button
        {
            Content = primaryText,
            MinWidth = 96
        };
        okBtn.Classes.Add("stardew");
        okBtn.Classes.Add("gold");
        okBtn.Click += (_, _) =>
        {
            _confirmed = true;
            Close();
        };
        buttonsPanel.Children.Add(okBtn);

        var stack = new StackPanel();
        stack.Children.Add(titleText);
        stack.Children.Add(scroll);
        stack.Children.Add(buttonsPanel);

        var inner = new Border { Child = stack };
        inner.Classes.Add("parchment-inner");

        var outer = new Border
        {
            Margin = new Thickness(10),
            Child = inner
        };
        outer.Classes.Add("parchment-outer");

        Content = outer;
    }

    public static async Task ShowInfoAsync(Window owner, string title, string message)
    {
        var dlg = new StardewMessageDialog(title, message, isConfirm: false, primaryText: "Đóng", secondaryText: null);
        await dlg.ShowDialog(owner);
    }

    public static async Task<bool> ShowConfirmAsync(
        Window owner,
        string title,
        string message,
        string yesText = "Đồng ý",
        string noText = "Hủy")
    {
        var dlg = new StardewMessageDialog(title, message, isConfirm: true, primaryText: yesText, secondaryText: noText);
        await dlg.ShowDialog(owner);
        return dlg._confirmed;
    }
}
