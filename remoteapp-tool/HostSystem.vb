Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports Microsoft.Win32

''' <summary>
''' Reads and changes the settings of this computer that the health check of Host Options
''' covers and that are not plain policy values: power plan, service recovery, network
''' adapter power saving, Microsoft Defender exclusions, Windows Update target version.
''' Needs administrator rights (RemoteApp Tool runs elevated).
''' </summary>
Module HostSystem

#Region "Power plan"

    <DllImport("powrprof.dll")>
    Private Function PowerGetActiveScheme(userRootPowerKey As IntPtr, ByRef activePolicyGuid As IntPtr) As UInteger
    End Function

    <DllImport("powrprof.dll")>
    Private Function PowerSetActiveScheme(userRootPowerKey As IntPtr, ByRef schemeGuid As Guid) As UInteger
    End Function

    <DllImport("powrprof.dll")>
    Private Function PowerReadACValueIndex(rootPowerKey As IntPtr, ByRef schemeGuid As Guid, ByRef subGroup As Guid, ByRef setting As Guid, ByRef valueIndex As UInteger) As UInteger
    End Function

    <DllImport("powrprof.dll")>
    Private Function PowerWriteACValueIndex(rootPowerKey As IntPtr, ByRef schemeGuid As Guid, ByRef subGroup As Guid, ByRef setting As Guid, valueIndex As UInteger) As UInteger
    End Function

    <DllImport("powrprof.dll")>
    Private Function PowerWriteDCValueIndex(rootPowerKey As IntPtr, ByRef schemeGuid As Guid, ByRef subGroup As Guid, ByRef setting As Guid, valueIndex As UInteger) As UInteger
    End Function

    <DllImport("kernel32.dll")>
    Private Function LocalFree(handle As IntPtr) As IntPtr
    End Function

    ' Sleep settings of a power plan (Microsoft: GUID_SLEEP_SUBGROUP, STANDBYIDLE, HIBERNATEIDLE)
    Private ReadOnly SleepSubgroup As New Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20")
    Private ReadOnly StandbyIdle As New Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da")
    Private ReadOnly HibernateIdle As New Guid("9d7815a6-7ee4-497e-8888-515a05f02364")

    Private Function ActiveScheme() As Guid
        Dim pointer As IntPtr
        Dim result = PowerGetActiveScheme(IntPtr.Zero, pointer)
        If result <> 0 Then Throw New ComponentModel.Win32Exception(CInt(result))
        Try
            Return CType(Marshal.PtrToStructure(pointer, GetType(Guid)), Guid)
        Finally
            LocalFree(pointer)
        End Try
    End Function

    ''' <summary>Seconds before sleep and before hibernation when plugged in; 0 = never, -1 = not readable.</summary>
    Public Sub ReadSleep(ByRef standbySeconds As Integer, ByRef hibernateSeconds As Integer)
        standbySeconds = -1
        hibernateSeconds = -1
        Try
            Dim scheme = ActiveScheme()
            Dim value As UInteger
            If PowerReadACValueIndex(IntPtr.Zero, scheme, SleepSubgroup, StandbyIdle, value) = 0 Then standbySeconds = CInt(Math.Min(value, CUInt(Integer.MaxValue)))
            If PowerReadACValueIndex(IntPtr.Zero, scheme, SleepSubgroup, HibernateIdle, value) = 0 Then hibernateSeconds = CInt(Math.Min(value, CUInt(Integer.MaxValue)))
        Catch
        End Try
    End Sub

    ''' <summary>Sets "never" for sleep and hibernation, plugged in and on battery, in the active power plan.</summary>
    Public Sub NeverSleep()
        Dim scheme = ActiveScheme()
        For Each setting In New Guid() {StandbyIdle, HibernateIdle}
            Dim result = PowerWriteACValueIndex(IntPtr.Zero, scheme, SleepSubgroup, setting, 0)
            If result <> 0 Then Throw New ComponentModel.Win32Exception(CInt(result))
            PowerWriteDCValueIndex(IntPtr.Zero, scheme, SleepSubgroup, setting, 0)
        Next
        ' The changed values apply when the plan is made active again
        Dim applied = PowerSetActiveScheme(IntPtr.Zero, scheme)
        If applied <> 0 Then Throw New ComponentModel.Win32Exception(CInt(applied))
    End Sub

#End Region

#Region "Programs"

    Public Class ProgramResult
        Public ExitCode As Integer = -1
        Public Output As String = ""
        Public TimedOut As Boolean
    End Class

    ''' <summary>Runs a program without a window and returns what it printed.</summary>
    Public Function RunHidden(fileName As String, arguments As String, Optional timeoutMs As Integer = 30000) As ProgramResult
        Dim result As New ProgramResult
        Dim info As New ProcessStartInfo(fileName, arguments) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True}
        Using p = Process.Start(info)
            ' Read on other threads, so a full pipe never blocks the program
            Dim output = p.StandardOutput.ReadToEndAsyncCompat()
            Dim errors = p.StandardError.ReadToEndAsyncCompat()
            If Not p.WaitForExit(timeoutMs) Then
                result.TimedOut = True
                Try
                    p.Kill()
                Catch
                End Try
                Return result
            End If
            p.WaitForExit()
            result.ExitCode = p.ExitCode
            result.Output = output() & errors()
        End Using
        Return result
    End Function

    ''' <summary>Starts reading a stream to its end on a pool thread; the returned function waits for the text.</summary>
    <Runtime.CompilerServices.Extension>
    Private Function ReadToEndAsyncCompat(reader As IO.StreamReader) As Func(Of String)
        Dim text As String = ""
        Dim done As New Threading.ManualResetEvent(False)
        Threading.ThreadPool.QueueUserWorkItem(Sub(state)
                                                   Try
                                                       text = reader.ReadToEnd()
                                                   Catch
                                                   Finally
                                                       done.Set()
                                                   End Try
                                               End Sub)
        Return Function()
                   done.WaitOne(5000)
                   Return text
               End Function
    End Function

    Private Function PowerShellPath() As String
        Return IO.Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\v1.0\powershell.exe")
    End Function

    Public Function RunPowerShell(script As String, Optional timeoutMs As Integer = 30000) As ProgramResult
        ' -EncodedCommand takes the script as Base64 of its UTF-16 text, so no quoting is needed
        Dim encoded = Convert.ToBase64String(Text.Encoding.Unicode.GetBytes(script))
        Return RunHidden(PowerShellPath(), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " & encoded, timeoutMs)
    End Function

#End Region

#Region "Network adapters and Microsoft Defender"

    Public Class SlowChecks
        ''' <summary>Adapters Windows may turn off to save power; -1 = not readable.</summary>
        Public PowerSavingAdapters As Integer = -1
        ''' <summary>Nothing when Microsoft Defender could not be asked.</summary>
        Public DefenderExclusions As String()
    End Class

    ''' <summary>Both values come from one PowerShell run, which takes a few seconds.</summary>
    Public Function ReadSlowChecks() As SlowChecks
        Dim checks As New SlowChecks
        Try
            Dim script =
                "$ErrorActionPreference='SilentlyContinue';" &
                "try { $n = @(Get-NetAdapter -Physical | Get-NetAdapterPowerManagement | Where-Object { $_.AllowComputerToTurnOffDevice -eq 'Enabled' }).Count; Write-Output ('NIC=' + $n) } catch { Write-Output 'NIC=?' };" &
                "try { $p = Get-MpPreference -ErrorAction Stop; Write-Output 'DEF=ok'; foreach ($e in @($p.ExclusionPath)) { if ($e) { Write-Output ('EXC=' + $e) } } } catch { Write-Output 'DEF=?' }"
            Dim result = RunPowerShell(script)
            If result.TimedOut Then Return checks
            Dim exclusions As List(Of String) = Nothing
            For Each line In result.Output.Split(New Char() {ChrW(13), ChrW(10)}, StringSplitOptions.RemoveEmptyEntries)
                Dim text = line.Trim()
                If text.StartsWith("NIC=") Then
                    Dim count As Integer
                    If Integer.TryParse(text.Substring(4), count) Then checks.PowerSavingAdapters = count
                ElseIf text = "DEF=ok" Then
                    exclusions = New List(Of String)
                ElseIf text.StartsWith("EXC=") AndAlso exclusions IsNot Nothing Then
                    exclusions.Add(text.Substring(4))
                End If
            Next
            If exclusions IsNot Nothing Then checks.DefenderExclusions = exclusions.ToArray()
        Catch
        End Try
        Return checks
    End Function

    Private Sub ThrowIfFailed(result As ProgramResult, what As String)
        If result.TimedOut Then Throw New TimeoutException(what & " did not finish in time.")
        If result.ExitCode <> 0 Then Throw New InvalidOperationException(what & " failed: " & result.Output.Trim())
    End Sub

    Public Sub DisableNetworkPowerSaving()
        ' Set-NetAdapterPowerManagement has no parameter for this setting: the value is changed on the
        ' object read from the adapter and the object is handed back. -NoRestart keeps the adapter up,
        ' so a remote session in use is not cut; adapters without the setting are not touched.
        Dim script = "$ProgressPreference='SilentlyContinue'; $failed = @(); " &
            "foreach ($p in @(Get-NetAdapter -Physical | Get-NetAdapterPowerManagement | Where-Object { $_.AllowComputerToTurnOffDevice -eq 'Enabled' })) { " &
            "try { $p.AllowComputerToTurnOffDevice = 'Disabled'; $p | Set-NetAdapterPowerManagement -NoRestart -ErrorAction Stop } " &
            "catch { $failed += ($p.Name + ': ' + $_.Exception.Message) } }; " &
            "if ($failed.Count -gt 0) { Write-Output ($failed -join '; '); exit 1 }; exit 0"
        ThrowIfFailed(RunPowerShell(script), "Changing the network adapter power setting")
    End Sub

    Public Sub AddDefenderExclusion(folder As String)
        Dim script = "$ErrorActionPreference='Stop'; Add-MpPreference -ExclusionPath '" & folder.Replace("'", "''") & "'"
        ThrowIfFailed(RunPowerShell(script), "Adding the Microsoft Defender exclusion")
    End Sub

#End Region

#Region "Remote Desktop service recovery"

    Public Function ReadFailureActions() As Byte()
        Try
            Using key = Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\TermService", False)
                If key Is Nothing Then Return Nothing
                Return TryCast(key.GetValue("FailureActions"), Byte())
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Three restarts 5 seconds apart, counted again after a day (the values winpodx uses).</summary>
    Public Sub SetServiceRecovery()
        Dim sc = IO.Path.Combine(Environment.SystemDirectory, "sc.exe")
        ThrowIfFailed(RunHidden(sc, "failure TermService reset= 86400 actions= restart/5000/restart/5000/restart/5000"), "Setting the recovery of the Remote Desktop service")
    End Sub

#End Region

#Region "RemoteApp Guest service"

    Public Const GuestFirewallRule As String = "RemoteApp Guest"
    Private Const GuestServiceKey As String = "SYSTEM\CurrentControlSet\Services\" & GuestData.ServiceName

    Public Class GuestServiceInfo
        ''' <summary>Version of the program delivered next to RemoteApp Tool; empty when it is missing.</summary>
        Public SourceVersion As String = ""
        Public Installed As Boolean
        Public ImagePath As String = ""
        Public InstalledVersion As String = ""
        Public Running As Boolean
        Public FirewallOpen As Boolean
        Public Port As Integer = GuestData.DefaultPort
    End Class

    ''' <summary>The service runs from its own folder, so a new version can be unpacked over RemoteApp Tool while it runs.</summary>
    Public Function GuestInstallFolder() As String
        Return IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RemoteApp Guest")
    End Function

    Public Function GuestInstalledExe() As String
        Return IO.Path.Combine(GuestInstallFolder(), GuestData.GuestExeName)
    End Function

    ''' <summary>The command line of the service: the quoted program and the word that tells it who started it.</summary>
    Public Function GuestImagePath() As String
        Return ChrW(34) & GuestInstalledExe() & ChrW(34) & " service"
    End Function

    Private Function FileVersionOf(file As String) As String
        Try
            If Not IO.File.Exists(file) Then Return ""
            Dim info = FileVersionInfo.GetVersionInfo(file)
            Return info.FileMajorPart & "." & info.FileMinorPart & "." & info.FileBuildPart & "." & info.FilePrivatePart
        Catch
            Return ""
        End Try
    End Function

    Private Function System32(program As String) As String
        Return IO.Path.Combine(Environment.SystemDirectory, program)
    End Function

    Public Function GuestFirewallRuleExists() As Boolean
        ' netsh ends with 0 when it shows at least one rule of that name (checked by the automated tests)
        Dim result = RunHidden(System32("netsh.exe"), "advfirewall firewall show rule name=" & ChrW(34) & GuestFirewallRule & ChrW(34))
        Return Not result.TimedOut AndAlso result.ExitCode = 0
    End Function

    Private Function GuestServiceRegistered() As Boolean
        Using key = Registry.LocalMachine.OpenSubKey(GuestServiceKey, False)
            Return key IsNot Nothing
        End Using
    End Function

    Public Function ReadGuestService(sourceExe As String) As GuestServiceInfo
        Dim info As New GuestServiceInfo
        info.SourceVersion = FileVersionOf(sourceExe)
        Try
            Using key = Registry.LocalMachine.OpenSubKey(GuestServiceKey, False)
                If key IsNot Nothing Then
                    info.Installed = True
                    info.ImagePath = Convert.ToString(key.GetValue("ImagePath", "", RegistryValueOptions.DoNotExpandEnvironmentNames))
                End If
            End Using
            Using key = Registry.LocalMachine.OpenSubKey("SOFTWARE\RemoteApp Tool", False)
                If key IsNot Nothing Then
                    Dim port = Convert.ToInt32(key.GetValue("GuestPort", GuestData.DefaultPort))
                    If port > 0 AndAlso port < 65536 Then info.Port = port
                End If
            End Using
        Catch
        End Try
        If info.Installed Then
            info.InstalledVersion = FileVersionOf(GuestInstalledExe())
            Try
                Using service As New ServiceProcess.ServiceController(GuestData.ServiceName)
                    info.Running = (service.Status = ServiceProcess.ServiceControllerStatus.Running)
                End Using
            Catch
            End Try
            info.FirewallOpen = GuestFirewallRuleExists()
        End If
        Return info
    End Function

    Private Sub StopGuestService()
        If Not GuestServiceRegistered() Then Return
        Using service As New ServiceProcess.ServiceController(GuestData.ServiceName)
            If service.Status <> ServiceProcess.ServiceControllerStatus.Stopped Then
                If service.Status <> ServiceProcess.ServiceControllerStatus.StopPending Then service.Stop()
                service.WaitForStatus(ServiceProcess.ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20))
            End If
        End Using
    End Sub

    ''' <summary>
    ''' Installs or updates the service from the program delivered with RemoteApp Tool: copies it
    ''' to its own folder, registers it to start with Windows, opens its port in the firewall for
    ''' this program only, and starts it.
    ''' </summary>
    Public Sub InstallGuestService(sourceExe As String)
        If Not IO.File.Exists(sourceExe) Then Throw New IO.FileNotFoundException(GuestData.GuestExeName & " is not in the folder of RemoteApp Tool. Unpack the whole archive.")
        Dim port = ReadGuestService(sourceExe).Port
        Dim quote = ChrW(34)
        Dim sc = System32("sc.exe")
        Dim netsh = System32("netsh.exe")

        StopGuestService()
        IO.Directory.CreateDirectory(GuestInstallFolder())
        IO.File.Copy(sourceExe, GuestInstalledExe(), True)

        ' Inside the quoted value, \" is a quote that belongs to the path
        Dim binPath = "binPath= " & quote & "\" & quote & GuestInstalledExe() & "\" & quote & " service" & quote
        If GuestServiceRegistered() Then
            ThrowIfFailed(RunHidden(sc, "config " & GuestData.ServiceName & " " & binPath & " start= auto"), "Updating the RemoteApp Guest service")
        Else
            ThrowIfFailed(RunHidden(sc, "create " & GuestData.ServiceName & " " & binPath & " start= auto DisplayName= " & quote & "RemoteApp Guest" & quote), "Creating the RemoteApp Guest service")
        End If
        RunHidden(sc, "description " & GuestData.ServiceName & " " & quote & "Tells RemoteApp Tray on the host which programs this computer has and what state it is in. Read only." & quote)
        RunHidden(sc, "failure " & GuestData.ServiceName & " reset= 86400 actions= restart/5000/restart/5000/restart/5000")

        RunHidden(netsh, "advfirewall firewall delete rule name=" & quote & GuestFirewallRule & quote)
        ThrowIfFailed(RunHidden(netsh, "advfirewall firewall add rule name=" & quote & GuestFirewallRule & quote & " dir=in action=allow protocol=TCP localport=" & port &
                                " program=" & quote & GuestInstalledExe() & quote & " profile=any"), "Opening the port of RemoteApp Guest in the firewall")

        Using service As New ServiceProcess.ServiceController(GuestData.ServiceName)
            If service.Status <> ServiceProcess.ServiceControllerStatus.Running Then
                If service.Status <> ServiceProcess.ServiceControllerStatus.StartPending Then service.Start()
                service.WaitForStatus(ServiceProcess.ServiceControllerStatus.Running, TimeSpan.FromSeconds(20))
            End If
        End Using
    End Sub

    ''' <summary>Stops and removes the service, its firewall rule and its folder.</summary>
    Public Sub RemoveGuestService()
        StopGuestService()
        Dim quote = ChrW(34)
        If GuestServiceRegistered() Then ThrowIfFailed(RunHidden(System32("sc.exe"), "delete " & GuestData.ServiceName), "Removing the RemoteApp Guest service")
        RunHidden(System32("netsh.exe"), "advfirewall firewall delete rule name=" & quote & GuestFirewallRule & quote)
        Try
            If IO.Directory.Exists(GuestInstallFolder()) Then IO.Directory.Delete(GuestInstallFolder(), True)
        Catch
            ' The file can stay locked for a moment after the service stopped; the folder is harmless
        End Try
    End Sub

    Public Sub RestartWindows()
        ThrowIfFailed(RunHidden(System32("shutdown.exe"), "/r /t 5"), "Restarting Windows")
    End Sub

#End Region

#Region "Windows version"

    Private Const CurrentVersionKey As String = "SOFTWARE\Microsoft\Windows NT\CurrentVersion"
    Private Const WindowsUpdatePolicyKey As String = "SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"

    Public Class WindowsVersionInfo
        ''' <summary>For example 25H2; empty when not readable.</summary>
        Public DisplayVersion As String = ""
        ''' <summary>"Windows 11" or "Windows 10", as the Windows Update policy names them.</summary>
        Public Product As String = ""
        Public IsServer As Boolean
        Public TargetEnabled As Boolean
        Public TargetVersion As String = ""
    End Class

    Public Function ReadWindowsVersion() As WindowsVersionInfo
        Dim info As New WindowsVersionInfo
        Try
            Using key = Registry.LocalMachine.OpenSubKey(CurrentVersionKey, False)
                If key IsNot Nothing Then
                    info.DisplayVersion = Convert.ToString(key.GetValue("DisplayVersion", ""))
                    Dim build As Integer
                    Integer.TryParse(Convert.ToString(key.GetValue("CurrentBuildNumber", "0")), build)
                    info.Product = If(build >= 22000, "Windows 11", "Windows 10")
                    info.IsServer = Convert.ToString(key.GetValue("InstallationType", "")).ToLowerInvariant().Contains("server")
                End If
            End Using
            Using key = Registry.LocalMachine.OpenSubKey(WindowsUpdatePolicyKey, False)
                If key IsNot Nothing Then
                    info.TargetEnabled = Convert.ToInt32(key.GetValue("TargetReleaseVersion", 0)) = 1
                    info.TargetVersion = Convert.ToString(key.GetValue("TargetReleaseVersionInfo", ""))
                End If
            End Using
        Catch
        End Try
        Return info
    End Function

    ''' <summary>Policy "Select the target Feature Update version": stay on the version installed now.</summary>
    Public Sub PinWindowsVersion(info As WindowsVersionInfo)
        If info.DisplayVersion = "" Then Throw New InvalidOperationException("The Windows version could not be read.")
        Using key = Registry.LocalMachine.CreateSubKey(WindowsUpdatePolicyKey)
            key.SetValue("TargetReleaseVersion", 1, RegistryValueKind.DWord)
            key.SetValue("ProductVersion", info.Product, RegistryValueKind.String)
            key.SetValue("TargetReleaseVersionInfo", info.DisplayVersion, RegistryValueKind.String)
        End Using
    End Sub

    Public Sub UnpinWindowsVersion()
        Using key = Registry.LocalMachine.OpenSubKey(WindowsUpdatePolicyKey, True)
            If key Is Nothing Then Return
            key.DeleteValue("TargetReleaseVersion", False)
            key.DeleteValue("ProductVersion", False)
            key.DeleteValue("TargetReleaseVersionInfo", False)
        End Using
    End Sub

#End Region

End Module
