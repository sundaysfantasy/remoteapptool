Fork of [kimmknight/remoteapptool](https://github.com/kimmknight/remoteapptool) 6.1.1.0 with security and bug fixes.

Security:
- rdpsign.exe is taken from System32 first; a copy next to RemoteApp Tool can no longer override it while the tool runs elevated.
- reg.exe (backup) is started by its full System32 path.
- Removed the committed ClickOnce temporary signing key.

Fixes:
- RD Gateway "attempt direct" option is applied only when checked.
- RDP signing waits for rdpsign.exe and reports failures.
- MSI creation reports candle/light errors instead of crashing.
- Icons load from paths with non-ASCII characters; native icon handles are freed.
- Certificate list no longer contains empty entries.

Requires .NET Framework 4.0 or later. Download the zip, extract and run `RemoteApp Tool.exe`.
