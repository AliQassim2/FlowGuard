using System.Windows;
using System.Windows.Media;
using FlowGuard.UI.Services;
using Wpf.Ui.Controls;

namespace FlowGuard.UI;

/// <summary>Write a problem or suggestion and send it to the developer from inside the app.</summary>
public partial class FeedbackWindow : FluentWindow
{
    private CancellationTokenSource? _sending;

    public FeedbackWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => MessageText.Focus();
        Closed += (_, _) => _sending?.Cancel();
    }

    private void OnTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        => SendButton.IsEnabled = _sending is null && MessageText.Text.Trim().Length >= 3;

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        string email = EmailBox.Text.Trim();
        if (email.Length > 0 && !(email.Contains('@') && email.Contains('.')))
        {
            ShowStatus("That email doesn't look right. Fix it or leave it empty.", error: true);
            return;
        }

        _sending = new CancellationTokenSource();
        SendButton.IsEnabled = false;
        SendButton.Content = "Sending…";
        ShowStatus("", error: false);
        string kind = IdeaOption.IsChecked == true ? "Suggestion" : "Problem";
        string? error = await FeedbackSender.SendAsync(kind, MessageText.Text, email, IncludeLogBox.IsChecked == true, _sending.Token);
        _sending = null;
        if (!IsLoaded)
            return;

        if (error is null)
        {
            ShowStatus("Sent. Thank you!" + (email.Length > 0 ? " I'll reply to your email." : ""), error: false);
            SendButton.Content = "Sent";
            CancelButton.Content = "Close";
            MessageText.IsReadOnly = true;
            await Task.Delay(2500);
            if (IsLoaded)
                Close();
        }
        else
        {
            ShowStatus($"{error} You can also email {FeedbackSender.SupportEmail}.", error: true);
            SendButton.Content = "Send";
            SendButton.IsEnabled = true;
        }
    }

    private void ShowStatus(string text, bool error)
    {
        StatusText.Text = text;
        StatusText.Foreground = error ? new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0xA4)) : new SolidColorBrush(Color.FromRgb(0x6C, 0xCB, 0x5F));
    }
}
