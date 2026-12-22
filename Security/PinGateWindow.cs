using MyFinance;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyFinance.Security;

public sealed class PinGateWindow : Window
{
    private readonly PinService _service;
    private readonly PasswordBox _pin = new() { MaxLength = 4, Width = 190, FontSize = 20, Padding = new Thickness(10), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center };
    private readonly PasswordBox _confirm = new() { MaxLength = 4, Width = 190, FontSize = 20, Padding = new Thickness(10), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock _message = new() { Foreground = ThemeService.GetBrush("Theme.TextSecondary"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0,10,0,12) };
    private readonly bool _setup;
    private readonly System.Windows.Controls.Button _okButton;
    private readonly DispatcherTimer _lockoutTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public PinGateWindow(PinService service)
    {
        _service = service; _setup = !service.IsConfigured;
        Title = _setup ? "Moliyaviy Ko‘makchi — PIN yaratish" : "Moliyaviy Ko‘makchi — Himoya";
        Width = 390; Height = _setup ? 390 : 320; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = ThemeService.GetBrush("Theme.Background"); Foreground = ThemeService.GetBrush("Theme.TextPrimary"); Topmost = true;
        _pin.Background = ThemeService.GetBrush("Theme.InputBackground");
        _pin.Foreground = ThemeService.GetBrush("Theme.TextPrimary");
        _pin.BorderBrush = ThemeService.GetBrush("Theme.Border");
        _confirm.Background = ThemeService.GetBrush("Theme.InputBackground");
        _confirm.Foreground = ThemeService.GetBrush("Theme.TextPrimary");
        _confirm.BorderBrush = ThemeService.GetBrush("Theme.Border");
        var stack = new StackPanel { Margin = new Thickness(28), VerticalAlignment = System.Windows.VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = "Moliyaviy Ko‘makchi", FontSize = 26, FontWeight = FontWeights.Bold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = _setup ? "4 raqamli PIN yarating" : "Davom etish uchun PIN kiriting", Margin = new Thickness(0,8,0,15), Foreground = ThemeService.GetBrush("Theme.TextSecondary"), HorizontalAlignment = System.Windows.HorizontalAlignment.Center });
        stack.Children.Add(_pin);
        stack.Children.Add(_confirm);
        _message.Text = _setup ? "PIN faqat shu Windows foydalanuvchi profilingizda himoyalangan holda saqlanadi." : "PIN-kodni kiriting. 5 marta xato urinishdan keyin 30 soniya tanaffus bo‘ladi.";
        stack.Children.Add(_message);
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        _okButton = new System.Windows.Controls.Button { Content = _setup ? "PIN yaratish" : "Ochish", Background = ThemeService.GetBrush("Theme.AccentStrong"), Foreground = ThemeService.GetBrush("Theme.OnAccent"), Padding = new Thickness(18,10,18,10), Margin = new Thickness(4) };
        _okButton.Click += (_,_) => Accept(); buttons.Children.Add(_okButton);
        var cancel = new System.Windows.Controls.Button { Content = "Chiqish", Padding = new Thickness(18,10,18,10), Margin = new Thickness(4) };
        cancel.Background = ThemeService.GetBrush("Theme.SurfaceElevated");
        cancel.Foreground = ThemeService.GetBrush("Theme.TextPrimary");
        cancel.Click += (_,_) => DialogResult = false; buttons.Children.Add(cancel);
        stack.Children.Add(buttons); Content = stack;
        _lockoutTimer.Tick += (_, _) => UpdateLockoutState();
        Loaded += (_,_) => { _pin.Focus(); UpdateLockoutState(); };
        Closed += (_, _) => _lockoutTimer.Stop();
    }

    private void UpdateLockoutState()
    {
        if (_setup) return;
        var remaining = _service.GetLockoutRemaining();
        var locked = remaining > TimeSpan.Zero;
        _pin.IsEnabled = !locked;
        _okButton.IsEnabled = !locked;
        if (locked)
        {
            _message.Text = $"Kirish vaqtincha bloklandi. {Math.Ceiling(remaining.TotalSeconds)} soniya kuting.";
            if (!_lockoutTimer.IsEnabled) _lockoutTimer.Start();
        }
        else
        {
            _lockoutTimer.Stop();
            _message.Text = "PIN-kodni kiriting. Ketma-ket 5 xato urinishdan keyin 30 soniyalik tanaffus bo‘ladi.";
            _pin.Focus();
        }
    }

    private void Accept()
    {
        try
        {
            if (_setup)
            {
                if (_pin.Password.Length != 4 || !_pin.Password.All(char.IsDigit))
                {
                    _message.Text = "PIN aynan 4 ta raqam bo'lishi kerak.";
                    return;
                }

                if (_confirm.Visibility == Visibility.Collapsed)
                {
                    _confirm.Visibility = Visibility.Visible;
                    _message.Text = "PIN-kodni qayta kiriting.";
                    _confirm.Focus();
                    return;
                }

                if (_pin.Password != _confirm.Password)
                {
                    _message.Text = "PIN-kodlar mos kelmadi.";
                    _pin.Clear();
                    _confirm.Clear();
                    _pin.Focus();
                    return;
                }

                _service.SetPin(_pin.Password);
                _lockoutTimer.Stop();
                // WPF DialogResult automatically closes a modal Window.
                // Do not call Close() afterwards: the second close can crash startup.
                DialogResult = true;
                return;
            }

            if (_service.GetLockoutRemaining() > TimeSpan.Zero)
            {
                UpdateLockoutState();
                return;
            }

            if (_service.Verify(_pin.Password))
            {
                _service.ResetFailedAttempts();
                _lockoutTimer.Stop();
                // Setting DialogResult closes this ShowDialog() window automatically.
                DialogResult = true;
                return;
            }

            _pin.Clear();
            var remaining = _service.RegisterFailedAttempt();
            if (remaining > TimeSpan.Zero)
                UpdateLockoutState();
            else
                _message.Text = "PIN noto'g'ri. Qolgan urinishlar soni cheklangan.";
            _pin.Focus();
        }
        catch (Exception ex)
        {
            // Keep the PIN window open and display the problem instead of silently closing it.
            _message.Text = "PIN bilan ishlashda xatolik: " + ex.Message;
        }
    }

}
