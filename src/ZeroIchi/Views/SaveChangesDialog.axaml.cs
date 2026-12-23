using Avalonia.Controls;
using Avalonia.Input;
using System;
using System.Globalization;
using System.Threading.Tasks;
using ZeroIchi.Localization;
using ZeroIchi.Services;

namespace ZeroIchi.Views;

public sealed partial class SaveChangesDialog : Window
{
    private SaveChangesResult Result { get; set; } = SaveChangesResult.Cancel;

    public SaveChangesDialog() : this(OperatingSystem.IsMacOS(), OperatingSystem.IsLinux())
    {
    }

    internal SaveChangesDialog(bool isMacOS, bool isLinux)
    {
        InitializeComponent();

        SaveButton.Click += (_, _) => { Result = SaveChangesResult.Save; Close(); };
        DiscardButton.Click += (_, _) => { Result = SaveChangesResult.Discard; Close(); };
        CancelButton.Click += (_, _) => Close();
        DialogAppearance.Attach(this, isMacOS, isLinux);

        if (isMacOS || isLinux)
            UseSaveLastButtonOrder();
    }

    private void UseSaveLastButtonOrder()
    {
        ButtonGrid.ColumnDefinitions = ColumnDefinitions.Parse("Auto,*,Auto,8,Auto");
        Grid.SetColumn(DiscardButton, 0);
        Grid.SetColumn(CancelButton, 2);
        Grid.SetColumn(SaveButton, 4);
        foreach (var button in new[] { DiscardButton, CancelButton, SaveButton })
            button.MinWidth = 80;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.S:
                Result = SaveChangesResult.Save;
                Close();
                e.Handled = true;
                break;
            case Key.N:
                Result = SaveChangesResult.Discard;
                Close();
                e.Handled = true;
                break;
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    public static async Task<SaveChangesResult> ShowAsync(Window owner, string fileName, Action<bool>? setOverlay = null)
    {
        var dialog = new SaveChangesDialog();
        dialog.MessageText.Text = string.Format(CultureInfo.CurrentCulture, Strings.SaveChangesMessage, fileName);
        setOverlay?.Invoke(true);

        try
        {
            await dialog.ShowDialog(owner);
            return dialog.Result;
        }
        finally
        {
            setOverlay?.Invoke(false);
        }
    }
}
