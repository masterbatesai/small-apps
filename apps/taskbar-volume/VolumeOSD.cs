using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TaskbarVolumeControl;

internal class VolumeOSD : Form
{
	private struct POINT
	{
		public int x;

		public int y;
	}

	private struct SIZE
	{
		public int cx;

		public int cy;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	private struct BLENDFUNCTION
	{
		public byte BlendOp;

		public byte BlendFlags;

		public byte SourceConstantAlpha;

		public byte AlphaFormat;
	}

	private const int CardW = 300;

	private const int CardH = 76;

	private const int Shadow = 18;

	private const int Radius = 8;

	private const int Gap = 10;

	private string _name = "";

	private float _level;

	private bool _muted;

	private string? _iconPath;

	private Bitmap? _icon;

	private float _scale = 1f;

	private Bitmap? _frame;

	private Point _pos;

	private double _alpha;

	private double _targetAlpha;

	private readonly Timer _anim = new Timer
	{
		Interval = 15
	};

	private readonly Timer _hide = new Timer
	{
		Interval = 1500
	};

	private const int WS_EX_LAYERED = 524288;

	private const int WS_EX_TRANSPARENT = 32;

	private const int WS_EX_TOOLWINDOW = 128;

	private const int WS_EX_NOACTIVATE = 134217728;

	private const int WS_EX_TOPMOST = 8;

	private const int ULW_ALPHA = 2;

	private const int SW_HIDE = 0;

	private const int SW_SHOWNOACTIVATE = 4;

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOMOVE = 2u;

	private const uint SWP_NOACTIVATE = 16u;

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private const uint MONITOR_DEFAULTTONEAREST = 2u;

	public string Position { get; set; } = "BottomRight";


	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.ExStyle |= 134742184;
			return createParams;
		}
	}

	protected override bool ShowWithoutActivation => true;

	public VolumeOSD()
	{
		base.FormBorderStyle = FormBorderStyle.None;
		base.ShowInTaskbar = false;
		base.StartPosition = FormStartPosition.Manual;
		_anim.Tick += delegate
		{
			Animate();
		};
		_hide.Tick += delegate
		{
			_hide.Stop();
			_targetAlpha = 0.0;
			_anim.Start();
		};
		CreateHandle();
	}

	public void ShowVolume(string name, string? exePath, float level, bool muted, Point anchor)
	{
		_name = name;
		_level = Math.Clamp(level, 0f, 1f);
		_muted = muted;
		if (!string.Equals(exePath, _iconPath, StringComparison.OrdinalIgnoreCase))
		{
			_iconPath = exePath;
			_icon?.Dispose();
			_icon = null;
			try
			{
				if (!string.IsNullOrEmpty(exePath))
				{
					using Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
					_icon = icon?.ToBitmap();
				}
			}
			catch
			{
			}
		}
		_scale = GetScale(anchor);
		Render();
		_pos = PlaceNear(anchor);
		if (!base.Visible || _alpha <= 0.0)
		{
			_alpha = 0.0;
			ShowWindow(base.Handle, 4);
		}
		SetWindowPos(base.Handle, HWND_TOPMOST, 0, 0, 0, 0, 19u);
		_targetAlpha = 1.0;
		Present();
		_anim.Start();
		_hide.Stop();
		_hide.Start();
	}

	private void Animate()
	{
		double num = ((_targetAlpha > _alpha) ? 0.16 : 0.09);
		if (Math.Abs(_targetAlpha - _alpha) <= num)
		{
			_alpha = _targetAlpha;
			_anim.Stop();
		}
		else
		{
			_alpha += ((_targetAlpha > _alpha) ? num : (0.0 - num));
		}
		if (_alpha <= 0.0)
		{
			ShowWindow(base.Handle, 0);
		}
		else
		{
			Present();
		}
	}

	private Point PlaceNear(Point anchor)
	{
		Screen screen = Screen.FromPoint(anchor);
		Rectangle workingArea = screen.WorkingArea;
		Rectangle bounds = screen.Bounds;
		int width = _frame.Width;
		int height = _frame.Height;
		int num = (int)(18f * _scale);
		int num2 = (int)(10f * _scale);
		int num3 = width - 2 * num;
		int num4 = height - 2 * num;
		string position = Position;
		int value;
		int value2;
		if (!(position == "TopCenter"))
		{
			if (position == "NearCursor")
			{
				if (workingArea.Left > bounds.Left)
				{
					value = workingArea.Left + num2;
					value2 = anchor.Y - num4 / 2;
				}
				else if (workingArea.Right < bounds.Right)
				{
					value = workingArea.Right - num2 - num3;
					value2 = anchor.Y - num4 / 2;
				}
				else if (workingArea.Top > bounds.Top)
				{
					value = anchor.X - num3 / 2;
					value2 = workingArea.Top + num2;
				}
				else
				{
					value = anchor.X - num3 / 2;
					value2 = workingArea.Bottom - num2 - num4;
				}
			}
			else
			{
				value = workingArea.Right - num2 - num3;
				value2 = workingArea.Bottom - num2 - num4;
			}
		}
		else
		{
			value = workingArea.Left + (workingArea.Width - num3) / 2;
			value2 = workingArea.Top + num2 * 2;
		}
		value = Math.Clamp(value, workingArea.Left + num2, Math.Max(workingArea.Left + num2, workingArea.Right - num2 - num3));
		value2 = Math.Clamp(value2, workingArea.Top + num2, Math.Max(workingArea.Top + num2, workingArea.Bottom - num2 - num4));
		return new Point(value - num, value2 - num);
	}

	private static float GetScale(Point pt)
	{
		try
		{
			POINT pt2 = default(POINT);
			pt2.x = pt.X;
			pt2.y = pt.Y;
			if (GetDpiForMonitor(MonitorFromPoint(pt2, 2u), 0, out var dpiX, out var _) == 0 && dpiX != 0)
			{
				return (float)dpiX / 96f;
			}
		}
		catch
		{
		}
		return 1f;
	}

	private void Render()
	{
		float scale = _scale;
		bool flag = Theme.IsLight();
		Color color = Theme.Accent(flag);
		Color color2 = (flag ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44));
		Color color3 = (flag ? Color.FromArgb(20, 0, 0, 0) : Color.FromArgb(28, 255, 255, 255));
		Color color4 = (flag ? Color.FromArgb(26, 26, 26) : Color.White);
		Color color5 = (flag ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255));
		Color color6 = (flag ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(80, 255, 255, 255));
		Color color7 = (flag ? Color.White : Color.FromArgb(69, 69, 69));
		Color color8 = (flag ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255));
		int width = (int)Math.Ceiling(336f * scale);
		int height = (int)Math.Ceiling(112f * scale);
		Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.Transparent);
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			graphics.ScaleTransform(scale, scale);
			RectangleF rectangleF = new RectangleF(18f, 18f, 300f, 76f);
			for (int num = 18; num >= 1; num--)
			{
				float num2 = 1f - (float)num / 19f;
				int alpha = (int)(flag ? (10f * num2 * num2) : (16f * num2 * num2));
				RectangleF r = RectangleF.Inflate(rectangleF, num, num);
				r.Offset(0f, 3f);
				using GraphicsPath path = Rounded(r, 8 + num);
				using SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0));
				graphics.FillPath(brush, path);
			}
			using (GraphicsPath path2 = Rounded(rectangleF, 8f))
			{
				using SolidBrush brush2 = new SolidBrush(color2);
				graphics.FillPath(brush2, path2);
			}
			using (GraphicsPath path3 = Rounded(RectangleF.Inflate(rectangleF, -0.5f, -0.5f), 8f))
			{
				using Pen pen = new Pen(color3, 1f);
				graphics.DrawPath(pen, path3);
			}
			float x = rectangleF.X;
			float y = rectangleF.Y;
			string text = (_muted ? "Muted" : $"{(int)Math.Round(_level * 100f)}%");
			float width2;
			using (Font font = Theme.Font(18f, FontStyle.Regular, "Segoe UI Variable Display Semibold", "Segoe UI Variable Display Semib", "Segoe UI Semibold"))
			{
				using SolidBrush brush3 = new SolidBrush(color4);
				using StringFormat format = new StringFormat
				{
					Alignment = StringAlignment.Far,
					LineAlignment = StringAlignment.Center
				};
				width2 = graphics.MeasureString(text, font).Width;
				graphics.DrawString(text, font, brush3, new RectangleF(x + 300f - 16f - 80f, y + 8f, 80f, 28f), format);
			}
			float num3 = x + 16f;
			if (_icon != null)
			{
				graphics.DrawImage(_icon, new RectangleF(x + 16f, y + 12f, 22f, 22f));
				num3 = x + 16f + 32f;
			}
			using (Font font2 = Theme.Font(14f, FontStyle.Regular, "Segoe UI Variable Text Semibold", "Segoe UI Semibold"))
			{
				using SolidBrush brush4 = new SolidBrush(color4);
				using StringFormat format2 = new StringFormat(StringFormatFlags.NoWrap)
				{
					Trimming = StringTrimming.EllipsisCharacter,
					LineAlignment = StringAlignment.Center
				};
				float val = x + 300f - 16f - width2 - 10f - num3;
				graphics.DrawString(_name, font2, brush4, new RectangleF(num3, y + 9f, Math.Max(10f, val), 28f), format2);
			}
			float num4 = y + 54f;
			using (Font font3 = Theme.IconFont(16f))
			{
				using SolidBrush brush5 = new SolidBrush(color5);
				using StringFormat format3 = new StringFormat
				{
					Alignment = StringAlignment.Center,
					LineAlignment = StringAlignment.Center
				};
				graphics.DrawString(Theme.VolumeGlyph(_level, _muted), font3, brush5, new RectangleF(x + 16f - 2f, num4 - 12f, 26f, 24f), format3);
			}
			float num5 = x + 16f + 34f;
			float num6 = x + 300f - 16f - 8f;
			float num7 = 4f;
			using (GraphicsPath path4 = Rounded(new RectangleF(num5, num4 - num7 / 2f, num6 - num5, num7), num7 / 2f))
			{
				using SolidBrush brush6 = new SolidBrush(color6);
				graphics.FillPath(brush6, path4);
			}
			float num8 = (_muted ? 0f : _level);
			float num9 = num5 + (num6 - num5) * num8;
			if (num9 - num5 > 0.5f)
			{
				using GraphicsPath path5 = Rounded(new RectangleF(num5, num4 - num7 / 2f, num9 - num5, num7), num7 / 2f);
				using SolidBrush brush7 = new SolidBrush(_muted ? color5 : color);
				graphics.FillPath(brush7, path5);
			}
			using (SolidBrush brush8 = new SolidBrush(color7))
			{
				graphics.FillEllipse(brush8, num9 - 10f, num4 - 10f, 20f, 20f);
			}
			using (Pen pen2 = new Pen(color8, 1f))
			{
				graphics.DrawEllipse(pen2, num9 - 10f + 0.5f, num4 - 10f + 0.5f, 19f, 19f);
			}
			using SolidBrush brush9 = new SolidBrush(_muted ? color5 : color);
			graphics.FillEllipse(brush9, num9 - 6f, num4 - 6f, 12f, 12f);
		}
		_frame?.Dispose();
		_frame = bitmap;
	}

	private static GraphicsPath Rounded(RectangleF r, float radius)
	{
		float num = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
		GraphicsPath graphicsPath = new GraphicsPath();
		if (num <= 0.1f)
		{
			graphicsPath.AddRectangle(r);
			return graphicsPath;
		}
		graphicsPath.AddArc(r.X, r.Y, num, num, 180f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}

	private void Present()
	{
		if (_frame == null)
		{
			return;
		}
		double num = 1.0 - Math.Pow(1.0 - _alpha, 3.0);
		int num2 = (int)Math.Round((1.0 - num) * 8.0 * (double)_scale);
		POINT pOINT = default(POINT);
		pOINT.x = _pos.X;
		pOINT.y = _pos.Y + num2;
		POINT pptDst = pOINT;
		SIZE sIZE = default(SIZE);
		sIZE.cx = _frame.Width;
		sIZE.cy = _frame.Height;
		SIZE psize = sIZE;
		POINT pprSrc = default(POINT);
		nint dC = GetDC(IntPtr.Zero);
		nint num3 = CreateCompatibleDC(dC);
		nint hbitmap = _frame.GetHbitmap(Color.FromArgb(0));
		nint hObject = SelectObject(num3, hbitmap);
		try
		{
			BLENDFUNCTION bLENDFUNCTION = default(BLENDFUNCTION);
			bLENDFUNCTION.BlendOp = 0;
			bLENDFUNCTION.BlendFlags = 0;
			bLENDFUNCTION.SourceConstantAlpha = (byte)Math.Clamp((int)Math.Round(num * 255.0), 0, 255);
			bLENDFUNCTION.AlphaFormat = 1;
			BLENDFUNCTION pblend = bLENDFUNCTION;
			UpdateLayeredWindow(base.Handle, dC, ref pptDst, ref psize, num3, ref pprSrc, 0, ref pblend, 2);
		}
		finally
		{
			SelectObject(num3, hObject);
			DeleteObject(hbitmap);
			DeleteDC(num3);
			ReleaseDC(IntPtr.Zero, dC);
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_anim.Dispose();
			_hide.Dispose();
			_frame?.Dispose();
			_icon?.Dispose();
		}
		base.Dispose(disposing);
	}

	[DllImport("user32.dll")]
	private static extern bool UpdateLayeredWindow(nint hwnd, nint hdcDst, ref POINT pptDst, ref SIZE psize, nint hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

	[DllImport("user32.dll")]
	private static extern nint GetDC(nint hWnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(nint hWnd, nint hDC);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hWnd, int cmd);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromPoint(POINT pt, uint flags);

	[DllImport("shcore.dll")]
	private static extern int GetDpiForMonitor(nint hmon, int type, out uint dpiX, out uint dpiY);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleDC(nint hDC);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(nint hdc);

	[DllImport("gdi32.dll")]
	private static extern nint SelectObject(nint hDC, nint hObject);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hObject);
}
