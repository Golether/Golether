using Avalonia.Controls;
using Avalonia.Interactivity;
using Golether.Client.Enums;

namespace Golether.UI.Views.Dialogs;

/// <summary>
/// Asks the host that leaves a session others are in whether to hand the session over, end it for everybody or stay.
/// </summary>
public sealed partial class LeaveHostDialog : Window
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LeaveHostDialog"/> class.
    /// </summary>
    public LeaveHostDialog()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Hands the session over.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private void OnHandOver(object? sender, RoutedEventArgs e) => Close(LeaveChoice.HandOver);

    /// <summary>
    /// Ends the session for everybody.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private void OnEnd(object? sender, RoutedEventArgs e) => Close(LeaveChoice.EndForAll);

    /// <summary>
    /// Keeps the session.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(LeaveChoice.Stay);
}
