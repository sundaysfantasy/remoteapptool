''' <summary>
''' Rules of the health check in Host Options: what was read from the computer goes in,
''' a state and a text come out. No window and no system access here, so the rules can be tested.
''' </summary>
Public NotInheritable Class HostHealth

    Public Enum HealthState
        Ok
        ''' <summary>Not as recommended; can be fixed.</summary>
        Attention
        ''' <summary>Optional or for information; not counted as a fault.</summary>
        Info
    End Enum

    Public Class HealthResult
        Public State As HealthState
        Public Detail As String = ""
    End Class

    Private Shared Function Make(state As HealthState, detail As String) As HealthResult
        Return New HealthResult With {.State = state, .Detail = detail}
    End Function

    ''' <summary>fDenyTSConnections: 0 = connections allowed; missing counts as denied (-1).</summary>
    Public Shared Function RemoteDesktop(denyConnections As Integer) As HealthResult
        If denyConnections = 0 Then Return Make(HealthState.Ok, "Remote Desktop connections are allowed.")
        Return Make(HealthState.Attention, "Remote Desktop connections to this computer are turned off.")
    End Function

    ''' <summary>The entries RemoteApp Tray starts on this computer, and the right to start them.</summary>
    Public Shared Function TrayEntries(allowAnyProgram As Boolean, explorerEntry As Boolean, logoffEntry As Boolean,
                                guestEntryPath As String, guestExpectedPath As String, guestExeExists As Boolean) As HealthResult
        Dim missing As New List(Of String)
        If Not allowAnyProgram Then missing.Add("'Allow any program' is off, so programs added from RemoteApp Tray do not start")
        If Not explorerEntry Then missing.Add("the File Explorer entry is missing")
        If Not logoffEntry Then missing.Add("the Close session entry is missing")
        If Not guestExeExists Then
            missing.Add("RemoteApp Guest.exe is not in the folder of RemoteApp Tool (unpack the whole archive)")
        ElseIf String.IsNullOrEmpty(guestEntryPath) Then
            missing.Add("the RemoteApp Guest entry is missing")
        ElseIf Not String.Equals(guestEntryPath, guestExpectedPath, StringComparison.OrdinalIgnoreCase) Then
            missing.Add("the RemoteApp Guest entry points to another folder (" & guestEntryPath & ")")
        End If
        If missing.Count = 0 Then Return Make(HealthState.Ok, "RemoteApp Tray can start programs, File Explorer, Close session and RemoteApp Guest.")
        Return Make(HealthState.Attention, Capitalize(String.Join("; ", missing.ToArray())) & ".")
    End Function

    Public Shared Function Wrapper(installed As Boolean, active As Boolean, termsrvVersion As String) As HealthResult
        Dim version = If(String.IsNullOrEmpty(termsrvVersion), "", " termsrv.dll " & termsrvVersion & ".")
        If active Then Return Make(HealthState.Ok, "Active: the console and each connection have their own session." & version)
        If installed Then Return Make(HealthState.Info, "Installed but off: one session at a time. Switch it on with 'Use RDP Wrapper' below." & version)
        Return Make(HealthState.Info, "Not installed: one session at a time; signing in at the console disconnects the remote apps." & version)
    End Function

    Public Shared Function OneSession(wrapperActive As Boolean, singleSession As Boolean) As HealthResult
        If singleSession = HostRules.OneSessionRecommended(wrapperActive) Then
            Return Make(HealthState.Ok, If(singleSession, "On, as recommended without the RDP wrapper.", "Off, as recommended with the RDP wrapper."))
        End If
        Return Make(HealthState.Attention, If(singleSession, "On, although the RDP wrapper is active.", "Off, although the RDP wrapper is not active."))
    End Function

    ''' <summary>Limits in milliseconds; -1 = not configured, 0 = never.</summary>
    Public Shared Function SessionLimits(disconnectedMs As Integer, remoteAppLogoffMs As Integer) As HealthResult
        If remoteAppLogoffMs > 0 Then
            Return Make(HealthState.Attention, "The RemoteApp logoff limit is set: Windows also applies it to sessions cut off with apps open, and their unsaved work is lost.")
        End If
        If disconnectedMs > 0 AndAlso disconnectedMs < 600000 Then
            Return Make(HealthState.Attention, "Disconnected sessions are ended after less than 10 minutes, also those cut off with apps open.")
        End If
        If disconnectedMs <= 0 Then Return Make(HealthState.Info, "Disconnected sessions are never ended; close them with Close session in RemoteApp Tray.")
        Return Make(HealthState.Ok, "A disconnected session is kept long enough to reconnect to it.")
    End Function

    Public Shared Function Graphics(policyValue As Integer) As HealthResult
        If policyValue = 1 Then Return Make(HealthState.Ok, "Remote sessions draw with the graphics adapter.")
        Return Make(HealthState.Attention, "Remote sessions draw without the graphics adapter (Microsoft Basic Render Driver).")
    End Function

    ''' <summary>
    ''' True when the first failure action of a service is "restart". The value is the registry
    ''' value FailureActions: a header of 20 bytes (count at offset 12), then 8 bytes per action
    ''' (type, delay); type 1 = restart the service.
    ''' </summary>
    Public Shared Function RestartsOnFailure(failureActions As Byte()) As Boolean
        If failureActions Is Nothing OrElse failureActions.Length < 28 Then Return False
        Dim count = BitConverter.ToInt32(failureActions, 12)
        If count < 1 Then Return False
        Return BitConverter.ToInt32(failureActions, 20) = 1
    End Function

    Public Shared Function ServiceRecovery(failureActions As Byte()) As HealthResult
        If RestartsOnFailure(failureActions) Then Return Make(HealthState.Ok, "Windows restarts the Remote Desktop service if it stops unexpectedly.")
        Return Make(HealthState.Attention, "If the Remote Desktop service stops unexpectedly, it stays stopped until it is started by hand.")
    End Function

    ''' <summary>Time limits in seconds for the plugged-in state; 0 = never, -1 = could not be read.</summary>
    Public Shared Function Sleep(standbySeconds As Integer, hibernateSeconds As Integer) As HealthResult
        If standbySeconds < 0 OrElse hibernateSeconds < 0 Then Return Make(HealthState.Info, "The power plan could not be read.")
        If standbySeconds = 0 AndAlso hibernateSeconds = 0 Then Return Make(HealthState.Ok, "This computer never sleeps or hibernates by itself.")
        Dim parts As New List(Of String)
        If standbySeconds > 0 Then parts.Add("sleeps after " & Minutes(standbySeconds))
        If hibernateSeconds > 0 Then parts.Add("hibernates after " & Minutes(hibernateSeconds))
        Return Make(HealthState.Attention, "This computer " & String.Join(" and ", parts.ToArray()) & " without input; remote apps are cut off when it does.")
    End Function

    Private Shared Function Minutes(seconds As Integer) As String
        If seconds < 120 Then Return seconds & " seconds"
        Return (seconds \ 60) & " minutes"
    End Function

    ''' <summary>Number of network adapters Windows may turn off to save power; -1 = could not be read.</summary>
    Public Shared Function NetworkPowerSaving(adapters As Integer) As HealthResult
        If adapters < 0 Then Return Make(HealthState.Info, "The power setting of the network adapters could not be read.")
        If adapters = 0 Then Return Make(HealthState.Ok, "Windows does not turn off the network adapter to save power.")
        Return Make(HealthState.Attention, "Windows may turn off " & adapters & " network adapter(s) to save power; the connection drops when it does.")
    End Function

    ''' <summary>exclusions = Nothing when Microsoft Defender could not be asked.</summary>
    Public Shared Function DefenderExclusion(wrapperFolder As String, exclusions As String()) As HealthResult
        If String.IsNullOrEmpty(wrapperFolder) Then Return Make(HealthState.Info, "The RDP wrapper is not installed; nothing to exclude.")
        If exclusions Is Nothing Then Return Make(HealthState.Info, "Microsoft Defender could not be asked for its exclusions (turned off, or managed by another program).")
        Dim folder = wrapperFolder.TrimEnd("\"c)
        For Each item In exclusions
            If String.Equals(item.Trim().TrimEnd("\"c), folder, StringComparison.OrdinalIgnoreCase) Then
                Return Make(HealthState.Ok, "Microsoft Defender does not scan " & folder & ".")
            End If
        Next
        Return Make(HealthState.Attention, "Microsoft Defender may quarantine the wrapper files in " & folder & ", because they patch the Remote Desktop service.")
    End Function

    ''' <summary>The policy "Select the target Feature Update version".</summary>
    Public Shared Function VersionPin(targetEnabled As Boolean, targetVersion As String, currentVersion As String, isServer As Boolean) As HealthResult
        If isServer Then Return Make(HealthState.Info, "Not used on Windows Server.")
        If String.IsNullOrEmpty(currentVersion) Then Return Make(HealthState.Info, "The Windows version could not be read.")
        If targetEnabled AndAlso String.Equals(targetVersion, currentVersion, StringComparison.OrdinalIgnoreCase) Then
            Return Make(HealthState.Ok, "Windows stays on version " & currentVersion & " and still gets the monthly updates. Monthly updates can also replace termsrv.dll.")
        End If
        If targetEnabled Then Return Make(HealthState.Info, "Windows Update is set to move to version " & targetVersion & "; this computer has " & currentVersion & ".")
        Return Make(HealthState.Info, "Optional: keep Windows on version " & currentVersion & ", so a new Windows version does not replace the termsrv.dll the RDP wrapper works with. Monthly updates still come.")
    End Function

    Public Shared Function Capitalize(text As String) As String
        If String.IsNullOrEmpty(text) Then Return text
        Return Char.ToUpperInvariant(text(0)) & text.Substring(1)
    End Function

End Class
