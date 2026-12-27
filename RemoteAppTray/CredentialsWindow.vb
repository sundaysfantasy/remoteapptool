''' <summary>Saves or removes the Remote Desktop credentials for one host.</summary>
Public Class CredentialsWindow
    Inherits Form

    Private ReadOnly HostName As String
    Private ReadOnly UserBox As TextBox
    Private ReadOnly PasswordBox As TextBox

    Public Sub New(host As String, user As String)
        HostName = host
        Text = "Credentials for " & host
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterScreen
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ClientSize = New Size(Px(560), Px(330))

        Dim body As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Padding = New Padding(Px(24), Px(0), Px(24), Px(0)), .BackColor = WindowBack}
        UserBox = New TextBox With {.BorderStyle = BorderStyle.FixedSingle, .Text = If(user, "")}
        PasswordBox = New TextBox With {.BorderStyle = BorderStyle.FixedSingle, .UseSystemPasswordChar = True}
        body.Controls.Add(MakeSettingCard("User name", "User account in the VM, for example Admin or VM\Admin.", UserBox))
        body.Controls.Add(MakeSettingCard("Password", "Stored in Windows Credential Manager on this computer.", PasswordBox))
        AddHandler body.Resize, Sub(s, e)
                                    For Each c As Control In body.Controls
                                        c.Width = body.ClientSize.Width - body.Padding.Horizontal
                                    Next
                                End Sub

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .Padding = New Padding(Px(24), Px(14), Px(24), Px(14)), .BackColor = WindowBack}
        Dim right As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = Px(300), .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim saveButton = MakeButton("Save", True)
        Dim cancelButton = MakeButton("Cancel")
        Dim removeButton = MakeButton("Remove saved")
        removeButton.Margin = New Padding(Px(0))
        removeButton.Enabled = SavedUser(host) IsNot Nothing
        right.Controls.Add(saveButton)
        right.Controls.Add(cancelButton)
        footer.Controls.Add(right)
        footer.Controls.Add(removeButton)
        AcceptButton = saveButton
        Me.CancelButton = cancelButton

        AddHandler saveButton.Click, Sub(s, e) SaveCredentials()
        AddHandler cancelButton.Click, Sub(s, e) Close()
        AddHandler removeButton.Click, Sub(s, e)
                                           CredentialStore.Delete(HostName)
                                           Close()
                                       End Sub

        Controls.Add(body)
        Controls.Add(footer)
        Controls.Add(MakeHeader("Saved credentials", "Remote Desktop connections to " & host & " sign in without asking."))
    End Sub

    Private Sub SaveCredentials()
        If UserBox.Text.Trim() = "" Then
            MessageBox.Show("Enter the user name.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Try
            CredentialStore.Save(HostName, UserBox.Text.Trim(), PasswordBox.Text)
            Close()
        Catch ex As Exception
            MessageBox.Show("The credentials could not be saved:" & vbCrLf & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

End Class
