using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using LibationFileManager;
using LibationUiBase;
using LibationUiBase.Forms;
using System.Threading.Tasks;

namespace LibationAvalonia.Dialogs;

public partial class RemoveToTrashDialog : DialogWindow
{
	public bool ShowEveryTime { get; private set; } = true;

	public RemoveToTrashDialog()
	{
		InitializeComponent();
		ControlToFocusOnShow = okButton;
	}

	public RemoveToTrashDialog(string title, string message, string checkboxText, bool initialChecked) : this()
	{
		Title = title;
		messageTextBlock.Text = message;
		showEveryTimeCheckBox.Content = checkboxText;
		showEveryTimeCheckBox.IsChecked = initialChecked;
	}

	private void OkButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
		=> SaveAndClose();

	protected override void SaveAndClose()
	{
		ShowEveryTime = showEveryTimeCheckBox.IsChecked == true;
		Close(DialogResult.OK);
	}

	public static Task<bool> ShowAsync(Window? owner, string title, string message, string checkboxText, bool initialChecked)
		=> Dispatcher.UIThread.InvokeAsync(async () =>
		{
			owner = owner?.IsLoaded is true ? owner : null;
			var dialog = new RemoveToTrashDialog(title, message, checkboxText, initialChecked);
			await displayDialogAsync(dialog, owner);
			return dialog.ShowEveryTime;
		});

	public static Task<bool> ShowIfNeededAsync(Window? owner, int removedCount)
		=> RemoveToTrashNoticeUi.ShowIfNeededAsync(removedCount, Configuration.Instance,
			(title, message, checkboxText, initialChecked) => ShowAsync(owner, title, message, checkboxText, initialChecked));

	private static async Task displayDialogAsync(RemoveToTrashDialog dialog, Window? owner)
	{
		if (owner is null)
		{
			if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
			{
				if (desktop.MainWindow?.IsLoaded is true)
					await dialog.ShowDialog(desktop.MainWindow);
				else
				{
					var tcs = new TaskCompletionSource();
					desktop.MainWindow = dialog;
					dialog.Closed += (_, _) => tcs.SetResult();
					dialog.Show();
					await tcs.Task;
				}
			}
			else
			{
				var window = new Window
				{
					IsVisible = false,
					Height = 1,
					Width = 1,
					WindowDecorations = WindowDecorations.None,
					ShowInTaskbar = false
				};

				window.Show();
				await dialog.ShowDialog(window);
				window.Close();
			}
		}
		else
		{
			await dialog.ShowDialog(owner);
		}
	}
}