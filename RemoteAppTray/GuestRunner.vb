''' <summary>Small window shown while RemoteApp Guest answers from the VM.</summary>
Public Class WaitWindow
    Inherits Form

    Private ReadOnly Folder As String
    Private ReadOnly Deadline As Date
    Private ReadOnly Ticker As New Timer With {.Interval = 400}

    Public TimedOut As Boolean
    Public ErrorText As String = ""

    Public Sub New(host As String, exchangeFolder As String, timeoutSeconds As Integer)
        Folder = exchangeFolder
        Deadline = Date.UtcNow.AddSeconds(timeoutSeconds)
        Text = "RemoteApp Tray"
        Font = UiFont(9)
        BackColor = WindowBack
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = True
        ClientSize = New Size(Px(420), Px(130))
        ' In the corner above the notification area and not on top of other windows: the dialogs
        ' of Remote Desktop (connection, credentials, certificate) open in the middle of the screen
        StartPosition = FormStartPosition.Manual
        Dim area = Screen.PrimaryScreen.WorkingArea
        Location = New Point(area.Right - Width - Px(16), area.Bottom - Height - Px(16))

        Dim message As New Label With {
            .Text = "Waiting for the answer of " & host & "..." & vbCrLf & "A Remote Desktop connection to the VM opens for a moment.",
            .Location = New Point(Px(20), Px(18)), .Size = New Size(Px(380), Px(50)), .ForeColor = TextPrimary}
        Dim cancelButton = MakeButton("Cancel")
        cancelButton.Location = New Point(ClientSize.Width - cancelButton.Width - Px(20), ClientSize.Height - cancelButton.Height - Px(16))
        AddHandler cancelButton.Click, Sub(s, e)
                                           DialogResult = DialogResult.Cancel
                                           Close()
                                       End Sub
        Me.CancelButton = cancelButton
        Controls.Add(message)
        Controls.Add(cancelButton)

        AddHandler Ticker.Tick, AddressOf Look
        AddHandler FormClosed, Sub(s, e) Ticker.Dispose()
        Ticker.Start()
    End Sub

    Private Sub Look(sender As Object, e As EventArgs)
        Try
            If File.Exists(Path.Combine(Folder, GuestData.ReportFileName)) Then
                Ticker.Stop()
                DialogResult = DialogResult.OK
                Close()
                Return
            End If
            Dim errorFile = Path.Combine(Folder, GuestData.ErrorFileName)
            If File.Exists(errorFile) Then
                Ticker.Stop()
                ErrorText = File.ReadAllText(errorFile)
                DialogResult = DialogResult.Abort
                Close()
                Return
            End If
        Catch
            ' The file is still being written: look again at the next tick
        End Try
        If Date.UtcNow > Deadline Then
            Ticker.Stop()
            TimedOut = True
            DialogResult = DialogResult.Cancel
            Close()
        End If
    End Sub

End Class

''' <summary>
''' Asks RemoteApp Guest in a VM for a report: starts it as a RemoteApp and waits for the file
''' it writes into a folder of this computer through the redirected drive.
''' </summary>
Module GuestRunner

    Private Function ExchangeRoot() As String
        Return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteApp Tray"), "Exchange")
    End Function

    ''' <summary>Folders left by earlier requests that did not finish.</summary>
    Private Sub RemoveOldFolders(root As String)
        Try
            For Each folder In Directory.GetDirectories(root)
                If Directory.GetCreationTimeUtc(folder) < Date.UtcNow.AddHours(-1) Then Directory.Delete(folder, True)
            Next
        Catch
        End Try
    End Sub

    Public Sub RemoveFolder(folder As String)
        Try
            If Not String.IsNullOrEmpty(folder) AndAlso Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' Returns the report, or Nothing when there was no answer. folder receives the folder with
    ''' the report and the icons; the caller removes it with RemoveFolder. With quiet, nothing is
    ''' shown when there is no answer.
    ''' </summary>
    Public Function Run(host As String, template As RdpApp, command As String, timeoutSeconds As Integer, quiet As Boolean, ByRef folder As String) As GuestReport
        Dim root = ExchangeRoot()
        Directory.CreateDirectory(root)
        RemoveOldFolders(root)
        folder = Path.Combine(root, Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)

        Dim tsFolder = GuestData.ToTsClientPath(folder)
        If tsFolder Is Nothing Then
            If Not quiet Then MessageBox.Show("The folder " & folder & " is not on a local drive, so the VM cannot write its answer there.", "RemoteApp Tray", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return Nothing
        End If

        LaunchGuest(host, template, command, tsFolder)

        Using wait As New WaitWindow(host, folder, timeoutSeconds)
            Dim answer = wait.ShowDialog()
            If answer = DialogResult.OK Then
                Try
                    Return GuestData.Load(Path.Combine(folder, GuestData.ReportFileName))
                Catch ex As Exception
                    If Not quiet Then MessageBox.Show("The answer of " & host & " could not be read:" & vbCrLf & vbCrLf & ex.Message, "RemoteApp Tray", MessageBoxButtons.OK, MessageBoxIcon.Error)
                    Return Nothing
                End Try
            End If
            If quiet Then Return Nothing
            If answer = DialogResult.Abort Then
                MessageBox.Show("RemoteApp Guest in " & host & " reported an error:" & vbCrLf & vbCrLf & wait.ErrorText, "RemoteApp Tray", MessageBoxButtons.OK, MessageBoxIcon.Error)
            ElseIf wait.TimedOut Then
                MessageBox.Show("No answer from " & host & " in " & timeoutSeconds & " seconds." & vbCrLf & vbCrLf &
                                "Check that:" & vbCrLf &
                                "- the VM is running and the connection to it opened;" & vbCrLf &
                                "- Host Options was saved in the VM with this version of RemoteApp Tool, with 'RemoteApp Tray entries' on;" & vbCrLf &
                                "- Drives are allowed in the connection dialog;" & vbCrLf &
                                "- no remote app of this VM was already open: an open session keeps the redirections it started with. Use Close session and try again.",
                                "RemoteApp Tray", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        End Using
        Return Nothing
    End Function

End Module
