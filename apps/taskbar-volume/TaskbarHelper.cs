using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace TaskbarVolumeControl;

internal class TaskbarHelper
{
	private class AppWindow
	{
		public nint Hwnd;

		public int ProcessId;

		public string Title = "";

		public string ProcessName = "";

		public string? ExePath;

		public string? FileDescription;

		public string? ProductName;
	}

	private struct POINT
	{
		public int x;

		public int y;
	}

	private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

	private readonly Settings _settings;

	private static readonly Regex RunningSuffixEn = new Regex("\\s*[-\\u2013\\u2014]\\s*\\d+\\s+running\\s+windows?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RunningSuffixAny = new Regex("\\s*[-\\u2013\\u2014]\\s*\\d+\\s+\\D+$", RegexOptions.Compiled);

	private static readonly Regex AppPrefix = new Regex("^\\s*(Приложение|Application|App|Uygulama|Proqram|Tətbiq)\\s*[:\\-\\u2013\\u2014]?\\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private UIA3Automation? _automation;

	private const int GWL_EXSTYLE = -20;

	private const int WS_EX_TOOLWINDOW = 128;

	private const int WS_EX_APPWINDOW = 262144;

	private const uint GW_OWNER = 4u;

	private const uint GA_ROOT = 2u;

	private const int DWMWA_CLOAKED = 14;

	private const int PROCESS_QUERY_LIMITED_INFORMATION = 4096;

	private static string CleanName(string name)
	{
		return AppPrefix.Replace(RunningSuffixAny.Replace(name, ""), "").Trim();
	}

	public TaskbarHelper(Settings settings)
	{
		_settings = settings;
	}

	private void Log(string msg)
	{
		Logger.Write(msg);
	}

	public static bool IsOverTaskbar(Point pt)
	{
		POINT p = default(POINT);
		p.x = pt.X;
		p.y = pt.Y;
		nint num = WindowFromPoint(p);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		string classNameOf = GetClassNameOf(GetAncestor(num, 2u));
		int num2;
		if (!(classNameOf == "Shell_TrayWnd"))
		{
			num2 = ((classNameOf == "Shell_SecondaryTrayWnd") ? 1 : 0);
			if (num2 == 0)
			{
				goto IL_007b;
			}
		}
		else
		{
			num2 = 1;
		}
		Logger.Write("[HIT] window class=" + GetClassNameOf(num) + " root=" + classNameOf);
		goto IL_007b;
		IL_007b:
		return (byte)num2 != 0;
	}

	public TaskbarTarget? GetTargetAt(Point pt)
	{
		if (FindTaskbarButton(pt, out string name, out string appId) == null)
		{
			Log("  [UIA] No app button under cursor");
			return null;
		}
		Log($"  [UIA] Button: \"{name}\"  AppId: \"{appId}\"");
		List<string> names = new List<string>();
		AddName(CleanName(name));
		AddName(RunningSuffixEn.Replace(name, ""));
		AddName(RunningSuffixAny.Replace(name, ""));
		AddName(name);
		string appIdLower = appId.ToLowerInvariant();
		TaskbarTarget taskbarTarget = null;
		int num = 0;
		foreach (AppWindow item in EnumAppWindows())
		{
			int num2 = Score(item, names, appIdLower);
			if (num2 > 0)
			{
				Log($"  [MATCH] {num2,3}  {item.ProcessName} (PID {item.ProcessId})  \"{item.Title}\"");
			}
			if (num2 > num)
			{
				num = num2;
				taskbarTarget = new TaskbarTarget
				{
					DisplayName = PickDisplayName(CleanName(name), item),
					ProcessId = item.ProcessId,
					ProcessName = item.ProcessName,
					ExePath = item.ExePath
				};
			}
		}
		if (taskbarTarget == null || num < 45)
		{
			Log("  [MATCH] No window matches this button");
			return null;
		}
		Log($"  [MATCH] -> {taskbarTarget.ProcessName} (PID {taskbarTarget.ProcessId})");
		return taskbarTarget;
		void AddName(string n)
		{
			n = n.Trim();
			if (n.Length > 0 && !names.Contains<string>(n, StringComparer.OrdinalIgnoreCase))
			{
				names.Add(n);
			}
		}
	}

	private static string Str(Func<string> get)
	{
		try
		{
			return get() ?? "";
		}
		catch
		{
			return "";
		}
	}

	private void LogElement(string prefix, AutomationElement e)
	{
		AutomationElement e2 = e;
		Log($"{prefix} type={Str(() => e2.Properties.ControlType.ValueOrDefault.ToString())} class={Str(() => e2.Properties.ClassName.ValueOrDefault)} name=\"{Str(() => e2.Properties.Name.ValueOrDefault)}\" id=\"{Str(() => e2.Properties.AutomationId.ValueOrDefault)}\" rect={Str(() => e2.Properties.BoundingRectangle.ValueOrDefault.ToString())}");
	}

	private bool IsAppButton(AutomationElement e, string cls, string id)
	{
		if (cls.Contains("TaskListButton", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (id.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		try
		{
			AutomationElement p = e.Parent;
			int num = 0;
			while (p != null && num < 3)
			{
				if (Str(() => p.Properties.ClassName.ValueOrDefault) == "MSTaskListWClass")
				{
					return true;
				}
				num++;
				p = p.Parent;
			}
		}
		catch
		{
		}
		return false;
	}

	private static bool IsButtonType(AutomationElement e)
	{
		ControlType valueOrDefault = e.Properties.ControlType.ValueOrDefault;
		if (valueOrDefault != ControlType.Button && valueOrDefault != ControlType.MenuItem)
		{
			return valueOrDefault == ControlType.ListItem;
		}
		return true;
	}

	private AutomationElement? FindTaskbarButton(Point pt, out string name, out string appId)
	{
		name = "";
		appId = "";
		if (_automation == null)
		{
			_automation = new UIA3Automation();
		}
		AutomationElement button = null;
		try
		{
			AutomationElement el = _automation.FromPoint(pt);
			ITreeWalker rawViewWalker = _automation.TreeWalkerFactory.GetRawViewWalker();
			int num = 0;
			while (el != null && num < 10)
			{
				LogElement($"  [UIA] depth {num}:", el);
				string text = Str(() => el.Properties.ClassName.ValueOrDefault);
				if (!(text == "Shell_TrayWnd") && !(text == "Shell_SecondaryTrayWnd"))
				{
					if (IsButtonType(el) && Str(() => el.Properties.Name.ValueOrDefault).Trim().Length > 0)
					{
						button = el;
						break;
					}
					el = rawViewWalker.GetParent(el);
					num++;
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Log("  [UIA] FromPoint failed: " + ex.Message);
		}
		if (button == null)
		{
			try
			{
				POINT p = default(POINT);
				p.x = pt.X;
				p.y = pt.Y;
				nint hWnd = WindowFromPoint(p);
				hWnd = GetAncestor(hWnd, 2u);
				AutomationElement[] array = _automation.FromHandle(hWnd).FindAllDescendants((ConditionFactory cf) => cf.ByControlType(ControlType.Button).Or(cf.ByControlType(ControlType.MenuItem)).Or(cf.ByControlType(ControlType.ListItem)));
				Log($"  [UIA] Fallback search: {array.Length} buttons on taskbar");
				AutomationElement[] array2 = array;
				foreach (AutomationElement b in array2)
				{
					Rectangle valueOrDefault = b.Properties.BoundingRectangle.ValueOrDefault;
					if (valueOrDefault.Width > 0 && valueOrDefault.Contains(pt) && Str(() => b.Properties.Name.ValueOrDefault).Trim().Length > 0 && (button == null || valueOrDefault.Width * valueOrDefault.Height < button.Properties.BoundingRectangle.ValueOrDefault.Width * button.Properties.BoundingRectangle.ValueOrDefault.Height))
					{
						button = b;
					}
				}
				if (button == null)
				{
					foreach (AutomationElement item in array.Take(40))
					{
						LogElement("    [UIA] btn", item);
					}
				}
			}
			catch (Exception ex2)
			{
				Log("  [UIA] Fallback search failed: " + ex2.Message);
			}
		}
		if (button == null)
		{
			return null;
		}
		LogElement("  [UIA] Button:", button);
		string cls = Str(() => button.Properties.ClassName.ValueOrDefault);
		string text2 = Str(() => button.Properties.AutomationId.ValueOrDefault);
		if (!IsAppButton(button, cls, text2))
		{
			Log("  [UIA] Not an app button (Start, Search, tray icon...)");
			return null;
		}
		name = Str(() => button.Properties.Name.ValueOrDefault);
		appId = (text2.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase) ? text2.Substring(6).Trim() : text2);
		return button;
	}

	private static int Score(AppWindow w, List<string> names, string appIdLower)
	{
		int num = 0;
		string text = ((w.ExePath != null) ? Path.GetFileName(w.ExePath).ToLowerInvariant() : "");
		if (text.Length > 0 && appIdLower.Length > 0 && (appIdLower.EndsWith("\\" + text) || appIdLower.EndsWith("/" + text) || appIdLower == text))
		{
			num = Math.Max(num, 100);
		}
		foreach (string name in names)
		{
			if (Eq(name, w.Title))
			{
				num = Math.Max(num, 95);
			}
			if (Eq(name, w.FileDescription) || Eq(name, w.ProductName))
			{
				num = Math.Max(num, 85);
			}
			if (w.Title.Length > 0 && (name.StartsWith(w.Title + " - ", StringComparison.OrdinalIgnoreCase) || w.Title.EndsWith(" - " + name, StringComparison.OrdinalIgnoreCase) || w.Title.EndsWith(" — " + name, StringComparison.OrdinalIgnoreCase)))
			{
				num = Math.Max(num, 75);
			}
			if (Eq(name, w.ProcessName))
			{
				num = Math.Max(num, 60);
			}
			if (name.Length >= 4 && w.Title.Contains(name, StringComparison.OrdinalIgnoreCase))
			{
				num = Math.Max(num, 50);
			}
		}
		string text2 = w.ProcessName.ToLowerInvariant();
		if (text2.Length >= 4 && appIdLower.Contains(text2))
		{
			num = Math.Max(num, 45);
		}
		return num;
	}

	private static string PickDisplayName(string buttonName, AppWindow w)
	{
		if (!buttonName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && buttonName.Length > 0)
		{
			return buttonName;
		}
		if (!string.IsNullOrWhiteSpace(w.Title))
		{
			return w.Title.Trim();
		}
		if (!string.IsNullOrWhiteSpace(w.FileDescription))
		{
			return w.FileDescription.Trim();
		}
		if (buttonName.Length <= 0)
		{
			return w.ProcessName;
		}
		return buttonName;
	}

	private static bool Eq(string a, string? b)
	{
		if (!string.IsNullOrWhiteSpace(b))
		{
			return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static List<AppWindow> EnumAppWindows()
	{
		List<AppWindow> list = new List<AppWindow>();
		int ownPid = Environment.ProcessId;
		EnumWindows(delegate(nint hWnd, nint _)
		{
			if (!IsWindowVisible(hWnd))
			{
				return true;
			}
			if (IsCloaked(hWnd))
			{
				return true;
			}
			int windowLong = GetWindowLong(hWnd, -20);
			if (((uint)windowLong & 0x80u) != 0 && (windowLong & 0x40000) == 0)
			{
				return true;
			}
			if (GetWindow(hWnd, 4u) != IntPtr.Zero && (windowLong & 0x40000) == 0)
			{
				return true;
			}
			string windowTitle = GetWindowTitle(hWnd);
			GetWindowThreadProcessId(hWnd, out var pid);
			if (pid == 0 || pid == ownPid)
			{
				return true;
			}
			string processPath = GetProcessPath((int)pid);
			string text = ((processPath != null) ? Path.GetFileNameWithoutExtension(processPath) : "");
			if (text.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
			{
				uint num = FindUwpChildPid(hWnd, pid);
				if (num != 0)
				{
					pid = num;
					processPath = GetProcessPath((int)pid);
					text = ((processPath != null) ? Path.GetFileNameWithoutExtension(processPath) : "");
				}
			}
			if (text.Length == 0)
			{
				try
				{
					text = Process.GetProcessById((int)pid).ProcessName;
				}
				catch
				{
					return true;
				}
			}
			AppWindow appWindow = new AppWindow
			{
				Hwnd = hWnd,
				ProcessId = (int)pid,
				Title = windowTitle,
				ProcessName = text,
				ExePath = processPath
			};
			if (processPath != null)
			{
				try
				{
					FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(processPath);
					appWindow.FileDescription = versionInfo.FileDescription;
					appWindow.ProductName = versionInfo.ProductName;
				}
				catch
				{
				}
			}
			list.Add(appWindow);
			return true;
		}, IntPtr.Zero);
		return list;
	}

	private static uint FindUwpChildPid(nint frame, uint framePid)
	{
		uint found = 0u;
		EnumChildWindows(frame, delegate(nint child, nint _)
		{
			GetWindowThreadProcessId(child, out var pid);
			if (pid != 0 && pid != framePid)
			{
				found = pid;
				return false;
			}
			return true;
		}, IntPtr.Zero);
		return found;
	}

	public static string? GetProcessPath(int pid)
	{
		nint num = OpenProcess(4096, inherit: false, pid);
		if (num == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			int size = stringBuilder.Capacity;
			return QueryFullProcessImageName(num, 0, stringBuilder, ref size) ? stringBuilder.ToString() : null;
		}
		finally
		{
			CloseHandle(num);
		}
	}

	private static bool IsCloaked(nint hWnd)
	{
		try
		{
			int value;
			return DwmGetWindowAttribute(hWnd, 14, out value, 4) == 0 && value != 0;
		}
		catch
		{
			return false;
		}
	}

	private static string GetWindowTitle(nint hWnd)
	{
		int windowTextLength = GetWindowTextLength(hWnd);
		if (windowTextLength == 0)
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(windowTextLength + 1);
		GetWindowText(hWnd, stringBuilder, stringBuilder.Capacity);
		return stringBuilder.ToString();
	}

	private static string GetClassNameOf(nint hWnd)
	{
		StringBuilder stringBuilder = new StringBuilder(256);
		GetClassName(hWnd, stringBuilder, stringBuilder.Capacity);
		return stringBuilder.ToString();
	}

	[DllImport("user32.dll")]
	private static extern nint WindowFromPoint(POINT p);

	[DllImport("user32.dll")]
	private static extern nint GetAncestor(nint hWnd, uint flags);

	[DllImport("user32.dll")]
	private static extern nint GetWindow(nint hWnd, uint cmd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumWindows(EnumWindowsProc cb, nint lParam);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumChildWindows(nint parent, EnumWindowsProc cb, nint lParam);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(nint hWnd, int index);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint pid);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(nint hWnd, StringBuilder sb, int max);

	[DllImport("user32.dll")]
	private static extern int GetWindowTextLength(nint hWnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(nint hWnd, StringBuilder sb, int max);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hWnd, int attr, out int value, int size);

	[DllImport("kernel32.dll")]
	private static extern nint OpenProcess(int access, bool inherit, int pid);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageName(nint h, int flags, StringBuilder sb, ref int size);
}
