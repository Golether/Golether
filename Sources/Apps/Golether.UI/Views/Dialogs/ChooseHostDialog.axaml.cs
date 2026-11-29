using Avalonia.Controls;
using Avalonia.Interactivity;
using Golether.Client.ViewModels;

namespace Golether.UI.Views.Dialogs;

/// <summary>
/// Lets the host that leaves choose the participant who becomes the host.
/// </summary>
public sealed partial class ChooseHostDialog : Window
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChooseHostDialog"/> class.
    /// </summary>
    public ChooseHostDialog()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ChooseHostDialog"/> class.
    /// </summary>
    /// <param name="viewModel">The choice.</param>
    public ChooseHostDialog(ChooseHostViewModel viewModel)
        : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    /// <summary>
    /// Takes the participant picked.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private void OnChoose(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ChooseHostViewModel { CanChoose: true })
        {
            Close(true);
        }
    }

    /// <summary>
    /// Keeps the session in the hands of the host.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
