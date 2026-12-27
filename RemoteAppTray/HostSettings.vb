Imports Microsoft.Win32

''' <summary>
''' Settings of this computer as a Remote Desktop client, and of RemoteApp Tray itself.
''' </summary>
Module HostSettings

    Private Const AppKeyPath As String = "Software\RemoteApp Tray"
    Private Const RunKeyPath As String = "Software\Microsoft\Windows\CurrentVersion\Run"
    Private Const RunValueName As String = "RemoteApp Tray"

    ' April 2026 Remote Desktop update: dialog with all redirections off for every .rdp file.
    ' RedirectionWarningDialogVersion = 1 brings back the previous dialog (redirections as in the file).
    Private Const ClientPolicyPath As String = "Software\Policies\Microsoft\Windows NT\Terminal Services\Client"
    Private Const ClientUserPath As String = "Software\Microsoft\Terminal Server Client"

    Public Property AppsFolder As String
        Get
            Using key = Registry.CurrentUser.OpenSubKey(AppKeyPath, False)
                Dim value = If(key Is Nothing, Nothing, TryCast(key.GetValue("AppsFolder"), String))
                If String.IsNullOrEmpty(value) Then
                    value = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteApp Tray", "Apps")
                End If
                Return value
            End Using
        End Get
        Set(value As String)
            Using key = Registry.CurrentUser.CreateSubKey(AppKeyPath)
                key.SetValue("AppsFolder", value, RegistryValueKind.String)
            End Using
        End Set
    End Property

    Public Property StartWithWindows As Boolean
        Get
            Using key = Registry.CurrentUser.OpenSubKey(RunKeyPath, False)
                Return key IsNot Nothing AndAlso key.GetValue(RunValueName) IsNot Nothing
            End Using
        End Get
        Set(value As Boolean)
            Using key = Registry.CurrentUser.CreateSubKey(RunKeyPath)
                If value Then
                    key.SetValue(RunValueName, """" & Application.ExecutablePath & """", RegistryValueKind.String)
                Else
                    key.DeleteValue(RunValueName, False)
                End If
            End Using
        End Set
    End Property

    ''' <summary>
    ''' When RemoteApp Tray starts with Windows, the entry points to the copy running now.
    ''' A newer version unpacked in another folder would otherwise leave Windows starting the old one.
    ''' </summary>
    Public Sub RefreshStartWithWindows()
        Try
            Dim expected = """" & Application.ExecutablePath & """"
            Using key = Registry.CurrentUser.OpenSubKey(RunKeyPath, True)
                If key Is Nothing Then Return
                Dim current = TryCast(key.GetValue(RunValueName), String)
                If current Is Nothing Then Return
                If Not String.Equals(current, expected, StringComparison.OrdinalIgnoreCase) Then
                    key.SetValue(RunValueName, expected, RegistryValueKind.String)
                End If
            End Using
        Catch
        End Try
    End Sub

    ''' <summary>Keep the tray icon on the taskbar instead of the overflow menu (on by default).</summary>
    Public Property ShowOnTaskbar As Boolean
        Get
            Using key = Registry.CurrentUser.OpenSubKey(AppKeyPath, False)
                Return key Is Nothing OrElse Convert.ToInt32(key.GetValue("ShowOnTaskbar", 1)) = 1
            End Using
        End Get
        Set(value As Boolean)
            Using key = Registry.CurrentUser.CreateSubKey(AppKeyPath)
                key.SetValue("ShowOnTaskbar", If(value, 1, 0), RegistryValueKind.DWord)
            End Using
            PromoteTrayIcon(value)
        End Set
    End Property

    ''' <summary>
    ''' Windows 11 keeps one entry per tray icon under HKCU\Control Panel\NotifyIconSettings;
    ''' IsPromoted = 1 shows the icon on the taskbar, 0 moves it to the overflow menu.
    ''' The entry is created by Windows the first time the icon is shown.
    ''' </summary>
    Public Sub PromoteTrayIcon(promote As Boolean)
        Try
            Dim exeName = "\" & IO.Path.GetFileName(Application.ExecutablePath).ToLowerInvariant()
            Using root = Registry.CurrentUser.OpenSubKey("Control Panel\NotifyIconSettings", False)
                If root Is Nothing Then Return
                For Each id In root.GetSubKeyNames()
                    Using entry = root.OpenSubKey(id, True)
                        If entry Is Nothing Then Continue For
                        Dim exe = Convert.ToString(entry.GetValue("ExecutablePath", "")).ToLowerInvariant()
                        If exe.EndsWith(exeName) Then
                            entry.SetValue("IsPromoted", If(promote, 1, 0), RegistryValueKind.DWord)
                        End If
                    End Using
                Next
            End Using
        Catch
        End Try
    End Sub

    ''' <summary>True when the pre-April 2026 connection dialog is in use.</summary>
    Public ReadOnly Property ClassicConnectionDialog As Boolean
        Get
            Using key = Registry.LocalMachine.OpenSubKey(ClientPolicyPath, False)
                If key Is Nothing Then Return False
                Return Convert.ToInt32(key.GetValue("RedirectionWarningDialogVersion", 0)) = 1
            End Using
        End Get
    End Property

    ''' <summary>
    ''' True once when the classic dialog was turned on from RemoteApp Tray and the policy value
    ''' is gone (Microsoft describes it as temporary; an update can remove it).
    ''' </summary>
    Public Function ClassicConnectionDialogLost() As Boolean
        Try
            Dim current = ClassicConnectionDialog
            Using key = Registry.CurrentUser.CreateSubKey(AppKeyPath)
                Dim wanted = key.GetValue("ClassicDialogWanted")
                If wanted Is Nothing Then
                    ' Turned on with an earlier version, which kept no record
                    If current Then key.SetValue("ClassicDialogWanted", 1, RegistryValueKind.DWord)
                    Return False
                End If
                If Convert.ToInt32(wanted) = 1 AndAlso Not current Then
                    key.SetValue("ClassicDialogWanted", 0, RegistryValueKind.DWord)
                    Return True
                End If
            End Using
        Catch
        End Try
        Return False
    End Function

    Private Sub RememberClassicConnectionDialog(enabled As Boolean)
        Try
            Using key = Registry.CurrentUser.CreateSubKey(AppKeyPath)
                key.SetValue("ClassicDialogWanted", If(enabled, 1, 0), RegistryValueKind.DWord)
            End Using
        Catch
        End Try
    End Sub

    ''' <summary>Writes the policy value. Needs administrator rights.</summary>
    Public Sub WriteClassicConnectionDialog(enabled As Boolean)
        Using key = Registry.LocalMachine.CreateSubKey(ClientPolicyPath)
            If enabled Then
                key.SetValue("RedirectionWarningDialogVersion", 1, RegistryValueKind.DWord)
            Else
                key.DeleteValue("RedirectionWarningDialogVersion", False)
            End If
        End Using
    End Sub

    ''' <summary>Marks the one-time "opening Remote Desktop files" notice as accepted for this user.</summary>
    Public Sub AcceptRdpLaunchNotice()
        Using key = Registry.CurrentUser.CreateSubKey(ClientUserPath)
            key.SetValue("RdpLaunchConsentAccepted", 1, RegistryValueKind.DWord)
        End Using
    End Sub

    ''' <summary>
    ''' Changes the classic dialog setting, starting an elevated copy of this program when needed.
    ''' Returns True when the setting was applied.
    ''' </summary>
    Public Function SetClassicConnectionDialog(enabled As Boolean) As Boolean
        If enabled Then AcceptRdpLaunchNotice()
        Try
            WriteClassicConnectionDialog(enabled)
            RememberClassicConnectionDialog(enabled)
            Return True
        Catch ex As UnauthorizedAccessException
        Catch ex As Security.SecurityException
        End Try

        Try
            Dim info As New ProcessStartInfo(Application.ExecutablePath, "--classic-dialog " & If(enabled, "on", "off")) With {
                .Verb = "runas",
                .UseShellExecute = True
            }
            Using p = Process.Start(info)
                p.WaitForExit()
                If p.ExitCode = 0 Then RememberClassicConnectionDialog(enabled)
                Return p.ExitCode = 0
            End Using
        Catch ex As ComponentModel.Win32Exception
            ' The user cancelled the administrator prompt
            Return False
        End Try
    End Function

End Module
