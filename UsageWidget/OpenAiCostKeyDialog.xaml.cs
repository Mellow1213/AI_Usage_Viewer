using System.Windows;

namespace UsageWidget;

public partial class OpenAiCostKeyDialog : Window
{
    internal OpenAiCostKeyDialog(bool hasSavedKey)
    {
        InitializeComponent();
        RemoveKey.Visibility = hasSavedKey ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => AdminKey.Focus();
    }

    internal string? Key { get; private set; }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var key = AdminKey.Password.Trim();
        if (key.Length == 0 || key.Any(character => character < '!' || character > '~'))
        {
            Feedback.Text = "공백 없이 조직 Admin API 키를 입력해주세요.";
            Feedback.Visibility = Visibility.Visible;
            return;
        }
        Key = key;
        AdminKey.Clear();
        DialogResult = true;
    }

    private void RemoveClick(object sender, RoutedEventArgs e)
    {
        AdminKey.Clear();
        DialogResult = true;
    }
}
