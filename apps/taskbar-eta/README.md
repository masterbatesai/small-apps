# TaskbarETA

A live countdown on the Windows taskbar for food deliveries and taxi rides (formerly "Wolt Taskbar Timer").

## Supported links
| Service | Link | Pill color |
|---|---|---|
| Wolt | `https://track.wolt.com/en/s/<code>` | Wolt blue |
| Wolt gifts | `https://track.wolt.com/en/s/<code>?type=gift`, `https://wolt.com/en/gift/<code>` | Wolt blue |
| Bolt Food | `https://food.bolt.eu/sharedActiveOrder/<token>` | Bolt green |
| Yango taxi | `https://yango.com/route/<id>` | Yango red |

## Use
1. Run `TaskbarETA.exe` (it sits in the tray, silently).
2. Copy a tracking link; it starts automatically. Or use the tray menu (Track link from clipboard / Enter tracking link), or run `TaskbarETA.exe <link>`.
3. The pill shows time left and the status, and hides 5 seconds after the order/ride is finished.

- Click the pill to open the tracking page; right-click for the menu; drag it along the taskbar to move it.
- Food: notifications when the courier is on the way, ~2 minutes before arrival, and on delivery. Bolt gives a delivery
  window (e.g. 14:45-15:10): the timer counts to the start of the window, then to its end.
- Yango: counts down to pickup ("Car coming" + plate), shows "Car is here" with a notification (car + plate) when the
  driver is waiting, then counts down to your destination.
- Settings: `%APPDATA%\TaskbarETA\settings.ini`.

## Upgrading from Wolt Taskbar Timer
Starting TaskbarETA closes the old app, takes over its settings and position, and moves the "Start with Windows" entry
to TaskbarETA.exe. You can then delete WoltTaskbarTimer.exe.

## How it works
- Wolt: reads the order from the tracking page's server-rendered HTML; gifts use `consumer-api.wolt.com/order-tracking-api/.../track/gift/<code>`.
- Bolt Food: `POST deliveryuser.live.boltsvc.net/deliveryClient/public/getOrderByToken` with `{"token": ...}` (same as its share page).
- Yango: `POST yango.com/4.0/sharedroute/info` with `{"key": ...}` (same as its share page).
- Taskbar: like FluentFlyout's widget, a per-pixel-alpha window is created as a child of `Shell_TrayWnd`; if that's not
  possible it falls back to an always-on-top overlay.

## Build
Run `build.bat` (uses the csc.exe that ships with Windows; nothing to install).
