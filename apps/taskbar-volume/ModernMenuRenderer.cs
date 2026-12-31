using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TaskbarVolumeControl;

internal class ModernMenuRenderer : ToolStripProfessionalRenderer
{
	private class Colors : ProfessionalColorTable
	{
		private readonly Color _bg;

		public override Color ToolStripDropDownBackground => _bg;

		public override Color ImageMarginGradientBegin => _bg;

		public override Color ImageMarginGradientMiddle => _bg;

		public override Color ImageMarginGradientEnd => _bg;

		public override Color MenuBorder => _bg;

		public override Color MenuItemBorder => Color.Transparent;

		public Colors(bool light)
		{
			_bg = (light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44));
			base.UseSystemColors = false;
		}
	}

	private readonly bool _light;

	private readonly Color _bg;

	private readonly Color _hover;

	private readonly Color _text;

	private readonly Color _textDisabled;

	private readonly Color _sep;

	private readonly Color _border;

	private readonly Color _accent;

	public ModernMenuRenderer(bool light)
		: base(new Colors(light))
	{
		_light = light;
		_bg = (light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44));
		_hover = (light ? Color.FromArgb(14, 0, 0, 0) : Color.FromArgb(18, 255, 255, 255));
		_text = (light ? Color.FromArgb(26, 26, 26) : Color.White);
		_textDisabled = (light ? Color.FromArgb(130, 0, 0, 0) : Color.FromArgb(140, 255, 255, 255));
		_sep = (light ? Color.FromArgb(20, 0, 0, 0) : Color.FromArgb(25, 255, 255, 255));
		_border = (light ? Color.FromArgb(25, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255));
		_accent = Theme.Accent(light);
		base.RoundedEdges = false;
	}

	protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
	{
		using SolidBrush brush = new SolidBrush(_bg);
		e.Graphics.FillRectangle(brush, e.AffectedBounds);
	}

	protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
	{
		using Pen pen = new Pen(_border);
		Rectangle rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
		e.Graphics.DrawRectangle(pen, rect);
	}

	protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
	{
	}

	protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
	{
		if (!e.Item.Selected || !e.Item.Enabled)
		{
			return;
		}
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		using GraphicsPath path = Rounded(new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2), 4);
		using SolidBrush brush = new SolidBrush(_hover);
		graphics.FillPath(brush, path);
	}

	protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
	{
		Color foreColor = (e.Item.Enabled ? _text : _textDisabled);
		Rectangle bounds = new Rectangle(e.TextRectangle.X, 0, e.Item.Width - e.TextRectangle.X, e.Item.Height);
		TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, bounds, foreColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
	}

	protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		using Font font = Theme.IconFont(e.Item.Font.Size * 1.1f);
		using SolidBrush brush = new SolidBrush(_accent);
		using StringFormat format = new StringFormat
		{
			Alignment = StringAlignment.Center,
			LineAlignment = StringAlignment.Center
		};
		Rectangle rectangle = new Rectangle(e.ImageRectangle.X - 2, 0, e.ImageRectangle.Width + 4, e.Item.Height);
		graphics.DrawString("\ue73e", font, brush, rectangle, format);
	}

	protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
	{
		int num = e.Item.Height / 2;
		using Pen pen = new Pen(_sep);
		e.Graphics.DrawLine(pen, 0, num, e.Item.Width, num);
	}

	protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		using Font font = Theme.IconFont(e.Item.Font.Size * 0.75f);
		using SolidBrush brush = new SolidBrush(_textDisabled);
		using StringFormat format = new StringFormat
		{
			Alignment = StringAlignment.Center,
			LineAlignment = StringAlignment.Center
		};
		Rectangle rectangle = new Rectangle(e.ArrowRectangle.X - 4, 0, e.ArrowRectangle.Width + 4, e.Item.Height);
		graphics.DrawString("\ue76c", font, brush, rectangle, format);
	}

	private static GraphicsPath Rounded(Rectangle r, int radius)
	{
		int num = radius * 2;
		GraphicsPath graphicsPath = new GraphicsPath();
		graphicsPath.AddArc(r.X, r.Y, num, num, 180f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}
}
