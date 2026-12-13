using System.Windows;
using System.Windows.Controls;

namespace Dayframe;

public partial class QuoteEditorWindow : Window
{
    public string Quote => QuoteBox.Text.Trim();
    public string Attribution => AttributionBox.Text.Trim();

    public QuoteEditorWindow(string quote = "", string attribution = "")
    {
        InitializeComponent();
        StartupRegistration.ApplyDarkTitleBar(this);
        QuoteBox.Text = quote;
        AttributionBox.Text = attribution;
        UpdateCharCount();
        Loaded += (_, _) => QuoteBox.Focus();
    }

    private void QuoteBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateCharCount();

    private void UpdateCharCount()
    {
        if (QuoteCharCount != null)
            QuoteCharCount.Text = $"{QuoteBox.Text.Length} / 320";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Quote))
        {
            QuoteValidation.Text = "Write a quote before saving.";
            QuoteBox.Focus();
            return;
        }
        QuoteValidation.Text = "";
        DialogResult = true;
    }
}
