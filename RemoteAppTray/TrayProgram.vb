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
            RefreshStartWithWindows()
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
                                          If ClassicConnectionDialogLost() Then
                                              Icon.ShowBalloonTip(20000, "RemoteApp Tray", "The classic connection dialog is no longer set on this computer (for example after a Windows update), so remote apps ask again with clipboard and drives unticked. Turn it on again in Settings.", ToolTipIcon.Warning)
                                          End If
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

    ''' <summary>A menu shows "&amp;" as an underline of the next letter; doubled, it is shown as it is.</summary>
    Private Shared Function MenuText(text As String) As String
        Return text.Replace("&", "&&")
    End Function

    Private Sub BuildMenu()
        Menu.Items.Clear()
        Dim apps = LoadApps()
        Dim hosts = apps.Select(Function(a) a.Host).Distinct().OrderBy(Function(h) h).ToList()

        ' Apps
        Menu.Items.Add(Header("Apps"))
        If LoadAppsError <> "" Then
            Menu.Items.Add(New ToolStripMenuItem("The apps folder cannot be read: " & MenuText(LoadAppsError)) With {.Enabled = False})
        ElseIf apps.Count = 0 Then
            Menu.Items.Add(New ToolStripMenuItem("No .rdp files in the apps folder") With {.Enabled = False})
        Else
            Dim multipleHosts = apps.Select(Function(a) a.Host).Distinct().Count() > 1
            For Each app In apps
                Dim a = app
                Dim text = MenuText(If(multipleHosts, a.Name & "   (" & a.Host & ")", a.Name))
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
            Menu.Items.Add(New ToolStripMenuItem("Close session" & suffix, Nothing, Sub(s, e) RunSafe(Sub() CloseSession(h, template))) With {
                .ToolTipText = "Logs off the remote session on the VM and closes the remote apps in it."
            })
        Next

        ' Saved credentials per VM
        If hosts.Count > 0 Then
            Menu.Items.Add(New ToolStripSeparator())
            Menu.Items.Add(Header("Credentials"))
            For Each host In hosts
                Dim h = host
                Dim saved = SavedUser(h)
                Dim user = saved
                If user Is Nothing Then
                    Dim fromFile = apps.FirstOrDefault(Function(a) a.Host = h AndAlso Not String.IsNullOrEmpty(a.UserName))
                    If fromFile IsNot Nothing Then user = fromFile.UserName
                End If
                Dim text = If(saved Is Nothing, h & "   -   save...", h & "   -   " & saved & " (change...)")
                Menu.Items.Add(New ToolStripMenuItem(text, Nothing, Sub(s, e) EditCredentials(h, user)))
            Next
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

    Private Sub CloseSession(host As String, template As RdpApp)
        Dim answer = MessageBox.Show("Close the remote session on " & host & "?" & vbCrLf & vbCrLf &
                                     "The remote apps open on it are closed and unsaved work in them is lost. The session of the VMware console is not affected.",
                                     "RemoteApp Tray", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
        If answer = DialogResult.OK Then LaunchLogoff(host, template)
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
