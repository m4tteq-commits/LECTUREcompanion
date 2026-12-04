using LectureCompanion.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class CoursesPage : Page
{
    private readonly CoursesViewModel _viewModel;

    public CoursesPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<CoursesViewModel>();
        DataContext = _viewModel;
    }

    private CoursesViewModel ViewModel => (CoursesViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }

    public void BeginNewCourse() => ViewModel.NewCourse();

    private void NewCourse_Click(object sender, RoutedEventArgs e) => ViewModel.NewCourse();

    private async void SaveCourse_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SaveCourseAsync();

    private async void DeleteCourse_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedCourse is not { } course)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi materia?",
            $"„{course.Title}” va fi ștearsă logic. Lecțiile rămân în bibliotecă fără materie.",
            "Șterge");
        if (confirmed)
        {
            await ViewModel.DeleteCourseAsync();
        }
    }

    private async void ArchiveCourse_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedCourse is not { } course)
        {
            return;
        }

        await ViewModel.SetArchivedAsync(!course.Archived);
    }

    private async void IncludeArchived_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle)
        {
            ViewModel.IncludeArchived = toggle.IsOn;
            await ViewModel.LoadAsync();
        }
    }

    private void NewSemester_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.NewSemester();
        SemesterPeriodToggle.IsChecked = false;
    }

    private async void SaveSemester_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SaveSemesterAsync();

    private void SemesterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not CoursesViewModel vm)
        {
            return;
        }

        var semester = vm.SelectedSemester;
        SemesterPeriodToggle.IsChecked =
            semester is not null && (semester.StartsOn is not null || semester.EndsOn is not null);
    }

    private void SemesterPeriod_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CoursesViewModel vm)
        {
            return;
        }

        var enabled = SemesterPeriodToggle.IsChecked == true;
        SemesterPeriodPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (enabled)
        {
            var fallback = DateTimeOffset.Now;
            vm.SemesterStart ??= vm.SemesterEnd ?? fallback;
            vm.SemesterEnd ??= vm.SemesterStart;
        }
        else
        {
            vm.SemesterStart = null;
            vm.SemesterEnd = null;
        }
    }

    private async void DeleteSemester_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedSemester is not { } semester)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi semestrul?",
            $"„{semester.Name}” va fi șters din organizarea locală. Materiile rămân.",
            "Șterge");
        if (confirmed)
        {
            await ViewModel.DeleteSemesterAsync();
        }
    }
}
