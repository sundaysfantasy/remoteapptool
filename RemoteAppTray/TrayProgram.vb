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
    Private StatusTimer As Windows.Forms.Timer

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
        Menu = New ContextMenuStrip With {.Font = UiFont(9.5), .ShowImageMargin = True, .ImageScalingSize = New Size(Px(18), Px(18))}
        AddHandler Menu.Opening, Sub(s, e)
                                     ' Built from the last known state of the VMs; the new check runs in the background
                                     BuildMenu()
                                     RefreshStatus()
                                 End Sub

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

        ' State of the VMs: checked now and every 30 seconds, never while the menu opens
        RefreshStatus()
        StatusTimer = New Windows.Forms.Timer With {.Interval = 30000}
        AddHandler StatusTimer.Tick, Sub(s, e) RefreshStatus()
        StatusTimer.Start()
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

    ''' <summary>The port of each VM: from the VM store, otherwise from its first .rdp file.</summary>
    Private Shared Function PortOf(host As String, apps As IEnumerable(Of RdpApp)) As Integer
        Dim stored = VmStore.Find(host)
        If stored IsNot Nothing Then Return stored.Port
        Dim first = apps.FirstOrDefault(Function(a) a.Host = host)
        Return If(first Is Nothing, RdpBuilder.DefaultPort, first.Port)
    End Function

    Private Shared Function HostsOf(apps As IEnumerable(Of RdpApp)) As List(Of String)
        Return apps.Select(Function(a) a.Host).Concat(VmStore.Known().Select(Function(v) v.Host)).Distinct().OrderBy(Function(h) h).ToList()
    End Function

    ''' <summary>Starts the check of every VM in the background; the menu shows the last known answers.</summary>
    Private Sub RefreshStatus()
        Try
            Dim apps = LoadApps()
            For Each host In HostsOf(apps)
                VmStatus.Refresh(host, PortOf(host, apps))
            Next
        Catch
        End Try
    End Sub

    Private Sub BuildMenu()
        Menu.Items.Clear()
        Dim apps = LoadApps()
        Dim hosts = HostsOf(apps)

        If LoadAppsError <> "" Then
            Menu.Items.Add(New ToolStripMenuItem("The apps folder cannot be read: " & MenuText(LoadAppsError)) With {.Enabled = False})
            Menu.Items.Add(New ToolStripSeparator())
        ElseIf hosts.Count = 0 Then
            Menu.Items.Add(New ToolStripMenuItem("No VM yet - use Add VM") With {.Enabled = False})
            Menu.Items.Add(New ToolStripSeparator())
        End If

        ' One section per VM
        For Each host In hosts
            Dim h = host
            Dim template = TemplateFor(h, apps)
            Dim online = VmStatus.IsOnline(h)
            Dim status = If(online.HasValue, If(online.Value, "   online", "   offline"), "")
            Menu.Items.Add(Header(MenuText(h) & status))

            ' What RemoteApp Guest last reported as not in order in the VM
            Dim report = VmStore.CachedReport(h)
            If report IsNot Nothing Then
                Dim problems = GuestData.StateProblems(report.State, Application.ProductVersion)
                If problems.Count > 0 Then
                    ' The state is the one of the last Refresh apps or Close session, not a live one
                    Menu.Items.Add(New ToolStripMenuItem(MenuText("At the last check: " & problems(0))) With {
                        .Enabled = False, .ToolTipText = String.Join(vbCrLf, problems.ToArray())})
                End If
            End If

            Dim hostApps = apps.Where(Function(a) a.Host = h).ToList()
            If hostApps.Count = 0 Then
                Menu.Items.Add(New ToolStripMenuItem("No apps yet - use Refresh apps in the VM settings") With {.Enabled = False})
            End If
            For Each app In hostApps
                Dim a = app
                Menu.Items.Add(New ToolStripMenuItem(MenuText(a.Name), AppImage(a.FilePath), Sub(s, e) RunSafe(Sub() LaunchApp(a))))
            Next
            Menu.Items.Add(New ToolStripMenuItem("File Explorer", Nothing, Sub(s, e) RunSafe(Sub()
                                                                                                If ConfirmOffline(h) Then LaunchExplorer(h, template)
                                                                                            End Sub)))
            Menu.Items.Add(New ToolStripMenuItem("Full desktop", Nothing, Sub(s, e) RunSafe(Sub()
                                                                                               If ConfirmOffline(h) Then LaunchDesktop(h, template)
                                                                                           End Sub)) With {
                .ToolTipText = "Without RDP Wrapper in the VM this takes over the session of the VMware console."
            })
            Menu.Items.Add(New ToolStripMenuItem("Close session", Nothing, Sub(s, e) RunSafe(Sub() CloseSession(h, template))) With {
                .ToolTipText = "Logs off the remote session on the VM and closes the remote apps in it."
            })

            Dim saved = SavedUser(h)
            Dim user = saved
            If user Is Nothing Then
                Dim fromFile = hostApps.FirstOrDefault(Function(a) Not String.IsNullOrEmpty(a.UserName))
                If fromFile IsNot Nothing Then user = fromFile.UserName
            End If
            Dim vmMenu As New ToolStripMenuItem("VM settings")
            vmMenu.DropDownItems.Add(New ToolStripMenuItem("Refresh apps...", Nothing, Sub(s, e) RunSafe(Sub() RefreshApps(h))) With {
                .ToolTipText = "Reads the programs of the Start Menu of the VM; you choose which ones appear here."})
            vmMenu.DropDownItems.Add(New ToolStripMenuItem("RDP options...", Nothing, Sub(s, e) RunSafe(Sub() EditOptions(h))) With {
                .ToolTipText = "Clipboard, drives, monitors and the other connection options of the apps added from here."})
            vmMenu.DropDownItems.Add(New ToolStripMenuItem(If(saved Is Nothing, "Save credentials...", "Credentials: " & MenuText(saved) & " (change...)"), Nothing, Sub(s, e) EditCredentials(h, user)))
            If VmStore.Find(h) IsNot Nothing Then
                vmMenu.DropDownItems.Add(New ToolStripMenuItem("Remove VM...", Nothing, Sub(s, e) RunSafe(Sub() RemoveVm(h))))
            End If
            Menu.Items.Add(vmMenu)
            Menu.Items.Add(New ToolStripSeparator())
        Next

        ' Other
        Menu.Items.Add(New ToolStripMenuItem("Add VM...", Nothing, Sub(s, e) RunSafe(Sub() AddVm())))
        Menu.Items.Add(New ToolStripMenuItem("Open apps folder", Nothing, Sub(s, e) RunSafe(Sub()
                                                                                                   IO.Directory.CreateDirectory(AppsFolder)
                                                                                                   Process.Start(AppsFolder)
                                                                                               End Sub)))
        Menu.Items.Add(New ToolStripMenuItem("Settings...", Nothing, Sub(s, e) ShowSettings()))
        Menu.Items.Add(New ToolStripMenuItem("Exit", Nothing, Sub(s, e) ExitTray()))
    End Sub

    ''' <summary>True to go on. A VM that did not answer the last check gets a question first.</summary>
    Private Function ConfirmOffline(host As String) As Boolean
        Dim online = VmStatus.IsOnline(host)
        If Not online.HasValue OrElse online.Value Then Return True
        Return MessageBox.Show(host & " did not answer the last check. It may be off or still starting." & vbCrLf & vbCrLf & "Try to connect anyway?",
                               "RemoteApp Tray", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes
    End Function

    Private Sub LaunchApp(app As RdpApp)
        If ConfirmOffline(app.Host) Then Launch(app)
    End Sub

    Private Sub AddVm()
        Using w As New AddVmWindow()
            If w.ShowDialog() <> DialogResult.OK Then Return
            Dim existing = VmStore.Find(w.Result.Host)
            If existing IsNot Nothing Then w.Result.Options = existing.Options
            VmStore.Save(w.Result)
            VmStatus.Refresh(w.Result.Host, w.Result.Port)
            If MessageBox.Show(w.Result.Host & " was added." & vbCrLf & vbCrLf & "Read the programs of the VM now? The VM must be running, and Host Options must have been saved in it.",
                               "RemoteApp Tray", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
                RefreshApps(w.Result.Host)
            End If
        End Using
    End Sub

    ''' <summary>A VM known only from .rdp files put there by hand becomes a stored VM when it is first changed here.</summary>
    Private Function StoredVm(host As String) As VmInfo
        Dim vm = VmStore.Find(host)
        If vm Is Nothing Then
            vm = New VmInfo With {.Host = host, .Port = PortOf(host, LoadApps())}
            VmStore.Save(vm)
        End If
        Return vm
    End Function

    Private Shared Sub CopyFolder(source As String, target As String)
        If Directory.Exists(target) Then Directory.Delete(target, True)
        Directory.CreateDirectory(target)
        For Each file In Directory.GetFiles(source)
            IO.File.Copy(file, Path.Combine(target, Path.GetFileName(file)), True)
        Next
    End Sub

    ''' <summary>Asks the VM for its programs, lets the user tick them and writes their .rdp files.</summary>
    Private Sub RefreshApps(host As String)
        If Not ConfirmOffline(host) Then Return
        Dim template = TemplateFor(host, LoadApps())
        Dim folder As String = Nothing
        Dim report As GuestReport
        Try
            report = GuestRunner.Run(host, template, "inventory", 120, False, folder)
            If report Is Nothing Then Return
            CopyFolder(folder, VmStore.CacheFolder(host))
        Finally
            GuestRunner.RemoveFolder(folder)
        End Try

        Dim vm = StoredVm(host)
        Dim vmFolder = VmStore.VmFolder(host)
        Dim ticked As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If Directory.Exists(vmFolder) Then
            For Each file In Directory.GetFiles(vmFolder, "*.rdp")
                ticked.Add(Path.GetFileNameWithoutExtension(file))
            Next
        End If

        Using picker As New AppPickerWindow(host, report.Apps, VmStore.CacheFolder(host), ticked)
            If picker.ShowDialog() <> DialogResult.OK Then Return
            Dim chosen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each app In picker.Selected
                WriteAppFile(vm, app, VmStore.CacheFolder(host))
                chosen.Add(GuestData.SafeFileName(app.Name))
            Next
            ' A program of the list that is no longer ticked loses its entry; other files in the folder stay
            For Each app In report.Apps
                Dim name = GuestData.SafeFileName(app.Name)
                If chosen.Contains(name) Then Continue For
                For Each extension In New String() {".rdp", ".png"}
                    Dim file = Path.Combine(vmFolder, name & extension)
                    If IO.File.Exists(file) Then IO.File.Delete(file)
                Next
            Next
        End Using
    End Sub

    ''' <summary>Edits the RDP options of a VM and writes them into the .rdp files made from its list.</summary>
    Private Sub EditOptions(host As String)
        Dim vm = StoredVm(host)
        Dim before = RdpOptionsStore.Parse(vm.Options)
        Dim after As String(,)
        Using editor As New RDPOptionsWindow()
            after = editor.EditAdditionalOptions(before)
        End Using
        Dim text = RdpOptionsStore.Serialize(after)
        If text = RdpOptionsStore.Serialize(before) Then Return
        vm.Options = text
        VmStore.Save(vm)

        Dim report = VmStore.CachedReport(host)
        Dim vmFolder = VmStore.VmFolder(host)
        If report Is Nothing OrElse Not Directory.Exists(vmFolder) Then Return
        For Each app In report.Apps
            If IO.File.Exists(Path.Combine(vmFolder, GuestData.SafeFileName(app.Name) & ".rdp")) Then WriteAppFile(vm, app, Nothing)
        Next
    End Sub

    Private Sub RemoveVm(host As String)
        Dim answer = MessageBox.Show("Remove " & host & " from RemoteApp Tray?" & vbCrLf & vbCrLf &
                                     "The app entries made from its list are deleted. Nothing changes in the VM, and .rdp files you put in the apps folder yourself stay.",
                                     "RemoteApp Tray", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
        If answer <> DialogResult.OK Then Return
        Dim report = VmStore.CachedReport(host)
        Dim vmFolder = VmStore.VmFolder(host)
        If report IsNot Nothing AndAlso Directory.Exists(vmFolder) Then
            For Each app In report.Apps
                For Each extension In New String() {".rdp", ".png"}
                    Dim file = Path.Combine(vmFolder, GuestData.SafeFileName(app.Name) & extension)
                    If IO.File.Exists(file) Then IO.File.Delete(file)
                Next
            Next
            Try
                If Directory.GetFileSystemEntries(vmFolder).Length = 0 Then Directory.Delete(vmFolder)
            Catch
            End Try
        End If
        GuestRunner.RemoveFolder(VmStore.CacheFolder(host))
        VmStore.Remove(host)
    End Sub

    Private Sub CloseSession(host As String, template As RdpApp)
        ' The windows open in the session, when RemoteApp Guest answers in time
        Dim open As List(Of String) = Nothing
        Dim folder As String = Nothing
        Try
            ' Asked only from a VM where RemoteApp Guest already answered once (Refresh apps):
            ' on a VM without it, the request would end in an error window of Remote Desktop
            Dim report As GuestReport = Nothing
            If VmStore.CachedReport(host) IsNot Nothing AndAlso VmStatus.IsOnline(host).GetValueOrDefault(True) Then
                report = GuestRunner.Run(host, template, "windows", 25, True, folder)
            End If
            If report IsNot Nothing Then
                open = report.Windows
                Try
                    ' Keep the state of the VM for the menu; the list of programs stays the one of the last Refresh apps
                    Dim cached = VmStore.CachedReport(host)
                    If cached IsNot Nothing Then
                        cached.State = report.State
                        cached.Windows = report.Windows
                        GuestData.Save(cached, Path.Combine(VmStore.CacheFolder(host), GuestData.ReportFileName))
                    End If
                Catch
                End Try
            End If
        Finally
            GuestRunner.RemoveFolder(folder)
        End Try

        Dim text = "Close the remote session on " & host & "?" & vbCrLf & vbCrLf
        If open Is Nothing Then
            text &= "The remote apps open on it are closed and unsaved work in them is lost. (The list of open windows could not be read from the VM.)"
        ElseIf open.Count = 0 Then
            text &= "No app window is open in it."
        Else
            text &= "These windows are closed and unsaved work in them is lost:" & vbCrLf & vbCrLf & "  " & String.Join(vbCrLf & "  ", open.Take(12).ToArray())
            If open.Count > 12 Then text &= vbCrLf & "  ... and " & (open.Count - 12) & " more"
        End If
        text &= vbCrLf & vbCrLf & "The session of the VMware console is not affected."
        Dim answer = MessageBox.Show(text, "RemoteApp Tray", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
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
