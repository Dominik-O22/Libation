using LibationFileManager;
using LibationUiBase;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LibationWinForms.Dialogs;

/// <summary>
/// Notice shown after books are removed from the library, telling the user they were
/// moved to the Trash Bin and how to restore them (issue #1070).
/// </summary>
public class RemoveToTrashDialog : Form
{
	private readonly CheckBox showEveryTimeCb;
	public bool ShowEveryTime { get; private set; } = true;

	private RemoveToTrashDialog(string title, string message, string checkboxText, bool initialChecked)
	{
		this.SetLibationIcon();
		Text = title;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		MaximizeBox = false;
		ShowInTaskbar = false;
		AutoScaleDimensions = new SizeF(96F, 96F);
		AutoScaleMode = AutoScaleMode.Dpi;
		BackColor = SystemColors.Window;
		KeyPreview = true;

		var iconBox = new PictureBox
		{
			Image = SystemIcons.Information.ToBitmap(),
			SizeMode = PictureBoxSizeMode.StretchImage,
			Size = new Size(32, 32)
		};
		var messageLbl = new Label
		{
			AutoSize = false,
			Text = message,
			UseMnemonic = false
		};
		showEveryTimeCb = new CheckBox
		{
			AutoSize = true,
			Text = checkboxText,
			Checked = initialChecked
		};
		var okBtn = new Button
		{
			Text = "OK",
			DialogResult = DialogResult.OK,
			Size = new Size(80, 28)
		};

		const int margin = 16;
		const int textLeft = margin + 32 + 12;
		const int textWidth = 420;
		const int gap = 12;

		int textHeight = TextRenderer.MeasureText(message, Font, new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak).Height + 4;
		iconBox.Location = new Point(margin, margin);
		messageLbl.Bounds = new Rectangle(textLeft, margin, textWidth, textHeight);
		showEveryTimeCb.Location = new Point(textLeft, messageLbl.Bottom + gap);
		int buttonTop = showEveryTimeCb.Bottom + gap;
		ClientSize = new Size(textLeft + textWidth + margin, buttonTop + okBtn.Height + margin);
		okBtn.Location = new Point(ClientSize.Width - margin - okBtn.Width, buttonTop);

		Controls.AddRange([iconBox, messageLbl, showEveryTimeCb, okBtn]);
		AcceptButton = okBtn;

		KeyDown += (_, e) =>
		{
			if (e.KeyCode == Keys.Escape)
			{
				DialogResult = DialogResult.Cancel;
				Close();
			}
		};

		FormClosed += (_, _) =>
		{
			// Closing with Esc or the X keeps the previous setting; only OK saves the checkbox state.
			if (DialogResult == DialogResult.OK)
				ShowEveryTime = showEveryTimeCb.Checked;
		};
	}

	public static bool ShowDialog(IWin32Window? owner, string title, string message, string checkboxText, bool initialChecked)
	{
		using var dialog = new RemoveToTrashDialog(title, message, checkboxText, initialChecked);
		dialog.ShowDialog(owner);
		return dialog.ShowEveryTime;
	}

	public static Task<bool> ShowIfNeededAsync(IWin32Window? owner, int removedCount)
		=> RemoveToTrashNoticeUi.ShowIfNeededAsync(removedCount, Configuration.Instance,
			(title, message, checkboxText, initialChecked) =>
				Task.FromResult(ShowDialog(owner, title, message, checkboxText, initialChecked)));
}