using System.Windows.Controls;
using System.Windows.Input;

namespace PrismPlaytimeCalibrator.App.Themes;

/// <summary>
/// Pure UI helper commands used inside control templates (e.g., Search field Clear button).
/// </summary>
public static class UiCommands
{
    public static ICommand ClearTextBoxCommand { get; } = new ClearTextBoxAction();

    private sealed class ClearTextBoxAction : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => parameter is TextBox;

        public void Execute(object? parameter)
        {
            if (parameter is TextBox textBox)
            {
                textBox.Clear();
                textBox.Focus();
            }
        }
    }
}
