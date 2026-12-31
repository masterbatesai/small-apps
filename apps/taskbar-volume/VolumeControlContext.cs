using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarVolumeControl;

internal class VolumeControlContext : ApplicationContext
{
	private readonly NotifyIcon _trayIcon;

	private readonly MouseHook _mouseHook;

	private readonly TaskbarHelper _taskbarHelper;

	private readonly VolumeController _volumeController;

	private readonly VolumeOSD _volumeOSD;

	private readonly Settings _settings;

	private readonly BlockingCollection<MouseWheelEventArgs> _wheelQueue = new BlockingCollection<MouseWheelEventArgs>(16);

	private readonly Thread _worker;

	private bool _consoleOpen;

	public VolumeControlContext()
	{
		_settings = Settings.Load();
		Logger.Settings = _settings;
		_trayIcon = new NotifyIcon
		{
			Icon = TrayIconFactory.Create(Theme.IsLight()),
			Text = "Taskbar Volume Control",
			Visible = true,
			ContextMenuStrip = CreateContextMenu()
		};
		_volumeOSD = new VolumeOSD
		{
			Position = _settings.PopupPosition
		};
		_volumeController = new VolumeController(_settings);
		_volumeController.SetOSD(_volumeOSD);
		_taskbarHelper = new TaskbarHelper(_settings);
		_worker = new Thread(WorkerLoop)
		{
			IsBackground = true,
			Name = "TaskbarVolumeWorker"
		};
		_worker.SetApartmentState(ApartmentState.MTA);
		_worker.Start();
		_mouseHook = new MouseHook();
		_mouseHook.MouseWheel += OnMouseWheel;
		_mouseHook.Install();
	}

	private ContextMenuStrip CreateContextMenu()
	{
		ContextMenuStrip menu = new ContextMenuStrip
		{
			ShowCheckMargin = true,
			ShowImageMargin = false,
			Padding = new Padding(0, 4, 0, 4),
			Font = Theme.Font(14f, FontStyle.Regular, "Segoe UI Variable Text", "Segoe UI")
		};
		ToolStripMenuItem toolStripMenuItem = Item("Taskbar Volume Control");
		toolStripMenuItem.Enabled = false;
		menu.Items.Add(toolStripMenuItem);
		menu.Items.Add(new ToolStripSeparator());
		ToolStripMenuItem stepMenu = Item("Volume step");
		int[] array = new int[7] { 1, 2, 3, 5, 10, 15, 20 };
		foreach (int step in array)
		{
			ToolStripMenuItem it2 = Item($"{step}%");
			it2.Checked = _settings.GetVolumeStepPercent() == step;
			it2.Click += delegate
			{
				_settings.SetVolumeStepPercent(step);
				_settings.Save();
				_volumeController.UpdateSettings(_settings);
				foreach (ToolStripMenuItem dropDownItem in stepMenu.DropDownItems)
				{
					dropDownItem.Checked = dropDownItem == it2;
				}
			};
			stepMenu.DropDownItems.Add(it2);
		}
		stepMenu.DropDown.Padding = new Padding(0, 4, 0, 4);
		if (stepMenu.DropDown is ToolStripDropDownMenu toolStripDropDownMenu)
		{
			toolStripDropDownMenu.ShowCheckMargin = true;
			toolStripDropDownMenu.ShowImageMargin = false;
		}
		stepMenu.DropDown.Opened += delegate
		{
			Theme.RoundCorners(stepMenu.DropDown.Handle);
		};
		menu.Items.Add(stepMenu);
		ToolStripMenuItem posMenu = Item("Popup position");
		(string, string)[] array2 = new(string, string)[3]
		{
			("BottomRight", "Bottom right"),
			("TopCenter", "Top center"),
			("NearCursor", "Above the button")
		};
		for (int i = 0; i < array2.Length; i++)
		{
			(string, string) tuple = array2[i];
			string key = tuple.Item1;
			string item = tuple.Item2;
			ToolStripMenuItem it = Item(item);
			it.Checked = _settings.PopupPosition == key;
			it.Click += delegate
			{
				_settings.PopupPosition = key;
				_settings.Save();
				_volumeOSD.Position = key;
				foreach (ToolStripMenuItem dropDownItem2 in posMenu.DropDownItems)
				{
					dropDownItem2.Checked = dropDownItem2 == it;
				}
			};
			posMenu.DropDownItems.Add(it);
		}
		posMenu.DropDown.Padding = new Padding(0, 4, 0, 4);
		if (posMenu.DropDown is ToolStripDropDownMenu toolStripDropDownMenu2)
		{
			toolStripDropDownMenu2.ShowCheckMargin = true;
			toolStripDropDownMenu2.ShowImageMargin = false;
		}
		posMenu.DropDown.Opened += delegate
		{
			Theme.RoundCorners(posMenu.DropDown.Handle);
		};
		menu.Items.Add(posMenu);
		ToolStripMenuItem autostart = Item("Start with Windows");
		autostart.Click += delegate
		{
			try
			{
				Autostart.Set(!Autostart.IsEnabled());
			}
			catch (Exception ex)
			{
				_trayIcon.ShowBalloonTip(3000, "Taskbar Volume Control", "Couldn't change autostart: " + ex.Message, ToolTipIcon.Warning);
			}
			autostart.Checked = Autostart.IsEnabled();
		};
		menu.Items.Add(autostart);
		menu.Items.Add(new ToolStripSeparator());
		ToolStripMenuItem debug = Item("Debug console");
		debug.Click += delegate
		{
			_settings.ShowDebugOutput = !_settings.ShowDebugOutput;
			debug.Checked = _settings.ShowDebugOutput;
			if (_settings.ShowDebugOutput && !_consoleOpen)
			{
				AllocConsole();
				_consoleOpen = true;
				Console.WriteLine("Debug console - scroll over a taskbar button to see what is detected.");
			}
			else if (!_settings.ShowDebugOutput && _consoleOpen)
			{
				FreeConsole();
				_consoleOpen = false;
			}
		};
		menu.Items.Add(debug);
		menu.Items.Add(new ToolStripSeparator());
		menu.Items.Add(Item("Exit", delegate
		{
			_trayIcon.Visible = false;
			_mouseHook.Dispose();
			Application.Exit();
		}));
		menu.Opening += delegate
		{
			ModernMenuRenderer renderer = new ModernMenuRenderer(Theme.IsLight());
			menu.Renderer = renderer;
			stepMenu.DropDown.Renderer = renderer;
			posMenu.DropDown.Renderer = renderer;
			autostart.Checked = Autostart.IsEnabled();
			debug.Checked = _settings.ShowDebugOutput;
		};
		menu.Opened += delegate
		{
			Theme.RoundCorners(menu.Handle);
		};
		return menu;
		static ToolStripMenuItem Item(string text, EventHandler? onClick = null)
		{
			return new ToolStripMenuItem(text, null, onClick)
			{
				Padding = new Padding(4, 6, 8, 6)
			};
		}
	}

	private void OnMouseWheel(object? sender, MouseWheelEventArgs e)
	{
		_wheelQueue.TryAdd(e);
	}

	private void WorkerLoop()
	{
		try
		{
			SetThreadDpiAwarenessContext(new IntPtr(-4));
		}
		catch
		{
		}
		foreach (MouseWheelEventArgs item in _wheelQueue.GetConsumingEnumerable())
		{
			try
			{
				if (TaskbarHelper.IsOverTaskbar(item.Location))
				{
					Logger.Write($"[WHEEL] {((item.Delta > 0) ? "up" : "down")} at {item.Location.X},{item.Location.Y}");
					TaskbarTarget targetAt = _taskbarHelper.GetTargetAt(item.Location);
					if (targetAt != null)
					{
						_volumeController.AdjustVolume(targetAt, item.Delta > 0, item.Location);
					}
				}
			}
			catch (Exception value)
			{
				Logger.Write($"[ERROR] {value}");
			}
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_mouseHook?.Dispose();
			_wheelQueue.CompleteAdding();
			_volumeController?.Dispose();
			_volumeOSD?.Dispose();
			_trayIcon.Visible = false;
			_trayIcon?.Dispose();
		}
		base.Dispose(disposing);
	}

	[DllImport("user32.dll")]
	private static extern nint SetThreadDpiAwarenessContext(nint dpiContext);

	[DllImport("kernel32.dll")]
	private static extern bool AllocConsole();

	[DllImport("kernel32.dll")]
	private static extern bool FreeConsole();
}
