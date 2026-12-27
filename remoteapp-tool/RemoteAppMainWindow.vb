Imports System.Runtime.InteropServices
Imports System.ComponentModel
Imports RemoteAppLib

Public Class RemoteAppMainWindow

    Private Sub RemoteAppMainWindow_Disposed(sender As Object, e As EventArgs) Handles Me.Disposed
        If Not Me.WindowState = FormWindowState.Maximized Then
            My.Settings.MainWindowWidth = Me.Width
            My.Settings.MainWindowHeight = Me.Height
        End If
    End Sub

    Private Sub RemoteAppMainWindow_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Dim sra As New SystemRemoteApps
        sra.Init()
        
        Try
            TestIconLib()
        Catch ex As System.IO.FileNotFoundException
            MessageBox.Show("IconLib.dll is unavailable. Please add it to the RemoteApp Tool folder.")
            End
        End Try

        Me.Text = My.Application.Info.Title & " " & My.Application.Info.Version.ToString & " (" & System.Net.Dns.GetHostName & ")"
        If Not My.Computer.Keyboard.ShiftKeyDown Then
            If Not My.Settings.MainWindowWidth < Me.MinimumSize.Width Then Me.Width = My.Settings.MainWindowWidth
            If Not My.Settings.MainWindowHeight < Me.MinimumSize.Height Then Me.Height = My.Settings.MainWindowHeight
        End If
        HelpSystem.SetupTips(Me)
        AddSysMenuItems()
        ReloadApps()

        OfferChanges()
    End Sub

    ''' <summary>
    ''' Reads the state of this computer in the background and, when something is not set as
    ''' remote apps need and was not refused before, offers the changes with a tick each.
    ''' </summary>
    Private Sub OfferChanges()
        Threading.ThreadPool.QueueUserWorkItem(Sub(state)
                                                   Try
                                                       Dim slow = HostSystem.ReadSlowChecks()
                                                       If IsDisposed OrElse Not IsHandleCreated Then Return
                                                       BeginInvoke(New Action(Sub() ShowChanges(slow)))
                                                   Catch
                                                       ' The window was closed meanwhile
                                                   End Try
                                               End Sub)
    End Sub

    Private Sub ShowChanges(slow As HostSystem.SlowChecks)
        Try
            Dim changes = RemoteAppHostOptions.PendingChanges(slow)
            If changes.Count = 0 Then Return
            Using window As New PendingChangesWindow(changes)
                If window.ShowDialog(Me) <> DialogResult.OK Then Return
            End Using
            Dim needsRestart As Boolean
            Cursor = Cursors.WaitCursor
            Dim failed As List(Of String)
            Try
                failed = RemoteAppHostOptions.ApplyChanges(changes, needsRestart)
            Finally
                Cursor = Cursors.Default
            End Try
            If failed.Count > 0 Then
                MessageBox.Show(Me, "Not everything could be changed:" & vbCrLf & vbCrLf & String.Join(vbCrLf, failed.ToArray()) & vbCrLf & vbCrLf & "The rest was applied. See Tools > Host Options > Health check.", "RemoteApp Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
            If needsRestart Then RemoteAppHostOptions.AskRestart(Me)
        Catch ex As Exception
            MessageBox.Show(Me, "The state of this computer could not be checked: " & ex.Message, "RemoteApp Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    Public Sub ReloadApps()

        Dim SelectedIndex = -1
        Dim SelectedName = ""
        Dim ItemsCount = Me.AppList.Items.Count

        ' Save the selection if there is one
        If Me.AppList.SelectedItems.Count > 0 Then
            SelectedIndex = Me.AppList.SelectedItems(0).Index
            SelectedName = Me.AppList.SelectedItems(0).Text
        End If

        Me.AppList.Clear()

        Dim SystemApps As New SystemRemoteApps
        Dim Apps As New RemoteAppCollection

        Apps = SystemApps.GetAll

        For Each App As RemoteApp In Apps
            ' The entries used by RemoteApp Tray are managed from Host Options
            If App.Name = RemoteAppHostOptions.LogoffAppName OrElse App.Name = RemoteAppHostOptions.ExplorerAppName OrElse App.Name = RemoteAppHostOptions.DisconnectAppName OrElse App.Name = GuestData.GuestAppName Then Continue For

            ' Check if the image is already present in SmallIcons before adding it
            If Not Me.SmallIcons.Images.ContainsKey(App.Name) Then
                Dim TheBitmap = GetAppBitmap(App.Name)
                Me.SmallIcons.Images.Add(App.Name, TheBitmap)
            End If

            ' Create the ListView item
            Dim AppItem As New ListViewItem(App.Name)
            AppItem.ToolTipText = App.FullName
            AppItem.ImageKey = App.Name ' Use the ImageKey as it was set
            AppList.Items.Add(AppItem)
        Next

        ' If there was previously a selection AND
        ' and an app hasn't just been removed
        ' and if the text of that selection hasn't changed
        ' then select the item again.
        If SelectedIndex > -1 Then
            If Me.AppList.Items.Count >= ItemsCount Then
                If Me.AppList.Items(SelectedIndex).Text = SelectedName Then
                    Me.AppList.Items(SelectedIndex).Selected = True
                End If
            End If
        End If

        UpdateWindowStateBasedOnSelection()
    End Sub

    Private Sub AppList_DoubleClick(sender As Object, e As EventArgs) Handles AppList.DoubleClick
        If Me.AppList.SelectedItems.Count = 1 Then
            EditRemoteApp(Me.AppList.SelectedItems(0).Text)
        End If
    End Sub

    Private Sub AppList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles AppList.SelectedIndexChanged
        UpdateWindowStateBasedOnSelection()
    End Sub

    Private Sub UpdateWindowStateBasedOnSelection()
        If AppList.SelectedItems.Count = 1 Then
            Me.EditButton.Enabled = True
            Me.DeleteButton.Enabled = True
            Me.CreateClientConnection.Enabled = True
            Me.DuplicateToolStripMenuItem.Enabled = True
        Else
            Me.EditButton.Enabled = False
            Me.DeleteButton.Enabled = False
            Me.CreateClientConnection.Enabled = False
            Me.DuplicateToolStripMenuItem.Enabled = False
        End If

        If Me.AppList.Items.Count = 0 Then
            NoAppsLabel.Visible = True
        Else
            NoAppsLabel.Visible = False
        End If
    End Sub

    Private Sub EditButton_Click(sender As Object, e As EventArgs) Handles EditButton.Click
        If Me.AppList.SelectedItems.Count = 1 Then
            EditRemoteApp(Me.AppList.SelectedItems(0).Text)
        End If
    End Sub

    Private Sub EditRemoteApp(AppName As String)
        Dim sra As New SystemRemoteApps
        RemoteAppEditWindow.EditRemoteApp(sra.GetApp(AppName))
        DeleteImage(AppName)
        ReloadApps()
    End Sub

    Private Sub DeleteImage(AppName)
        If Me.SmallIcons.Images.ContainsKey(AppName) Then
            Me.SmallIcons.Images.RemoveByKey(AppName)
        End If
    End Sub

    Private Sub DeleteButton_Click(sender As Object, e As EventArgs) Handles DeleteButton.Click
        DeleteRemoteApp(AppList.SelectedItems(0).Text)
        DeleteImage(AppList.SelectedItems(0).Text)
        ReloadApps()
    End Sub

    Private Sub DeleteRemoteApp(ByVal AppName As String)
        If MessageBox.Show("Are you sure you want to remove " & AppName & "?", "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = Windows.Forms.DialogResult.Yes Then
            Dim sra As New SystemRemoteApps
            sra.DeleteApp(AppName)
        End If
    End Sub

    Private Sub CreateButton_Click(sender As Object, e As EventArgs) Handles CreateButton.Click
        RemoteAppEditWindow.CreateRemoteApp()
        ReloadApps()
    End Sub

    'System Menu Code (for about box)
    Private Declare Function AppendMenu Lib "user32.dll" Alias "AppendMenuA" (ByVal hMenu As IntPtr, ByVal uFlags As Int32, ByVal uIDNewItem As IntPtr, ByVal lpNewItem As String) As Boolean
    Private Declare Function GetSystemMenu Lib "user32.dll" (ByVal hWnd As IntPtr, ByVal bRevert As Boolean) As IntPtr
    Private Const MF_STRING As Integer = &H0
    Private Const MF_SEPARATOR As Integer = &H800
    Private Const WM_SYSCOMMAND = &H112

    Private Sub AddSysMenuItems()
        'Get the System Menus Handle.
        Dim hSysMenu As IntPtr = GetSystemMenu(Me.Handle, False)
        'Add a standard Separator Item.
        AppendMenu(hSysMenu, MF_SEPARATOR, 1000, Nothing)
        'Add an About Menu Item.
        AppendMenu(hSysMenu, MF_STRING, 1001, "About...")
    End Sub

    Protected Overrides Sub WndProc(ByRef m As System.Windows.Forms.Message)
        MyBase.WndProc(m)
        If (m.Msg = WM_SYSCOMMAND) Then
            Select Case m.WParam.ToInt32
                Case 1001
                    RemoteAppAboutWindow.ShowDialog()
            End Select
        End If
    End Sub

    Private Sub CreateClientConnection_Click(sender As Object, e As EventArgs) Handles CreateClientConnection.Click
        Dim sra As New SystemRemoteApps
        RemoteAppCreateClientConnection.CreateClientConnection(sra.GetApp(Me.AppList.SelectedItems(0).Text))
    End Sub

    Private Sub HostOptionsToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles HostOptionsToolStripMenuItem.Click
        RemoteAppHostOptions.SetValues()
        RemoteAppHostOptions.ShowDialog()
    End Sub

    Private Sub AboutToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles AboutToolStripMenuItem.Click
        RemoteAppAboutWindow.ShowDialog()
    End Sub

    Private Sub ExitToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles ExitToolStripMenuItem.Click
        ' Close, not End: End skips the shutdown code that saves the settings
        Me.Close()
    End Sub

    Private Sub WebsiteToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles WebsiteToolStripMenuItem.Click
        System.Diagnostics.Process.Start("https://github.com/sundaysfantasy/remoteapptool")
    End Sub

    Private Sub RemoveUnusedFileTypeAssociationsToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles RemoveUnusedFileTypeAssociationsToolStripMenuItem.Click
        LocalFtaModule.RemoveUnusedFTAs()
    End Sub

    Private Sub NewRemoteAppadvancedToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles NewRemoteAppadvancedToolStripMenuItem.Click
        RemoteAppEditWindow.CreateRemoteApp(True)
        ReloadApps()
    End Sub

    Private Sub BackupAllRemoteAppsToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles BackupAllRemoteAppsToolStripMenuItem.Click
        BackupSaveFileDialog.FileName = System.Net.Dns.GetHostName & " RemoteApps Backup " & DateTime.Now.ToString("yyyy-MM-dd") & ".reg"
        DialogResult = BackupSaveFileDialog.ShowDialog()

        If DialogResult = DialogResult.OK Then
            Dim RemoteAppRegPath = "HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Terminal Server\TSAppAllowList\Applications"
            Dim BackupSavePath = BackupSaveFileDialog.FileName

            Dim StartInfo As New ProcessStartInfo(GetSysDir() & "\reg.exe", "export """ & RemoteAppRegPath & """ """ & BackupSavePath & """ /y")
            StartInfo.WindowStyle = ProcessWindowStyle.Hidden
            StartInfo.UseShellExecute = False
            StartInfo.CreateNoWindow = True
            Using RegProcess As Process = System.Diagnostics.Process.Start(StartInfo)
                RegProcess.WaitForExit()
                If RegProcess.ExitCode <> 0 Then
                    MessageBox.Show("The backup could not be created (reg.exe exit code " & RegProcess.ExitCode & ").", "Backup", MessageBoxButtons.OK, MessageBoxIcon.Error)
                End If
            End Using
        End If

    End Sub

    Private Sub DuplicateToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles DuplicateToolStripMenuItem.Click
        DuplicateRemoteApp(AppList.SelectedItems(0).Text)
        ReloadApps()
    End Sub

    Private Sub DuplicateRemoteApp(AppName As String)
        Dim sra As New SystemRemoteApps
        sra.DuplicateApp(AppName)
    End Sub
End Class