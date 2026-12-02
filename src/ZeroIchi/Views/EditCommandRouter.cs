using Avalonia.Controls;
using System;
using System.Windows.Input;

namespace ZeroIchi.Views;

internal sealed class EditCommandRouter(
    Func<ICommand?> documentCommand,
    Func<bool>? documentEnabled,
    Action<TextBox>? textBoxAction,
    Func<object?> getFocusedElement) : ICommand
{
    private EventHandler? _canExecuteChanged;
    private ICommand? _observedCommand;

    public event EventHandler? CanExecuteChanged
    {
        add
        {
            _canExecuteChanged += value;
            ObserveDocumentCommand();
        }
        remove => _canExecuteChanged -= value;
    }

    public ICommand? DocumentCommand => documentCommand();

    public bool CanExecute(object? parameter) =>
        (textBoxAction is not null && getFocusedElement() is TextBox)
        || (documentCommand()?.CanExecute(parameter) == true && (documentEnabled?.Invoke() ?? true));

    public void Execute(object? parameter)
    {
        if (textBoxAction is not null && getFocusedElement() is TextBox textBox)
            textBoxAction(textBox);
        else
            documentCommand()?.Execute(parameter);
    }

    public void NotifyStateChanged()
    {
        ObserveDocumentCommand();
        _canExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ObserveDocumentCommand()
    {
        var command = documentCommand();
        if (ReferenceEquals(command, _observedCommand)) return;

        _observedCommand?.CanExecuteChanged -= OnDocumentCanExecuteChanged;
        _observedCommand = command;
        _observedCommand?.CanExecuteChanged += OnDocumentCanExecuteChanged;
    }

    private void OnDocumentCanExecuteChanged(object? sender, EventArgs e) =>
        _canExecuteChanged?.Invoke(this, EventArgs.Empty);
}
