using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace TaskbarVolumeControl;

internal class VolumeController : IDisposable
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct PROCESSENTRY32
	{
		public uint dwSize;

		public uint cntUsage;

		public uint th32ProcessID;

		public nint th32DefaultHeapID;

		public uint th32ModuleID;

		public uint cntThreads;

		public uint th32ParentProcessID;

		public int pcPriClassBase;

		public uint dwFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
		public string szExeFile;
	}

	private readonly MMDeviceEnumerator _deviceEnumerator;

	private readonly Dictionary<string, DateTime> _lastAdjustment = new Dictionary<string, DateTime>();

	private Settings _settings;

	private VolumeOSD? _osd;

	private const uint TH32CS_SNAPPROCESS = 2u;

	public VolumeController(Settings settings)
	{
		_deviceEnumerator = new MMDeviceEnumerator();
		_settings = settings;
	}

	public void SetOSD(VolumeOSD osd)
	{
		_osd = osd;
	}

	public void UpdateSettings(Settings settings)
	{
		_settings = settings;
	}

	private void Log(string msg)
	{
		Logger.Write(msg);
	}

	public void AdjustVolume(TaskbarTarget target, bool increase, Point anchor)
	{
		TaskbarTarget target2 = target;
		string key = target2.ProcessName.ToLowerInvariant();
		if (_lastAdjustment.TryGetValue(key, out var value) && (DateTime.Now - value).TotalMilliseconds < (double)_settings.ThrottleMs)
		{
			Log("  [VOLUME] Throttled");
			return;
		}
		_lastAdjustment[key] = DateTime.Now;
		HashSet<int> descendants = GetDescendants(target2.ProcessId);
		descendants.Add(target2.ProcessId);
		List<AudioSessionControl> list = new List<AudioSessionControl>();
		try
		{
			foreach (MMDevice item in _deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
			{
				AudioSessionManager audioSessionManager = item.AudioSessionManager;
				audioSessionManager.RefreshSessions();
				SessionCollection sessions = audioSessionManager.Sessions;
				for (int i = 0; i < sessions.Count; i++)
				{
					AudioSessionControl audioSessionControl = sessions[i];
					if (audioSessionControl.State == AudioSessionState.AudioSessionStateExpired)
					{
						continue;
					}
					int getProcessID = (int)audioSessionControl.GetProcessID;
					if (getProcessID == 0)
					{
						continue;
					}
					bool flag = descendants.Contains(getProcessID);
					if (!flag)
					{
						string processPath = TaskbarHelper.GetProcessPath(getProcessID);
						if (processPath != null)
						{
							flag = ((target2.ExePath != null) ? string.Equals(processPath, target2.ExePath, StringComparison.OrdinalIgnoreCase) : string.Equals(Path.GetFileNameWithoutExtension(processPath), target2.ProcessName, StringComparison.OrdinalIgnoreCase));
						}
					}
					if (flag)
					{
						list.Add(audioSessionControl);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log("  [VOLUME] ERROR enumerating sessions: " + ex.Message);
			return;
		}
		if (list.Count == 0)
		{
			Log("  [VOLUME] " + target2.ProcessName + " has no audio session (it must be playing or have played sound)");
			return;
		}
		try
		{
			float volume = list[0].SimpleAudioVolume.Volume;
			float newVolume = (increase ? Math.Min(1f, volume + _settings.VolumeStep) : Math.Max(0f, volume - _settings.VolumeStep));
			newVolume = (float)Math.Round(newVolume, 2);
			bool muted = false;
			foreach (AudioSessionControl item2 in list)
			{
				item2.SimpleAudioVolume.Volume = newVolume;
				muted |= item2.SimpleAudioVolume.Mute;
			}
			Log($"  [VOLUME] {target2.DisplayName}: {volume:P0} -> {newVolume:P0} ({list.Count} session(s))");
			VolumeOSD osd = _osd;
			if (osd != null && osd.IsHandleCreated)
			{
				string name = ((target2.DisplayName.Length > 0) ? target2.DisplayName : target2.ProcessName);
				osd.BeginInvoke(delegate
				{
					osd.ShowVolume(name, target2.ExePath, newVolume, muted, anchor);
				});
			}
		}
		catch (Exception ex2)
		{
			Log("  [VOLUME] ERROR: " + ex2.Message);
		}
	}

	private static HashSet<int> GetDescendants(int rootPid)
	{
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		nint num = CreateToolhelp32Snapshot(2u, 0u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return new HashSet<int>();
		}
		try
		{
			PROCESSENTRY32 pROCESSENTRY = default(PROCESSENTRY32);
			pROCESSENTRY.dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>();
			PROCESSENTRY32 pe = pROCESSENTRY;
			if (Process32First(num, ref pe))
			{
				do
				{
					int th32ParentProcessID = (int)pe.th32ParentProcessID;
					int th32ProcessID = (int)pe.th32ProcessID;
					if (!dictionary.TryGetValue(th32ParentProcessID, out var value))
					{
						value = (dictionary[th32ParentProcessID] = new List<int>());
					}
					value.Add(th32ProcessID);
				}
				while (Process32Next(num, ref pe));
			}
		}
		finally
		{
			CloseHandle(num);
		}
		HashSet<int> hashSet = new HashSet<int>();
		Stack<int> stack = new Stack<int>();
		stack.Push(rootPid);
		while (stack.Count > 0)
		{
			int key = stack.Pop();
			if (!dictionary.TryGetValue(key, out var value2))
			{
				continue;
			}
			foreach (int item in value2)
			{
				if (item != rootPid && hashSet.Add(item))
				{
					stack.Push(item);
				}
			}
		}
		return hashSet;
	}

	public void Dispose()
	{
		_deviceEnumerator?.Dispose();
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool Process32First(nint snap, ref PROCESSENTRY32 pe);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool Process32Next(nint snap, ref PROCESSENTRY32 pe);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);
}
