using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace TaskbarVolumeControl;

internal class MouseHook : IDisposable
{
	private delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);

	private struct POINT
	{
		public int x;

		public int y;
	}

	private struct MSLLHOOKSTRUCT
	{
		public POINT pt;

		public uint mouseData;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	private const int WH_MOUSE_LL = 14;

	private const int WM_MOUSEWHEEL = 522;

	private readonly LowLevelMouseProc _proc;

	private nint _hookId = IntPtr.Zero;

	public event EventHandler<MouseWheelEventArgs>? MouseWheel;

	public MouseHook()
	{
		_proc = HookCallback;
	}

	public void Install()
	{
		_hookId = SetWindowsHookEx(14, _proc, GetModuleHandle(null), 0u);
	}

	private nint HookCallback(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0 && wParam == 522)
		{
			MSLLHOOKSTRUCT mSLLHOOKSTRUCT = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
			int delta = (short)((mSLLHOOKSTRUCT.mouseData >> 16) & 0xFFFF);
			this.MouseWheel?.Invoke(this, new MouseWheelEventArgs
			{
				Location = new Point(mSLLHOOKSTRUCT.pt.x, mSLLHOOKSTRUCT.pt.y),
				Delta = delta
			});
		}
		return CallNextHookEx(_hookId, nCode, wParam, lParam);
	}

	public void Dispose()
	{
		if (_hookId != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_hookId);
			_hookId = IntPtr.Zero;
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern nint SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWindowsHookEx(nint hhk);

	[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern nint GetModuleHandle(string? lpModuleName);
}
