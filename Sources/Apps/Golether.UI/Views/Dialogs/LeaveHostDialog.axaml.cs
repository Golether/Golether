using Avalonia.Controls;
using Avalonia.Interactivity;
using Golether.Client.Enums;
using Golether.Localization;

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
    /// Initializes a new instance of the <see cref="LeaveHostDialog"/> class.
    /// </summary>
    /// <param name="canHandOver">Whether some participant can lead the others; otherwise the hand-over is shown
    /// disabled, with the reason.</param>
    public LeaveHostDialog(bool canHandOver)
        : this()
    {
        HandOverButton.IsEnabled = canHandOver;
        if (!canHandOver)
        {
            ToolTip.SetTip(HandOverHolder, Texts.Get("Main.Leave.NoSuccessor"));
            HandOverButton.IsDefault = false;
        }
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
