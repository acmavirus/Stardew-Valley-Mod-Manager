using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using StardewModManager.Core.Models;

namespace StardewModManager.App.Views;

public sealed class GameFolderPickerWindow : Window
{
    public GameDetectionResult? SelectedResult { get; private set; }

    public GameFolderPickerWindow(IReadOnlyList<GameDetectionResult> results)
    {
        Title = "Chọn thư mục Stardew Valley";
        Width = 640;
        Height = 380;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = SolidColorBrush.Parse("#4A2812");

        var titleText = new TextBlock
        {
            Text = $"Tìm thấy {results.Count} bản cài đặt Stardew Valley",
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = SolidColorBrush.Parse("#341808"),
            Margin = new Thickness(0, 0, 0, 4)
        };

        var subText = new TextBlock
        {
            Text = "Hãy chọn thư mục game bạn muốn quản lý mod:",
            FontSize = 12.5,
            Foreground = SolidColorBrush.Parse("#603818"),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var listBox = new ListBox
        {
            Height = 200,
            Background = SolidColorBrush.Parse("#FDF1CE"),
            BorderBrush = SolidColorBrush.Parse("#C49354"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(5)
        };

        foreach (var item in results)
        {
            var smapiTag = item.HasSmapi ? "Có SMAPI" : "Chưa thấy SMAPI";
            var modsTag = item.ModsFolderExists ? "Đã có Mods" : "Chưa có Mods";

            var card = new StackPanel { Margin = new Thickness(6, 4) };
            card.Children.Add(new TextBlock
            {
                Text = item.GameFolderPath,
                FontWeight = FontWeight.Bold,
                FontSize = 13,
                Foreground = SolidColorBrush.Parse("#341808"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            card.Children.Add(new TextBlock
            {
                Text = $"Nguồn: {item.Source}  •  {smapiTag}  •  {modsTag}",
                FontSize = 11.5,
                Foreground = SolidColorBrush.Parse("#603818")
            });

            listBox.Items.Add(new ListBoxItem { Tag = item, Content = card });
        }

        if (listBox.Items.Count > 0)
            listBox.SelectedIndex = 0;

        void Confirm()
        {
            if (listBox.SelectedItem is ListBoxItem lbi && lbi.Tag is GameDetectionResult res)
            {
                SelectedResult = res;
                Close();
            }
        }

        listBox.DoubleTapped += (_, _) => Confirm();

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };

        var cancelBtn = new Button { Content = "Hủy", MinWidth = 84 };
        cancelBtn.Classes.Add("stardew");
        cancelBtn.Classes.Add("parchment");
        cancelBtn.Click += (_, _) => Close();

        var okBtn = new Button { Content = "Chọn thư mục này", MinWidth = 144 };
        okBtn.Classes.Add("stardew");
        okBtn.Classes.Add("gold");
        okBtn.Click += (_, _) => Confirm();

        footer.Children.Add(cancelBtn);
        footer.Children.Add(okBtn);

        var mainStack = new DockPanel();
        DockPanel.SetDock(titleText, Dock.Top);
        DockPanel.SetDock(subText, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        mainStack.Children.Add(titleText);
        mainStack.Children.Add(subText);
        mainStack.Children.Add(footer);
        mainStack.Children.Add(listBox);

        var inner = new Border { Child = mainStack };
        inner.Classes.Add("parchment-inner");

        var outer = new Border { Margin = new Thickness(10), Child = inner };
        outer.Classes.Add("parchment-outer");

        Content = outer;
    }
}
