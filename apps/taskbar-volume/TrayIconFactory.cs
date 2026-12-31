using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TaskbarVolumeControl;

internal static class TrayIconFactory
{
	public static Icon Create(bool lightTaskbar)
	{
		try
		{
			using Stream stream = typeof(TrayIconFactory).Assembly.GetManifestResourceStream("app.ico");
			if (stream != null)
			{
				return new Icon(stream, SystemInformation.SmallIconSize);
			}
		}
		catch
		{
		}
		using Bitmap bitmap = new Bitmap(32, 32);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.Transparent);
			graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			using Font font = Theme.IconFont(26f);
			using SolidBrush brush = new SolidBrush(lightTaskbar ? Color.Black : Color.White);
			using StringFormat format = new StringFormat
			{
				Alignment = StringAlignment.Center,
				LineAlignment = StringAlignment.Center
			};
			graphics.DrawString("\ue995", font, brush, new RectangleF(0f, 0f, 32f, 32f), format);
		}
		nint hicon = bitmap.GetHicon();
		Icon result = (Icon)Icon.FromHandle(hicon).Clone();
		DestroyIcon(hicon);
		return result;
	}

	[DllImport("user32.dll")]
	private static extern bool DestroyIcon(nint h);
}
