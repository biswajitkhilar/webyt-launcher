Fixes the per-user update path for WebYT Launcher, including Windows Installer errors 1603 and 1925 caused by an all-users request. The MSI normalizes the installation scope before looking for an older version. Future update attempts save a local installer diagnostic log.

Includes the 0.2.0 tray controls, transfer limits, notifications, activity history and signature checks.

If updating from 0.1.1 fails, close WebYT Launcher, run this signed MSI directly and reopen it from Start. No uninstall is needed.
