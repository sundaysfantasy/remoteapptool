Imports System.Threading

''' <summary>
''' RemoteApp Tray: launches RemoteApps from .rdp files and manages their sessions
''' from the notification area.
''' </summary>
Public Class TrayProgram
    Inherits ApplicationContext

    Private ReadOnly Icon As NotifyIcon
    Private ReadOnly Menu As ContextMenuStrip
    Private Settings As SettingsWindow

    <STAThread>
    Public Shared Sub Main(args As String())
        ' Elevated helper: only writes the machine policy and exits
        If args.Length = 2 AndAlso args(0) = "--classic-dialog" Then
            Try
                WriteClassicConnectionDialog(args(1) = "on")
                Environment.Exit(0)
            Catch
                Environment.Exit(1)
            End Try
        End If

        Dim created As Boolean
        Using mutex As New Mutex(True, "RemoteAppTray-" & Environment.UserName, created)
            If Not created Then
                ' Another copy is running (for example an older version started with Windows):
                ' close it, so the copy just started (usually the newer one) takes over.
                Dim current = Process.GetCurrentProcess()
                For Each other In Process.GetProcessesByName(current.ProcessName)
                    If other.Id <> current.Id AndAlso other.SessionId = current.SessionId Then
                        Try
                            other.Kill()
                            other.WaitForExit(5000)
                        Catch
                        End Try
                    End If
                Next
                Try
                    If Not mutex.WaitOne(5000) Then Return
                Catch ex As AbandonedMutexException
                    ' The closed copy owned the mutex; it now belongs to this one
                End Try
            End If
            Application.EnableVisualStyles()
            Application.SetCompatibleTextRenderingDefault(False)
            Application.Run(New TrayProgram())
        End Using
    End Sub

    Public Sub New()
        Menu = New ContextMenuStrip With {.Font = UiFont(9.5), .ShowImageMargin = False}
        AddHandler Menu.Opening, Sub(s, e) BuildMenu()

        Icon = New NotifyIcon With {
            .Icon = LoadTrayIcon(),
            .Text = "RemoteApp Tray",
            .ContextMenuStrip = Menu,
            .Visible = True
        }
        AddHandler Icon.MouseUp, Sub(s, e)
                                     If e.Button = MouseButtons.Left Then
                                         ' Show the same menu on left click
                                         Dim show = GetType(NotifyIcon).GetMethod("ShowContextMenu", Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic)
                                         If show IsNot Nothing Then show.Invoke(Icon, Nothing)
                                     End If
                                 End Sub
        BuildMenu()

        ' Windows creates the tray icon entry a moment after the icon is shown
        Dim promoteTimer As New Windows.Forms.Timer With {.Interval = 3000}
        AddHandler promoteTimer.Tick, Sub(s, e)
                                          promoteTimer.Stop()
                                          promoteTimer.Dispose()
                                          If ShowOnTaskbar Then PromoteTrayIcon(True)
                                      End Sub
        promoteTimer.Start()
    End Sub

    Private Shared Function LoadTrayIcon() As Icon
        Try
            Return Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        Catch
            Return SystemIcons.Application
        End Try
    End Function

    Private Function Header(text As String) As ToolStripLabel
        Return New ToolStripLabel(text) With {.Font = UiFont(9, FontStyle.Bold), .ForeColor = TextSecondary}
    End Function

    Private Sub BuildMenu()
        Menu.Items.Clear()
        Dim apps = LoadApps()
        Dim hosts = apps.Select(Function(a) a.Host).Distinct().OrderBy(Function(h) h).ToList()
        Dim connected = ConnectedHosts(hosts)

        ' Apps
        Menu.Items.Add(Header("Apps"))
        If apps.Count = 0 Then
            Menu.Items.Add(New ToolStripMenuItem("No .rdp files in the apps folder") With {.Enabled = False})
        Else
            Dim multipleHosts = apps.Select(Function(a) a.Host).Distinct().Count() > 1
            For Each app In apps
                Dim a = app
                Dim text = If(multipleHosts, a.Name & "   (" & a.Host & ")", a.Name)
                Menu.Items.Add(New ToolStripMenuItem(text, Nothing, Sub(s, e) RunSafe(Sub() Launch(a))))
            Next
        End If

        ' File Explorer and full desktop for each VM
        For Each host In hosts
            Dim h = host
            Dim template = apps.FirstOrDefault(Function(a) a.Host = h)
            Dim suffix = If(hosts.Count > 1, "   (" & h & ")", "")
            Menu.Items.Add(New ToolStripMenuItem("File Explorer" & suffix, Nothing, Sub(s, e) RunSafe(Sub() LaunchExplorer(h, template))))
            Menu.Items.Add(New ToolStripMenuItem("Full desktop" & suffix, Nothing, Sub(s, e) RunSafe(Sub() LaunchDesktop(h, template))) With {
                .ToolTipText = "Without RDP Wrapper in the VM this takes over the session of the VMware console."
            })
        Next

        ' Sessions per host
        If hosts.Count > 0 Then
            Menu.Items.Add(New ToolStripSeparator())
            Menu.Items.Add(Header("Sessions"))
            For Each host In hosts
                Dim h = host
                Dim isConnected = connected.Contains(h)
                Dim state = If(isConnected, "connected", "not connected")
                Dim item As New ToolStripMenuItem(h & "   -   " & state)
                Dim user = SavedUser(h)
                If user Is Nothing Then
                    Dim fromFile = apps.FirstOrDefault(Function(a) a.Host = h AndAlso Not String.IsNullOrEmpty(a.UserName))
                    If fromFile IsNot Nothing Then user = fromFile.UserName
                End If

                item.DropDownItems.Add(New ToolStripMenuItem("Disconnect", Nothing, Sub(s, e) RunSafe(Sub() Disconnect(h, user))) With {
                    .Enabled = isConnected,
                    .ToolTipText = "Closes the connection to this VM. The apps keep running in the VM; start any app again to get them back."
                })
                item.DropDownItems.Add(New ToolStripMenuItem("Log off", Nothing, Sub(s, e) ConfirmLogoff(h, user)) With {
                    .ToolTipText = "Ends the session in the VM and closes all its apps."
                })
                item.DropDownItems.Add(New ToolStripSeparator())
                item.DropDownItems.Add(New ToolStripMenuItem(If(SavedUser(h) Is Nothing, "Save credentials...", "Change saved credentials..."), Nothing, Sub(s, e) EditCredentials(h, user)))
                Menu.Items.Add(item)
            Next
            Menu.Items.Add(New ToolStripMenuItem("Disconnect all", Nothing, Sub(s, e) RunSafe(Sub() DisconnectAll())) With {
                .Enabled = connected.Count > 0,
                .ToolTipText = "Closes all Remote Desktop connections of this computer. The apps keep running in the VMs."
            })
        End If

        ' Other
        Menu.Items.Add(New ToolStripSeparator())
        Menu.Items.Add(New ToolStripMenuItem("Open apps folder", Nothing, Sub(s, e) RunSafe(Sub()
                                                                                                   IO.Directory.CreateDirectory(AppsFolder)
                                                                                                   Process.Start(AppsFolder)
                                                                                               End Sub)))
        Menu.Items.Add(New ToolStripMenuItem("Settings...", Nothing, Sub(s, e) ShowSettings()))
        Menu.Items.Add(New ToolStripMenuItem("Exit", Nothing, Sub(s, e) ExitTray()))
    End Sub

    Private Sub ConfirmLogoff(host As String, user As String)
        Dim answer = MessageBox.Show("Log off the session on " & host & "?" & vbCrLf & vbCrLf &
                                     "All apps in that session are closed. Unsaved work is lost.",
                                     "RemoteApp Tray", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning)
        If answer = DialogResult.OK Then RunSafe(Sub() Logoff(host, user))
    End Sub

    Private Sub EditCredentials(host As String, user As String)
        Using w As New CredentialsWindow(host, user)
            w.ShowDialog()
        End Using
    End Sub

    Private Sub ShowSettings()
        If Settings Is Nothing OrElse Settings.IsDisposed Then
            Settings = New SettingsWindow()
            Settings.Show()
        Else
            Settings.Activate()
        End If
    End Sub

    Private Sub RunSafe(action As Action)
        Try
            action()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "RemoteApp Tray", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub ExitTray()
        Icon.Visible = False
        Icon.Dispose()
        ExitThread()
    End Sub

End Class
