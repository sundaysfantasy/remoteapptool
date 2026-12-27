Fork of [kimmknight/remoteapptool](https://github.com/kimmknight/remoteapptool) 6.1.1.0. Setup guide (Romanian): GHID.md in the archive.

New in 6.8.1.0:
- Font smoothing (ClearType text in remote windows) is on in the recommended RDP options. Options you already saved are kept as they are; turn it on in RDP options > Display.
- RemoteApp Tray: Close session asks its question at once, without a list of programs, and the menu line shows only "Remote session open" or "disconnected". The list showed the processes of the session, most of them started by Windows itself, not what you had open; a service cannot see the windows of a session.

6.8.0.0:
- RemoteApp Guest is now a Windows service in the VM (LocalSystem, starts with Windows, also with nobody signed in). RemoteApp Tray asks it directly over the network on TCP port 47631; no Remote Desktop connection is opened for it any more and the drives of the host are no longer needed. The connection is encrypted and signed, and the service answers only a client that signs in with a Windows account of the VM (the user and password saved in RemoteApp Tray). It only reads. The firewall rule is limited to the service program. The way through Remote Desktop of 6.7.0.0 is removed, together with its hidden RemoteApp entry.
- RemoteApp Tool: when it starts and something on the computer is not set as remote apps need, it shows the changes with a switch and an explanation each. Apply makes the ones left on; the ones switched off are not offered again and stay in Host Options > Health check. It asks whether to restart Windows when a change needs it. This replaces opening Host Options by itself on a new computer. It also appears after a new version that brings something to change, for example the service to update.
- Host Options, Health check: new rows RemoteApp Guest service (install, update, remove), Administrator prompts and Language bar. Disconnected sessions that are never ended now count as something to fix (2 hours recommended).
- RemoteApp Tray: the state of each VM in the menu is live (asked every 30 seconds): what needs attention in the VM, whether a remote session is open and how many programs run in it, or the exact reason the VM could not be asked and what to do. After the VM refuses the saved user and password it is not asked again until they are changed, so the account in the VM is not locked.
- RemoteApp Tray: Refresh apps reads the list from the service and asks for the credentials when none are saved. Close session lists the programs running in the remote session (process names, not window titles).

6.7.0.0:
- New program in the archive: RemoteApp Guest.exe. It runs in the VM without a window, started by RemoteApp Tray as a RemoteApp, and reports the programs of the Start Menu, the open windows and the state of the VM into a folder of the host through the redirected drives. It changes nothing in the VM. Keep it in the folder of RemoteApp Tool.exe (unpack the whole archive) and save Host Options once with this version.
- RemoteApp Tray: Add VM and Refresh apps. The tray reads the programs of the VM, you tick the ones you want, and it writes their .rdp files and icons itself, in a subfolder per VM of the apps folder. These programs start by their path in the VM and need "Allow any program" in Host Options; nothing has to be published in RemoteApp Tool. RDP options per VM are edited on the host; Remove VM deletes the entries made from the list. .rdp files you put in the apps folder yourself keep working and are not touched.
- RemoteApp Tray: the menu has one section per VM with online/offline (the Remote Desktop port, checked every 30 seconds in the background), icons next to the apps, and a "VM settings" submenu (Refresh apps, RDP options, credentials, Remove VM). A VM that did not answer the last check gets a question before connecting. Saved credentials moved into "VM settings".
- RemoteApp Tray: Close session lists the windows open in the session before it asks, on a VM where RemoteApp Guest has answered before. A line under the VM name shows what the last report found not in order (Host Options never saved, wrapper off, RemoteApp limit set, older RemoteApp Tool).
- Host Options: new "Health check" at the top. It reads the real state of the computer and has a Fix button per row: Remote Desktop, RemoteApp Tray entries, RDP wrapper, One session per user, session time limits, graphics adapter, Remote Desktop service recovery (restart on failure), sleep and hibernation, network adapter power saving, Microsoft Defender exclusion for the wrapper folder, and an optional "Keep version" that keeps Windows on the installed feature version (monthly updates still come). "Apply all" saves the recommended settings and fixes the rows; the wrapper and the Windows version stay as they are.
- RemoteApp Tool opens Host Options by itself on a computer where it was never saved.
- Create Client Connection: the .ico file is always written next to the .rdp file, so RemoteApp Tray shows the icon.

6.6.2.0:
- Host Options: new "Use the graphics adapter in remote sessions" (policy bEnumerateHWBeforeSW), on in the recommended settings. Remote sessions then draw with the graphics adapter instead of the Microsoft Basic Render Driver. On a computer where Host Options was already saved it is shown as it is set there; turn it on and save.

6.6.1.0:
- MSI installer: the shortcut tag is left out when its box is not ticked.
- Create Client Connection: an icon index outside the icons of the file no longer stops the creation; the first icon is used.
- RemoteApp Tray: names with "&" are shown correctly in the menu; an apps folder that cannot be read is reported as such instead of "No .rdp files".
- Removing unused file type associations skips registry keys that cannot be opened.
- Host Options: "Allow any program" no longer says "Not recommended". Website links and README point to this fork.

6.6.0.2:
- RemoteApp Tray: "Close session" for each VM logs off the remote session on it (logoff.exe run as a RemoteApp), after a confirmation. Needs Host Options > RemoteApp Tray entries saved once with this version in the VM.

6.6.0.1:
- Host Options: "Log off RemoteApp sessions after" is no longer recommended (Not configured). In a test on Windows 11 26200, with 30 seconds it also logged off sessions cut off with TIA Portal or cmd open, 30 seconds after the connection was lost. Only "End disconnected sessions after" (2 hours) remains recommended. Computers saved with the earlier recommendations show the new values with a note; press Save to write them.

6.6.0.0:
- Host Options, time limits: new "Log off RemoteApp sessions after" (30 seconds recommended), which applies only after the last remote app was closed. "End disconnected sessions after" is now recommended at 2 hours, so a session cut off with apps open is no longer ended after 30 seconds with its unsaved work. Computers saved with the earlier recommendation show the new values with a note; they are written on Save.
- Host Options, RDP wrapper: 'One session per user' follows the wrapper (off with it, on without it). Switching the wrapper restarts the related services as the rdprrap installer does, and puts the previous DLL back if the Remote Desktop service does not start. The status shows the termsrv.dll version and warns when the rdprrap installer has the wrapper saved as the original DLL.
- Host Options: new "Up to 60 frames per second" (DWMFRAMEINTERVAL), applied after a restart.
- RemoteApp Tray: tells you once when the classic connection dialog setting is gone from the computer.
- Guide: wrapper compatibility check, safe order for updating rdprrap, new recommended values.

6.5.4.0:
- RDP options: Clipboard, Printers, Serial (COM) ports, Plug and Play devices and Use all monitors are always written to the .rdp file with the value shown in the window. Before, a value equal to the default of the window was left out, and for these five the Microsoft documentation lists another default. Effect on new .rdp files: Plug and Play devices is written as none unless you set it.
- RDP options: Server authentication and Expand working directory on host now show the default of the Microsoft documentation (Not required, On); nothing changes in the file unless you change them.
- RDP options: Windows key combinations has the value for remote apps (In the remote app when it has focus, keyboardhook 3).
- Create Client Connection: the alternate server address follows the server address until you set another one, and is written to the .rdp file only when it differs.
- New/Properties of a RemoteApp: Browse fills the path and the fields still empty; what you typed stays.

6.5.3.0:
- Settings are kept in %APPDATA%\RemoteApp Tool\settings.xml, independent of the program folder and version (before, each new version or folder started from the defaults). The settings of the earlier version are taken over on the first start; its user.config files are left in place.
- A new install, and an install that still had the old default RDP option list, uses the recommended options (LAN connection type, no network detection, no credential prompt on every connection). .rdp files created earlier are not changed: create them again.
- Create Client Connection: Save writes the settings at once; RDP options with everything reset stay empty after a restart.
- File > Exit saves the settings like closing the window does.
- RemoteApp names: a blank name is refused; names that differ only in letter case or surrounding spaces count as the same application (no silent overwrite); rename writes the new entry before removing the old one.
- File type associations: an icon value without an index, or with a comma in the path, no longer breaks the application list.
- Host Options: the window stays open and reports the error when the settings could not be saved.
- RemoteApp Tray: with Start with Windows on, the entry follows the copy started last, so a new version in another folder replaces the old one at the next sign-in.
- Automated tests run before every release.

6.5.2.0:
- RDP options: recommended defaults now set the connection type to LAN and turn off network type detection (connection type:i:6, networkautodetect:i:0), for lower input lag with a VM on the same computer. Used for new installs, by Reset and by Recommended.

6.5.1.0:
- Host Options: recommended settings are preselected the first time on a computer (written on Save), and a Recommended button brings them back. "30 seconds" added to the session time limits.

6.5.0.0:
- RemoteApp Tray: removed connection state, Disconnect, Disconnect all and Log off; the menu lists apps, File Explorer, Full desktop and saved credentials per VM, and opens without delay.
- Host Options: "RemoteApp Tray entries" publishes only the File Explorer entry and removes the Log off and Disconnect entries of earlier versions.

6.4.0.0:
- RemoteApp Tray: connection state per VM from the TCP connections of mstsc.exe (mstsc can serve every connection from one mstsc.exe -Embedding process, so the command line no longer tells the host).
- Disconnect now closes only the chosen VM, by running tsdiscon.exe in its session; new Disconnect all closes every connection.
- Host Options: "RemoteApp Tray entries" also publishes the hidden Disconnect entry (save Host Options again in each VM).

6.3.6.0:
- RemoteApp Tray: Full desktop opens full screen again, and without the RemoteApp shell (alternate shell) taken from the app .rdp file.

6.3.5.0:
- RemoteApp Tray: starting it while another copy is running (for example an older version started with Windows) closes the other copy, so a new version takes effect without signing out.

6.3.4.0:
- RemoteApp Tray: Full desktop opens in a window (70% of the screen); the remote resolution follows the window when it is resized.
- File Explorer entry always opens This PC (save Host Options in the VM again to update the entry).

6.3.3.0:
- RemoteApp Tray: "Show icon on the taskbar" (on by default) keeps the icon next to the clock instead of the hidden icons menu.

6.3.2.0:
- RemoteApp Tray: File Explorer (as a RemoteApp) and Full desktop for each VM, using the settings of an existing .rdp file for that VM.
- Host Options: "RemoteApp Tray entries" publishes the hidden Log off and File Explorer entries.

6.3.1.0:
- Settings windows scale with the screen DPI; titles and switches are no longer cut off.
- Host Options: the device redirection policy is shown only when one is set on the VM, with a switch to remove it, so clipboard, drives and other devices are set in one place: the RDP options of each .rdp file.

6.3.0.0:
- RemoteApp Tray (runs on the client): launches the .rdp files from a folder, shows the sessions per host with Disconnect and Log off, saves credentials in Windows Credential Manager, starts with Windows, and can switch the Remote Desktop connection dialog back to the pre-April 2026 behaviour (redirections as set in the .rdp file).
- Host Options: RDP Wrapper status and switch (TermService ServiceDll), link to rdprrap; log off entry for RemoteApp Tray; UAC prompts on the normal desktop so they are visible in remote apps; hide the language bar.
- Recommended RDP options no longer force a credential prompt.

6.2.1.0:
- Host Options: "One session per user" switch (fSingleSessionPerUser). An RDP or RemoteApp connection of the same user takes over the existing session, including the console session.

6.2.0.0:
- New RDP Options window: settings grouped by category (Display, Redirection, Audio, Session, Sign-in and security, Performance), switches and drop-down lists instead of raw values, search, and a "Changed" view. Changed settings are marked.
- Removed RDP options that have no effect on RemoteApp connections (desktop size, screen mode, wallpaper, connection bar, smart sizing, SuperPan, span monitors, console/admin session and similar).
- Cancel in RDP Options now discards the changes.
- New Host Options window with device redirection policy for the host (clipboard, drives, printers, COM ports, audio playback, audio recording, Plug and Play devices), which overrides what the .rdp files ask for, and session time limits as preset durations.

Security and bug fixes (since 6.1.2.0):
- rdpsign.exe is taken from System32 first; a copy next to RemoteApp Tool can no longer override it while the tool runs elevated.
- reg.exe (backup) is started by its full System32 path.
- Removed the committed ClickOnce temporary signing key.
- RD Gateway "attempt direct" option is applied only when checked.
- RDP signing waits for rdpsign.exe and reports failures.
- MSI creation reports candle/light errors instead of crashing.
- Icons load from paths with non-ASCII characters; native icon handles are freed.
- Certificate list no longer contains empty entries.

Requires .NET Framework 4.0 or later. Download the zip, extract and run `RemoteApp Tool.exe`.
