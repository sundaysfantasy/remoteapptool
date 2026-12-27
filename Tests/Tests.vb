Imports System.IO
Imports Microsoft.Win32
Imports RemoteAppLib

' Same company as RemoteApp Tool, so the user.config path of .NET can be compared
<Assembly: Reflection.AssemblyCompany("kimmknight, MrBrianGale, wk6768, danielb7390")>
<Assembly: Reflection.AssemblyVersion("1.2.3.4")>

''' <summary>
''' Tests of the parts of RemoteApp Tool that have no window. Run Tests.exe;
''' exit code 0 = all passed. The registry tests write only under
''' HKLM\SOFTWARE\RemoteApp Tool Tests and need administrator rights.
''' --skip-registry leaves out the tests that use the libraries of the program,
''' which need the Visual Basic runtime of the .NET Framework (not present in Mono).
''' </summary>
Module TestProgram

    Private Failed As Integer = 0
    Private Passed As Integer = 0

    Private Sub Check(condition As Boolean, what As String)
        If condition Then
            Passed += 1
        Else
            Failed += 1
            Console.WriteLine("FAIL: " & what)
        End If
    End Sub

    Private Sub CheckEqual(expected As String, actual As String, what As String)
        Check(String.Equals(expected, actual, StringComparison.Ordinal), what & " (expected [" & expected & "], got [" & actual & "])")
    End Sub

    Private Sub Group(name As String, body As Action)
        Console.WriteLine("== " & name)
        Try
            body()
        Catch ex As Exception
            Failed += 1
            Console.WriteLine("FAIL: " & name & " stopped: " & ex.ToString())
        End Try
    End Sub

    Function Main(args As String()) As Integer
        Group("RDP options", AddressOf RdpOptionsTests)
        Group("Settings file", AddressOf SettingsFileTests)
        Group("Settings provider", AddressOf SettingsProviderTests)
        Group("Icon value", AddressOf IconValueTests)
        Group("Host rules", AddressOf HostRulesTests)
        Group("Host health", AddressOf HostHealthTests)
        Group("Guest report", AddressOf GuestDataTests)
        Group("Tray .rdp builder", AddressOf RdpBuilderTests)
        If Environment.OSVersion.Platform = PlatformID.Win32NT Then Group("user.config path of .NET", AddressOf UserConfigPathTests)
        If Array.IndexOf(args, "--skip-registry") >= 0 Then
            Console.WriteLine("== .rdp file, Registry: skipped")
        Else
            Group(".rdp file", AddressOf RdpFileTests)
            Group("Registry", AddressOf RegistryTests)
        End If
        If Array.IndexOf(args, "--system-changes") >= 0 Then Group("Host system", AddressOf HostSystemTests)
        Dim guestIndex = Array.IndexOf(args, "--guest-report")
        If guestIndex >= 0 AndAlso guestIndex + 1 < args.Length Then
            Dim guestFolder = args(guestIndex + 1)
            Group("Guest program", Sub() GuestReportFileTests(guestFolder))
        End If
        Console.WriteLine(Passed & " passed, " & Failed & " failed")
        Return If(Failed = 0, 0, 1)
    End Function

#Region "RDP options"

    Private Const CrLf As String = ChrW(13) & ChrW(10)

    Private ReadOnly LegacyLines As String() = {
        "disableremoteappcapscheck|disableremoteappcapscheck|i|1",
        "drivestoredirect|drivestoredirect|s|*",
        "prompt_for_credentials|prompt for credentials|i|1",
        "promptcredentialonce|promptcredentialonce|i|0",
        "redirectcomports|redirectcomports|i|1",
        "span_monitors|span monitors|i|1",
        "use_multimon|use multimon|i|1"
    }

    Private Const AlwaysWritten As String = "redirectclipboard:i:1" & CrLf & "redirectprinters:i:1" & CrLf & "redirectcomports:i:0" & CrLf & "devicestoredirect:s:" & CrLf & "use multimon:i:0"

    Private Function RdpLines(rows As String(,)) As List(Of String)
        Return New List(Of String)(RdpOptionsStore.ToRdpLines(rows).Split(New String() {CrLf}, StringSplitOptions.None))
    End Function

    Private Function Find(rows As String(,), rdpName As String) As String
        For r = 0 To RdpOptionsStore.RowCount(rows) - 1
            If rows(r, 1) = rdpName Then Return rows(r, 3)
        Next
        Return Nothing
    End Function

    Private Sub RdpOptionsTests()
        ' B1: nothing saved = recommended options, with LAN and without the credential prompt
        For Each empty In New String() {Nothing, "", "   ", CrLf}
            Dim rows = RdpOptionsStore.Parse(empty)
            CheckEqual("6", RdpOptionsStore.RowCount(rows).ToString(), "empty text gives the recommended rows")
            CheckEqual("6", Find(rows, "connection type"), "recommended has connection type 6")
            CheckEqual("0", Find(rows, "networkautodetect"), "recommended has networkautodetect 0")
            Check(Find(rows, "prompt for credentials") Is Nothing, "recommended has no prompt for credentials")
        Next

        ' B8: zero rows survive a save and a load
        Dim none = RdpOptionsStore.Parse(RdpOptionsStore.NoneMarker)
        CheckEqual("0", RdpOptionsStore.RowCount(none).ToString(), "(none) gives zero rows")
        CheckEqual("(none)", RdpOptionsStore.Serialize(none), "zero rows are saved as (none)")
        CheckEqual("(none)", RdpOptionsStore.Serialize(New String(,) {{}}), "an array without columns is saved as (none)")
        CheckEqual("(none)", RdpOptionsStore.Serialize(Nothing), "Nothing is saved as (none)")
        Dim editorEmpty(-1, 3) As String
        CheckEqual("(none)", RdpOptionsStore.Serialize(editorEmpty), "the empty result of the options window is saved as (none)")
        CheckEqual("0", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(RdpOptionsStore.Serialize(editorEmpty))).ToString(), "zero rows round trip")
        CheckEqual(AlwaysWritten, RdpOptionsStore.ToRdpLines(none), "zero rows give only the always written options")
        CheckEqual(AlwaysWritten, RdpOptionsStore.ToRdpLines(New String(,) {{}}), "an array without columns gives only the always written options")

        ' Round trip, both kinds of line ends, a value with the separator in it
        Dim custom = "audiomode|audiomode|i|2" & CrLf & "x|shell working directory|s|C:\a|b"
        Dim parsed = RdpOptionsStore.Parse(custom)
        CheckEqual("2", RdpOptionsStore.RowCount(parsed).ToString(), "two rows parsed")
        CheckEqual("C:\a|b", Find(parsed, "shell working directory"), "a value keeps its | character")
        CheckEqual(custom, RdpOptionsStore.Serialize(parsed), "rows round trip")
        CheckEqual("2", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(custom.Replace(CrLf, ChrW(10)))).ToString(), "rows separated by LF only are read")
        CheckEqual("audiomode:i:2" & CrLf & "shell working directory:s:C:\a|b" & CrLf & AlwaysWritten, RdpOptionsStore.ToRdpLines(parsed), ".rdp lines")

        ' B6: an option switched off is in the file, whatever the default of the client is
        Dim comOff = RdpLines(RdpOptionsStore.Parse("redirectcomports|redirectcomports|i|0"))
        Check(comOff.Contains("redirectcomports:i:0"), "COM ports off is written")
        Dim clipOff = RdpLines(RdpOptionsStore.Parse("redirectclipboard|redirectclipboard|i|0"))
        Check(clipOff.Contains("redirectclipboard:i:0"), "clipboard off is written")
        Check(Not clipOff.Contains("redirectclipboard:i:1"), "clipboard is written once")
        Check(clipOff.Contains("redirectprinters:i:1"), "an unchanged option is written with the value shown")
        CheckEqual("5", clipOff.Count.ToString(), "five always written options")
        Dim upper = RdpLines(RdpOptionsStore.Parse("x|Use Multimon|i|1"))
        CheckEqual("5", upper.Count.ToString(), "an option is not written twice when its name differs in letter case")

        ' The recommended options in the file
        Dim recommendedLines = RdpLines(RdpOptionsStore.Recommended())
        CheckEqual("9", recommendedLines.Count.ToString(), "recommended: six options and three always written ones")
        For Each expected In New String() {"disableremoteappcapscheck:i:1", "drivestoredirect:s:*", "redirectcomports:i:1", "use multimon:i:1",
                                           "connection type:i:6", "networkautodetect:i:0", "redirectclipboard:i:1", "redirectprinters:i:1", "devicestoredirect:s:"}
            Check(recommendedLines.Contains(expected), "recommended .rdp has " & expected)
        Next
        For Each name In New String() {"redirectclipboard", "redirectprinters", "redirectcomports", "devicestoredirect", "use multimon"}
            Check(RdpOptionsStore.ExplicitDefault(name) IsNot Nothing, "always written: " & name)
        Next
        Check(RdpOptionsStore.ExplicitDefault("audiomode") Is Nothing, "audiomode is written only when changed")

        ' R5: the alternate address
        CheckEqual("", RdpAddress.AlternateToWrite("192.168.29.130", "192.168.29.130"), "same address is not written twice")
        CheckEqual("", RdpAddress.AlternateToWrite("VM11P", " vm11p "), "same name in another letter case is not written twice")
        CheckEqual("", RdpAddress.AlternateToWrite("VM11P", ""), "an empty alternate address is not written")
        CheckEqual("vm.example.com", RdpAddress.AlternateToWrite("192.168.29.130", " vm.example.com "), "another address is written")
        Check(RdpAddress.FollowsServer("", "VM11P", "VM11P"), "follows: empty")
        Check(RdpAddress.FollowsServer("192.168.29.130", "192.168.29.130", "VM11P"), "follows: equal to the server address")
        Check(RdpAddress.FollowsServer("vm11p", "192.168.29.130", "VM11P"), "follows: the computer name filled in automatically")
        Check(Not RdpAddress.FollowsServer("vm.example.com", "192.168.29.130", "VM11P"), "an address set by the user stays")
        CheckEqual("6", RdpOptionsStore.RowCount(RdpOptionsStore.Parse("not an option list")).ToString(), "text without valid rows gives the recommended rows")
        CheckEqual("1", RdpOptionsStore.RowCount(RdpOptionsStore.Parse("broken" & CrLf & "audiomode|audiomode|i|2")).ToString(), "invalid lines are skipped")

        ' The recommended list round trips and is not taken for the old default
        Dim recommendedText = RdpOptionsStore.Serialize(RdpOptionsStore.Recommended())
        CheckEqual("6", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(recommendedText)).ToString(), "recommended rows round trip")
        Check(Not RdpOptionsStore.IsLegacyDefault(recommendedText), "recommended list is not the old default")

        ' The old default list, as .NET saved it and as an XML reader returns it
        Dim legacy = String.Join(CrLf, LegacyLines)
        Check(RdpOptionsStore.IsLegacyDefault(legacy), "old default list recognised (CRLF)")
        Check(RdpOptionsStore.IsLegacyDefault(legacy.Replace(CrLf, ChrW(10))), "old default list recognised (LF)")
        Check(RdpOptionsStore.IsLegacyDefault(LegacyLines(2) & CrLf & LegacyLines(3) & CrLf & LegacyLines(1)), "old default list as saved by the options window recognised")
        Check(Not RdpOptionsStore.IsLegacyDefault(legacy & CrLf & "audiomode|audiomode|i|2"), "old list with an added option is kept")
        Check(Not RdpOptionsStore.IsLegacyDefault(legacy.Replace("drivestoredirect|s|*", "drivestoredirect|s|C:")), "old list with a changed value is kept")
        Check(Not RdpOptionsStore.IsLegacyDefault(LegacyLines(1)), "a single option of the old list is kept")
        Check(Not RdpOptionsStore.IsLegacyDefault(""), "empty text is not the old default")
        Check(Not RdpOptionsStore.IsLegacyDefault(RdpOptionsStore.NoneMarker), "(none) is not the old default")
    End Sub

#End Region

    ''' <summary>The whole .rdp text, put together as Create Client Connection does.</summary>
    Private Function RdpText(server As String, alternate As String, rows As String(,)) As List(Of String)
        Dim rdp As New RDPFileLib.RDPFile With {
            .full_address = server,
            .alternate_full_address = RdpAddress.AlternateToWrite(server, alternate),
            .server_port = 3389,
            .remoteapplicationname = "TIA Portal",
            .remoteapplicationprogram = "||TIA",
            .remoteapplicationmode = 1,
            .alternate_shell = "rdpinit.exe",
            .AdditionalOptions = RdpOptionsStore.ToRdpLines(rows)
        }
        Dim text As String = rdp.GetRDPstring()
        Return New List(Of String)(text.Split(New String() {CrLf}, StringSplitOptions.RemoveEmptyEntries))
    End Function

    Private Function PropertyName(line As String) As String
        Return line.Substring(0, line.IndexOf(":"c)).ToLowerInvariant()
    End Function

    Private Sub RdpFileTests()
        Dim lines = RdpText("192.168.29.130", "192.168.29.130", RdpOptionsStore.Recommended())
        Dim names As New List(Of String)
        For Each line In lines
            Check(Not names.Contains(PropertyName(line)), "property written once: " & line)
            names.Add(PropertyName(line))
        Next
        For Each expected In New String() {"full address:s:192.168.29.130", "remoteapplicationmode:i:1", "remoteapplicationprogram:s:||TIA", "alternate shell:s:rdpinit.exe",
                                           "connection type:i:6", "networkautodetect:i:0", "redirectclipboard:i:1", "drivestoredirect:s:*", "use multimon:i:1"}
            Check(lines.Contains(expected), ".rdp has " & expected)
        Next
        Check(Not names.Contains("alternate full address"), "R5: no alternate address when it is the server address")
        Check(Not names.Contains("prompt for credentials"), "no credential prompt line")

        lines = RdpText("192.168.29.130", "vm.example.com", RdpOptionsStore.Parse(RdpOptionsStore.NoneMarker))
        Check(lines.Contains("alternate full address:s:vm.example.com"), "R5: another alternate address is written")
        Check(lines.Contains("redirectcomports:i:0"), "B6: without options, COM ports are written as off")
        Check(lines.Contains("use multimon:i:0"), "B6: without options, all monitors is written as off")
    End Sub

    ''' <summary>Stands in for the Windows services; records what was asked of it.</summary>
    Private Class FakeServices
        Implements HostRules.IServiceControl

        Public Running As New List(Of String)
        Public Dll As String
        Public Log As New List(Of String)
        ''' <summary>DLLs with which the Remote Desktop service does not start.</summary>
        Public BadDlls As New List(Of String)
        Public FailStop As Boolean

        Public Function IsRunning(serviceName As String) As Boolean Implements HostRules.IServiceControl.IsRunning
            If serviceName = "Missing" Then Throw New InvalidOperationException("no such service")
            Return Running.Contains(serviceName)
        End Function

        Public Sub StopService(serviceName As String) Implements HostRules.IServiceControl.StopService
            If FailStop AndAlso serviceName = HostRules.TermService Then Throw New TimeoutException("stop timed out")
            Log.Add("stop " & serviceName)
            Running.Remove(serviceName)
        End Sub

        Public Sub StartService(serviceName As String) Implements HostRules.IServiceControl.StartService
            If serviceName = HostRules.TermService AndAlso BadDlls.Contains(Dll) Then Throw New TimeoutException("start timed out")
            Log.Add("start " & serviceName & If(serviceName = HostRules.TermService, " with " & Dll, ""))
            If Not Running.Contains(serviceName) Then Running.Add(serviceName)
        End Sub

        Public Sub SetServiceDll(path As String) Implements HostRules.IServiceControl.SetServiceDll
            Dll = path
        End Sub
    End Class

    Private Function NewServices(dll As String, ParamArray running As String()) As FakeServices
        Dim services As New FakeServices
        services.Dll = dll
        services.Running.AddRange(running)
        Return services
    End Function

    Private Sub HostRulesTests()
        Const Original As String = "%SystemRoot%\System32\termsrv.dll"
        Const Wrapper As String = "C:\Program Files\RDP Wrapper\termwrap.dll"

        ' D2
        Check(HostRules.OneSessionRecommended(False), "without the wrapper: one session per user")
        Check(Not HostRules.OneSessionRecommended(True), "with the wrapper: separate sessions")

        ' R1: the limits of earlier versions are recognised, nothing else
        Check(HostRules.IsOldRecommendedLimits(30000, -1), "30 s for every disconnected session: recommended up to 6.5.4.0")
        Check(HostRules.IsOldRecommendedLimits(7200000, 30000), "30 s RemoteApp limit with 2 hours: recommended by 6.6.0.0")
        Check(Not HostRules.IsOldRecommendedLimits(30000, 30000), "30 s for both was set on purpose")
        Check(Not HostRules.IsOldRecommendedLimits(7200000, -1), "the new limits are left alone")
        Check(Not HostRules.IsOldRecommendedLimits(-1, -1), "no limits are left alone")
        CheckEqual("-1", HostRules.RecommendedRemoteAppLogoffMs.ToString(), "RemoteApp limit not configured")
        Check(HostRules.LimitsNeedReplacing(1, 7200000, 30000), "limits saved by 6.6.0.0 are replaced")
        Check(HostRules.LimitsNeedReplacing(1, 30000, -1), "limits saved by older versions are replaced")
        Check(Not HostRules.LimitsNeedReplacing(HostRules.CurrentSavedLevel, 7200000, 30000), "the same limits saved with this version are the user's choice")
        Check(Not HostRules.LimitsNeedReplacing(0, 30000, -1), "never saved: the recommended settings are used instead")
        Check(Not HostRules.LimitsNeedReplacing(1, 3600000, -1), "other limits are left alone")
        CheckEqual("7200000", HostRules.RecommendedDisconnectedMs.ToString(), "disconnected limit 2 h")
        CheckEqual("15", HostRules.FrameInterval60Fps.ToString(), "DWMFRAMEINTERVAL for 60 frames per second")

        ' R7
        Check(HostRules.OriginalDllIsWrapper(Wrapper, "C:\Program Files\RDP Wrapper"), "saved original DLL in the wrapper folder")
        Check(HostRules.OriginalDllIsWrapper("c:\program files\rdp wrapper\termwrap.dll", "C:\Program Files\RDP Wrapper\"), "letter case and trailing backslash")
        Check(Not HostRules.OriginalDllIsWrapper("C:\WINDOWS\System32\termsrv.dll", "C:\Program Files\RDP Wrapper"), "saved original DLL of Windows")
        Check(Not HostRules.OriginalDllIsWrapper("", "C:\Program Files\RDP Wrapper"), "no saved DLL")
        Check(HostRules.IsWrapperDll(Wrapper), "wrapper DLL")
        Check(Not HostRules.IsWrapperDll(Original), "termsrv.dll is not the wrapper")
        Check(Not HostRules.IsWrapperDll("C:\WINDOWS\System32\TermSrv.dll"), "termsrv.dll in another letter case")
        Check(Not HostRules.IsWrapperDll(""), "no value is not the wrapper")

        ' R2: normal switch; the services that were running run again, in the order of the rdprrap installer
        Dim s = NewServices(Original, HostRules.TermService, "UmRdpService", "SessionEnv")
        Dim result = HostRules.SwitchServiceDll(s, Wrapper, Original)
        CheckEqual("Switched", result.Outcome.ToString(), "switch to the wrapper")
        CheckEqual(Wrapper, s.Dll, "the wrapper DLL is set")
        CheckEqual("stop UmRdpService;stop SessionEnv;stop TermService;start TermService with " & Wrapper & ";start UmRdpService;start SessionEnv", String.Join(";", s.Log.ToArray()), "order of the restart")

        ' A sibling that was stopped stays stopped
        s = NewServices(Original, HostRules.TermService, "UmRdpService")
        result = HostRules.SwitchServiceDll(s, Wrapper, Original)
        Check(Not s.Running.Contains("SessionEnv"), "a service that was stopped is not started")
        Check(s.Running.Contains("UmRdpService") AndAlso s.Running.Contains(HostRules.TermService), "the others run")

        ' R2: the service does not start with the wrapper -> previous DLL back, service and siblings running
        s = NewServices(Original, HostRules.TermService, "UmRdpService", "SessionEnv")
        s.BadDlls.Add(Wrapper)
        result = HostRules.SwitchServiceDll(s, Wrapper, Original)
        CheckEqual("RolledBack", result.Outcome.ToString(), "failed start is rolled back")
        CheckEqual(Original, s.Dll, "the previous DLL is put back")
        Check(s.Running.Contains(HostRules.TermService), "the Remote Desktop service runs after the rollback")
        Check(s.Running.Contains("UmRdpService") AndAlso s.Running.Contains("SessionEnv"), "the siblings run after the rollback")
        Check(result.Message <> "", "the rollback is reported")

        ' The rollback keeps the DLL that was really in use, not a fixed one
        s = NewServices(Wrapper, HostRules.TermService)
        s.BadDlls.Add(Original)
        result = HostRules.SwitchServiceDll(s, Original, Wrapper)
        CheckEqual("RolledBack", result.Outcome.ToString(), "switching the wrapper off is rolled back too")
        CheckEqual(Wrapper, s.Dll, "back to the wrapper that was working")

        ' Neither DLL starts
        s = NewServices(Original, HostRules.TermService, "UmRdpService")
        s.BadDlls.Add(Wrapper)
        s.BadDlls.Add(Original)
        result = HostRules.SwitchServiceDll(s, Wrapper, Original)
        CheckEqual("Failed", result.Outcome.ToString(), "both starts failed")
        CheckEqual(Original, s.Dll, "the previous DLL is left in place")
        Check(Not s.Running.Contains(HostRules.TermService), "the service is reported as not running")

        ' The service does not stop: nothing is changed
        s = NewServices(Original, HostRules.TermService, "UmRdpService")
        s.FailStop = True
        result = HostRules.SwitchServiceDll(s, Wrapper, Original)
        CheckEqual("Failed", result.Outcome.ToString(), "stop failed")
        CheckEqual(Original, s.Dll, "the DLL is not changed when the service does not stop")
        Check(s.Running.Contains("UmRdpService"), "the sibling is started again")
    End Sub

    Private Function FailureActions(count As Integer, firstType As Integer) As Byte()
        Dim bytes(20 + 8 * Math.Max(count, 1) - 1) As Byte
        BitConverter.GetBytes(86400).CopyTo(bytes, 0)
        BitConverter.GetBytes(count).CopyTo(bytes, 12)
        BitConverter.GetBytes(20).CopyTo(bytes, 16)
        BitConverter.GetBytes(firstType).CopyTo(bytes, 20)
        BitConverter.GetBytes(5000).CopyTo(bytes, 24)
        Return bytes
    End Function

    Private Sub CheckState(expected As HostHealth.HealthState, result As HostHealth.HealthResult, what As String)
        CheckEqual(expected.ToString(), result.State.ToString(), what)
        Check(result.Detail <> "", what & ": has a text")
    End Sub

    Private Sub HostHealthTests()
        Dim ok = HostHealth.HealthState.Ok, attention = HostHealth.HealthState.Attention, info = HostHealth.HealthState.Info
        Const Guest As String = "C:\Tools\RemoteApp Guest.exe"

        CheckState(ok, HostHealth.RemoteDesktop(0), "Remote Desktop allowed")
        CheckState(attention, HostHealth.RemoteDesktop(1), "Remote Desktop denied")
        CheckState(attention, HostHealth.RemoteDesktop(-1), "Remote Desktop value missing counts as denied")

        CheckState(ok, HostHealth.TrayEntries(True, True, True, Guest, "c:\tools\remoteapp guest.exe", True), "all tray entries present")
        CheckState(attention, HostHealth.TrayEntries(False, True, True, Guest, Guest, True), "allow any program off")
        CheckState(attention, HostHealth.TrayEntries(True, False, True, Guest, Guest, True), "File Explorer entry missing")
        CheckState(attention, HostHealth.TrayEntries(True, True, False, Guest, Guest, True), "Close session entry missing")
        CheckState(attention, HostHealth.TrayEntries(True, True, True, "", Guest, True), "guest entry missing")
        CheckState(attention, HostHealth.TrayEntries(True, True, True, "D:\Old\RemoteApp Guest.exe", Guest, True), "guest entry of another folder")
        Check(HostHealth.TrayEntries(True, True, True, "", Guest, False).Detail.Contains("unpack"), "missing guest program is named as the cause")

        CheckState(ok, HostHealth.Wrapper(True, True, "10.0.26100.1"), "wrapper active")
        CheckState(info, HostHealth.Wrapper(True, False, ""), "wrapper installed, off")
        CheckState(info, HostHealth.Wrapper(False, False, ""), "wrapper not installed")

        CheckState(ok, HostHealth.OneSession(True, False), "wrapper on, one session off")
        CheckState(ok, HostHealth.OneSession(False, True), "wrapper off, one session on")
        CheckState(attention, HostHealth.OneSession(True, True), "wrapper on, one session on")
        CheckState(attention, HostHealth.OneSession(False, False), "wrapper off, one session off")

        CheckState(ok, HostHealth.SessionLimits(7200000, -1), "2 hours, no RemoteApp limit")
        CheckState(attention, HostHealth.SessionLimits(7200000, 30000), "RemoteApp limit set")
        CheckState(attention, HostHealth.SessionLimits(30000, -1), "30 s for every disconnected session")
        CheckState(info, HostHealth.SessionLimits(-1, -1), "no limits")
        CheckState(info, HostHealth.SessionLimits(0, 0), "never")

        CheckState(ok, HostHealth.Graphics(1), "graphics policy on")
        CheckState(attention, HostHealth.Graphics(0), "graphics policy off")

        Check(HostHealth.RestartsOnFailure(FailureActions(3, 1)), "first action restart")
        Check(Not HostHealth.RestartsOnFailure(FailureActions(3, 0)), "first action none")
        Check(Not HostHealth.RestartsOnFailure(FailureActions(0, 1)), "no actions")
        Check(Not HostHealth.RestartsOnFailure(Nothing), "no value")
        Check(Not HostHealth.RestartsOnFailure(New Byte() {1, 2, 3}), "value too short")
        CheckState(ok, HostHealth.ServiceRecovery(FailureActions(3, 1)), "service recovery set")
        CheckState(attention, HostHealth.ServiceRecovery(Nothing), "service recovery not set")

        CheckState(ok, HostHealth.Sleep(0, 0), "never sleeps")
        CheckState(attention, HostHealth.Sleep(1800, 0), "sleeps after 30 minutes")
        Check(HostHealth.Sleep(1800, 0).Detail.Contains("30 minutes"), "sleep time shown in minutes")
        CheckState(attention, HostHealth.Sleep(0, 10800), "hibernates")
        CheckState(info, HostHealth.Sleep(-1, 0), "power plan not readable")

        CheckState(ok, HostHealth.NetworkPowerSaving(0), "no adapter with power saving")
        CheckState(attention, HostHealth.NetworkPowerSaving(1), "one adapter with power saving")
        CheckState(info, HostHealth.NetworkPowerSaving(-1), "adapters not readable")

        Const Folder As String = "C:\Program Files\RDP Wrapper"
        CheckState(ok, HostHealth.DefenderExclusion(Folder, New String() {"C:\Other", "c:\program files\rdp wrapper\"}), "wrapper folder excluded")
        CheckState(attention, HostHealth.DefenderExclusion(Folder, New String() {"C:\Other"}), "wrapper folder not excluded")
        CheckState(attention, HostHealth.DefenderExclusion(Folder, New String() {}), "no exclusions")
        CheckState(info, HostHealth.DefenderExclusion(Folder, Nothing), "Defender not available")
        CheckState(info, HostHealth.DefenderExclusion("", New String() {}), "wrapper not installed")

        CheckState(ok, HostHealth.VersionPin(True, "25H2", "25h2", False), "version kept")
        CheckState(info, HostHealth.VersionPin(False, "", "25H2", False), "version not kept is optional, not a fault")
        CheckState(info, HostHealth.VersionPin(True, "26H2", "25H2", False), "another target version")
        CheckState(info, HostHealth.VersionPin(False, "", "", False), "version not readable")
        CheckState(info, HostHealth.VersionPin(True, "25H2", "25H2", True), "server")
    End Sub

    Private Sub GuestDataTests()
        CheckEqual("\\tsclient\C\Users\me\AppData\Roaming\RemoteApp Tray\Exchange\1", GuestData.ToTsClientPath("c:\Users\me\AppData\Roaming\RemoteApp Tray\Exchange\1"), "local path seen from the VM")
        Check(GuestData.ToTsClientPath("\\server\share\x") Is Nothing, "a network path has no \\tsclient form")
        Check(GuestData.ToTsClientPath("") Is Nothing, "empty path")
        Check(GuestData.IsExchangeFolder("\\tsclient\C\Users\me\x"), "folder of the client")
        Check(GuestData.IsExchangeFolder("\\TSCLIENT\D\x"), "letter case")
        Check(Not GuestData.IsExchangeFolder("C:\Windows\Temp"), "a folder of the VM is refused")
        Check(Not GuestData.IsExchangeFolder("\\tsclient\C\x\..\..\y"), "a path with .. is refused")
        Check(Not GuestData.IsExchangeFolder("\\tsclient\"), "no folder")
        Check(Not GuestData.IsExchangeFolder(Nothing), "no path")

        CheckEqual("TIA Portal V20", GuestData.SafeFileName(" TIA Portal V20 "), "plain name")
        CheckEqual("A_B__C_ D", GuestData.SafeFileName("A/B\\C: D."), "characters not allowed in file names")
        CheckEqual("app", GuestData.SafeFileName("   "), "blank name")
        CheckEqual("80", GuestData.SafeFileName(New String("x"c, 200)).Length.ToString(), "long name is cut")

        Const Win As String = "C:\Windows"
        Check(GuestData.IsWantedShortcut("TIA Portal", "C:\Program Files\Siemens\Portal.exe", True, Win), "program")
        Check(Not GuestData.IsWantedShortcut("Manual", "C:\Docs\manual.pdf", True, Win), "document")
        Check(Not GuestData.IsWantedShortcut("Gone", "C:\Gone\gone.exe", False, Win), "missing target")
        Check(Not GuestData.IsWantedShortcut("Uninstall X", "C:\X\setup.exe", True, Win), "uninstaller by name")
        Check(Not GuestData.IsWantedShortcut("X", "C:\X\unins000.exe", True, Win), "uninstaller by file")
        Check(Not GuestData.IsWantedShortcut("Office", "c:\windows\Installer\{1}\icon.exe", True, Win), "advertised shortcut")
        Check(Not GuestData.IsWantedShortcut("Empty", "", False, Win), "no target")

        Dim tidy = GuestData.Tidy(New GuestApp() {
            New GuestApp With {.Name = "Zeta", .Path = "C:\z.exe"},
            New GuestApp With {.Name = "Alpha", .Path = "C:\a.exe"},
            New GuestApp With {.Name = "Alpha again", .Path = "c:\A.EXE"},
            New GuestApp With {.Name = "Alpha", .Path = "C:\a.exe", .Arguments = "/x"},
            New GuestApp With {.Name = "", .Path = "C:\Tools\noname.exe"}})
        CheckEqual("Alpha|Alpha (2)|noname|Zeta", String.Join("|", tidy.Select(Function(a) a.Name).ToArray()), "sorted, without repeats, names unique")

        Dim work = NewTempFolder()
        Try
            Dim report As New GuestReport
            report.State.MachineName = "VM11P"
            report.State.ToolVersion = "6.7.0.0"
            report.State.WrapperActive = "1"
            report.State.HostOptionsLevel = "2"
            report.State.RemoteAppLimitMs = "-1"
            report.Apps.Add(New GuestApp With {.Name = "A & B <1>", .Path = "C:\Program Files\A\a.exe", .Arguments = "-p ""x y""", .WorkingDirectory = "C:\Program Files\A", .IconFile = "A _ B _1_.png"})
            report.Apps.Add(New GuestApp With {.Name = "Plain", .Path = "C:\p.exe"})
            report.Windows.Add("Project1 - TIA Portal (Siemens.Automation.Portal)")
            Dim file = Path.Combine(work, GuestData.ReportFileName)
            GuestData.Save(report, file)
            GuestData.Save(report, file) ' a second report replaces the first
            Check(Not IO.File.Exists(file & ".tmp"), "no temporary report is left")
            Dim loaded = GuestData.Load(file)
            CheckEqual("VM11P|6.7.0.0|1|2|-1", loaded.State.MachineName & "|" & loaded.State.ToolVersion & "|" & loaded.State.WrapperActive & "|" & loaded.State.HostOptionsLevel & "|" & loaded.State.RemoteAppLimitMs, "state round trips")
            CheckEqual("2", loaded.Apps.Count.ToString(), "two apps")
            CheckEqual("A & B <1>|C:\Program Files\A\a.exe|-p ""x y""|C:\Program Files\A|A _ B _1_.png", loaded.Apps(0).Name & "|" & loaded.Apps(0).Path & "|" & loaded.Apps(0).Arguments & "|" & loaded.Apps(0).WorkingDirectory & "|" & loaded.Apps(0).IconFile, "app round trips")
            CheckEqual("Project1 - TIA Portal (Siemens.Automation.Portal)", loaded.Windows(0), "window round trips")
        Finally
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try

        Dim good As New GuestState With {.HostOptionsLevel = "2", .RemoteAppLimitMs = "-1", .WrapperActive = "1", .ToolVersion = "6.7.0.0"}
        CheckEqual("0", GuestData.StateProblems(good, "6.7.0.0").Count.ToString(), "a VM in order has nothing to report")
        CheckEqual("0", GuestData.StateProblems(New GuestState, "6.7.0.0").Count.ToString(), "values that could not be read are not reported as faults")
        CheckEqual("0", GuestData.StateProblems(Nothing, "6.7.0.0").Count.ToString(), "no state")
        Dim bad As New GuestState With {.HostOptionsLevel = "0", .RemoteAppLimitMs = "30000", .WrapperActive = "0", .ToolVersion = "6.6.2.0"}
        CheckEqual("4", GuestData.StateProblems(bad, "6.7.0.0").Count.ToString(), "never saved, limit set, wrapper off, older version")
        CheckEqual("0", GuestData.StateProblems(New GuestState With {.ToolVersion = "6.8.0.0"}, "6.7.0.0").Count.ToString(), "a newer tool in the VM is fine")
    End Sub

    Private Function CountOf(lines As List(Of String), propertyName As String) As Integer
        Return lines.Where(Function(x) x.ToLowerInvariant().StartsWith(propertyName.ToLowerInvariant() & ":")).Count()
    End Function

    Private Sub RdpBuilderTests()
        Dim host As String = Nothing
        Dim port As Integer
        RdpBuilder.SplitAddress(" VM11P ", host, port)
        CheckEqual("VM11P|3389", host & "|" & port, "address without a port")
        RdpBuilder.SplitAddress("192.168.29.130:3390", host, port)
        CheckEqual("192.168.29.130|3390", host & "|" & port, "address with a port")
        RdpBuilder.SplitAddress("vm:abc", host, port)
        CheckEqual("vm:abc|3389", host & "|" & port, "text after the colon that is not a port")
        RdpBuilder.SplitAddress("fe80::1", host, port)
        CheckEqual("fe80::1|3389", host & "|" & port, "an IPv6 address is taken whole")
        RdpBuilder.SplitAddress(Nothing, host, port)
        CheckEqual("|3389", host & "|" & port, "no address")

        Dim options = RdpOptionsStore.Recommended()
        Dim app As New GuestApp With {.Name = "TIA Portal V20", .Path = "C:\Program Files\Siemens\Automation\Portal V20\Bin\Siemens.Automation.Portal.exe",
                                      .Arguments = " /x ", .WorkingDirectory = "C:\Program Files\Siemens"}
        Dim lines = RdpBuilder.AppLines("vm11p", 3389, app, options)
        Dim names As New List(Of String)
        For Each line In lines
            Dim name = PropertyName(line)
            Check(Not names.Contains(name), "tray .rdp: property written once: " & line)
            names.Add(name)
        Next
        For Each expected In New String() {"full address:s:vm11p", "alternate shell:s:rdpinit.exe", "remoteapplicationmode:i:1",
                                           "remoteapplicationprogram:s:C:\Program Files\Siemens\Automation\Portal V20\Bin\Siemens.Automation.Portal.exe",
                                           "remoteapplicationname:s:TIA Portal V20", "remoteapplicationcmdline:s:/x",
                                           "shell working directory:s:C:\Program Files\Siemens", "connection type:i:6",
                                           "drivestoredirect:s:*", "redirectclipboard:i:1", "disableremoteappcapscheck:i:1"}
            Check(lines.Contains(expected), "tray .rdp has " & expected)
        Next
        CheckEqual("0", CountOf(lines, "server port").ToString(), "default port is not written")
        CheckEqual("1", CountOf(RdpBuilder.AppLines("vm", 3390, app, options), "server port").ToString(), "another port is written")
        Check(RdpBuilder.AppLines("vm", 3390, app, options).Contains("server port:i:3390"), "port value")

        ' A program without arguments or folder; no options at all
        Dim plain = RdpBuilder.AppLines("vm", 3389, New GuestApp With {.Name = "Calc", .Path = "C:\Windows\System32\calc.exe"}, RdpOptionsStore.Parse(RdpOptionsStore.NoneMarker))
        CheckEqual("0", CountOf(plain, "remoteapplicationcmdline").ToString(), "no arguments line without arguments")
        CheckEqual("0", CountOf(plain, "shell working directory").ToString(), "no folder line without a folder")
        Check(plain.Contains("disableremoteappcapscheck:i:1"), "the capability check is skipped even without options")
        Check(plain.Contains("redirectclipboard:i:1"), "the always written options are there")

        ' A working directory set in the options of the VM wins over the one of the shortcut
        Dim withFolder = RdpBuilder.AppLines("vm", 3389, app, RdpOptionsStore.Parse("x|shell working directory|s|D:\Work"))
        CheckEqual("1", CountOf(withFolder, "shell working directory").ToString(), "one working directory")
        Check(withFolder.Contains("shell working directory:s:D:\Work"), "the working directory of the options is kept")

        ' The connection that starts RemoteApp Guest
        Dim base As New List(Of String) From {"full address:s:vm", "alternate shell:s:rdpinit.exe", "drivestoredirect:s:", "remoteapplicationprogram:s:||TIA",
                                              "remoteapplicationname:s:TIA", "remoteapplicationcmdline:s:old", "prompt for credentials:i:0"}
        Dim guest = RdpBuilder.GuestLines(base, "inventory", "\\tsclient\C\Users\me\AppData\Roaming\RemoteApp Tray\Exchange\1")
        Check(guest.Contains("remoteapplicationprogram:s:||RemoteAppToolGuest"), "guest: published name")
        Check(guest.Contains("remoteapplicationcmdline:s:inventory ""\\tsclient\C\Users\me\AppData\Roaming\RemoteApp Tray\Exchange\1"""), "guest: command and quoted folder")
        Check(guest.Contains("drivestoredirect:s:*"), "guest: drives are redirected")
        CheckEqual("1", CountOf(guest, "drivestoredirect").ToString(), "guest: one drives line")
        CheckEqual("1", CountOf(guest, "remoteapplicationprogram").ToString(), "guest: one program line")
        CheckEqual("1", CountOf(guest, "remoteapplicationcmdline").ToString(), "guest: one arguments line")
        Check(guest.Contains("prompt for credentials:i:0"), "guest: the other lines are kept")
        CheckEqual("7", base.Count.ToString(), "guest: the lines given are not changed")
    End Sub

    ''' <summary>
    ''' The parts of the Host Options health check that talk to Windows, run for real. They change
    ''' the power plan, the recovery of the Remote Desktop service, the Windows Update target and
    ''' the Microsoft Defender exclusions of the computer, so they run only with --system-changes
    ''' (the build server, which is thrown away after the run).
    ''' </summary>
    Private Sub HostSystemTests()
        Dim standby, hibernate As Integer
        HostSystem.ReadSleep(standby, hibernate)
        Console.WriteLine("   sleep before: standby=" & standby & " hibernate=" & hibernate)
        Check(standby >= 0 AndAlso hibernate >= 0, "the power plan can be read")
        ' Start from a computer that does sleep, so the fix has something to change
        Dim system32 = Environment.SystemDirectory
        HostSystem.RunHidden(IO.Path.Combine(system32, "powercfg.exe"), "/change standby-timeout-ac 30")
        HostSystem.ReadSleep(standby, hibernate)
        Console.WriteLine("   sleep set for the test: standby=" & standby & " hibernate=" & hibernate)
        CheckEqual("1800", standby.ToString(), "a sleep time set with powercfg is read back in seconds")
        CheckEqual("Attention", HostHealth.Sleep(standby, hibernate).State.ToString(), "sleep row asks for attention while the computer sleeps")
        HostSystem.NeverSleep()
        HostSystem.ReadSleep(standby, hibernate)
        CheckEqual("0|0", standby & "|" & hibernate, "after the fix the computer never sleeps or hibernates")
        CheckEqual("Ok", HostHealth.Sleep(standby, hibernate).State.ToString(), "sleep row is OK after the fix")

        Console.WriteLine("   service recovery before: " & HostHealth.RestartsOnFailure(HostSystem.ReadFailureActions()))
        ' Start from a service without recovery actions
        Dim cleared = HostSystem.RunHidden(IO.Path.Combine(system32, "sc.exe"), "failure TermService reset= 0 actions= " & ChrW(34) & ChrW(34))
        Console.WriteLine("   recovery cleared for the test: exit " & cleared.ExitCode & ", restarts=" & HostHealth.RestartsOnFailure(HostSystem.ReadFailureActions()))
        Check(Not HostHealth.RestartsOnFailure(HostSystem.ReadFailureActions()), "a service without recovery actions is seen as such")
        HostSystem.SetServiceRecovery()
        Check(HostHealth.RestartsOnFailure(HostSystem.ReadFailureActions()), "after the fix the Remote Desktop service restarts on failure")

        Dim version = HostSystem.ReadWindowsVersion()
        Console.WriteLine("   Windows: " & version.Product & " " & version.DisplayVersion & " server=" & version.IsServer & " target=" & version.TargetEnabled & " " & version.TargetVersion)
        Check(version.DisplayVersion <> "", "the Windows version can be read")
        HostSystem.PinWindowsVersion(version)
        Dim pinned = HostSystem.ReadWindowsVersion()
        Check(pinned.TargetEnabled AndAlso pinned.TargetVersion = version.DisplayVersion, "the Windows version is kept after the fix")
        HostSystem.UnpinWindowsVersion()
        Check(Not HostSystem.ReadWindowsVersion().TargetEnabled, "the Windows version is released again")

        Dim slow = HostSystem.ReadSlowChecks()
        Console.WriteLine("   adapters with power saving: " & slow.PowerSavingAdapters & "; Defender exclusions readable: " & (slow.DefenderExclusions IsNot Nothing))
        Check(slow.PowerSavingAdapters >= 0, "the power setting of the network adapters can be read")
        HostSystem.DisableNetworkPowerSaving()
        Dim after = HostSystem.ReadSlowChecks()
        Console.WriteLine("   adapters with power saving after the fix: " & after.PowerSavingAdapters)
        CheckEqual("0", after.PowerSavingAdapters.ToString(), "no network adapter is left with power saving after the fix")
        If slow.DefenderExclusions IsNot Nothing Then
            Dim folder = "C:\RemoteApp Tool Test Folder"
            HostSystem.AddDefenderExclusion(folder)
            Dim exclusions = HostSystem.ReadSlowChecks().DefenderExclusions
            CheckEqual("Ok", HostHealth.DefenderExclusion(folder, exclusions).State.ToString(), "a folder added to the Microsoft Defender exclusions is found there")
        End If

        Dim program = HostSystem.RunHidden(IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c echo hello & exit 3")
        CheckEqual("3|hello", program.ExitCode & "|" & program.Output.Trim(), "a hidden program returns its exit code and its text")
    End Sub

    ''' <summary>A report written by RemoteApp Guest itself (run with selftest on Windows) can be read and is plausible.</summary>
    Private Sub GuestReportFileTests(folder As String)
        Dim report = GuestData.Load(Path.Combine(folder, GuestData.ReportFileName))
        Console.WriteLine("   machine=" & report.State.MachineName & " version=" & report.State.ToolVersion & " wrapper=" & report.State.WrapperActive &
                          " level=" & report.State.HostOptionsLevel & " limit=" & report.State.RemoteAppLimitMs & " apps=" & report.Apps.Count & " windows=" & report.Windows.Count)
        Check(report.State.MachineName <> "", "guest: machine name")
        Check(report.State.ToolVersion <> "", "guest: version")
        Check(report.State.WrapperActive = "0" OrElse report.State.WrapperActive = "1", "guest: the wrapper state was read")
        CheckEqual("0", report.State.HostOptionsLevel, "guest: Host Options never saved on this computer")
        CheckEqual("-1", report.State.RemoteAppLimitMs, "guest: no RemoteApp limit on this computer")
        Check(report.Apps.Count > 0, "guest: programs found in the Start Menu")
        Dim withIcon = 0
        For Each app In report.Apps
            Check(app.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(app.Path), "guest: " & app.Name & " points to an existing program")
            If app.IconFile <> "" AndAlso File.Exists(Path.Combine(folder, app.IconFile)) Then withIcon += 1
        Next
        Console.WriteLine("   first programs: " & String.Join("; ", report.Apps.Take(6).Select(Function(a) a.Name).ToArray()))
        Check(withIcon > 0, "guest: icons were written (" & withIcon & " of " & report.Apps.Count & ")")
    End Sub

#Region "Settings file"

    Private Function NewTempFolder() As String
        Dim folder = Path.Combine(Path.GetTempPath(), "RemoteAppToolTests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Private Function XmlText(value As String) As String
        Return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
    End Function

    ''' <summary>A user.config as .NET writes it for the settings of RemoteApp Tool.</summary>
    Private Sub WriteUserConfig(root As String, company As String, program As String, version As String, section As String, values As Dictionary(Of String, String), written As Date)
        Dim folder = Path.Combine(Path.Combine(Path.Combine(root, company), program), version)
        Directory.CreateDirectory(folder)
        Dim text As New System.Text.StringBuilder
        text.Append("<?xml version=""1.0"" encoding=""utf-8""?>" & CrLf & "<configuration>" & CrLf & "    <userSettings>" & CrLf & "        <" & section & ">" & CrLf)
        For Each pair In values
            text.Append("            <setting name=""" & pair.Key & """ serializeAs=""String"">" & CrLf)
            text.Append("                <value>" & XmlText(pair.Value) & "</value>" & CrLf & "            </setting>" & CrLf)
        Next
        text.Append("        </" & section & ">" & CrLf & "    </userSettings>" & CrLf & "</configuration>")
        Dim fileName = Path.Combine(folder, "user.config")
        File.WriteAllText(fileName, text.ToString(), System.Text.Encoding.UTF8)
        File.SetLastWriteTimeUtc(fileName, written)
    End Sub

    Private Function Pairs(ParamArray items As String()) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)
        For i = 0 To items.Length - 2 Step 2
            result(items(i)) = items(i + 1)
        Next
        Return result
    End Function

    Private Const Company As String = "kimmknight,_MrBrianGale,_wk6768,_danielb7390"

    Private Sub SettingsFileTests()
        Dim work = NewTempFolder()
        Dim oldPath = AppSettingsFile.FilePath
        Dim oldRoot = AppSettingsFile.LegacyRoot
        Try
            ' Save and load, with characters that need care in XML
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "a"), "settings.xml")
            AppSettingsFile.LegacyRoot = Path.Combine(work, "no-such-folder")
            Dim values = Pairs("SavedServerAddress", "vm <1> & ""x""", "SavedRDPOptions", "a|b|i|1" & CrLf & "c|d|s|*", "Empty", "")
            AppSettingsFile.Save(values)
            AppSettingsFile.Save(values) ' second write replaces the file
            Dim loaded = AppSettingsFile.Load()
            CheckEqual("3", loaded.Count.ToString(), "three values loaded")
            CheckEqual("vm <1> & ""x""", loaded("SavedServerAddress"), "special characters round trip")
            CheckEqual("", loaded("Empty"), "empty value round trips")
            CheckEqual("2", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(loaded("SavedRDPOptions"))).ToString(), "option rows round trip through the file")
            Check(Not File.Exists(AppSettingsFile.FilePath & ".tmp"), "no temporary file is left")

            ' No file and nothing to import: empty set, and the file is created
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "b"), "settings.xml")
            CheckEqual("0", AppSettingsFile.Load().Count.ToString(), "first run without earlier settings gives no values")
            Check(File.Exists(AppSettingsFile.FilePath), "the settings file is created on the first run")

            ' B2: import from the user.config of earlier versions, kept per folder and version
            Dim root = Path.Combine(work, "local")
            Dim legacy = String.Join(CrLf, LegacyLines)
            WriteUserConfig(root, Company, "RemoteApp_Tool.exe_Url_aaaa", "6.5.0.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedServerAddress", "OLDVM", "SavedServerPort", "3390"), New Date(2026, 1, 1))
            WriteUserConfig(root, Company, "RemoteApp_Tool.exe_Url_bbbb", "6.5.2.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedServerAddress", "VM11P", "SavedServerPort", "3391", "SavedRDPOptions", legacy, "MainWindowWidth", "900"), New Date(2026, 6, 1))
            WriteUserConfig(root, Company, "RemoteApp_Tool.exe_Url_bbbb", "6.4.0.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedServerAddress", "OLDER"), New Date(2026, 3, 1))
            ' Newer files that are not settings of RemoteApp Tool
            WriteUserConfig(root, Company, "RemoteAppTray.exe_Url_cccc", "6.5.2.0", "RemoteAppTray.My.MySettings",
                            Pairs("SavedServerAddress", "TRAY"), New Date(2026, 9, 1))
            WriteUserConfig(root, "Other", "Other.exe_Url_dddd", "1.0.0.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedServerAddress", "OTHER"), New Date(2026, 9, 1))
            Directory.CreateDirectory(Path.Combine(Path.Combine(Path.Combine(root, Company), "RemoteApp_Tool.exe_Url_eeee"), "6.5.1.0"))
            File.WriteAllText(Path.Combine(Path.Combine(Path.Combine(Path.Combine(root, Company), "RemoteApp_Tool.exe_Url_eeee"), "6.5.1.0"), "user.config"), "not xml")

            Dim found = AppSettingsFile.FindLegacyUserConfig(root)
            Check(found IsNot Nothing AndAlso found.Contains("bbbb") AndAlso found.Contains("6.5.2.0"), "the most recently written user.config of RemoteApp Tool is found: " & found)

            AppSettingsFile.LegacyRoot = root
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "c"), "settings.xml")
            Dim imported = AppSettingsFile.Load()
            CheckEqual("VM11P", imported("SavedServerAddress"), "server address imported")
            CheckEqual("3391", imported("SavedServerPort"), "port imported")
            CheckEqual("900", imported("MainWindowWidth"), "window width imported")
            Check(Not imported.ContainsKey("SavedRDPOptions"), "B1: the old default option list is not carried over")

            ' The import happens once: later changes of the old files are not read again
            WriteUserConfig(root, Company, "RemoteApp_Tool.exe_Url_ffff", "6.5.2.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedServerAddress", "LATER"), New Date(2026, 12, 1))
            CheckEqual("VM11P", AppSettingsFile.Load()("SavedServerAddress"), "the import is done once")

            ' Options the user changed are carried over
            Dim root2 = Path.Combine(work, "local2")
            WriteUserConfig(root2, Company, "RemoteApp_Tool.exe_Url_aaaa", "6.5.2.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedRDPOptions", legacy & CrLf & "audiomode|audiomode|i|2"), New Date(2026, 6, 1))
            AppSettingsFile.LegacyRoot = root2
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "d"), "settings.xml")
            Dim kept = AppSettingsFile.Load()
            Check(kept.ContainsKey("SavedRDPOptions"), "a changed option list is carried over")
            CheckEqual("8", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(kept("SavedRDPOptions"))).ToString(), "the carried over list has its eight rows")

            ' An unreadable settings file does not stop the program and is kept aside
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "e"), "settings.xml")
            Directory.CreateDirectory(Path.GetDirectoryName(AppSettingsFile.FilePath))
            File.WriteAllText(AppSettingsFile.FilePath, "<settings><setting")
            CheckEqual("0", AppSettingsFile.Load().Count.ToString(), "an unreadable file gives no values")
            Check(File.Exists(AppSettingsFile.FilePath & ".bad"), "the unreadable file is kept as .bad")
        Finally
            AppSettingsFile.FilePath = oldPath
            AppSettingsFile.LegacyRoot = oldRoot
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
    End Sub

    Private Sub SettingsProviderTests()
        Dim work = NewTempFolder()
        Dim oldPath = AppSettingsFile.FilePath
        Dim oldRoot = AppSettingsFile.LegacyRoot
        Try
            Dim root = Path.Combine(work, "local")
            WriteUserConfig(root, Company, "RemoteApp_Tool.exe_Url_aaaa", "6.5.2.0", AppSettingsFile.LegacySectionName,
                            Pairs("SavedServerAddress", "VM11P", "SavedServerPort", "3391", "SavedOpenWithNotepad", "True",
                                  "MainWindowWidth", "900", "SavedRDPOptions", String.Join(CrLf, LegacyLines)), New Date(2026, 6, 1))
            AppSettingsFile.LegacyRoot = root
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "p"), "settings.xml")

            Dim settings = My.MySettings.Default
            settings.Reload()

            ' First run of this version: values of the earlier version, whatever folder it ran from
            CheckEqual("VM11P", settings.SavedServerAddress, "My.Settings: server address from the earlier version")
            CheckEqual("3391", settings.SavedServerPort.ToString(), "My.Settings: port from the earlier version")
            Check(settings.SavedOpenWithNotepad, "My.Settings: Boolean from the earlier version")
            CheckEqual("900", settings.MainWindowWidth.ToString(), "My.Settings: Long from the earlier version")
            CheckEqual("", settings.SavedRDPOptions, "My.Settings: the old default option list became the recommended one")
            CheckEqual("True", settings.SavedMSIShortcutDesktop.ToString(), "My.Settings: a value never saved has its default")
            CheckEqual("remote", settings.SavedShortcutTag, "My.Settings: a text never saved has its default")

            ' Change, save, read again
            settings.SavedServerAddress = "SCE11P"
            settings.SavedServerPort = 3392
            settings.SavedUseRDGateway = True
            settings.SavedRDPOptions = RdpOptionsStore.NoneMarker
            settings.Save()
            Dim saved = AppSettingsFile.ReadFile(AppSettingsFile.FilePath)
            CheckEqual("SCE11P", saved("SavedServerAddress"), "file: changed text")
            CheckEqual("3392", saved("SavedServerPort"), "file: changed number")
            CheckEqual("True", saved("SavedUseRDGateway"), "file: changed Boolean")
            CheckEqual("900", saved("MainWindowWidth"), "file: an imported value stays")
            Check(Not saved.ContainsKey("SavedShortcutTag"), "file: a value never changed is not written")

            settings.SavedServerAddress = "not saved"
            settings.Reload()
            CheckEqual("SCE11P", settings.SavedServerAddress, "My.Settings: saved text read again")
            CheckEqual("3392", settings.SavedServerPort.ToString(), "My.Settings: saved number read again")
            Check(settings.SavedUseRDGateway, "My.Settings: saved Boolean read again")
            CheckEqual("0", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(settings.SavedRDPOptions)).ToString(), "B8: no options stay no options after a restart")

            ' Reset in Create Client Connection stores the empty text = recommended
            settings.SavedRDPOptions = ""
            settings.Save()
            settings.Reload()
            CheckEqual("6", RdpOptionsStore.RowCount(RdpOptionsStore.Parse(settings.SavedRDPOptions)).ToString(), "after Reset the recommended options are used")

            ' New install: no earlier settings at all
            AppSettingsFile.LegacyRoot = Path.Combine(work, "no-such-folder")
            AppSettingsFile.FilePath = Path.Combine(Path.Combine(work, "q"), "settings.xml")
            settings.Reload()
            CheckEqual("", settings.SavedServerAddress, "new install: empty server address")
            CheckEqual("3389", settings.SavedServerPort.ToString(), "new install: port 3389")
            Dim rows = RdpOptionsStore.Parse(settings.SavedRDPOptions)
            CheckEqual("6", Find(rows, "connection type"), "B1: new install uses connection type 6")
            Check(Find(rows, "prompt for credentials") Is Nothing, "B1: new install does not ask for credentials every time")
        Finally
            AppSettingsFile.FilePath = oldPath
            AppSettingsFile.LegacyRoot = oldRoot
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
    End Sub

#End Region

    ''' <summary>
    ''' Where the .NET Framework itself keeps user.config for this exe. The import of
    ''' earlier settings relies on: LocalAppData\(company)\(exe name...)\(version)\user.config.
    ''' </summary>
    Private Sub UserConfigPathTests()
        Dim fileName = Configuration.ConfigurationManager.OpenExeConfiguration(Configuration.ConfigurationUserLevel.PerUserRoamingAndLocal).FilePath
        Console.WriteLine("   " & fileName)
        Dim local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).TrimEnd("\"c)
        Check(fileName.StartsWith(local & "\", StringComparison.OrdinalIgnoreCase), "user.config is under LocalAppData")
        Dim parts = fileName.Substring(local.Length + 1).Split("\"c)
        CheckEqual("4", parts.Length.ToString(), "company, program, version, file")
        If parts.Length = 4 Then
            Check(parts(0).StartsWith("kimmknight", StringComparison.Ordinal), "first folder comes from the company: " & parts(0))
            Check(parts(1).StartsWith("Tests", StringComparison.Ordinal), "second folder starts with the exe name: " & parts(1))
            CheckEqual("1.2.3.4", parts(2), "third folder is the version")
            CheckEqual("user.config", parts(3), "file name")
        End If
    End Sub

#Region "Registry"

    Private Sub IconValueTests()
        Dim iconPath As String = Nothing
        Dim iconIndex As String = Nothing
        SystemRemoteApps.SplitIconValue("C:\a\b.exe,3", iconPath, iconIndex)
        CheckEqual("C:\a\b.exe|3", iconPath & "|" & iconIndex, "path and index")
        SystemRemoteApps.SplitIconValue("C:\a, b\c.exe,-12", iconPath, iconIndex)
        CheckEqual("C:\a, b\c.exe|-12", iconPath & "|" & iconIndex, "path with a comma")
        SystemRemoteApps.SplitIconValue("C:\a\b.exe", iconPath, iconIndex)
        CheckEqual("C:\a\b.exe|0", iconPath & "|" & iconIndex, "value without an index")
        SystemRemoteApps.SplitIconValue("C:\a, b\c.exe", iconPath, iconIndex)
        CheckEqual("C:\a, b\c.exe|0", iconPath & "|" & iconIndex, "path with a comma and no index")
        SystemRemoteApps.SplitIconValue("", iconPath, iconIndex)
        CheckEqual("|0", iconPath & "|" & iconIndex, "empty value")
        SystemRemoteApps.SplitIconValue(Nothing, iconPath, iconIndex)
        CheckEqual("|0", iconPath & "|" & iconIndex, "missing value")
    End Sub

    Private Const TestRoot As String = "SOFTWARE\RemoteApp Tool Tests"
    Private Const TestApps As String = TestRoot & "\Applications"

    Private Function NewApp(name As String, fullName As String) As RemoteApp
        Dim app As New RemoteApp
        app.Name = name
        app.FullName = fullName
        app.Path = "C:\Windows\notepad.exe"
        app.VPath = "C:\Windows\notepad.exe"
        app.IconPath = "C:\Windows\notepad.exe"
        Return app
    End Function

    Private Function KeyNames() As String
        Using key = Registry.LocalMachine.OpenSubKey(TestApps)
            Dim names = key.GetSubKeyNames()
            Array.Sort(names, StringComparer.Ordinal)
            Return String.Join(";", names)
        End Using
    End Function

    Private Function Throws(body As Action) As Boolean
        Try
            body()
            Return False
        Catch ex As Exception
            Return True
        End Try
    End Function

    Private Sub RegistryTests()
        Registry.LocalMachine.DeleteSubKeyTree(TestRoot, False)
        Registry.LocalMachine.CreateSubKey(TestApps).Close()
        Try
            ' B3: a blank name is refused and nothing lands in the Applications key
            Check(Throws(Sub() Call New SystemRemoteApps(TestApps).SaveApp(NewApp("", "Blank"))), "a blank name is refused")
            Check(Throws(Sub() Call New SystemRemoteApps(TestApps).SaveApp(NewApp("   ", "Blank"))), "a name of spaces is refused")
            Using key = Registry.LocalMachine.OpenSubKey(TestApps)
                CheckEqual("0", key.GetValueNames().Length.ToString(), "no value is written into the Applications key")
                CheckEqual("0", key.GetSubKeyNames().Length.ToString(), "no application is created")
            End Using

            ' The name is saved without spaces around it
            Call New SystemRemoteApps(TestApps).SaveApp(NewApp("  TIA  ", "TIA Portal"))
            CheckEqual("TIA", KeyNames(), "the name is saved trimmed")
            Dim apps As New SystemRemoteApps(TestApps)
            Check(apps.AppExists("TIA"), "exists: same name")
            Check(apps.AppExists("tia"), "exists: other letter case")
            Check(apps.AppExists(" Tia "), "exists: spaces around")
            Check(Not apps.AppExists("TIA2"), "another name does not exist")
            Check(Not apps.AppExists(""), "a blank name does not exist")

            ' Rename onto an existing application is refused and both stay
            Call New SystemRemoteApps(TestApps).SaveApp(NewApp("EPLAN", "EPLAN P8"))
            Check(Throws(Sub() Call New SystemRemoteApps(TestApps).RenameApp("EPLAN", "tia")), "rename onto an existing name is refused")
            CheckEqual("EPLAN;TIA", KeyNames(), "both applications are still there")
            CheckEqual("TIA Portal", New SystemRemoteApps(TestApps).GetApp("TIA").FullName, "the existing application is not overwritten")
            CheckEqual("EPLAN P8", New SystemRemoteApps(TestApps).GetApp("EPLAN").FullName, "the renamed application is not lost")
            Check(Throws(Sub() Call New SystemRemoteApps(TestApps).RenameApp("EPLAN", "  ")), "rename to a blank name is refused")
            CheckEqual("EPLAN;TIA", KeyNames(), "a refused rename changes nothing")

            ' Rename that only changes the letter case
            Call New SystemRemoteApps(TestApps).RenameApp("EPLAN", "Eplan")
            CheckEqual("Eplan;TIA", KeyNames(), "the letter case of a name can be changed")
            CheckEqual("EPLAN P8", New SystemRemoteApps(TestApps).GetApp("Eplan").FullName, "values kept when the letter case changes")

            ' Ordinary rename
            Call New SystemRemoteApps(TestApps).RenameApp("Eplan", "Eplan P8")
            CheckEqual("Eplan P8;TIA", KeyNames(), "rename")
            CheckEqual("EPLAN P8", New SystemRemoteApps(TestApps).GetApp("Eplan P8").FullName, "values kept by rename")

            ' Duplicate does not overwrite a name that differs only in letter case
            Call New SystemRemoteApps(TestApps).DuplicateApp("TIA")
            CheckEqual("Eplan P8;TIA;TIA copy", KeyNames(), "duplicate")

            ' B10: file type values without an index, and with a comma in the path
            Using key = Registry.LocalMachine.CreateSubKey(TestApps & "\TIA\Filetypes")
                key.SetValue(".ap20", "C:\Program Files\Siemens\a.exe")
                key.SetValue(".zap20", "C:\Tools, v2\a.exe,4")
            End Using
            Dim tia = New SystemRemoteApps(TestApps).GetApp("TIA")
            CheckEqual("2", tia.FileTypeAssociations.Count.ToString(), "both file types are read")
            For Each fta As FileTypeAssociation In tia.FileTypeAssociations
                If fta.Extension = ".ap20" Then CheckEqual("C:\Program Files\Siemens\a.exe|0", fta.IconPath & "|" & fta.IconIndex, "file type without an index")
                If fta.Extension = ".zap20" Then CheckEqual("C:\Tools, v2\a.exe|4", fta.IconPath & "|" & fta.IconIndex, "file type with a comma in the path")
            Next
            CheckEqual("3", New SystemRemoteApps(TestApps).GetAll().Count.ToString(), "the list of applications loads with such values")
        Finally
            Registry.LocalMachine.DeleteSubKeyTree(TestRoot, False)
        End Try
    End Sub

#End Region

End Module
