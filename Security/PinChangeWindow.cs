using MyFinance;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyFinance.Security;

public sealed class PinChangeWindow : Window
{
    private readonly PinService _service;
    private readonly PasswordBox _oldPin = new() { MaxLength = 4, Padding = new Thickness(9), FontSize = 18, Width = 180 };
    private readonly PasswordBox _newPin = new() { MaxLength = 4, Padding = new Thickness(9), FontSize = 18, Width = 180 };
    private readonly PasswordBox _confirmPin = new() { MaxLength = 4, Padding = new Thickness(9), FontSize = 18, Width = 180 };
    private readonly TextBlock _status = new() { Foreground = ThemeService.GetBrush("Theme.Danger"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };

    public PinChangeWindow(PinService service)
    {
        _service = service;
        Title = "Moliyaviy Ko‘makchi — PIN-kodni o'zgartirish";
        Width = 370; Height = 420; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ThemeService.GetBrush("Theme.Background"); Foreground = ThemeService.GetBrush("Theme.TextPrimary");
        foreach (var box in new[] { _oldPin, _newPin, _confirmPin })
        {
            box.Background = ThemeService.GetBrush("Theme.InputBackground");
            box.Foreground = ThemeService.GetBrush("Theme.TextPrimary");
            box.BorderBrush = ThemeService.GetBrush("Theme.Border");
        }
        var stack = new StackPanel { Margin = new Thickness(25), VerticalAlignment = System.Windows.VerticalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = "PIN-kodni o'zgartirish", FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0,0,0,15) });
        AddField(stack, "AMALDAGI PIN", _oldPin);
        AddField(stack, "YANGI 4 RAQAMLI PIN", _newPin);
        AddField(stack, "YANGI PINNI TASDIQLANG", _confirmPin);
        stack.Children.Add(_status);
        var save = new System.Windows.Controls.Button { Content = "Saqlash", Background = ThemeService.GetBrush("Theme.AccentStrong"), Foreground = ThemeService.GetBrush("Theme.OnAccent"), Padding = new Thickness(16,10,16,10), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        save.Click += (_,_) => Save(); stack.Children.Add(save);
        Content = stack;
    }

    private static void AddField(System.Windows.Controls.Panel parent, string label, PasswordBox box)
    {
        parent.Children.Add(new TextBlock { Text = label, FontSize = 9, Foreground = ThemeService.GetBrush("Theme.TextSecondary"), Margin = new Thickness(0,8,0,5), FontWeight = FontWeights.Bold });
        parent.Children.Add(box);
    }

    private void Save()
    {
        if (!_service.Verify(_oldPin.Password)) { _status.Text = "Amaldagi PIN noto'g'ri."; _oldPin.Clear(); return; }
        if (_newPin.Password.Length != 4 || !_newPin.Password.All(char.IsDigit)) { _status.Text = "Yangi PIN aynan 4 ta raqam bo'lishi kerak."; return; }
        if (_newPin.Password != _confirmPin.Password) { _status.Text = "Yangi PIN-kodlar mos kelmadi."; _newPin.Clear(); _confirmPin.Clear(); return; }
        _service.SetPin(_newPin.Password);
        DialogResult = true;
        Close();
    }
}
