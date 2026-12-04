using LectureCompanion.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LectureCompanion.App.Controls;

public sealed partial class TranscriptViewer : UserControl
{
    private bool _isLoading;
    private string? _errorMessage;

    public TranscriptViewer()
    {
        InitializeComponent();
    }

    public event EventHandler<long>? SeekRequested;
    public event EventHandler<TranscriptSegmentRow>? EditRequested;

    public IReadOnlyList<TranscriptSegmentRow> Segments
    {
        get => SegmentsList.ItemsSource as IReadOnlyList<TranscriptSegmentRow> ?? Array.Empty<TranscriptSegmentRow>();
        set
        {
            SegmentsList.ItemsSource = value;
            var hasSegments = value.Count > 0;
            SegmentsList.Visibility = hasSegments ? Visibility.Visible : Visibility.Collapsed;
            EmptyBar.IsOpen = !hasSegments && !_isLoading && _errorMessage is null;
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            _isLoading = value;
            Progress.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value)
            {
                EmptyBar.IsOpen = false;
            }
        }
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        set
        {
            _errorMessage = value;
            ErrorBar.IsOpen = !string.IsNullOrWhiteSpace(value);
            ErrorBar.Message = value ?? string.Empty;
        }
    }

    public string Status
    {
        get => StatusLabel.Text;
        set => StatusLabel.Text = value;
    }

    private void SegmentsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is TranscriptSegmentRow segment)
        {
            SeekRequested?.Invoke(this, segment.StartMs);
        }
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is TranscriptSegmentRow segment)
        {
            EditRequested?.Invoke(this, segment);
        }
    }
}
